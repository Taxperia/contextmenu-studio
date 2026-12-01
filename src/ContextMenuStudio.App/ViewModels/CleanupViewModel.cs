using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>One row per detected problem with its recommended fix.</summary>
public partial class IssueRowViewModel : ObservableObject
{
    public IssueRowViewModel(AnalysisIssue issue, ILocalizationService loc)
    {
        Issue = issue;
        _isSelected = issue.Severity == IssueSeverity.Error;
        Message = issue.Message;
        SeverityText = issue.Severity switch
        {
            IssueSeverity.Error => loc["cleanup.severityError"],
            IssueSeverity.Warning => loc["cleanup.severityWarning"],
            _ => loc["cleanup.severityInfo"],
        };
    }

    public AnalysisIssue Issue { get; }

    [ObservableProperty]
    private bool _isSelected;

    public string Message { get; }

    public string SeverityText { get; }

    public string EntryName => Issue.EntryName;

    public string Recommendation => Issue.Recommendation ?? string.Empty;

    public string Target => Issue.KeyPath?.ToString() ?? Issue.FilePath ?? string.Empty;

    public IssueSeverity Severity => Issue.Severity;
}

/// <summary>Cleanup page: async cancellable analysis with per-issue confirmation and fixes.</summary>
public partial class CleanupViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly IMenuScanner _scanner;
    private readonly IAnalysisService _analysis;
    private readonly IMenuManagementService _management;
    private readonly IBackupService _backup;
    private readonly DialogService _dialogs;
    private readonly MainViewModel _main;

    private CancellationTokenSource? _scanCts;

    public CleanupViewModel(
        IMenuScanner scanner,
        IAnalysisService analysis,
        IMenuManagementService management,
        IBackupService backup,
        DialogService dialogs,
        ILocalizationService loc,
        MainViewModel main)
        : base(loc)
    {
        _scanner = scanner;
        _analysis = analysis;
        _management = management;
        _backup = backup;
        _dialogs = dialogs;
        _main = main;
    }

    public ObservableCollection<IssueRowViewModel> Issues { get; } = new();

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private string _scanStatus = string.Empty;

    [ObservableProperty]
    private int _scannedCount;

    [ObservableProperty]
    private int _errorCount;

    [ObservableProperty]
    private int _warningCount;

    [ObservableProperty]
    private bool _hasResults;

    [RelayCommand]
    private async Task ScanAsync()
    {
        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        var progress = new CallbackProgressSink((p, s) =>
        {
            ScanStatus = s;
        }, _scanCts.Token);

        IsScanning = true;
        try
        {
            var entries = await _scanner.ScanAsync(progress);
            ScannedCount = entries.Count;
            var report = await _analysis.AnalyzeAsync(entries, progress);

            Issues.Clear();
            foreach (var issue in report.Issues.OrderByDescending(i => i.Severity))
            {
                Issues.Add(new IssueRowViewModel(issue, Localization));
            }

            ErrorCount = report.ErrorCount;
            WarningCount = report.WarningCount;
            HasResults = Issues.Count > 0;
            _main.ShowToast(Loc.Format("cleanup.doneToast", Issues.Count));
        }
        catch (OperationCanceledException)
        {
            _main.ShowToast(Loc["common.cancelled"]);
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand]
    private void CancelScan() => _scanCts?.Cancel();

    [RelayCommand]
    private void SelectAllErrors()
    {
        foreach (var issue in Issues.Where(i => i.Severity == IssueSeverity.Error))
        {
            issue.IsSelected = true;
        }
    }

    [RelayCommand]
    private async Task FixSelectedAsync()
    {
        var selected = Issues.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0)
        {
            return;
        }

        if (!_dialogs.Confirm(Loc["cleanup.confirmTitle"], Loc.Format("cleanup.confirmMessage", selected.Count)))
        {
            return;
        }

        // Automatic pre-change backup for the entire affected scope.
        var backup = await _backup.CreateBackupAsync(
            selected.Select(i => new MenuEntry
            {
                Id = i.Issue.EntryId,
                KeyPath = i.Issue.KeyPath,
                FilePath = i.Issue.FilePath,
                Location = i.Issue.Location,
                Kind = i.Issue.Kind,
                KeyName = i.Issue.EntryName,
                DisplayName = i.Issue.EntryName,
                EffectiveHive = i.Issue.KeyPath?.Hive == RegistryHiveKind.LocalMachine
                    ? RegistryHiveKind.LocalMachine
                    : RegistryHiveKind.CurrentUser,
            }), BackupReason.BeforeCleanup, "Before cleanup fixes", NullProgressSink.Instance);

        var fixedCount = 0;
        var failed = new List<string>();
        foreach (var row in selected)
        {
            var entry = new MenuEntry
            {
                Id = row.Issue.EntryId,
                KeyPath = row.Issue.KeyPath,
                FilePath = row.Issue.FilePath,
                Location = row.Issue.Location,
                Kind = row.Issue.Kind,
                KeyName = row.Issue.EntryName,
                DisplayName = row.Issue.EntryName,
            };

            var result = await _management.DeleteAsync(entry);
            if (result.Success)
            {
                fixedCount++;
                Issues.Remove(row);
            }
            else
            {
                failed.Add($"{row.EntryName}: {result.Message}");
            }
        }

        ErrorCount = Issues.Count(i => i.Severity == IssueSeverity.Error);
        WarningCount = Issues.Count(i => i.Severity == IssueSeverity.Warning);
        HasResults = Issues.Count > 0;
        _main.ShowToast(Loc.Format("cleanup.fixedToast", fixedCount, failed.Count));
    }

    public void OnNavigatedTo(string globalSearch) { }
}

/// <summary>Simple progress adapter with cancellation.</summary>
public sealed class CallbackProgressSink : IProgressSink
{
    private readonly Action<int, string> _callback;

    public CallbackProgressSink(Action<int, string> callback, CancellationToken token)
    {
        _callback = callback;
        CancellationToken = token;
    }

    public CancellationToken CancellationToken { get; }

    public void Report(int percent, string status) => _callback(percent, status);
}
