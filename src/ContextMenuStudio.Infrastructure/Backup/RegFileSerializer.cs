using System.IO;
using System.Text;
using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Infrastructure.Backup;

/// <summary>
/// Serializes registry snapshots into the documented "Windows Registry Editor Version 5.00"
/// file format so backups can also be imported by regedit directly.
/// </summary>
public static class RegFileSerializer
{
    private const string Header = "Windows Registry Editor Version 5.00";

    public static string Serialize(IEnumerable<RegistryKeySnapshot> snapshots)
    {
        var sb = new StringBuilder(4096);
        sb.Append(Header).Append("\r\n\r\n");

        foreach (var snapshot in snapshots)
        {
            AppendKey(sb, snapshot);
        }

        return sb.ToString();
    }

    private static void AppendKey(StringBuilder sb, RegistryKeySnapshot snapshot)
    {
        var path = ToRegPath(snapshot.Path);
        if (path is null)
        {
            return;
        }

        if (snapshot.Existed)
        {
            sb.Append('[').Append(path).Append(']').Append("\r\n");
            foreach (var value in snapshot.Values)
            {
                AppendValue(sb, value);
            }

            sb.Append("\r\n");
        }
        else
        {
            // regedit removal marker: key with no data after a minus sign.
            sb.Append("[-").Append(path).Append(']').Append("\r\n\r\n");
        }

        foreach (var child in snapshot.SubKeys)
        {
            AppendKey(sb, child);
        }
    }

    private static void AppendValue(StringBuilder sb, RegistryValueData value)
    {
        var name = value.Name.Length == 0 ? "@" : "\"" + Escape(value.Name) + "\"";
        sb.Append(name).Append('=');

        switch (value.Kind)
        {
            case RegistryValueKindKind.String:
                sb.Append('"').Append(Escape(value.AsString() ?? string.Empty)).Append('"');
                break;
            case RegistryValueKindKind.DWord:
                sb.Append("dword:").Append(value.AsInt32().ToString("x8"));
                break;
            case RegistryValueKindKind.QWord:
                var q = value.Data is long l ? l : (long)value.AsInt32();
                sb.Append("qword:").Append(q.ToString("x16"));
                break;
            case RegistryValueKindKind.Binary:
                var bytes = value.Data as byte[] ?? Array.Empty<byte>();
                sb.Append(bytes.Length == 0 ? "hex:" : "hex:" + string.Join(",", bytes.Select(b => b.ToString("x2"))));
                break;
            case RegistryValueKindKind.ExpandString:
                sb.Append("hex(2):").Append(EncodeUtf16Hex(value.AsString() ?? string.Empty));
                break;
            case RegistryValueKindKind.MultiString:
                sb.Append("hex(7):").Append(EncodeMultiStringHex((value.Data as string[]) ?? Array.Empty<string>()));
                break;
            case RegistryValueKindKind.None:
                sb.Append("hex(0):");
                break;
            default:
                sb.Append('"').Append(Escape(value.AsString() ?? string.Empty)).Append('"');
                break;
        }

        sb.Append("\r\n");
    }

    /// <summary>HKCR is not writable in reg files; exported keys map to their long hive names.</summary>
    private static string? ToRegPath(string path)
    {
        var parsed = RegistryPath.TryParse(path);
        if (parsed is null)
        {
            return null;
        }

        var longHive = parsed.Hive switch
        {
            RegistryHiveKind.LocalMachine => "HKEY_LOCAL_MACHINE",
            RegistryHiveKind.CurrentUser => "HKEY_CURRENT_USER",
            RegistryHiveKind.ClassesRoot => "HKEY_CLASSES_ROOT",
            _ => null,
        };
        return longHive + (parsed.SubKey.Length > 0 ? "\\" + parsed.SubKey : string.Empty);
    }

    private static string Escape(string text) => text
        .Replace("\\", "\\\\")
        .Replace("\"", "\\\"")
        .Replace("\r\n", "\\r\\n")
        .Replace("\n", "\\n")
        .Replace("\r", "\\r");

    /// <summary>REG_EXPAND_SZ: UTF-16LE bytes, NUL terminated, grouped as hex pairs.</summary>
    private static string EncodeUtf16Hex(string text)
    {
        var bytes = Encoding.Unicode.GetBytes(text + "\0");
        return string.Join(",", bytes.Select(b => b.ToString("x2")));
    }

    private static string EncodeMultiStringHex(string[] parts)
    {
        var joined = string.Join("\0", parts) + "\0\0";
        var bytes = Encoding.Unicode.GetBytes(joined);
        return string.Join(",", bytes.Select(b => b.ToString("x2")));
    }

    /// <summary>Writes a .reg file using UTF-16LE encoding with BOM (regedit native format).</summary>
    public static void WriteFile(string targetFile, string content)
    {
        File.WriteAllText(targetFile, content, new UnicodeEncoding(bigEndian: false, byteOrderMark: true));
    }
}
