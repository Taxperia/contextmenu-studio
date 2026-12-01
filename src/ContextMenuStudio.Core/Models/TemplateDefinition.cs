namespace ContextMenuStudio.Core.Models;

public enum TemplateCategory
{
    SoftwareDevelopment = 0,
    FileManagement = 1,
    SystemTools = 2,
    MediaTools = 3,
}

/// <summary>How an optional external dependency is located on the machine.</summary>
public enum DependencyCheckKind
{
    /// <summary>Executable name searched in PATH (e.g. git.exe).</summary>
    PathSearch = 0,

    /// <summary>Fixed well known install path pattern.</summary>
    WellKnownPath = 1,

    /// <summary>Bundled with Windows, always available (powershell.exe).</summary>
    BundledWithWindows = 2,
}

public sealed class ExternalDependency
{
    public required string Name { get; init; }
    public DependencyCheckKind CheckKind { get; init; } = DependencyCheckKind.PathSearch;

    /// <summary>Executable file name for PathSearch, or path template with %ProgramFiles% tokens.</summary>
    public required string Target { get; init; }

    /// <summary>Resolved absolute path when available, null otherwise.</summary>
    public string? ResolvedPath { get; set; }

    public bool IsAvailable =>
        CheckKind == DependencyCheckKind.BundledWithWindows || ResolvedPath is not null;
}

/// <summary>
/// A ready made menu item. The catalog builds real CustomMenuItem instances;
/// nothing is installed until the user confirms.
/// </summary>
public sealed class TemplateDefinition
{
    public required string Key { get; init; }
    public required TemplateCategory Category { get; init; }

    /// <summary>Localization resource key for the display name.</summary>
    public required string NameResourceKey { get; init; }

    /// <summary>Localization resource key for the description.</summary>
    public required string DescriptionResourceKey { get; init; }

    /// <summary>Default target locations the UI can adjust before install.</summary>
    public IReadOnlyList<MenuLocation> DefaultLocations { get; init; } = new[] { MenuLocation.File, MenuLocation.Folder };

    /// <summary>Restrict to file extensions; empty means all files/folders.</summary>
    public IReadOnlyList<string> FileExtensions { get; init; } = Array.Empty<string>();

    /// <summary>Optional external dependencies; templates warn when unavailable.</summary>
    public IReadOnlyList<ExternalDependency> Dependencies { get; init; } = Array.Empty<ExternalDependency>();

    /// <summary>Whether the template works for folders as well as files.</summary>
    public bool SupportsFolders { get; init; } = true;

    public bool IsInstalled { get; set; }
}
