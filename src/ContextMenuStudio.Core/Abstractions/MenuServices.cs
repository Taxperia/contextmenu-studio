using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Core.Abstractions;

/// <summary>Discovers context menu entries across all managed locations.</summary>
public interface IMenuScanner
{
    /// <summary>Scans every managed location. Runs fully off the UI thread; cancellable.</summary>
    Task<IReadOnlyList<MenuEntry>> ScanAsync(IProgressSink progress, ScanOptions? options = null);

    Task<IReadOnlyList<MenuEntry>> ScanLocationAsync(MenuLocation location, IProgressSink progress);
}

public sealed class ScanOptions
{
    public bool IncludeChildren { get; set; } = true;
    public bool IncludeShellExtensions { get; set; } = true;
    public bool IncludeSendTo { get; set; } = true;
    public bool IncludeNewMenu { get; set; } = true;
    public List<MenuLocation>? OnlyLocations { get; set; }
    public RegistryViewKind View { get; set; } = RegistryViewKind.Default;
}

/// <summary>Applies state changes and edits to discovered entries.</summary>
public interface IMenuManagementService
{
    Task<OperationResult> SetEnabledAsync(MenuEntry entry, bool enabled);

    Task<OperationResult> DeleteAsync(MenuEntry entry);

    Task<OperationResult> SetDisplayNameAsync(MenuEntry entry, string newDisplayName);

    Task<OperationResult> SetIconAsync(MenuEntry entry, string? iconPath, int iconIndex);

    Task<OperationResult> SetExtendedAsync(MenuEntry entry, bool showOnlyWithShift);

    Task<OperationResult> SetPositionAsync(MenuEntry entry, string? position);

    /// <summary>Reorders custom (app managed) verbs by rewriting the registry key order.</summary>
    Task<OperationResult> ReorderAsync(MenuLocation location, IReadOnlyList<string> orderedVerbNames);

    /// <summary>Entry id -> enabled state for the current machine state (profile capture / restore).</summary>
    Task<Dictionary<string, bool>> CaptureEnabledStatesAsync(IEnumerable<MenuEntry> entries);
}

/// <summary>Snapshot based backup and restore with integrity verification.</summary>
public interface IBackupService
{
    Task<OperationResult<BackupInfo>> CreateBackupAsync(
        IEnumerable<MenuEntry>? scope, BackupReason reason, string description, IProgressSink progress);

    Task<IReadOnlyList<BackupInfo>> ListBackupsAsync();

    Task<OperationResult> RestoreBackupAsync(string backupId, IProgressSink progress);

    Task<OperationResult> DeleteBackupAsync(string backupId);

    Task<OperationResult> ExportBackupAsync(string backupId, string targetFile, BackupExportFormat format);

    Task<OperationResult> VerifyBackupAsync(string backupId);

    Task<OperationResult<int>> PruneOldBackupsAsync(int retentionDays);

    /// <summary>Backs up a single entry (used by every mutating operation before it runs).</summary>
    Task<OperationResult<BackupInfo>> BackupEntryAsync(MenuEntry entry, BackupReason reason, string description);

    /// <summary>Persists a snapshot that was captured by the caller (pre-operation state).</summary>
    Task<OperationResult<BackupInfo>> SaveSnapshotAsync(BackupSnapshot snapshot);
}

public enum BackupExportFormat
{
    Json = 0,
    Reg = 1,
}

/// <summary>Undo/redo over registry and file mutations plus a queryable operation log.</summary>
public interface IHistoryService
{
    Task<OperationResult> RecordAsync(HistoryRecord record);

    Task<OperationResult> UndoLastAsync();

    Task<OperationResult> RedoLastAsync();

    Task<IReadOnlyList<HistoryRecord>> GetRecentAsync(int count);

    Task ClearAsync();

    bool CanUndo { get; }

    bool CanRedo { get; }
}
