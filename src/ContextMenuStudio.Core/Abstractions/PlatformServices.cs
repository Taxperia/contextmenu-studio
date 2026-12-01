using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Core.Abstractions;

/// <summary>Loads and persists application settings.</summary>
public interface ISettingsService
{
    AppSettings Settings { get; }

    Task SaveAsync();

    /// <summary>Resets to defaults (explicit user action).</summary>
    Task ResetAsync();

    event EventHandler? SettingsChanged;
}

/// <summary>Persists structured LogRecords as JSON lines.</summary>
public interface ILogStore
{
    void Write(LogRecord record);

    Task<IReadOnlyList<LogRecord>> ReadRecentAsync(int count);

    Task ClearAsync();
}

/// <summary>
/// Runs a batch of registry operations in an elevated helper process.
/// The app itself stays non elevated; UAC appears only when HKLM writes are required.
/// </summary>
public interface IElevationService
{
    bool IsElevated { get; }

    /// <summary>Returns true when the batch needs elevation (any HKLM target outside user scope).</summary>
    bool RequiresElevation(IReadOnlyList<ElevatedRegistryOperation> operations);

    Task<OperationResult> ExecuteAsync(IReadOnlyList<ElevatedRegistryOperation> operations, string description);
}

/// <summary>A single serialized registry mutation for the elevated helper.</summary>
public sealed class ElevatedRegistryOperation
{
    public string Kind { get; init; } = "set";

    /// <summary>Values: set | deleteKey | createKey | deleteValue</summary>
    public string Path { get; init; } = string.Empty;

    public string ValueName { get; init; } = string.Empty;

    public string ValueType { get; init; } = "String";

    public string? StringData { get; init; }
    public int IntData { get; init; }
    public string? HexData { get; init; }

    /// <summary>Serialized RegistryKeySnapshot for restore style operations.</summary>
    public string? SnapshotJson { get; init; }
}

/// <summary>Checks GitHub Releases for updates, downloads and verifies them.</summary>
public interface IUpdateService
{
    Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellation = default);

    Task<OperationResult<string>> DownloadAsync(UpdateInfo update, IProgress<(long received, long total)> progress, CancellationToken cancellation = default);

    Task<IReadOnlyList<UpdateInfo>> GetRecentReleasesAsync(int count, CancellationToken cancellation = default);
}

public sealed class UpdateCheckResult
{
    public bool Success { get; init; }
    public bool UpdateAvailable { get; init; }
    public UpdateInfo? Latest { get; init; }
    public string? ErrorMessage { get; init; }
    public string CurrentVersion { get; init; } = string.Empty;
}

public sealed class UpdateInfo
{
    public string Version { get; init; } = string.Empty;
    public string TagName { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string ReleaseNotes { get; init; } = string.Empty;
    public bool IsPrerelease { get; init; }
    public DateTime PublishedUtc { get; init; }
    public string? InstallerUrl { get; init; }
    public long InstallerSizeBytes { get; init; }
    public string? InstallerSha256 { get; init; }
    public string HtmlUrl { get; init; } = string.Empty;
}

/// <summary>SQLite backed persistence for custom items, profiles, history and backup metadata.</summary>
public interface IDatabase
{
    Task InitializeAsync();

    Task<int> ExecuteAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null);

    /// <summary>Returns rows as name -> value dictionaries. Values are long/string/byte[]/double/dblnull.</summary>
    Task<List<Dictionary<string, object?>>> QueryAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null);

    Task<T?> ScalarAsync<T>(string sql, IReadOnlyDictionary<string, object?>? parameters = null);
}
