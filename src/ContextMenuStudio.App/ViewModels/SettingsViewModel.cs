using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.App.Theming;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using Microsoft.Win32;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>Settings page: theme, language, backups, startup, updates, developer mode, reset.</summary>
public partial class SettingsViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly ISettingsService _settings;
    private readonly ThemeService _theme;
    private readonly ILocalizationService _localization;
    private readonly IBackupService _backup;
    private readonly DialogService _dialogs;
    private readonly MainViewModel _main;
    private readonly IEnvironmentInfo _environment;

    public SettingsViewModel(
        ISettingsService settings,
        ThemeService theme,
        ILocalizationService localization,
        IBackupService backup,
        DialogService dialogs,
        ILocalizationService loc,
        MainViewModel main,
        IEnvironmentInfo environment)
        : base(loc)
    {
        _settings = settings;
        _theme = theme;
        _localization = localization;
        _backup = backup;
        _dialogs = dialogs;
        _main = main;
        _environment = environment;

        Themes = new[]
        {
            new ChoiceItem<ThemeMode>(ThemeMode.System, loc["settings.themeSystem"]),
            new ChoiceItem<ThemeMode>(ThemeMode.Light, loc["settings.themeLight"]),
            new ChoiceItem<ThemeMode>(ThemeMode.Dark, loc["settings.themeDark"]),
        };
        Languages = localization.AvailableLanguages
            .Select(l => new ChoiceItem<string>(l.Code, l.NativeName))
            .ToList();
        AccentChoices = new[]
        {
            "#0F6CBD", "#0078D4", "#038387", "#107C10", "#8764B8", "#C239B3", "#E3008C", "#CA5010", "#744DA9", "#498205",
        };

        LoadFromSettings();
    }

    public IReadOnlyList<ChoiceItem<ThemeMode>> Themes { get; }

    public IReadOnlyList<ChoiceItem<string>> Languages { get; }

    public IReadOnlyList<string> AccentChoices { get; }

    [ObservableProperty]
    private ChoiceItem<ThemeMode> _selectedTheme = null!;

    [ObservableProperty]
    private ChoiceItem<string> _selectedLanguage = null!;

    [ObservableProperty]
    private string _selectedAccent = "#0F6CBD";

    [ObservableProperty]
    private bool _runAtStartup;

    [ObservableProperty]
    private bool _autoBackup;

    [ObservableProperty]
    private int _backupRetentionDays;

    [ObservableProperty]
    private bool _showNotifications;

    [ObservableProperty]
    private bool _checkUpdatesOnStartup;

    [ObservableProperty]
    private bool _betaChannel;

    [ObservableProperty]
    private bool _animations;

    [ObservableProperty]
    private bool _developerMode;

    [ObservableProperty]
    private string _backupDirectory = string.Empty;

    private bool _suppressWrite;

    private void LoadFromSettings()
    {
        _suppressWrite = true;
        var s = _settings.Settings;
        SelectedTheme = Themes.First(t => t.Value == s.Theme);
        SelectedLanguage = Languages.FirstOrDefault(l => l.Value == s.Language) ?? Languages.First();
        SelectedAccent = s.AccentColorHex;
        RunAtStartup = s.RunAtWindowsStartup;
        AutoBackup = s.AutoBackup;
        BackupRetentionDays = s.BackupRetentionDays;
        ShowNotifications = s.ShowNotifications;
        CheckUpdatesOnStartup = s.CheckForUpdatesOnStartup;
        BetaChannel = s.UpdateChannel == UpdateChannel.Beta;
        Animations = s.EnableAnimations;
        DeveloperMode = s.DeveloperMode;
        BackupDirectory = s.BackupDirectory ?? _environment.BackupDirectory;
        _suppressWrite = false;
    }

    partial void OnSelectedThemeChanged(ChoiceItem<ThemeMode> value)
    {
        if (_suppressWrite || value is null)
        {
            return;
        }

        _settings.Settings.Theme = value.Value;
        _theme.ApplyTheme();
        _ = SaveAsync();
    }

    partial void OnSelectedLanguageChanged(ChoiceItem<string> value)
    {
        if (_suppressWrite || value is null)
        {
            return;
        }

        _settings.Settings.Language = value.Value;
        _localization.SetLanguage(value.Value);
        _ = SaveAsync();
    }

    partial void OnSelectedAccentChanged(string value)
    {
        if (_suppressWrite || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        _settings.Settings.AccentColorHex = value;
        _theme.ApplyAccent(value);
        _ = SaveAsync();
    }

    partial void OnRunAtStartupChanged(bool value)
    {
        if (_suppressWrite)
        {
            return;
        }

        SetRunAtStartup(value);
        _settings.Settings.RunAtWindowsStartup = value;
        _ = SaveAsync();
    }

    partial void OnAutoBackupChanged(bool value)
    {
        if (_suppressWrite)
        {
            return;
        }

        _settings.Settings.AutoBackup = value;
        _ = SaveAsync();
    }

    partial void OnBackupRetentionDaysChanged(int value)
    {
        if (_suppressWrite)
        {
            return;
        }

        _settings.Settings.BackupRetentionDays = Math.Clamp(value, 1, 3650);
        _ = SaveAsync();
    }

    partial void OnShowNotificationsChanged(bool value)
    {
        if (_suppressWrite)
        {
            return;
        }

        _settings.Settings.ShowNotifications = value;
        _ = SaveAsync();
    }

    partial void OnCheckUpdatesOnStartupChanged(bool value)
    {
        if (_suppressWrite)
        {
            return;
        }

        _settings.Settings.CheckForUpdatesOnStartup = value;
        _ = SaveAsync();
    }

    partial void OnBetaChannelChanged(bool value)
    {
        if (_suppressWrite)
        {
            return;
        }

        _settings.Settings.UpdateChannel = value ? UpdateChannel.Beta : UpdateChannel.Stable;
        _ = SaveAsync();
    }

    partial void OnAnimationsChanged(bool value)
    {
        if (_suppressWrite)
        {
            return;
        }

        _settings.Settings.EnableAnimations = value;
        _ = SaveAsync();
    }

    partial void OnDeveloperModeChanged(bool value)
    {
        if (_suppressWrite)
        {
            return;
        }

        _settings.Settings.DeveloperMode = value;
        _ = SaveAsync();
    }

    private async Task SaveAsync()
    {
        await _settings.SaveAsync();
        _main.ShowToast(Loc["settings.savedToast"]);
    }

    /// <summary>Run at startup uses the documented HKCU Run key - no elevation needed.</summary>
    private static void SetRunAtStartup(bool enabled)
    {
        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using var key = Registry.CurrentUser.CreateSubKey(runKey, writable: true);
        if (enabled)
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                key.SetValue("ContextMenuStudio", $"\"{exe}\"", RegistryValueKind.String);
            }
        }
        else
        {
            key.DeleteValue("ContextMenuStudio", throwOnMissingValue: false);
        }
    }

    [RelayCommand]
    private void PickBackupDirectory()
    {
        var folder = _dialogs.PickFolder(Loc["settings.pickBackupDir"]);
        if (folder is null)
        {
            return;
        }

        _settings.Settings.BackupDirectory = folder;
        BackupDirectory = folder;
        _ = SaveAsync();
    }

    [RelayCommand]
    private async Task ResetAsync()
    {
        if (!_dialogs.Confirm(Loc["settings.resetTitle"], Loc["settings.resetConfirm"]))
        {
            return;
        }

        // Startup key reflects defaults again.
        SetRunAtStartup(enabled: false);
        await _settings.ResetAsync();
        LoadFromSettings();
        _theme.ApplyTheme();
        _main.ShowToast(Loc["settings.resetDoneToast"]);
    }

    public void OnNavigatedTo(string globalSearch) { }
}

public sealed record ChoiceItem<T>(T Value, string Label)
    where T : notnull;
