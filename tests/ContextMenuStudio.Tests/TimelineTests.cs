using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;
using Xunit;

namespace ContextMenuStudio.Tests;

/// <summary>Undo/redo semantics over the fake registry.</summary>
public class TimelineTests : IDisposable
{
    private readonly string _tempDir;
    private readonly FakeRegistryStore _registry;
    private readonly SqliteDatabase _database;
    private readonly MutationApplier _applier;
    private readonly HistoryService _history;

    public TimelineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "cms-hist-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _registry = new FakeRegistryStore();
        _database = new SqliteDatabase(Path.Combine(_tempDir, "test.db"));
        _applier = new MutationApplier(_registry);
        _history = new HistoryService(_database, _applier);
    }

    [Fact]
    public async Task UndoRestoresPreviousValue()
    {
        await EnsureDbAsync();
        var path = RegistryPath.CurrentUser(@"Software\Classes\*\shell\cms_a");
        _registry.CreateKey(path);
        _registry.SetValue(path, "MUIVerb", new RegistryValueData { Name = "MUIVerb", Data = "Before" });

        var before = _registry.CaptureKeyTree(path);
        _registry.SetValue(path, "MUIVerb", new RegistryValueData { Name = "MUIVerb", Data = "After" });

        await _history.RecordAsync(new HistoryRecord
        {
            Operation = "Edit",
            Target = "test",
            UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload
            {
                Before = new List<RegistryKeySnapshot> { before },
            }),
        });

        Assert.True(_history.CanUndo);
        var undo = await _history.UndoLastAsync();
        Assert.True(undo.Success);
        Assert.Equal("Before", _registry.GetValues(path).First(v => v.Name == "MUIVerb").AsString());
    }

    [Fact]
    public async Task UndoDeletesKeysCreatedAfterSnapshot()
    {
        await EnsureDbAsync();
        var path = RegistryPath.CurrentUser(@"Software\Classes\*\shell\cms_b");
        var missingState = _registry.CaptureKeyTree(path);

        _registry.CreateKey(path);
        await _history.RecordAsync(new HistoryRecord
        {
            Operation = "Create",
            Target = "test",
            UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload
            {
                Before = new List<RegistryKeySnapshot> { missingState },
            }),
        });

        var undo = await _history.UndoLastAsync();
        Assert.True(undo.Success);
        Assert.False(_registry.KeyExists(path));
    }

    [Fact]
    public async Task NewOperationClearsRedoStack()
    {
        await EnsureDbAsync();
        var path = RegistryPath.CurrentUser(@"Software\Classes\*\shell\cms_c");
        _registry.CreateKey(path);
        var before = _registry.CaptureKeyTree(path);

        await _history.RecordAsync(new HistoryRecord
        {
            Operation = "Edit",
            Target = "t1",
            UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload
            {
                Before = new List<RegistryKeySnapshot> { before },
            }),
        });

        await _history.UndoLastAsync();
        Assert.True(_history.CanRedo);

        // A fresh operation must discard the redo state.
        await _history.RecordAsync(new HistoryRecord
        {
            Operation = "Edit2",
            Target = "t2",
            UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload
            {
                Before = new List<RegistryKeySnapshot> { before },
            }),
        });

        Assert.False(_history.CanRedo);
        Assert.True(_history.CanUndo);
    }

    [Fact]
    public async Task UndoTwiceWithoutRedo_FailsGracefully()
    {
        await EnsureDbAsync();
        var path = RegistryPath.CurrentUser(@"Software\Classes\*\shell\cms_d");
        _registry.CreateKey(path);
        var before = _registry.CaptureKeyTree(path);

        await _history.RecordAsync(new HistoryRecord
        {
            Operation = "Edit",
            Target = "t",
            UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload
            {
                Before = new List<RegistryKeySnapshot> { before },
            }),
        });

        Assert.True((await _history.UndoLastAsync()).Success);
        var second = await _history.UndoLastAsync();
        Assert.False(second.Success);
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
        }
    }
}
