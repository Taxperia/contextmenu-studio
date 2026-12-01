using System.Collections.ObjectModel;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Views;
using ContextMenuStudio.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>Navigation targets. Glyphs use Segoe MDL2 Assets, available on Windows 10 and 11.</summary>
public sealed partial class NavItemViewModel : ObservableObject
{
    public NavItemViewModel(string key, string glyph, Func<UserControl> createPage)
    {
        Key = key;
        Glyph = glyph;
        _createPage = createPage;
    }

    public string Key { get; }

    public string Glyph { get; }

    /// <summary>Localized display label; set by the shell when the language changes.</summary>
    [ObservableProperty]
    private string _label = string.Empty;

    private readonly Func<UserControl> _createPage;

    [ObservableProperty]
    private bool _isSelected;

    public UserControl CreatePage() => _createPage();
}

/// <summary>Hosts navigation, global commands (undo/redo/refresh) and the toast notification bar.</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly IServiceProvider _services;
    private readonly ILocalizationService _loc;
    private readonly IHistoryService _history;

    public MainViewModel(IServiceProvider services, ILocalizationService loc, IHistoryService history)
    {
        _services = services;
        _loc = loc;
        _history = history;
        BuildNavigation();
    }

    public ObservableCollection<NavItemViewModel> Navigation { get; } = new();

    [ObservableProperty]
    private string _appTitle = "ContextMenu Studio";

    [ObservableProperty]
    private string _searchToolTip = string.Empty;

    [ObservableProperty]
    private string _undoToolTip = string.Empty;

    [ObservableProperty]
    private string _redoToolTip = string.Empty;

    [ObservableProperty]
    private NavItemViewModel? _selectedNav;

    [ObservableProperty]
    private UserControl? _currentPage;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _toastMessage = string.Empty;

    [ObservableProperty]
    private bool _isToastVisible;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _busyText = string.Empty;

    [ObservableProperty]
    private bool _canUndo;

    [ObservableProperty]
    private bool _canRedo;

    public event EventHandler<string>? SearchRequested;

    public event EventHandler? RefreshRequested;

    public event EventHandler<NavItemViewModel>? Navigated;

    public void NavigateByKey(string key)
    {
        var item = Navigation.FirstOrDefault(n => n.Key == key);
        if (item is null)
        {
            return;
        }

        SelectedNav = item;
    }

    partial void OnSelectedNavChanged(NavItemViewModel? value)
    {
        if (value is null)
        {
            return;
        }

        foreach (var nav in Navigation)
        {
            nav.IsSelected = nav == value;
        }

        CurrentPage = value.CreatePage();
        if (CurrentPage.DataContext is ILocatablePage locatable)
        {
            locatable.OnNavigatedTo(SearchText);
        }

        Navigated?.Invoke(this, value);
    }

    partial void OnSearchTextChanged(string value) => SearchRequested?.Invoke(this, value);

    [RelayCommand]
    private async Task UndoAsync()
    {
        var result = await _history.UndoLastAsync();
        ShowToast(result.Success ? _loc["history.toast.undone"] : result.Message ?? _loc["history.toast.nothing"]);
        RefreshRequested?.Invoke(this, EventArgs.Empty);
        await RefreshUndoFlagsAsync();
    }

    [RelayCommand]
    private async Task RedoAsync()
    {
        var result = await _history.RedoLastAsync();
        ShowToast(result.Success ? _loc["history.toast.redone"] : result.Message ?? _loc["history.toast.nothing"]);
        RefreshRequested?.Invoke(this, EventArgs.Empty);
        await RefreshUndoFlagsAsync();
    }

    [RelayCommand]
    private void Refresh()
    {
        RefreshRequested?.Invoke(this, EventArgs.Empty);
    }

    public async Task RefreshUndoFlagsAsync()
    {
        var recent = await _history.GetRecentAsync(50);
        CanUndo = _history.CanUndo || recent.Any(r => !r.Undone);
        CanRedo = _history.CanRedo;
    }

    public void ShowToast(string message)
    {
        ToastMessage = message;
        IsToastVisible = true;
        _toastTimer?.Change(TimeSpan.FromSeconds(4), Timeout.InfiniteTimeSpan);
        _toastTimer ??= new System.Threading.Timer(_ =>
        {
            System.Windows.Application.Current?.Dispatcher.Invoke(() => IsToastVisible = false);
        });
    }

    private System.Threading.Timer? _toastTimer;

    private void BuildNavigation()
    {
        Navigation.Add(new NavItemViewModel("overview", "\ue80f", () => _services.GetRequiredService<OverviewPage>()));
        Navigation.Add(new NavItemViewModel("manager", "\ue8fd", () => _services.GetRequiredService<MenuManagerPage>()));
        Navigation.Add(new NavItemViewModel("creator", "\ue710", () => _services.GetRequiredService<MenuCreatorPage>()));
        Navigation.Add(new NavItemViewModel("editor", "\ue70f", () => _services.GetRequiredService<VisualEditorPage>()));
        Navigation.Add(new NavItemViewModel("templates", "\ue8a5", () => _services.GetRequiredService<TemplatesPage>()));
        Navigation.Add(new NavItemViewModel("cleanup", "\ue74d", () => _services.GetRequiredService<CleanupPage>()));
        Navigation.Add(new NavItemViewModel("profiles", "\ue77b", () => _services.GetRequiredService<ProfilesPage>()));
        Navigation.Add(new NavItemViewModel("registry", "\ue944", () => _services.GetRequiredService<RegistryEditorPage>()));
        Navigation.Add(new NavItemViewModel("backup", "\ue8e5", () => _services.GetRequiredService<BackupPage>()));
        Navigation.Add(new NavItemViewModel("history", "\ue81c", () => _services.GetRequiredService<HistoryPage>()));
        Navigation.Add(new NavItemViewModel("settings", "\ue713", () => _services.GetRequiredService<SettingsPage>()));
        Navigation.Add(new NavItemViewModel("about", "\ue946", () => _services.GetRequiredService<AboutPage>()));
    }
}

/// <summary>Pages receive the active global search term when navigated to.</summary>
public interface ILocatablePage
{
    void OnNavigatedTo(string globalSearch);
}
