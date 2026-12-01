using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Core.Abstractions;

/// <summary>Validation report for user authored configurations.</summary>
public sealed class ValidationResult
{
    public bool IsValid => Errors.Count == 0;
    public List<string> Errors { get; } = new();
    public List<string> Warnings { get; } = new();

    public void AddError(string message) => Errors.Add(message);
    public void AddWarning(string message) => Warnings.Add(message);

    public static ValidationResult Success() => new();
}

/// <summary>CRUD + registry lifecycle for user authored menu items.</summary>
public interface ICustomMenuService
{
    Task<IReadOnlyList<CustomMenuItem>> GetAllAsync();

    Task<OperationResult<CustomMenuItem>> SaveAsync(CustomMenuItem item, bool applyToRegistry);

    Task<OperationResult> DeleteAsync(string itemId, bool removeFromRegistry);

    Task<OperationResult<ValidationResult>> ValidateAsync(CustomMenuItem item);

    /// <summary>Installs the item as classic registry verbs (HKCU\Software\Classes).</summary>
    Task<OperationResult> ApplyAsync(CustomMenuItem item);

    /// <summary>Removes the registry verbs but keeps the definition for later re-use.</summary>
    Task<OperationResult> UninstallAsync(string itemId);

    Task<OperationResult<CustomMenuItem>> DuplicateAsync(string itemId);
}

/// <summary>Profile capture, storage and switching.</summary>
public interface IProfileService
{
    Task<IReadOnlyList<Profile>> GetAllAsync();

    Task<OperationResult<Profile>> CreateAsync(string name, string? description);

    Task<OperationResult<Profile>> CreateFromPresetAsync(string presetKey, string name);

    Task<OperationResult> UpdateAsync(Profile profile);

    Task<OperationResult> DeleteAsync(string profileId);

    /// <summary>Captures the enabled state of every app-visible entry into the profile.</summary>
    Task<OperationResult<Profile>> CaptureCurrentStateAsync(string profileId, IReadOnlyList<MenuEntry> currentEntries);

    /// <summary>Applies only the entries the profile explicitly captured.</summary>
    Task<OperationResult> ApplyAsync(string profileId, IProgressSink progress);
}

/// <summary>Template catalog, dependency detection and one click installation.</summary>
public interface ITemplateService
{
    Task<IReadOnlyList<TemplateDefinition>> GetTemplatesAsync();

    Task<ExternalDependency[]> CheckDependenciesAsync(TemplateDefinition template);

    Task<OperationResult> InstallAsync(TemplateDefinition template, IReadOnlyList<MenuLocation> locations, string? iconPath = null);

    Task<OperationResult> UninstallAsync(TemplateDefinition template);

    Task<CustomMenuItem> BuildCustomItemAsync(TemplateDefinition template, IReadOnlyList<MenuLocation> locations, string? iconPath);
}

/// <summary>Finds leftover, broken and suspicious entries. Never deletes anything by itself.</summary>
public interface IAnalysisService
{
    Task<AnalysisReport> AnalyzeAsync(IReadOnlyList<MenuEntry> entries, IProgressSink progress);
}

/// <summary>Environment facts the UI and services rely on.</summary>
public interface IEnvironmentInfo
{
    bool IsWindows11OrLater { get; }
    int BuildNumber { get; }
    string OsVersionString { get; }
    string OsDisplayName { get; }
    string Architecture { get; }
    bool IsUserAdministrator { get; }
    string AppVersion { get; }
    string AppDataDirectory { get; }
    string BackupDirectory { get; }
    string DatabasePath { get; }
    string AppExecutablePath { get; }
}

/// <summary>Refreshes Explorer so registry changes appear immediately.</summary>
public interface IExplorerRefreshService
{
    /// <summary>Broadcasts SHChangeNotify(SHCNE_ASSOCCHANGED) so menus update without a shell restart.</summary>
    void NotifyMenusChanged();

    /// <summary>Restarts Explorer (explicit, user confirmed action only).</summary>
    Task<OperationResult> RestartExplorerAsync();
}
