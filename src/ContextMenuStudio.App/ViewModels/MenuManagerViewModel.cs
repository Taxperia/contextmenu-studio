using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace ContextMenuStudio.App.ViewModels;

public enum OriginFilter
{
    All,
    Windows,
    ThirdParty,
    AppManaged,
    Problematic,
    Favorites,
}

/// <summary>Localized choice wrapper for the origin filter dropdown.</summary>
public sealed record OriginChoice(OriginFilter Value, string Label);

/// <summary>Menu manager page: scan, filter, inspect and manage every discovered entry.</summary>
public partial class MenuManagerViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly IMenuScanner _scanner;
    private readonly IMenuManagementService _management;
    private readonly IAnalysisService _analysis;
    private readonly IExplorerRefreshService _shell;
    private readonly ISettingsService _settings;
    private readonly IconService _icons;
    private readonly DialogService _dialogs;
    private readonly MainViewModel _main;
    private readonly ILogStore _log;

    private readonly ObservableCollection<MenuEntryRowViewModel> _items = new();

    public MenuManagerViewModel(
        IMenuScanner scanner,
        IMenuManagementService management,
        IAnalysisService analysis,
        IExplorerRefreshService shell,
        ISettingsService settings,
        IconService icons,
        DialogService dialogs,
        ILocalizationService loc,
        MainViewModel main,
        ILogStore log)
        : base(loc)
    {
        _scanner = scanner;
        _management = management;
        _analysis = analysis;
        _shell = shell;
        _settings = settings;
        _icons = icons;
        _dialogs = dialogs;
        _main = main;
        _log = log;

        Rows = CollectionViewSource.GetDefaultView(_items);
        Rows.Filter = FilterRow;
        OriginChoices = new[]
        {
            new OriginChoice(OriginFilter.All, loc["manager.filterAll"]),
            new OriginChoice(OriginFilter.Windows, loc["manager.filterWindows"]),
            new OriginChoice(OriginFilter.ThirdParty, loc["manager.filterThirdParty"]),
            new OriginChoice(OriginFilter.AppManaged, loc["manager.filterApp"]),
            new OriginChoice(OriginFilter.Problematic, loc["manager.filterProblematic"]),
            new OriginChoice(OriginFilter.Favorites, loc["manager.filterFavorites"]),
        };
        _selectedOriginChoice = OriginChoices[0];
        _ = ScanAsync();
    }

    public ICollectionView Rows { get; }

    public IReadOnlyList<OriginChoice> OriginChoices { get; }

    [ObservableProperty]
    private MenuEntryRowViewModel? _selectedRow;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private MenuLocation? _selectedLocation;

    [ObservableProperty]
    private OriginChoice? _selectedOriginChoice;

    [ObservableProperty]
    private bool _showDisabledOnly;

    [ObservableProperty]
    private bool _showChildren = true;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private int _visibleCount;

    [ObservableProperty]
    private int _totalCount;

    public IReadOnlyList<MenuLocation?> LocationChoices { get; } = BuildLocationChoices();

    private static IReadOnlyList<MenuLocation?> BuildLocationChoices()
    {
        var list = new List<MenuLocation?> { null };
        list.AddRange(Enum.GetValues<MenuLocation>().Cast<MenuLocation?>());
        return list;
    }

    partial void OnSearchTextChanged(string value) => RefreshRows();

    partial void OnSelectedLocationChanged(MenuLocation? value) => RefreshRows();

    partial void OnSelectedOriginChoiceChanged(OriginChoice? value) => RefreshRows();

    partial void OnShowDisabledOnlyChanged(bool value) => RefreshRows();

    partial void OnShowChildrenChanged(bool value) => RefreshRows();

    partial void OnSelectedRowChanged(MenuEntryRowViewModel? value)
    {
        _ = RefreshAnalysisBadgesAsync();
    }

    public async Task ScanAsync()
    {
        IsLoading = true;
        try
        {
            var entries = await _scanner.ScanAsync(NullProgressSink.Instance);
            var report = await _analysis.AnalyzeAsync(entries, NullProgressSink.Instance);
            var issueIds = report.Issues.Select(i => i.EntryId).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var rows = new List<MenuEntryRowViewModel>();
            foreach (var entry in entries)
            {
                var row = new MenuEntryRowViewModel(entry, showChildren: false)
                {
                    IsIssueFlagged = issueIds.Contains(entry.Id),
                };
                rows.Add(row);
                foreach (var child in entry.Children)
                {
                    rows.Add(new MenuEntryRowViewModel(child, showChildren: true)
                    {
                        IsIssueFlagged = issueIds.Contains(child.Id),
                    });
                }
            }

            _items.Clear();
            foreach (var row in rows)
            {
                _items.Add(row);
            }

            RefreshRows();
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void RefreshRows()
    {
        Rows.Refresh();
        TotalCount = _items.Count;
        VisibleCount = Rows.Cast<MenuEntryRowViewModel>().Count();
    }

    private bool FilterRow(object item)
    {
        if (item is not MenuEntryRowViewModel row)
        {
            return false;
        }

        if (!ShowChildren && row.IsChild)
        {
            return false;
        }

        if (SelectedLocation is not null && row.Location != SelectedLocation)
        {
            return false;
        }

        if (ShowDisabledOnly && row.IsEnabled)
        {
            return false;
        }

        var originFilter = SelectedOriginChoice?.Value ?? OriginFilter.All;
        switch (originFilter)
        {
            case OriginFilter.Windows when row.Origin != ItemOrigin.WindowsBuiltIn:
            case OriginFilter.ThirdParty when row.Origin != ItemOrigin.ThirdParty:
            case OriginFilter.AppManaged when row.Origin != ItemOrigin.AppManaged:
            case OriginFilter.Problematic when !row.HasIssues:
                return false;
        }

        if (originFilter == OriginFilter.Favorites)
        {
            return _settings.Settings.FavoriteEntryIds.Contains(row.Entry.Id);
        }

        var search = SearchText.Trim();
        if (search.Length == 0)
        {
            return true;
        }

        return row.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase)
            || (row.Command?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
            || (row.KeyPathText?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
            || (row.FilePath?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
            || (row.Clsid?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
            || KindTextMatches(row, search);
    }

    private static bool KindTextMatches(MenuEntryRowViewModel row, string search) =>
        row.KindText.Contains(search, StringComparison.OrdinalIgnoreCase)
        || row.LocationText.Contains(search, StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ actions

    [RelayCommand]
    private async Task ToggleEnabledAsync(MenuEntryRowViewModel? row)
    {
        row ??= SelectedRow;
        if (row is null)
        {
            return;
        }

        var result = await _management.SetEnabledAsync(row.Entry, !row.IsEnabled);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        await ReplaceRowAsync(row);
        await AfterMutationAsync(result);
    }

    [RelayCommand]
    private async Task DeleteAsync(MenuEntryRowViewModel? row)
    {
        row ??= SelectedRow;
        if (row is null)
        {
            return;
        }

        var message = Loc.Format("manager.deleteConfirm", row.DisplayName);
        if (!_dialogs.Confirm(Loc["manager.delete"], message))
        {
            return;
        }

        var result = await _management.DeleteAsync(row.Entry);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        _items.Remove(row);
        RefreshRows();
        await AfterMutationAsync(result);
    }

    [RelayCommand]
    private async Task RenameAsync(MenuEntryRowViewModel? row)
    {
        row ??= SelectedRow;
        if (row is null)
        {
            return;
        }

        var newName = _dialogs.Prompt(Loc["manager.rename"], Loc["manager.renamePrompt"], row.DisplayName);
        if (string.IsNullOrWhiteSpace(newName) || newName == row.DisplayName)
        {
            return;
        }

        var result = await _management.SetDisplayNameAsync(row.Entry, newName);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        await ReplaceRowAsync(row);
        await AfterMutationAsync(result);
    }

    [RelayCommand]
    private async Task ChangeIconAsync(MenuEntryRowViewModel? row)
    {
        row ??= SelectedRow;
        if (row is null)
        {
            return;
        }

        var icon = _dialogs.PickIconFile();
        if (icon is null)
        {
            return;
        }

        var result = await _management.SetIconAsync(row.Entry, icon, 0);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        await ReplaceRowAsync(row);
        await AfterMutationAsync(result);
    }

    [RelayCommand]
    private async Task ToggleExtendedAsync(MenuEntryRowViewModel? row)
    {
        row ??= SelectedRow;
        if (row is null)
        {
            return;
        }

        var result = await _management.SetExtendedAsync(row.Entry, !row.Extended);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        await ReplaceRowAsync(row);
        await AfterMutationAsync(result);
    }

    [RelayCommand]
    private async Task SetPositionTopAsync(MenuEntryRowViewModel? row) => await SetPositionAsync(row, "Top");

    [RelayCommand]
    private async Task SetPositionBottomAsync(MenuEntryRowViewModel? row) => await SetPositionAsync(row, null);

    private async Task SetPositionAsync(MenuEntryRowViewModel? row, string? position)
    {
        row ??= SelectedRow;
        if (row is null)
        {
            return;
        }

        var result = await _management.SetPositionAsync(row.Entry, position);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        await ReplaceRowAsync(row);
        await AfterMutationAsync(result);
    }

    [RelayCommand]
    private void CopyPath(MenuEntryRowViewModel? row)
    {
        row ??= SelectedRow;
        if (row is null)
        {
            return;
        }

        var text = row.KeyPathText ?? row.FilePath ?? string.Empty;
        Clipboard.SetText(text);
        _main.ShowToast(Loc["common.copied"]);
    }

    [RelayCommand]
    private void OpenInRegedit(MenuEntryRowViewModel? row)
    {
        row ??= SelectedRow;
        if (row?.KeyPath is null)
        {
            return;
        }

        // Documented supported approach: pass the key path on the regedit command line
        // (HKLM\... or HKCU\...); regedit jumps to it and asks for confirmation.
        var path = row.KeyPath!.ToLongString();
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "regedit.exe",
                Arguments = $"\"{path}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _dialogs.Error(Loc["error.generic"], ex.Message);
        }
    }

    [RelayCommand]
    private void ToggleFavorite(MenuEntryRowViewModel? row)
    {
        row ??= SelectedRow;
        if (row is null)
        {
            return;
        }

        var favorites = _settings.Settings.FavoriteEntryIds;
        if (!favorites.Remove(row.Entry.Id))
        {
            favorites.Add(row.Entry.Id);
        }

        _ = _settings.SaveAsync();
        RefreshRows();
    }

    [RelayCommand]
    private void RefreshList() => _ = ScanAsync();

    [RelayCommand]
    private void NotifyShell()
    {
        _shell.NotifyMenusChanged();
        _main.ShowToast(Loc["manager.shellNotified"]);
    }

    [RelayCommand]
    private async Task BatchEnableAsync() => await BatchAsync(enable: true);

    [RelayCommand]
    private async Task BatchDisableAsync() => await BatchAsync(enable: false);

    private async Task BatchAsync(bool enable)
    {
        var selected = SelectedRow is null
            ? Array.Empty<MenuEntryRowViewModel>()
            : new[] { SelectedRow };
        if (selected.Length == 0)
        {
            return;
        }

        foreach (var row in selected)
        {
            var result = await _management.SetEnabledAsync(row.Entry, enable);
            if (result.Success)
            {
                await ReplaceRowAsync(row);
            }
            else
            {
                _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
                return;
            }
        }

        await AfterMutationAsync(OperationResult.Ok());
    }

    private async Task AfterMutationAsync(OperationResult result)
    {
        _shell.NotifyMenusChanged();
        await _main.RefreshUndoFlagsAsync();
        _main.ShowToast(Loc["manager.changeApplied"]);
    }

    private async Task ReplaceRowAsync(MenuEntryRowViewModel row)
    {
        // Re-read the single entry from the registry for truthful state display.
        var entries = await _scanner.ScanAsync(NullProgressSink.Instance, new ScanOptions
        {
            OnlyLocations = new List<MenuLocation> { row.Location },
        });
        var fresh = FindEntry(entries, row.Entry.Id) ?? row.Entry;
        var replacement = row.WithEntry(fresh);
        var index = _items.IndexOf(row);
        if (index >= 0)
        {
            _items[index] = replacement;
            SelectedRow = replacement;
        }

        RefreshRows();
    }

    private static MenuEntry? FindEntry(IReadOnlyList<MenuEntry> entries, string id)
    {
        foreach (var entry in entries)
        {
            if (entry.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }

            foreach (var child in entry.Children)
            {
                if (child.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                {
                    return child;
                }
            }
        }

        return null;
    }

    private Task RefreshAnalysisBadgesAsync() => Task.CompletedTask;

    public void OnNavigatedTo(string globalSearch)
    {
        SearchText = globalSearch;
    }
}
