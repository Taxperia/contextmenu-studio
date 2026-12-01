using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Shell;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>About page with update checking against GitHub Releases.</summary>
public partial class AboutViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly IUpdateService _updates;
    private readonly IEnvironmentInfo _environment;
    private readonly Windows11IntegrationService _win11;
    private readonly IRegistryStore _registry;
    private readonly DialogService _dialogs;
    private readonly MainViewModel _main;

    public AboutViewModel(
        IUpdateService updates,
        IEnvironmentInfo environment,
        Windows11IntegrationService win11,
        IRegistryStore registry,
        DialogService dialogs,
        ILocalizationService loc,
        MainViewModel main)
        : base(loc)
    {
        _updates = updates;
        _environment = environment;
        _win11 = win11;
        _registry = registry;
        _dialogs = dialogs;
        _main = main;

        OsSummary = $"{_environment.OsDisplayName} · {_environment.Architecture}";
        VersionText = "v" + _environment.AppVersion;
        IsWindows11 = _environment.IsWindows11OrLater;
        _ = LoadModernEntriesAsync();
    }

    [ObservableProperty]
    private string _osSummary;

    [ObservableProperty]
    private string _versionText;

    [ObservableProperty]
    private bool _isWindows11;

    [ObservableProperty]
    private bool _isChecking;

    [ObservableProperty]
    private string _updateStatusText = string.Empty;

    [ObservableProperty]
    private string _releaseNotes = string.Empty;

    [ObservableProperty]
    private string _latestVersion = string.Empty;

    [ObservableProperty]
    private UpdateInfo? _availableUpdate;

    [ObservableProperty]
    private ObservableCollection<ModernMenuEntry> _modernEntries = new();

    [ObservableProperty]
    private bool _classicMenuMode;

    private async Task LoadModernEntriesAsync()
    {
        await System.Threading.Tasks.Task.Run(() =>
        {
            var entries = _win11.DetectModernMenuEntries();
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                ModernEntries = new ObservableCollection<ModernMenuEntry>(entries);
            });
        });
        ClassicMenuMode = _win11.IsClassicMenuMode();
    }

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        IsChecking = true;
        try
        {
            if (_updates is Infrastructure.Update.GitHubUpdateService github)
            {
                github.ChannelProvider = () => _settingsChannel();
            }

            var result = await _updates.CheckForUpdatesAsync();
            if (!result.Success)
            {
                UpdateStatusText = Localization.Format("about.updateError", result.ErrorMessage ?? "");
                return;
            }

            if (!result.UpdateAvailable)
            {
                UpdateStatusText = Localization.Format("about.upToDate", result.CurrentVersion);
                ReleaseNotes = string.Empty;
                return;
            }

            AvailableUpdate = result.Latest;
            LatestVersion = result.Latest!.Version;
            ReleaseNotes = result.Latest.ReleaseNotes ?? string.Empty;
            UpdateStatusText = Localization.Format("about.updateAvailable", LatestVersion);
        }
        finally
        {
            IsChecking = false;
        }
    }

    private UpdateChannel _settingsChannel()
    {
        // Read through the DI container to avoid a second settings instance.
        if (System.Windows.Application.Current is App
            && App.Services.GetService(typeof(ISettingsService)) is ISettingsService settings)
        {
            return settings.Settings.UpdateChannel;
        }

        return UpdateChannel.Stable;
    }

    [RelayCommand]
    private async Task DownloadUpdateAsync()
    {
        if (AvailableUpdate?.InstallerUrl is null)
        {
            _dialogs.Info(Loc["about.updateTitle"], Loc["about.noInstaller"]);
            return;
        }

        IsChecking = true;
        try
        {
            var progress = new Progress<(long received, long total)>(p =>
            {
                UpdateStatusText = p.total > 0
                    ? Localization.Format("about.downloading", (int)(p.received * 100.0 / p.total))
                    : Localization.Format("about.downloadingBytes", p.received);
            });

            var download = await _updates.DownloadAsync(AvailableUpdate, progress);
            if (!download.Success)
            {
                UpdateStatusText = download.Message ?? Loc["error.generic"];
                return;
            }

            UpdateStatusText = Loc["about.downloaded"];
            // Launch the installer only after explicit user confirmation.
            if (_dialogs.Confirm(Loc["about.updateTitle"], Loc["about.runInstallerConfirm"]))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = download.Value!,
                    UseShellExecute = true,
                });
            }
        }
        finally
        {
            IsChecking = false;
        }
    }

    [RelayCommand]
    private void OpenReleases()
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = AppMetadata.RepositoryUrl + "/releases",
            UseShellExecute = true,
        });
    }

    [RelayCommand]
    private void OpenIssues()
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = AppMetadata.IssueUrl,
            UseShellExecute = true,
        });
    }

    [RelayCommand]
    private void OpenRepository()
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = AppMetadata.RepositoryUrl,
            UseShellExecute = true,
        });
    }

    public void OnNavigatedTo(string globalSearch) { }
}
