using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Backup;
using ContextMenuStudio.Infrastructure.Storage;
using Xunit;

namespace ContextMenuStudio.Tests;

/// <summary>
/// Backup save/restore/verify flow against the fake registry and a temp directory.
/// </summary>
public class BackupServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly FakeRegistryStore _registry;
    private readonly SqliteDatabase _database;
    private readonly BackupService _backup;

    public BackupServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "cms-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _registry = new FakeRegistryStore();
        _database = new SqliteDatabase(Path.Combine(_tempDir, "test.db"));
        _backup = new BackupService(_registry, _database, Path.Combine(_tempDir, "backups"));
    }

    [Fact]
    public async Task SaveSnapshot_PersistsAndVerifies()
    {
        await EnsureDbAsync();
        var snapshot = new BackupSnapshot
        {
            Description = "unit test",
            RegistryKeys = new List<RegistryKeySnapshot>
            {
                new()
                {
                    Path = @"HKCU\Software\Classes\*\shell\cms_x",
                    Existed = true,
                    Values = new List<RegistryValueData>
                    {
                        new() { Name = "MUIVerb", Kind = RegistryValueKindKind.String, Data = "Item" },
                    },
                },
            },
        };

        var save = await _backup.SaveSnapshotAsync(snapshot);
        Assert.True(save.Success);

        var verify = await _backup.VerifyBackupAsync(save.Value!.Id);
        Assert.True(verify.Success);

        var list = await _backup.ListBackupsAsync();
        Assert.Single(list);
        Assert.Equal(1, list[0].RegistryKeyCount);
    }

    [Fact]
    public async Task Restore_RecreatesDeletedKeys()
    {
        await EnsureDbAsync();
        var path = RegistryPath.CurrentUser(@"Software\Classes\*\shell\cms_restore");
        _registry.CreateKey(path);
        _registry.SetValue(path, "MUIVerb", new RegistryValueData { Name = "MUIVerb", Data = "Mine" });

        var before = _registry.CaptureKeyTree(path);
        var save = await _backup.SaveSnapshotAsync(new BackupSnapshot
        {
            Description = "pre-delete",
            RegistryKeys = new List<RegistryKeySnapshot> { before },
        });
        Assert.True(save.Success);

        // Simulate the deletion the user performs.
        _registry.DeleteKeyTree(path);
        Assert.False(_registry.KeyExists(path));

        var restore = await _backup.RestoreBackupAsync(save.Value!.Id, NullProgressSink.Instance);
        Assert.True(restore.Success);
        Assert.True(_registry.KeyExists(path));
        Assert.Equal("Mine", _registry.GetValues(path).First(v => v.Name == "MUIVerb").AsString());
    }

    [Fact]
    public async Task Restore_RemovesKeysThatDidNotExistBefore()
    {
        await EnsureDbAsync();
        var path = RegistryPath.CurrentUser(@"Software\Classes\*\shell\cms_extra");
        var beforeState = _registry.CaptureKeyTree(path); // did not exist
        Assert.False(beforeState.Existed);

        _registry.CreateKey(path);
        _registry.SetValue(path, "MUIVerb", new RegistryValueData { Name = "MUIVerb", Data = "New" });

        var save = await _backup.SaveSnapshotAsync(new BackupSnapshot
        {
            Description = "pre-create",
            RegistryKeys = new List<RegistryKeySnapshot> { beforeState },
        });

        var restore = await _backup.RestoreBackupAsync(save.Value!.Id, NullProgressSink.Instance);
        Assert.True(restore.Success);
        Assert.False(_registry.KeyExists(path));
    }

    [Fact]
    public async Task TamperedBackup_FailsVerification()
    {
        await EnsureDbAsync();
        var save = await _backup.SaveSnapshotAsync(new BackupSnapshot { Description = "to tamper" });
        Assert.True(save.Success);

        // Corrupt the file contents on disk.
        var file = Path.Combine(_tempDir, "backups", save.Value!.FileName);
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"description\"", "\"tampered\"", StringComparison.Ordinal));

        var verify = await _backup.VerifyBackupAsync(save.Value.Id);
        Assert.False(verify.Success);
    }

    [Fact]
    public async Task PruneOldBackups_RemovesOnlyOldOnes()
    {
        await EnsureDbAsync();
        var fresh = await _backup.SaveSnapshotAsync(new BackupSnapshot { Description = "fresh" });

        var old = new BackupSnapshot { Description = "old", CreatedUtc = DateTime.UtcNow.AddDays(-90) };
        var oldSave = await _backup.SaveSnapshotAsync(old);

        var pruned = await _backup.PruneOldBackupsAsync(retentionDays: 30);
        Assert.Equal(1, pruned.Value);

        var remaining = await _backup.ListBackupsAsync();
        Assert.Single(remaining);
        Assert.Equal(fresh.Value!.Id, remaining[0].Id);
    }


    // xunit v2 IAsyncLifetime deadlocks under the vstest adapter on this machine setup,
    // so initialization is awaited lazily inside each test instead.
    private readonly SemaphoreSlim _initGate = new(1, 1);
    private bool _initialized;

    private async Task EnsureDbAsync()
    {
        if (_initialized)
        {
            return;
        }

        await _initGate.WaitAsync();
        try
        {
            if (!_initialized)
            {
                await _database.InitializeAsync();
                _initialized = true;
            }
        }
        finally
        {
            _initGate.Release();
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
            // best effort cleanup
        }
    }
}
