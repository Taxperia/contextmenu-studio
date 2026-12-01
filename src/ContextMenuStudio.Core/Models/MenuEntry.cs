namespace ContextMenuStudio.Core.Models;

/// <summary>
/// A single context menu entry discovered on the system (or authored by the user).
/// Immutable snapshot; management services produce new instances via `with`.
/// </summary>
public sealed record MenuEntry
{
    /// <summary>Stable identity: registry path for registry entries, file path for SendTo links.</summary>
    public required string Id { get; init; }

    /// <summary>Registry key backing this entry. Null for SendTo links.</summary>
    public RegistryPath? KeyPath { get; init; }

    /// <summary>File path for SendTo links (.lnk) and ShellNew template files.</summary>
    public string? FilePath { get; init; }

    public MenuLocation Location { get; init; }

    public MenuKind Kind { get; init; } = MenuKind.StaticVerb;

    /// <summary>Registry key name or link file name (never localized).</summary>
    public required string KeyName { get; init; }

    /// <summary>Text shown in the menu (MUIVerb / default value / resolved link name).</summary>
    public required string DisplayName { get; init; }

    /// <summary>Raw default value of the verb key when it differs from DisplayName.</summary>
    public string? RawDisplayValue { get; init; }

    /// <summary>Resolved command line ("shell\verb\command" default value or shellex target).</summary>
    public string? Command { get; init; }

    /// <summary>Command executable extracted from Command, if any.</summary>
    public string? CommandTarget { get; init; }

    public string? Arguments { get; init; }

    public string? IconPath { get; init; }

    public int IconIndex { get; init; }

    public bool Enabled { get; init; } = true;

    public ItemOrigin Origin { get; init; } = ItemOrigin.ThirdParty;

    /// <summary>True when the entry is a critical Windows component the app refuses to delete.</summary>
    public bool IsProtected { get; init; }

    /// <summary>CLSID for shellex handlers and modern packaged entries.</summary>
    public string? Clsid { get; init; }

    /// <summary>File extension (".txt") for FileType location entries and ShellNew.</summary>
    public string? FileExtension { get; init; }

    /// <summary>True when the verb has the "Extended" value (only visible with Shift).</summary>
    public bool Extended { get; init; }

    /// <summary>True when the verb key carries a "Position" value (Top / Bottom).</summary>
    public bool HasPosition => !string.IsNullOrEmpty(Position);

    public string? Position { get; init; }

    /// <summary>True when the verb carries ProgrammaticAccessOnly (hidden from the visible menu).</summary>
    public bool ProgrammaticAccessOnly { get; init; }

    /// <summary>Hive that owns the data; HKCR entries resolve to HKLM or HKCU.</summary>
    public RegistryHiveKind EffectiveHive { get; init; } = RegistryHiveKind.CurrentUser;

    /// <summary>Sub verbs registered under this verb (classic submenus). Empty when none.</summary>
    public IReadOnlyList<MenuEntry> Children { get; init; } = Array.Empty<MenuEntry>();

    /// <summary>True when entry was created by ContextMenu Studio (cms_* key prefix).</summary>
    public bool IsAppManaged => Origin == ItemOrigin.AppManaged;

    /// <summary>Package identity for Windows 11 modern entries, e.g. "Microsoft.WindowsTerminal_8wekyb3d8bbwe".</summary>
    public string? PackageFamilyName { get; init; }

    /// <summary>AppliesTo filter REG_SZ from shellex handlers.</summary>
    public string? AppliesTo { get; init; }

    /// <summary>Issue codes assigned by the analyzer (empty when healthy).</summary>
    public IReadOnlyList<IssueCode> Issues { get; init; } = Array.Empty<IssueCode>();

    /// <summary>Deterministic identifier for a registry backed entry.</summary>
    public static string CreateId(RegistryPath path) => path.ToString().ToUpperInvariant();

    public static string CreateIdForFile(string filePath) => "FILE::" + filePath.ToUpperInvariant();

    public MenuEntry WithIssues(IReadOnlyList<IssueCode> issues) => this with { Issues = issues };

    public override string ToString() => $"{Location}::{KeyName} ({DisplayName})";
}
