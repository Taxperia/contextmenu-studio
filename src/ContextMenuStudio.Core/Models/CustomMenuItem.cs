namespace ContextMenuStudio.Core.Models;

/// <summary>
/// A user authored menu item. Serialized to JSON and applied as classic registry verbs
/// (HKCU\Software\Classes) so no admin rights are required.
/// </summary>
public sealed class CustomMenuItem
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    /// <summary>Registry verb key name. Assigned on first apply, prefixed with cms_.</summary>
    public string VerbName { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Icon file path. Supports ,index suffix resolved by the shell.</summary>
    public string? IconPath { get; set; }

    public CustomActionType ActionType { get; set; } = CustomActionType.LaunchApplication;

    /// <summary>Executable / file / folder / URL / script depending on ActionType.</summary>
    public string Command { get; set; } = string.Empty;

    /// <summary>Inline command for Cmd/PowerShell actions.</summary>
    public string? InlineCommand { get; set; }

    public string? Arguments { get; set; }

    public string? WorkingDirectory { get; set; }

    public bool RunAsAdmin { get; set; }

    public MultiFileMode MultiFileBehavior { get; set; } = MultiFileMode.PassAllSelected;

    /// <summary>Locations where this item appears.</summary>
    public List<MenuLocation> Locations { get; set; } = new();

    /// <summary>When set, the item is registered per extension (SystemFileAssociations).</summary>
    public List<string> FileExtensions { get; set; } = new();

    /// <summary>Show only when Shift is held ("Extended" verb value).</summary>
    public bool ShowOnlyWithShift { get; set; }

    /// <summary>Verb Position value: "Top" or "Bottom". Null follows the default order.</summary>
    public string? Position { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>Nested sub items rendered as classic submenus (one level of nesting per registry rules).</summary>
    public List<CustomMenuItem> SubItems { get; set; } = new();

    /// <summary>Separator rendered after the item ("SeparatorAfter" style key). Windows honors an empty
    /// key name reserved for separators only on some surfaces, so we emulate with a titled dash rule.</summary>
    public bool SeparatorAfter { get; set; }

    public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;

    public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Installed locations recorded after a successful apply (for reliable uninstall).</summary>
    public List<string> AppliedRegistryPaths { get; set; } = new();

    public bool HasSubItems => SubItems.Count > 0;

    /// <summary>Registry verb names must be valid key names.</summary>
    public static string BuildVerbName(string title)
    {
        var invalid = new char[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };
        var sb = new System.Text.StringBuilder();
        foreach (var c in title.Trim())
        {
            sb.Append(invalid.Contains(c) ? '_' : c);
        }

        var name = sb.ToString().Trim();
        if (name.Length == 0)
        {
            name = "Item";
        }

        return name.Length > 60 ? name[..60] : name;
    }
}
