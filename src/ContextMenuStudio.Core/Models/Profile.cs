namespace ContextMenuStudio.Core.Models;

/// <summary>A named set of enable/disable decisions that can be applied and switched.</summary>
public sealed record Profile
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public ProfileKind Kind { get; init; } = ProfileKind.Custom;

    public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;

    public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>EntryId -> enabled state. Only entries explicitly captured by the profile.</summary>
    public Dictionary<string, bool> EntryStates { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Metadata per captured entry so the profile remains understandable and reviewable.</summary>
    public Dictionary<string, ProfileEntryInfo> EntryInfos { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Human readable snapshot of an entry captured into a profile.</summary>
public sealed class ProfileEntryInfo
{
    public string DisplayName { get; init; } = string.Empty;
    public MenuLocation Location { get; init; }
    public string? Command { get; init; }
    public string? KeyPath { get; init; }
}

/// <summary>Preset profile templates shipped with the app.</summary>
public static class ProfilePresets
{
    public static IReadOnlyList<PresetDefinition> Presets { get; } = new[]
    {
        new PresetDefinition("developer", "Profile.Developer", MenuLocation.File, MenuLocation.Folder, MenuLocation.FolderBackground, MenuLocation.DesktopBackground),
        new PresetDefinition("gamer", "Profile.Gamer", MenuLocation.DesktopBackground, MenuLocation.ThisPC),
        new PresetDefinition("designer", "Profile.Designer", MenuLocation.File, MenuLocation.Folder),
        new PresetDefinition("sysadmin", "Profile.SysAdmin", MenuLocation.ThisPC, MenuLocation.Drive, MenuLocation.RecycleBin),
        new PresetDefinition("minimalist", "Profile.Minimalist", MenuLocation.File, MenuLocation.Folder, MenuLocation.DesktopBackground),
    };

    public sealed record PresetDefinition(string Key, string NameResourceKey, params MenuLocation[] ScopedLocations);
}
