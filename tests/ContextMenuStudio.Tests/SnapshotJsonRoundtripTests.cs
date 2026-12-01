using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;
using Xunit;

namespace ContextMenuStudio.Tests;

/// <summary>
/// Registry snapshots travel through JSON for backups and undo payloads.
/// Values must come back with their exact type, never as JsonElement.
/// </summary>
public class SnapshotJsonRoundtripTests
{
    private static RegistryKeySnapshot Sample() => new()
    {
        Path = @"HKCU\Software\Classes\*\shell\cms_x",
        Existed = true,
        Values = new List<RegistryValueData>
        {
            new() { Name = "", Kind = RegistryValueKindKind.String, Data = "Default display" },
            new() { Name = "MUIVerb", Kind = RegistryValueKindKind.String, Data = "Item" },
            new() { Name = "Sort", Kind = RegistryValueKindKind.DWord, Data = 7 },
            new() { Name = "Big", Kind = RegistryValueKindKind.QWord, Data = 1234567890123L },
            new() { Name = "Blob", Kind = RegistryValueKindKind.Binary, Data = new byte[] { 1, 2, 3 } },
            new() { Name = "Path", Kind = RegistryValueKindKind.ExpandString, Data = "%SystemRoot%" },
            new() { Name = "Lines", Kind = RegistryValueKindKind.MultiString, Data = new[] { "a", "b" } },
        },
        SubKeys = new List<RegistryKeySnapshot>
        {
            new()
            {
                Path = @"HKCU\Software\Classes\*\shell\cms_x\command",
                Existed = true,
                Values = new List<RegistryValueData>
                {
                    new() { Name = "", Kind = RegistryValueKindKind.String, Data = "cmd.exe" },
                },
            },
        },
    };

    [Fact]
    public void ValuesKeepTheirTypesThroughJson()
    {
        var snapshot = Sample();
        var json = CmsJson.Serialize(snapshot);
        var restored = CmsJson.Deserialize<RegistryKeySnapshot>(json)!;

        Assert.True(restored.Existed);
        Assert.Equal(7, restored.Values.Count);

        var mui = restored.Values.First(v => v.Name == "MUIVerb");
        Assert.Equal("Item", mui.AsString());

        Assert.Equal(7, restored.Values.First(v => v.Name == "Sort").AsInt32());

        var big = restored.Values.First(v => v.Name == "Big");
        Assert.Equal(1234567890123L, big.Data);

        var blob = restored.Values.First(v => v.Name == "Blob").Data;
        Assert.IsType<byte[]>(blob);
        Assert.Equal(new byte[] { 1, 2, 3 }, blob);

        Assert.Equal("%SystemRoot%", restored.Values.First(v => v.Name == "Path").AsString());

        var multi = restored.Values.First(v => v.Name == "Lines").Data;
        Assert.Equal(new[] { "a", "b" }, multi);

        Assert.Single(restored.SubKeys);
        Assert.Equal("cmd.exe", restored.SubKeys[0].Values[0].AsString());
    }

    [Fact]
    public void CompactPayloadRoundtripWorks()
    {
        var payload = new MutationPayload
        {
            Before = new List<RegistryKeySnapshot> { Sample() },
        };
        var json = CmsJson.SerializeCompact(payload);
        var restored = CmsJson.Deserialize<MutationPayload>(json)!;

        var mui = restored.Before[0].Values.First(v => v.Name == "MUIVerb");
        Assert.Equal("Item", mui.AsString());
    }
}
