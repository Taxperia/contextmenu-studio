using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using System.Windows.Input;
using ContextMenuStudio.Infrastructure.Custom;
using Microsoft.Extensions.DependencyInjection;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>Custom menu creator: full editor with validation and live command preview.</summary>
public partial class MenuCreatorViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly ICustomMenuService _customMenus;
    private readonly DialogService _dialogs;
    private readonly MainViewModel _main;
    private readonly ILogStore _log;

    public MenuCreatorViewModel(
        ICustomMenuService customMenus,
        DialogService dialogs,
        ILocalizationService loc,
        MainViewModel main,
        ILogStore log)
        : base(loc)
    {
        _customMenus = customMenus;
        _dialogs = dialogs;
        _main = main;
        _log = log;

        ActionTypes = Enum.GetValues<CustomActionType>();
        LocationOptions = MenuLocations.CustomizableLocations
            .Select(l => new LocationChoice(l, LocationLabel(l)))
            .ToList();
        MultiFileOptions = new[]
        {
            new MultiFileChoice(MultiFileMode.PassAllSelected, loc["creator.multiPassAll"]),
            new MultiFileChoice(MultiFileMode.RunOncePerItem, loc["creator.multiRunPerItem"]),
            new MultiFileChoice(MultiFileMode.IgnoreSelection, loc["creator.multiIgnore"]),
        };
        _selectedMultiFile = MultiFileOptions[0];
        _ = LoadExistingAsync();
    }

    [ObservableProperty]
    private CustomMenuItem _item = new() { Title = string.Empty, ActionType = CustomActionType.LaunchApplication };

    [ObservableProperty]
    private bool _isEditingExisting;

    public IReadOnlyList<CustomActionType> ActionTypes { get; }

    public IReadOnlyList<LocationChoice> LocationOptions { get; }

    public IReadOnlyList<MultiFileChoice> MultiFileOptions { get; }

    [ObservableProperty]
    private MultiFileChoice _selectedMultiFile;

    [ObservableProperty]
    private ObservableCollection<SubItemRow> _subItems = new();

    [ObservableProperty]
    private SubItemRow? _selectedSubItem;

    [ObservableProperty]
    private ObservableCollection<string> _validationErrors = new();

    [ObservableProperty]
    private ObservableCollection<string> _validationWarnings = new();

    [ObservableProperty]
    private string _commandPreview = string.Empty;

    [ObservableProperty]
    private bool _hasValidationErrors;

    [ObservableProperty]
    private bool _isSaving;

    public string? IconPreviewPath => Item.IconPath;

    public bool IsAdminAction => Item.RunAsAdmin;

    partial void OnItemChanged(CustomMenuItem value) => RefreshPreview();

    partial void OnSelectedMultiFileChanged(MultiFileChoice value)
    {
        Item.MultiFileBehavior = value.Value;
        RefreshPreview();
    }

    private async Task LoadExistingAsync()
    {
        var items = await _customMenus.GetAllAsync();
        ExistingItems = items.ToList();
    }

    public List<CustomMenuItem> ExistingItems { get; private set; } = new();

    // ---------------------------------------------------------------- form actions

    [RelayCommand]
    private void PickCommand()
    {
        var file = _dialogs.PickFile(Loc["creator.pickTarget"], "Executables and files (*.exe;*.bat;*.cmd;*.lnk;*)|*.exe;*.bat;*.cmd;*.lnk;*.*|All files (*.*)|*.*");
        if (file is not null)
        {
            Item.Command = file;
            RefreshPreview();
        }
    }

    [RelayCommand]
    private void PickWorkingDirectory()
    {
        var folder = _dialogs.PickFolder(Loc["creator.pickWorkDir"]);
        if (folder is not null)
        {
            Item.WorkingDirectory = folder;
            RefreshPreview();
        }
    }

    [RelayCommand]
    private void PickIcon()
    {
        var icon = _dialogs.PickIconFile();
        if (icon is not null)
        {
            Item.IconPath = icon;
            OnPropertyChanged(nameof(IconPreviewPath));
            RefreshPreview();
        }
    }

    [RelayCommand]
    private void ClearIcon()
    {
        Item.IconPath = null;
        OnPropertyChanged(nameof(IconPreviewPath));
        RefreshPreview();
    }

    [RelayCommand]
    private void AddSubItem()
    {
        var sub = new SubItemRow(new CustomMenuItem
        {
            Title = "Sub item",
            ActionType = CustomActionType.LaunchApplication,
            Command = string.Empty,
        }, Loc["creator.pickTarget"], _dialogs);
        SubItems.Add(sub);
        SelectedSubItem = sub;
    }

    [RelayCommand]
    private void RemoveSubItem(SubItemRow? sub)
    {
        sub ??= SelectedSubItem;
        if (sub is null)
        {
            return;
        }

        SubItems.Remove(sub);
        RefreshPreview();
    }

    [RelayCommand]
    private void MoveSubItemUp(SubItemRow? sub)
    {
        sub ??= SelectedSubItem;
        if (sub is null)
        {
            return;
        }

        var index = SubItems.IndexOf(sub);
        if (index > 0)
        {
            SubItems.Move(index, index - 1);
            RefreshPreview();
        }
    }

    [RelayCommand]
    private void MoveSubItemDown(SubItemRow? sub)
    {
        sub ??= SelectedSubItem;
        if (sub is null)
        {
            return;
        }

        var index = SubItems.IndexOf(sub);
        if (index >= 0 && index < SubItems.Count - 1)
        {
            SubItems.Move(index, index + 1);
            RefreshPreview();
        }
    }

    [RelayCommand]
    private void RefreshPreview()
    {
        Item.SubItems = SubItems.Select(s => s.Item).ToList();
        Item.Locations = LocationOptions.Where(l => l.IsSelected).Select(l => l.Value).ToList();
        var build = CommandBuilder.Build(Item);
        CommandPreview = build.Success
            ? build.Command!
            : build.Error ?? Loc["creator.previewUnavailable"];
        OnPropertyChanged(nameof(IsAdminAction));
    }

    [RelayCommand]
    private async Task ValidateAsync()
    {
        SyncItemFromForm();
        var result = await _customMenus.ValidateAsync(Item);
        ValidationErrors = new ObservableCollection<string>(result.Value?.Errors ?? new List<string>());
        ValidationWarnings = new ObservableCollection<string>(result.Value?.Warnings ?? new List<string>());
        HasValidationErrors = ValidationErrors.Count == 0;
    }

    [RelayCommand]
    private Task SaveAndApplyAsync() => SaveCoreAsync(applyToRegistry: true);

    [RelayCommand]
    private Task SaveDraftOnlyAsync() => SaveCoreAsync(applyToRegistry: false);

    private async Task SaveCoreAsync(bool applyToRegistry)
    {
        SyncItemFromForm();
        IsSaving = true;
        try
        {
            var result = await _customMenus.SaveAsync(Item, applyToRegistry);
            if (!result.Success)
            {
                _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
                return;
            }

            _log.Write(new LogRecord
            {
                Kind = LogEntryKind.Info,
                Category = "Creator",
                Message = $"Saved custom item '{Item.Title}' (apply={applyToRegistry})",
            });

            _main.ShowToast(applyToRegistry ? Loc["creator.savedApplied"] : Loc["creator.savedDraft"]);
            ResetForm();
            await LoadExistingAsync();
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private async Task EditExistingAsync(CustomMenuItem? existing)
    {
        if (existing is null)
        {
            return;
        }

        // Deep copy so edits stay isolated until saved.
        var json = System.Text.Json.JsonSerializer.Serialize(existing, CmsJsonForCopy.Options);
        var copy = System.Text.Json.JsonSerializer.Deserialize<CustomMenuItem>(json, CmsJsonForCopy.Options);
        if (copy is null)
        {
            return;
        }

        Item = copy;
        IsEditingExisting = true;
        SubItems = new ObservableCollection<SubItemRow>(
            copy.SubItems.Select(s => new SubItemRow(s, Loc["creator.pickTarget"], _dialogs)));
        foreach (var choice in LocationOptions)
        {
            choice.IsSelected = copy.Locations.Contains(choice.Value);
        }

        SelectedMultiFile = MultiFileOptions.First(m => m.Value == copy.MultiFileBehavior);
        OnPropertyChanged(nameof(IconPreviewPath));
        RefreshPreview();
        await Task.CompletedTask;
    }

    [RelayCommand]
    private void NewDraft()
    {
        ResetForm();
    }

    private void ResetForm()
    {
        Item = new CustomMenuItem
        {
            Title = string.Empty,
            ActionType = CustomActionType.LaunchApplication,
            MultiFileBehavior = SelectedMultiFile.Value,
        };
        IsEditingExisting = false;
        SubItems.Clear();
        ValidationErrors.Clear();
        ValidationWarnings.Clear();
        foreach (var choice in LocationOptions)
        {
            choice.IsSelected = false;
        }

        CommandPreview = string.Empty;
        OnPropertyChanged(nameof(IconPreviewPath));
    }

    private void SyncItemFromForm()
    {
        Item.MultiFileBehavior = SelectedMultiFile.Value;
        Item.SubItems = SubItems.Select(s => s.Item).ToList();
        Item.Locations = LocationOptions.Where(l => l.IsSelected).Select(l => l.Value).ToList();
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

public sealed record LocationChoice(MenuLocation Value, string Label)
{
    public bool IsSelected { get; set; }
}

public sealed record MultiFileChoice(MultiFileMode Value, string Label);

/// <summary>Editable row for sub items.</summary>
public partial class SubItemRow : ObservableObject
{
    private readonly DialogService _dialogs;

    public SubItemRow(CustomMenuItem item, string pickDialogTitle, DialogService dialogs)
    {
        Item = item;
        _pickDialogTitle = pickDialogTitle;
        _dialogs = dialogs;
    }

    public CustomMenuItem Item { get; }

    private readonly string _pickDialogTitle;

        public string Title
    {
        get => Item.Title;
        set { Item.Title = value; OnPropertyChanged(); }
    }

    public string Command
    {
        get => Item.Command;
        set { Item.Command = value; OnPropertyChanged(); }
    }

    public CustomActionType ActionType
    {
        get => Item.ActionType;
        set { Item.ActionType = value; OnPropertyChanged(); }
    }

    public string InlineCommand
    {
        get => Item.InlineCommand ?? string.Empty;
        set { Item.InlineCommand = value; OnPropertyChanged(); }
    }

    public ICommand PickCommandCommand => new RelayCommand(() =>
    {
        var file = _dialogs.PickFile(_pickDialogTitle, "All files (*.*)|*.*");
        if (file is not null)
        {
            Command = file;
        }
    });
}

internal static class CmsJsonForCopy
{
    public static System.Text.Json.JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };
}
