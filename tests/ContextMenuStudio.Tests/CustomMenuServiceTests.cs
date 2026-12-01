using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Custom;
using ContextMenuStudio.Infrastructure.Registry;
using ContextMenuStudio.Infrastructure.Backup;
using ContextMenuStudio.Infrastructure.Storage;
using ContextMenuStudio.Infrastructure.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ContextMenuStudio.Tests;

/// <summary>
/// Custom item lifecycle against the fake registry: apply, discover, uninstall.
/// No real registry keys are touched anywhere in this class.
/// </summary>
public class CustomMenuServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly FakeRegistryStore _registry;
    private readonly SqliteDatabase _database;
    private readonly BackupService _backup;
    private readonly MutationApplier _applier;
    private readonly HistoryService _history;
    private readonly CustomMenuService _service;

    public CustomMenuServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "cms-custom-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _registry = new FakeRegistryStore();
        _database = new SqliteDatabase(Path.Combine(_tempDir, "test.db"));
        _backup = new BackupService(_registry, _database, Path.Combine(_tempDir, "backups"));
        _applier = new MutationApplier(_registry);
        _history = new HistoryService(_database, _applier);
        // Tests must never touch the real registry: inject the fake store into the elevation executor.
        var elevation = new ElevationService("cms.exe", _registry);
        var shell = new ExplorerRefreshService();
        _service = new CustomMenuService(
            _database, _registry, _backup, _history, elevation, shell,
            new JsonLogStore(Path.Combine(_tempDir, "logs")),
            NullLogger<CustomMenuService>.Instance);
    }

    private static CustomMenuItem SampleItem() => new()
    {
        Title = "Open in test app",
        ActionType = CustomActionType.LaunchApplication,
        Command = @"C:\Windows\System32\notepad.exe",
        Locations = new List<MenuLocation> { MenuLocation.File },
        MultiFileBehavior = MultiFileMode.PassAllSelected,
    };

    [Fact]
    public async Task SaveWithApply_RegistersUserVerb()
    {
        await EnsureDbAsync();
        var item = SampleItem();
        var result = await _service.SaveAsync(item, applyToRegistry: true);
        Assert.True(result.Success);

        var verbRoot = MenuLocations.GetUserVerbRoot(MenuLocation.File).Join(item.VerbName);
        Assert.True(_registry.KeyExists(verbRoot));

        var values = _registry.GetValues(verbRoot);
        Assert.Contains(values, v => v.Name == "MUIVerb" && v.AsString() == "Open in test app");

        var commandValues = _registry.GetValues(verbRoot.Join("command"));
        Assert.Contains(commandValues, v => (v.AsString() ?? string.Empty).Contains("notepad.exe", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ValidationRejectsInvalidItems()
    {
        await EnsureDbAsync();
        var invalid = new CustomMenuItem
        {
            Title = string.Empty,
            ActionType = CustomActionType.OpenWebsite,
            Command = "not-a-url",
            Locations = new List<MenuLocation>(),
        };

        var result = await _service.SaveAsync(invalid, applyToRegistry: false);
        Assert.False(result.Success);
    }

    [Fact]
    public async Task ValidationWarnsOnMissingTarget()
    {
        await EnsureDbAsync();
        var item = SampleItem();
        item.Command = @"C:\Definitely\Missing\app.exe";
        var validation = await _service.ValidateAsync(item);
        Assert.True(validation.Value!.IsValid);
        Assert.NotEmpty(validation.Value.Warnings);
    }

    [Fact]
    public async Task Uninstall_RemovesRegistryKeys()
    {
        await EnsureDbAsync();
        var item = SampleItem();
        await _service.SaveAsync(item, applyToRegistry: true);
        var verbRoot = MenuLocations.GetUserVerbRoot(MenuLocation.File).Join(item.VerbName);
        Assert.True(_registry.KeyExists(verbRoot));

        var uninstall = await _service.UninstallAsync(item.Id);
        Assert.True(uninstall.Success);
        Assert.False(_registry.KeyExists(verbRoot));
    }

    [Fact]
    public async Task Duplicate_CreatesIndependentCopy()
    {
        await EnsureDbAsync();
        var item = SampleItem();
        await _service.SaveAsync(item, applyToRegistry: false);

        var duplicate = await _service.DuplicateAsync(item.Id);
        Assert.True(duplicate.Success);
        Assert.NotEqual(item.Id, duplicate.Value!.Id);
        Assert.Contains("(copy)", duplicate.Value.Title);

        var all = await _service.GetAllAsync();
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task SubItems_RegisterUnderParentVerb()
    {
        await EnsureDbAsync();
        var item = SampleItem();
        item.SubItems.Add(new CustomMenuItem
        {
            Title = "Sub action",
            ActionType = CustomActionType.LaunchApplication,
            Command = @"C:\Windows\System32\mspaint.exe",
        });

        var result = await _service.SaveAsync(item, applyToRegistry: true);
        Assert.True(result.Success);

        var parent = MenuLocations.GetUserVerbRoot(MenuLocation.File).Join(item.VerbName);
        Assert.True(_registry.KeyExists(parent));

        // SubCommands value marks the parent as a submenu container.
        Assert.Contains(_registry.GetValues(parent), v => v.Name == "SubCommands");

        var subFound = _registry.GetSubKeyNames(parent.Join("shell"))
            .Any(k => k.StartsWith(MenuLocations.AppVerbPrefix, StringComparison.OrdinalIgnoreCase));
        Assert.True(subFound);
    }

    [Fact]
    public async Task ShiftOnly_WritesExtendedValue()
    {
        await EnsureDbAsync();
        var item = SampleItem();
        item.ShowOnlyWithShift = true;
        await _service.SaveAsync(item, applyToRegistry: true);

        var verbRoot = MenuLocations.GetUserVerbRoot(MenuLocation.File).Join(item.VerbName);
        Assert.Contains(_registry.GetValues(verbRoot), v => v.Name == "Extended");
    }

    [Fact]
    public async Task DisabledItem_WritesLegacyDisable()
    {
        await EnsureDbAsync();
        var item = SampleItem();
        item.Enabled = false;
        await _service.SaveAsync(item, applyToRegistry: true);

        var verbRoot = MenuLocations.GetUserVerbRoot(MenuLocation.File).Join(item.VerbName);
        Assert.Contains(_registry.GetValues(verbRoot), v => v.Name == "LegacyDisable");
    }

    [Fact]
    public async Task ExtensionScopedItem_GoesToSystemFileAssociations()
    {
        await EnsureDbAsync();
        var item = SampleItem();
        item.Locations.Clear();
        item.FileExtensions.Add(".txt");
        await _service.SaveAsync(item, applyToRegistry: true);

        var root = MenuLocations.GetUserVerbRoot(MenuLocation.FileType, ".txt").Join(item.VerbName);
        Assert.True(_registry.KeyExists(root));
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
