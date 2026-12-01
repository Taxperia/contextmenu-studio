using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Backup;
using Xunit;

namespace ContextMenuStudio.Tests;

/// <summary>REG file serialization must produce regedit compatible output.</summary>
public class RegFileSerializerTests
{
    [Fact]
    public void SerializesStringAndDwordValues()
    {
        var snapshots = new[]
        {
            new RegistryKeySnapshot
            {
                Path = @"HKCU\Software\Classes\*\shell\cms_test",
                Existed = true,
                Values = new List<RegistryValueData>
                {
                    new() { Name = "MUIVerb", Kind = RegistryValueKindKind.String, Data = "Test item" },
                    new() { Name = "Sort", Kind = RegistryValueKindKind.DWord, Data = 1 },
                },
            },
        };

        var content = RegFileSerializer.Serialize(snapshots);

        Assert.StartsWith("Windows Registry Editor Version 5.00", content);
        Assert.Contains("[HKEY_CURRENT_USER\\Software\\Classes\\*\\shell\\cms_test]", content);
        Assert.Contains("\"MUIVerb\"=\"Test item\"", content);
        Assert.Contains("\"Sort\"=dword:00000001", content);
    }

    [Fact]
    public void SerializesMissingKeysAsRemoveMarkers()
    {
        var snapshots = new[]
        {
            new RegistryKeySnapshot
            {
                Path = @"HKCU\Software\Classes\Gone",
                Existed = false,
            },
        };

        var content = RegFileSerializer.Serialize(snapshots);
        Assert.Contains("[-HKEY_CURRENT_USER\\Software\\Classes\\Gone]", content);
    }

    [Fact]
    public void SerializesExpandStringAsHex2()
    {
        var snapshots = new[]
        {
            new RegistryKeySnapshot
            {
                Path = @"HKLM\Software\Test",
                Existed = true,
                Values = new List<RegistryValueData>
                {
                    new() { Name = "Path", Kind = RegistryValueKindKind.ExpandString, Data = "%SystemRoot%" },
                },
            },
        };

        var content = RegFileSerializer.Serialize(snapshots);
        Assert.Contains("\"Path\"=hex(2):", content);
    }

    [Fact]
    public void WritesUtf16FileWithBom()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"cms-test-{Guid.NewGuid():N}.reg");
        try
        {
            RegFileSerializer.WriteFile(temp, "Windows Registry Editor Version 5.00\r\n");
            var bytes = File.ReadAllBytes(temp);
            // UTF-16LE BOM = FF FE
            Assert.Equal(0xFF, bytes[0]);
            Assert.Equal(0xFE, bytes[1]);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
