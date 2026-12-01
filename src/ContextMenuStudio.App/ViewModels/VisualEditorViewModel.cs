using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Custom;
using System.Windows.Media;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>
/// Visual editor: drag-drop ordering of ContextMenu Studio items per location with a
/// faithful Windows 10/11 style preview (light/dark). Windows orders third party verbs
/// alphabetically - the editor is honest about that in the preview notes.
/// </summary>
public partial class VisualEditorViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly IMenuScanner _scanner;
    private readonly IMenuManagementService _management;
    private readonly ICustomMenuService _customMenus;
    private readonly IconService _icons;
    private readonly DialogService _dialogs;
    private readonly MainViewModel _main;

    public VisualEditorViewModel(
        IMenuScanner scanner,
        IMenuManagementService management,
        ICustomMenuService customMenus,
        IconService icons,
        DialogService dialogs,
        ILocalizationService loc,
        MainViewModel main)
        : base(loc)
    {
        _scanner = scanner;
        _management = management;
        _customMenus = customMenus;
        _icons = icons;
        _dialogs = dialogs;
        _main = main;

        Locations = MenuLocations.CustomizableLocations
            .Select(l => new LocationChoice(l, LocationLabel(l)))
            .ToList();
        _selectedLocation = Locations[0];
        _ = ReloadAsync();
    }

    public IReadOnlyList<LocationChoice> Locations { get; }

    [ObservableProperty]
    private LocationChoice _selectedLocation;

    [ObservableProperty]
    private ObservableCollection<EditorItemRow> _items = new();

    [ObservableProperty]
    private EditorItemRow? _selectedItem;

    [ObservableProperty]
    private bool _previewWindows11 = true;

    [ObservableProperty]
    private bool _previewDarkTheme = false;

    [ObservableProperty]
    private bool _isSavingOrder;

    [ObservableProperty]
    private string _diffSummary = string.Empty;

    partial void OnSelectedLocationChanged(LocationChoice value) => _ = ReloadAsync();

    public async Task ReloadAsync()
    {
        var entries = await _scanner.ScanAsync(NullProgressSink.Instance, new ScanOptions
        {
            OnlyLocations = new List<MenuLocation> { SelectedLocation.Value },
        });

        var appVerbs = entries
            .Where(e => e.Kind is MenuKind.StaticVerb and not MenuKind.SubVerb && e.IsAppManaged)
            .OrderBy(e => e.KeyName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var systemVerbs = entries
            .Where(e => e.Kind is MenuKind.StaticVerb and not MenuKind.SubVerb && !e.IsAppManaged)
            .OrderBy(e => e.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Items = new ObservableCollection<EditorItemRow>(
            appVerbs.Select(e => new EditorItemRow(e, appManaged: true, _icons))
                .Concat(systemVerbs.Select(e => new EditorItemRow(e, appManaged: false, _icons))));
        DiffSummary = string.Empty;
    }

    [RelayCommand]
    private async Task MoveUpAsync(EditorItemRow? row)
    {
        row ??= SelectedItem;
        if (row is null || !row.IsAppManaged)
        {
            return;
        }

        var index = Items.IndexOf(row);
        var target = index - 1;
        while (target >= 0 && !Items[target].IsAppManaged)
        {
            target--;
        }

        if (target < 0)
        {
            return;
        }

        Items.Move(index, target);
        await SaveOrderIfConfirmedAsync();
    }

    [RelayCommand]
    private async Task MoveDownAsync(EditorItemRow? row)
    {
        row ??= SelectedItem;
        if (row is null || !row.IsAppManaged)
        {
            return;
        }

        var index = Items.IndexOf(row);
        var target = index + 1;
        while (target < Items.Count && !Items[target].IsAppManaged)
        {
            target++;
        }

        if (target >= Items.Count)
        {
            return;
        }

        Items.Move(index, target);
        await SaveOrderIfConfirmedAsync();
    }

    /// <summary>Drag-drop drop handler from the view.</summary>
    public async Task DropMoveAsync(EditorItemRow source, EditorItemRow target)
    {
        if (!source.IsAppManaged || !target.IsAppManaged || source == target)
        {
            return;
        }

        var sourceIndex = Items.IndexOf(source);
        var targetIndex = Items.IndexOf(target);
        Items.Move(sourceIndex, targetIndex);
        await SaveOrderIfConfirmedAsync();
    }

    [RelayCommand]
    private async Task DuplicateAsync(EditorItemRow? row)
    {
        row ??= SelectedItem;
        if (row?.Entry.VerbSource() is null)
        {
            return;
        }

        var all = await _customMenus.GetAllAsync();
        var match = all.FirstOrDefault(i => i.VerbName == row.Entry.VerbSource());
        if (match is null)
        {
            _dialogs.Warning(Loc["common.warning"], Loc["editor.notTracked"]);
            return;
        }

        var result = await _customMenus.DuplicateAsync(match.Id);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        _main.ShowToast(Loc["editor.duplicated"]);
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ToggleVisibleAsync(EditorItemRow? row)
    {
        row ??= SelectedItem;
        if (row is null)
        {
            return;
        }

        var result = await _management.SetEnabledAsync(row.Entry, !row.Entry.Enabled);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        _main.ShowToast(Loc["manager.changeApplied"]);
        await ReloadAsync();
    }

    private async Task SaveOrderIfConfirmedAsync()
    {
        var ordered = Items.Where(i => i.IsAppManaged).Select(i => i.Entry.KeyName).ToList();
        var summary = string.Join(" → ", Items
            .Where(i => i.IsAppManaged)
            .Select(i => i.Entry.DisplayName));

        IsSavingOrder = true;
        try
        {
            var result = await _management.ReorderAsync(SelectedLocation.Value, ordered);
            DiffSummary = result.Success ? Loc["editor.orderSaved"] : result.Message ?? string.Empty;
            if (result.Success)
            {
                _main.ShowToast(Loc["editor.orderSaved"]);
            }
        }
        finally
        {
            IsSavingOrder = false;
        }
    }

    private string LocationLabel(MenuLocation location) => location switch
    {
        MenuLocation.DesktopBackground => Loc["location.desktop"],
        MenuLocation.File => Loc["location.files"],
        MenuLocation.Folder => Loc["location.folders"],
        MenuLocation.Drive => Loc["location.drives"],
        MenuLocation.ThisPC => Loc["location.thispc"],
        MenuLocation.RecycleBin => Loc["location.recyclebin"],
        _ => location.ToString(),
    };

    public void OnNavigatedTo(string globalSearch) { }
}

/// <summary>Row for the visual editor list. VerbSource links back to the CustomMenuItem verb name.</summary>
public sealed class EditorItemRow
{
    public EditorItemRow(MenuEntry entry, bool appManaged, IconService icons)
    {
        Entry = entry;
        IsAppManaged = appManaged;
        Icon = icons.GetIcon(entry.IconPath, entry.IconIndex);
    }

    public MenuEntry Entry { get; }

    public bool IsAppManaged { get; }

    public string DisplayName => Entry.DisplayName;

    public bool Visible => Entry.Enabled;

    public string OriginText => IsAppManaged ? "ContextMenu Studio" : "Windows / 3rd party";

    public ImageSource? Icon { get; }
}

internal static class MenuEntryExtensions
{
    public static string? VerbSource(this MenuEntry entry) =>
        entry.KeyName.StartsWith(MenuLocations.AppVerbPrefix, StringComparison.OrdinalIgnoreCase)
            ? entry.KeyName
            : null;
}
