using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>Operation history page with undo/redo.</summary>
public partial class HistoryViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly IHistoryService _history;
    private readonly MainViewModel _main;

    public HistoryViewModel(IHistoryService history, ILocalizationService loc, MainViewModel main)
        : base(loc)
    {
        _history = history;
        _main = main;
        _ = LoadAsync();
    }

    public ObservableCollection<HistoryRecord> Records { get; } = new();

    [ObservableProperty]
    private bool _canUndo;

    [ObservableProperty]
    private bool _canRedo;

    public async Task LoadAsync()
    {
        var records = await _history.GetRecentAsync(100);
        Records.Clear();
        foreach (var record in records)
        {
            Records.Add(record);
        }

        CanUndo = _history.CanUndo;
        CanRedo = _history.CanRedo;
    }

    [RelayCommand]
    private async Task UndoAsync()
    {
        var result = await _history.UndoLastAsync();
        _main.ShowToast(result.Success ? Loc["history.toast.undone"] : result.Message ?? Loc["history.toast.nothing"]);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task RedoAsync()
    {
        var result = await _history.RedoLastAsync();
        _main.ShowToast(result.Success ? Loc["history.toast.redone"] : result.Message ?? Loc["history.toast.nothing"]);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ClearAsync()
    {
        await _history.ClearAsync();
        await LoadAsync();
    }

    public void OnNavigatedTo(string globalSearch) => _ = LoadAsync();
}
