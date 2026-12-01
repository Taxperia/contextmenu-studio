using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>Backup page: create, restore, verify, export, delete and prune backups.</summary>
public partial class BackupViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly IBackupService _backup;
    private readonly IMenuScanner _scanner;
    private readonly ISettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly MainViewModel _main;

    public BackupViewModel(
        IBackupService backup,
        IMenuScanner scanner,
        ISettingsService settings,
        DialogService dialogs,
        ILocalizationService loc,
        MainViewModel main)
        : base(loc)
    {
        _backup = backup;
        _scanner = scanner;
        _settings = settings;
        _dialogs = dialogs;
        _main = main;
        _ = LoadAsync();
    }

    public ObservableCollection<BackupInfo> Backups { get; } = new();

    [ObservableProperty]
    private BackupInfo? _selectedBackup;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _busyText = string.Empty;

    [ObservableProperty]
    private string _retentionText = string.Empty;

    public async Task LoadAsync()
    {
        var backups = await _backup.ListBackupsAsync();
        Backups.Clear();
        foreach (var backup in backups)
        {
            Backups.Add(backup);
        }

        RetentionText = Loc.Format("backup.retentionText", _settings.Settings.BackupRetentionDays);
    }

    [RelayCommand]
    private async Task CreateManualAsync()
    {
        IsBusy = true;
        BusyText = Loc["backup.creating"];
        try
        {
            var entries = await _scanner.ScanAsync(NullProgressSink.Instance);
            var result = await _backup.CreateBackupAsync(entries, BackupReason.Manual,
                Loc["backup.manualDescription"], NullProgressSink.Instance);
            if (!result.Success)
            {
                _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
                return;
            }

            await LoadAsync();
            _main.ShowToast(Loc["backup.createdToast"]);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        if (SelectedBackup is null)
        {
            return;
        }

        if (!_dialogs.Confirm(Loc["backup.restoreTitle"],
                Loc.Format("backup.restoreConfirm", SelectedBackup.CreatedUtc.ToLocalTime().ToString("g"))))
        {
            return;
        }

        IsBusy = true;
        BusyText = Loc["backup.restoring"];
        try
        {
            var result = await _backup.RestoreBackupAsync(SelectedBackup.Id, NullProgressSink.Instance);
            if (!result.Success)
            {
                _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
                return;
            }

            _main.ShowToast(Loc["backup.restoredToast"]);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task VerifyAsync()
    {
        if (SelectedBackup is null)
        {
            return;
        }

        var result = await _backup.VerifyBackupAsync(SelectedBackup.Id);
        if (result.Success)
        {
            _dialogs.Info(Loc["backup.verifyTitle"], Loc["backup.verifyOk"]);
        }
        else
        {
            _dialogs.Error(Loc["backup.verifyTitle"], result.Message ?? Loc["error.generic"]);
        }
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (SelectedBackup is null)
        {
            return;
        }

        var file = _dialogs.PickFileToSave(Loc["backup.exportTitle"], $"cms-backup-{SelectedBackup.Id[..8]}",
            "Registry file (*.reg)|*.reg|Backup JSON (*.json)|*.json");
        if (file is null)
        {
            return;
        }

        var format = file.EndsWith(".reg", StringComparison.OrdinalIgnoreCase)
            ? BackupExportFormat.Reg
            : BackupExportFormat.Json;
        var result = await _backup.ExportBackupAsync(SelectedBackup.Id, file, format);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        _main.ShowToast(Loc["backup.exportedToast"]);
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (SelectedBackup is null)
        {
            return;
        }

        if (!_dialogs.Confirm(Loc["backup.deleteTitle"], Loc["backup.deleteConfirm"]))
        {
            return;
        }

        var result = await _backup.DeleteBackupAsync(SelectedBackup.Id);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        await LoadAsync();
    }

    [RelayCommand]
    private async Task PruneAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _backup.PruneOldBackupsAsync(_settings.Settings.BackupRetentionDays);
            await LoadAsync();
            _main.ShowToast(Loc.Format("backup.prunedToast", result.Value));
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void OnNavigatedTo(string globalSearch)
    {
        _ = LoadAsync();
    }
}
