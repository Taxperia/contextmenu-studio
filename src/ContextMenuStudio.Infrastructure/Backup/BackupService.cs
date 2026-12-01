using System.IO;
using System.Security.Cryptography;
using System.Text;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Backup;

/// <summary>
/// Snapshot based backup service. Backups contain only the registry keys and files
/// an operation touches, never unrelated system state. Integrity is verified with SHA-256.
/// </summary>
public sealed class BackupService : IBackupService
{
    private readonly IRegistryStore _registry;
    private readonly IDatabase _database;
    private readonly string _backupDirectory;
    private readonly ILogger<BackupService>? _logger;

    public BackupService(
        IRegistryStore registry,
        IDatabase database,
        string backupDirectory,
        ILogger<BackupService>? logger = null)
    {
        _registry = registry;
        _database = database;
        _backupDirectory = backupDirectory;
        _logger = logger;
        Directory.CreateDirectory(backupDirectory);
    }

    public async Task<OperationResult<BackupInfo>> CreateBackupAsync(
        IEnumerable<MenuEntry>? scope, BackupReason reason, string description, IProgressSink progress)
    {
        var snapshot = new BackupSnapshot
        {
            Reason = reason,
            Description = description,
            RegistryKeys = new List<RegistryKeySnapshot>(),
            Files = new List<FileSnapshot>(),
        };

        var keys = new List<RegistryPath>();
        if (scope is not null)
        {
            foreach (var entry in scope)
            {
                if (entry.KeyPath is not null)
                {
                    keys.Add(ToWritablePath(entry));
                }
                else if (entry.FilePath is not null && File.Exists(entry.FilePath))
                {
                    try
                    {
                        ((List<FileSnapshot>)snapshot.Files).Add(new FileSnapshot
                        {
                            Path = entry.FilePath,
                            Content = await File.ReadAllBytesAsync(entry.FilePath, progress.CancellationToken),
                        });
                    }
                    catch (IOException ex)
                    {
                        _logger?.LogWarning(ex, "Backup could not read {File}", entry.FilePath);
                    }
                }
            }
        }

        var list = keys.DistinctBy(k => k.ToString()).ToList();
        for (var i = 0; i < list.Count; i++)
        {
            progress.CancellationToken.ThrowIfCancellationRequested();
            progress.Report((int)((i + 1) * 100.0 / Math.Max(1, list.Count)), list[i].SubKey);
            try
            {
                ((List<RegistryKeySnapshot>)snapshot.RegistryKeys).Add(_registry.CaptureKeyTree(list[i]));
            }
            catch (RegistryOperationException ex)
            {
                _logger?.LogWarning(ex, "Key not captured: {Path}", list[i]);
            }
        }

        return await SaveSnapshotAsync(snapshot);
    }

    public async Task<OperationResult<BackupInfo>> BackupEntryAsync(MenuEntry entry, BackupReason reason, string description)
        => await CreateBackupAsync(new[] { entry }, reason, description, NullProgressSink.Instance);

    public async Task<OperationResult<BackupInfo>> SaveSnapshotAsync(BackupSnapshot snapshot)
    {
        try
        {
            snapshot = snapshot with
            {
                ApplicationVersion = Environment.Version.ToString(),
            };
            var checksum = ComputeChecksum(snapshot);
            var stored = snapshot with { Checksum = checksum };
            var fileName = $"cms-{snapshot.CreatedUtc:yyyyMMdd-HHmmss}-{snapshot.Id[..8]}.backup.json";
            var fullPath = Path.Combine(_backupDirectory, fileName);
            await File.WriteAllTextAsync(fullPath, CmsJson.Serialize(stored), Encoding.UTF8);

            var info = new BackupInfo
            {
                Id = snapshot.Id,
                CreatedUtc = snapshot.CreatedUtc,
                Reason = snapshot.Reason,
                Description = snapshot.Description,
                RegistryKeyCount = snapshot.RegistryKeys.Count,
                FileCount = snapshot.Files.Count,
                SizeBytes = new FileInfo(fullPath).Length,
                FileName = fileName,
                Checksum = checksum,
            };

            await _database.ExecuteAsync("""
                INSERT INTO backups (id, created_utc, reason, description, key_count, file_count, size_bytes, file_name, checksum)
                VALUES (@id, @created, @reason, @desc, @keys, @files, @size, @file, @checksum)
                """, new Dictionary<string, object?>
            {
                ["@id"] = info.Id,
                ["@created"] = info.CreatedUtc.ToString("O"),
                ["@reason"] = (int)info.Reason,
                ["@desc"] = info.Description,
                ["@keys"] = info.RegistryKeyCount,
                ["@files"] = info.FileCount,
                ["@size"] = info.SizeBytes,
                ["@file"] = info.FileName,
                ["@checksum"] = info.Checksum,
            });

            _logger?.LogInformation("Backup {Id} saved ({Keys} keys, {Files} files)", info.Id, info.RegistryKeyCount, info.FileCount);
            return OperationResult<BackupInfo>.Ok(info);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogError(ex, "Backup save failed");
            return OperationResult<BackupInfo>.Fail(ResultErrorCode.BackupFailed, "Backup could not be written.", ex.Message);
        }
    }

