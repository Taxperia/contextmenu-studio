using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Shell;
using ContextMenuStudio.App.Services;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>Dashboard statistics over the live system state.</summary>
public partial class OverviewViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly IMenuScanner _scanner;
    private readonly IAnalysisService _analysis;
    private readonly IBackupService _backup;
    private readonly IHistoryService _history;
    private readonly IEnvironmentInfo _environment;
    private readonly Windows11IntegrationService _win11;
    private readonly ILocalizationService _loc;
    private readonly MainViewModel _main;

    public OverviewViewModel(
        IMenuScanner scanner,
        IAnalysisService analysis,
        IBackupService backup,
        IHistoryService history,
        IEnvironmentInfo environment,
        Windows11IntegrationService win11,
        ILocalizationService loc,
        MainViewModel main)
        : base(loc)
    {
        _scanner = scanner;
        _analysis = analysis;
        _backup = backup;
        _history = history;
        _environment = environment;
        _win11 = win11;
        _loc = loc;
        _main = main;
        _ = LoadAsync();
    }

    [ObservableProperty]
    private int _totalItems;

    [ObservableProperty]
    private int _enabledItems;

    [ObservableProperty]
    private int _disabledItems;

    [ObservableProperty]
    private int _issueCount;

    [ObservableProperty]
    private int _appManagedItems;

    [ObservableProperty]
    private int _backupCount;

    [ObservableProperty]
    private string _lastBackupText = "–";

    [ObservableProperty]
    private string _osSummary = string.Empty;

    [ObservableProperty]
    private string _classicMenuStatusText = string.Empty;

    [ObservableProperty]
    private bool _isClassicMenuMode;

    [ObservableProperty]
    private ObservableCollection<HistoryRecord> _recentOperations = new();

    [ObservableProperty]
    private bool _isLoading;

    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var entries = await _scanner.ScanAsync(NullProgressSink.Instance);
            var report = await _analysis.AnalyzeAsync(entries, NullProgressSink.Instance);

            TotalItems = entries.Count;
            EnabledItems = entries.Count(e => e.Enabled);
            DisabledItems = entries.Count(e => !e.Enabled);
            IssueCount = report.Issues.Count;
            AppManagedItems = entries.Count(e => e.IsAppManaged);

            var backups = await _backup.ListBackupsAsync();
            BackupCount = backups.Count;
            var last = backups.MaxBy(b => b.CreatedUtc);
            LastBackupText = last is null
                ? _loc["overview.noBackup"]
                : last.CreatedUtc.ToLocalTime().ToString("g");

            var recent = await _history.GetRecentAsync(6);
            RecentOperations = new ObservableCollection<HistoryRecord>(recent);

            OsSummary = $"{_environment.OsDisplayName} · {_environment.Architecture} · v{_environment.AppVersion}";
            var classic = _win11.IsClassicMenuMode();
            IsClassicMenuMode = classic;
            ClassicMenuStatusText = _environment.IsWindows11OrLater
                ? _loc.Format(classic ? "overview.classicOn" : "overview.classicOff", _loc["windows11.classicMode"])
                : _loc["overview.win10Note"];
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync() => await LoadAsync();

    [RelayCommand]
    private void Navigate(string key) => _main.NavigateByKey(key);

    public void OnNavigatedTo(string globalSearch)
    {
        // Fresh data on every visit keeps the dashboard truthful without caching stale counts.
        _ = LoadAsync();
    }
}
