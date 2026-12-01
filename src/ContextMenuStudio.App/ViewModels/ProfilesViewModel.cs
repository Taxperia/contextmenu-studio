using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;
using System.IO;

namespace ContextMenuStudio.App.ViewModels;

public partial class ProfileRowViewModel : ObservableObject
{
    public ProfileRowViewModel(Profile profile, ILocalizationService loc)
    {
        Profile = profile;
        _name = profile.Name;
        _description = profile.Description ?? string.Empty;
        _entryCount = profile.EntryStates.Count;
        KindText = profile.Kind switch
        {
            ProfileKind.Preset => loc["profiles.kindPreset"],
            ProfileKind.Snapshot => loc["profiles.kindSnapshot"],
            _ => loc["profiles.kindCustom"],
        };
    }

    public Profile Profile { get; }

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private string _description;

    [ObservableProperty]
    private int _entryCount;

    public string KindText { get; }
}

/// <summary>Profiles page: create, capture, switch, import and export profiles.</summary>
public partial class ProfilesViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly IProfileService _profiles;
    private readonly IMenuScanner _scanner;
    private readonly DialogService _dialogs;
    private readonly MainViewModel _main;
    private readonly ILogStore _log;

    public ProfilesViewModel(
        IProfileService profiles,
        IMenuScanner scanner,
        DialogService dialogs,
        ILocalizationService loc,
        MainViewModel main,
        ILogStore log)
        : base(loc)
    {
        _profiles = profiles;
        _scanner = scanner;
        _dialogs = dialogs;
        _main = main;
        _log = log;
        _ = LoadAsync();
    }

    public ObservableCollection<ProfileRowViewModel> Profiles { get; } = new();

    [ObservableProperty]
    private ProfileRowViewModel? _selectedProfile;

    [ObservableProperty]
    private string _newProfileName = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _busyText = string.Empty;

    public IReadOnlyList<string> PresetKeys { get; } = ProfilePresets.Presets.Select(p => p.Key).ToList();

    public async Task LoadAsync()
    {
        var profiles = await _profiles.GetAllAsync();
        Profiles.Clear();
        foreach (var profile in profiles)
        {
            Profiles.Add(new ProfileRowViewModel(profile, Localization));
        }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (string.IsNullOrWhiteSpace(NewProfileName))
        {
            _dialogs.Warning(Loc["common.warning"], Loc["profiles.nameRequired"]);
            return;
        }

        var result = await _profiles.CreateAsync(NewProfileName.Trim(), null);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        NewProfileName = string.Empty;
        await LoadAsync();
        _main.ShowToast(Loc["profiles.createdToast"]);
    }

    [RelayCommand]
    private async Task CreateFromPresetAsync(string presetKey)
    {
        var result = await _profiles.CreateFromPresetAsync(presetKey, Localization["profiles.preset." + presetKey]);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        await LoadAsync();
        _main.ShowToast(Loc["profiles.createdToast"]);
    }

    [RelayCommand]
    private async Task DeleteAsync(ProfileRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        if (!_dialogs.Confirm(Loc["profiles.deleteTitle"], Loc.Format("profiles.deleteConfirm", row.Name)))
        {
            return;
        }

        await _profiles.DeleteAsync(row.Profile.Id);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task CaptureAsync(ProfileRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        IsBusy = true;
        BusyText = Loc["profiles.capturing"];
        try
        {
            var entries = await _scanner.ScanAsync(NullProgressSink.Instance);
            var result = await _profiles.CaptureCurrentStateAsync(row.Profile.Id, entries);
            if (!result.Success)
            {
                _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
                return;
            }

            await LoadAsync();
            _main.ShowToast(Loc.Format("profiles.capturedToast", row.Name));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ApplyAsync(ProfileRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        if (row.Profile.EntryStates.Count == 0)
        {
            _dialogs.Warning(Loc["common.warning"], Loc["profiles.emptyProfile"]);
            return;
        }

        if (!_dialogs.Confirm(Loc["profiles.applyTitle"], Loc.Format("profiles.applyConfirm", row.Name, row.EntryCount)))
        {
            return;
        }

        IsBusy = true;
        BusyText = Loc["profiles.applying"];
        try
        {
            var result = await _profiles.ApplyAsync(row.Profile.Id, NullProgressSink.Instance);
            if (!result.Success)
            {
                _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
                return;
            }

            _main.ShowToast(Loc.Format("profiles.appliedToast", row.Name));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ExportAsync(ProfileRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        var file = _dialogs.PickFileToSave(Loc["profiles.exportTitle"], SanitizeFileName(row.Name) + ".cmsprofile.json",
            "Profile JSON (*.cmsprofile.json)|*.cmsprofile.json");
        if (file is null)
        {
            return;
        }

        var json = Infrastructure.Storage.CmsJson.Serialize(row.Profile);
        await File.WriteAllTextAsync(file, json, System.Text.Encoding.UTF8);
        _main.ShowToast(Loc["profiles.exportedToast"]);
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        var file = _dialogs.PickFile(Loc["profiles.importTitle"], "Profile JSON (*.cmsprofile.json;*.json)|*.cmsprofile.json;*.json");
        if (file is null)
        {
            return;
        }

        try
        {
            var json = await File.ReadAllTextAsync(file);
            var profile = Infrastructure.Storage.CmsJson.Deserialize<Profile>(json);
            if (profile is null)
            {
                _dialogs.Warning(Loc["common.warning"], Loc["profiles.importInvalid"]);
                return;
            }

            profile = profile with { Id = Guid.NewGuid().ToString("N"), Kind = ProfileKind.Custom };
            await _profiles.UpdateAsync(profile);
            await LoadAsync();
            _main.ShowToast(Loc["profiles.importedToast"]);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            _dialogs.Warning(Loc["common.warning"], Loc["profiles.importInvalid"] + "\n" + ex.Message);
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Join("_", name.Split(invalid, StringSplitOptions.RemoveEmptyEntries));
    }

    public void OnNavigatedTo(string globalSearch) { }
}