    public async Task<IReadOnlyList<BackupInfo>> ListBackupsAsync()
    {
        var rows = await _database.QueryAsync("SELECT * FROM backups ORDER BY created_utc DESC");
        var list = new List<BackupInfo>(rows.Count);
        foreach (var row in rows)
        {
            list.Add(new BackupInfo
            {
                Id = (string)row["id"]!,
                CreatedUtc = DateTime.Parse((string)row["created_utc"]!).ToUniversalTime(),
                Reason = (BackupReason)Convert.ToInt32(row["reason"]),
                Description = row["description"] as string ?? string.Empty,
                RegistryKeyCount = (int)Convert.ToInt64(row["key_count"] ?? 0L),
                FileCount = (int)Convert.ToInt64(row["file_count"] ?? 0L),
                SizeBytes = Convert.ToInt64(row["size_bytes"] ?? 0L),
                FileName = (string)row["file_name"]!,
                Checksum = row["checksum"] as string ?? string.Empty,
            });
        }

        return list;
    }

    public async Task<OperationResult> RestoreBackupAsync(string backupId, IProgressSink progress)
    {
        var verify = await VerifyBackupAsync(backupId);
        if (!verify.Success)
        {
            return verify;
        }

        var snapshot = await LoadSnapshotAsync(backupId);
        if (snapshot is null)
        {
            return OperationResult.Fail(ResultErrorCode.RestoreFailed, "Backup file is missing or unreadable.");
        }

        // Safety: capture the current state before overwriting it.
        var safety = new BackupSnapshot
        {
            Reason = BackupReason.BeforeRestore,
            Description = $"Automatic safety copy before restoring backup {backupId}",
        };
        foreach (var key in snapshot.RegistryKeys)
        {
            var parsed = RegistryPath.TryParse(key.Path);
            if (parsed is not null)
            {
                ((List<RegistryKeySnapshot>)safety.RegistryKeys).Add(_registry.CaptureKeyTree(parsed));
            }
        }

        foreach (var file in snapshot.Files)
        {
            if (File.Exists(file.Path))
            {
                ((List<FileSnapshot>)safety.Files).Add(new FileSnapshot
                {
                    Path = file.Path,
                    Content = await File.ReadAllBytesAsync(file.Path, progress.CancellationToken),
                });
            }
        }

        await SaveSnapshotAsync(safety);

        var failures = new List<string>();
        var total = snapshot.RegistryKeys.Count + snapshot.Files.Count;
        var done = 0;

        foreach (var key in snapshot.RegistryKeys)
        {
            progress.CancellationToken.ThrowIfCancellationRequested();
            progress.Report((int)(++done * 100.0 / Math.Max(1, total)), key.Path);
            var parsed = RegistryPath.TryParse(key.Path);
            if (parsed is null)
            {
                failures.Add($"Invalid path {key.Path}");
                continue;
            }

            try
            {
                _registry.RestoreKeyTree(parsed, key);
            }
            catch (RegistryOperationException ex)
            {
                failures.Add($"{key.Path}: {ex.Message}");
            }
        }

        foreach (var file in snapshot.Files)
        {
            progress.CancellationToken.ThrowIfCancellationRequested();
            progress.Report((int)(++done * 100.0 / Math.Max(1, total)), file.Path);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file.Path)!);
                await File.WriteAllBytesAsync(file.Path, file.Content, progress.CancellationToken);
            }
            catch (IOException ex)
            {
                failures.Add($"{file.Path}: {ex.Message}");
            }
        }

        _logger?.LogInformation("Backup {Id} restored ({Failures} failures)", backupId, failures.Count);
        return failures.Count == 0
            ? OperationResult.Ok()
            : OperationResult.Fail(ResultErrorCode.RestoreFailed, "Restore finished with errors.", string.Join("; ", failures));
    }

    public async Task<OperationResult> DeleteBackupAsync(string backupId)
    {
        var rows = await _database.QueryAsync(
            "SELECT file_name FROM backups WHERE id = @id", new Dictionary<string, object?> { ["@id"] = backupId });
        if (rows.Count == 0)
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "Backup not found.");
        }

        var fileName = (string)rows[0]["file_name"]!;
        var path = Path.Combine(_backupDirectory, fileName);
        if (File.Exists(path))
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException ex)
            {
                return OperationResult.Fail(ResultErrorCode.OperationFailed, "Backup file could not be deleted.", ex.Message);
            }
        }

        await _database.ExecuteAsync("DELETE FROM backups WHERE id = @id", new Dictionary<string, object?> { ["@id"] = backupId });
        return OperationResult.Ok();
    }

    public async Task<OperationResult> ExportBackupAsync(string backupId, string targetFile, BackupExportFormat format)
    {
        var snapshot = await LoadSnapshotAsync(backupId);
        if (snapshot is null)
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "Backup not found.");
        }

        try
        {
            if (format == BackupExportFormat.Reg)
            {
                RegFileSerializer.WriteFile(targetFile, RegFileSerializer.Serialize(snapshot.RegistryKeys));
            }
            else
            {
                await File.WriteAllTextAsync(targetFile, CmsJson.Serialize(snapshot), Encoding.UTF8);
            }

            return OperationResult.Ok();
        }
        catch (IOException ex)
        {
            return OperationResult.Fail(ResultErrorCode.OperationFailed, "Export failed.", ex.Message);
        }
    }

    public async Task<OperationResult> VerifyBackupAsync(string backupId)
    {
        var snapshot = await LoadSnapshotAsync(backupId);
        if (snapshot is null)
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "Backup not found.");
        }

        var expected = await _database.ScalarAsync<string>(
            "SELECT checksum FROM backups WHERE id = @id", new Dictionary<string, object?> { ["@id"] = backupId });
        if (string.IsNullOrEmpty(expected))
        {
            return OperationResult.Fail(ResultErrorCode.VerificationFailed, "Backup has no recorded checksum.");
        }

        var actual = ComputeChecksum(snapshot);
        return actual.Equals(expected, StringComparison.OrdinalIgnoreCase)
            ? OperationResult.Ok()
            : OperationResult.Fail(ResultErrorCode.VerificationFailed, "Backup integrity check failed.", $"Expected {expected}, got {actual}");
    }

    public async Task<OperationResult<int>> PruneOldBackupsAsync(int retentionDays)
    {
        var cutoff = DateTime.UtcNow.AddDays(-retentionDays);
        var rows = await _database.QueryAsync(
            "SELECT id, created_utc FROM backups WHERE created_utc < @cut",
            new Dictionary<string, object?> { ["@cut"] = cutoff.ToString("O") });

        var removed = 0;
        foreach (var row in rows)
        {
            var delete = await DeleteBackupAsync((string)row["id"]!);
            if (delete.Success)
            {
                removed++;
            }
        }

        return OperationResult<int>.Ok(removed);
    }

    // ------------------------------------------------------------------ internals

    private async Task<BackupSnapshot?> LoadSnapshotAsync(string backupId)
    {
        var rows = await _database.QueryAsync(
            "SELECT file_name FROM backups WHERE id = @id", new Dictionary<string, object?> { ["@id"] = backupId });
        if (rows.Count == 0)
        {
            return null;
        }

        var path = Path.Combine(_backupDirectory, (string)rows[0]["file_name"]!);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var json = await File.ReadAllTextAsync(path, Encoding.UTF8);
            return CmsJson.Deserialize<BackupSnapshot>(json);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            _logger?.LogError(ex, "Backup file unreadable: {Path}", path);
            return null;
        }
    }

    private static string ComputeChecksum(BackupSnapshot snapshot)
    {
        var canonical = snapshot with { Checksum = string.Empty };
        var json = System.Text.Json.JsonSerializer.Serialize(canonical, CmsJson.Compact);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes);
    }

    /// <summary>
    /// Snapshots must be captured at the writable location: HKCR entries resolve to
    /// HKCU\Software\Classes (user) or HKLM\Software\Classes (machine).
    /// </summary>
    internal static RegistryPath ToWritablePath(MenuEntry entry)
    {
        var key = entry.KeyPath!;
        if (key.Hive != RegistryHiveKind.ClassesRoot)
        {
            return key;
        }

        return entry.EffectiveHive == RegistryHiveKind.LocalMachine
            ? ToMachineClasses(key)
            : key.ToUserClasses();
    }

    internal static RegistryPath ToMachineClasses(RegistryPath hkcrPath)
    {
        var sub = hkcrPath.SubKey.StartsWith(RegistryPath.HkcrRoot + "\\", StringComparison.OrdinalIgnoreCase)
            ? hkcrPath.SubKey[(RegistryPath.HkcrRoot.Length + 1)..]
            : hkcrPath.SubKey;
        return RegistryPath.LocalMachine($@"Software\Classes\{sub}");
    }
}
