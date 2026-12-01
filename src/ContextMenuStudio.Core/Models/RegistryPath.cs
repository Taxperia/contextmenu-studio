using System.Text;

namespace ContextMenuStudio.Core.Models;

/// <summary>
/// A fully qualified registry path: hive + view + sub key.
/// Implements the same hive/view semantics that Microsoft.Win32.RegistryKey.OpenSubKey exposes.
/// </summary>
public sealed record RegistryPath
{
    public const string HklmRoot = "HKEY_LOCAL_MACHINE";
    public const string HkcuRoot = "HKEY_CURRENT_USER";
    public const string HkcrRoot = "HKEY_CLASSES_ROOT";

    public RegistryHiveKind Hive { get; init; } = RegistryHiveKind.LocalMachine;
    public string SubKey { get; init; } = string.Empty;
    public RegistryViewKind View { get; init; } = RegistryViewKind.Default;

    public static RegistryPath LocalMachine(string subKey, RegistryViewKind view = RegistryViewKind.Default) =>
        new() { Hive = RegistryHiveKind.LocalMachine, SubKey = Normalize(subKey), View = view };

    public static RegistryPath CurrentUser(string subKey, RegistryViewKind view = RegistryViewKind.Default) =>
        new() { Hive = RegistryHiveKind.CurrentUser, SubKey = Normalize(subKey), View = view };

    public static RegistryPath ClassesRoot(string subKey, RegistryViewKind view = RegistryViewKind.Default) =>
        new() { Hive = RegistryHiveKind.ClassesRoot, SubKey = Normalize(subKey), View = view };

    /// <summary>Parses strings such as "HKEY_LOCAL_MACHINE\SOFTWARE\..." or "HKLM\...". Returns null when malformed.</summary>
    public static RegistryPath? TryParse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var parts = text.Trim().Split('\\', 2);
        var hiveName = parts[0].Trim().ToUpperInvariant();
        var hive = hiveName switch
        {
            "HKEY_LOCAL_MACHINE" or "HKLM" => RegistryHiveKind.LocalMachine,
            "HKEY_CURRENT_USER" or "HKCU" => RegistryHiveKind.CurrentUser,
            "HKEY_CLASSES_ROOT" or "HKCR" => RegistryHiveKind.ClassesRoot,
            _ => (RegistryHiveKind?)null,
        };

        if (hive is null)
        {
            return null;
        }

        var rest = parts.Length > 1 ? Normalize(parts[1]) : string.Empty;
        return new RegistryPath { Hive = hive.Value, SubKey = rest };
    }

    public static string Normalize(string subKey) =>
        subKey.Trim().Replace('/', '\\').Trim('\\');

    public RegistryPath Join(string child) => this with
    {
        SubKey = string.IsNullOrEmpty(child) ? SubKey : $"{SubKey}\\{Normalize(child)}",
    };

    /// <summary>The same path expressed in HKCU\Software\Classes, which merges into HKCR for the current user.</summary>
    public RegistryPath ToUserClasses()
    {
        var sub = SubKey.StartsWith(HkcrRoot + "\\", StringComparison.OrdinalIgnoreCase)
            ? SubKey[(HkcrRoot.Length + 1)..]
            : SubKey;
        return CurrentUser($@"Software\Classes\{sub}");
    }

    public override string ToString() => $"{HiveToString()}\\{SubKey}";

    /// <summary>Regedit compatible display name (HKEY_LOCAL_MACHINE\...).</summary>
    public string ToLongString() => $"{HiveToLongString()}\\{SubKey}";

    public string HiveToString() => Hive switch
    {
        RegistryHiveKind.LocalMachine => "HKLM",
        RegistryHiveKind.CurrentUser => "HKCU",
        RegistryHiveKind.ClassesRoot => "HKCR",
        _ => throw new ArgumentOutOfRangeException(nameof(Hive)),
    };

    public string HiveToLongString() => Hive switch
    {
        RegistryHiveKind.LocalMachine => HklmRoot,
        RegistryHiveKind.CurrentUser => HkcuRoot,
        RegistryHiveKind.ClassesRoot => HkcrRoot,
        _ => throw new ArgumentOutOfRangeException(nameof(Hive)),
    };
}

public enum RegistryHiveKind
{
    LocalMachine = 0,
    CurrentUser = 1,
    ClassesRoot = 2,
}

public enum RegistryViewKind
{
    Default = 0,
    Registry64 = 1,
    Registry32 = 2,
}

public enum RegistryValueKindKind
{
    String = 0,
    ExpandString = 1,
    Binary = 2,
    DWord = 3,
    QWord = 4,
    MultiString = 5,
    None = 6,
    Unknown = 7,
}

/// <summary>A single registry value, view independent.</summary>
public sealed record RegistryValueData
{
    public string Name { get; init; } = string.Empty;
    public RegistryValueKindKind Kind { get; init; } = RegistryValueKindKind.String;
    public object? Data { get; init; }

    public string? AsString() => Data as string;

    public int AsInt32(int fallback = 0) => Data switch
    {
        int i => i,
        long l => unchecked((int)l),
        byte[] b when b.Length >= 4 => BitConverter.ToInt32(b, 0),
        _ => fallback,
    };
}
