using System.Collections.ObjectModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.App.ViewModels;

public partial class TemplateCardViewModel : ObservableObject
{
    public TemplateCardViewModel(TemplateDefinition template, ILocalizationService loc)
    {
        Template = template;
        _name = loc[template.NameResourceKey.ToLowerInvariant()];
        _description = loc[template.DescriptionResourceKey.ToLowerInvariant()];
        _isInstalled = template.IsInstalled;
    }

    public TemplateDefinition Template { get; }

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private string _description;

    [ObservableProperty]
    private bool _isInstalled;

    [ObservableProperty]
    private bool _dependenciesAvailable = true;

    [ObservableProperty]
    private string _dependencyText = string.Empty;

    public string CategoryGlyph => Template.Category switch
    {
        TemplateCategory.SoftwareDevelopment => "\ue943",
        TemplateCategory.FileManagement => "\ue8b7",
        TemplateCategory.SystemTools => "\ue7f8",
        TemplateCategory.MediaTools => "\ue8b2",
        _ => "\ue8a5",
    };
}

/// <summary>Templates page with per-category grouping and dependency checks.</summary>
public partial class TemplatesViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly ITemplateService _templates;
    private readonly DialogService _dialogs;
    private readonly MainViewModel _main;

    public TemplatesViewModel(
        ITemplateService templates,
        DialogService dialogs,
        ILocalizationService loc,
        MainViewModel main)
        : base(loc)
    {
        _templates = templates;
        _dialogs = dialogs;
        _main = main;
        _ = LoadAsync();
    }

    public IReadOnlyList<TemplateCategory> Categories { get; } = Enum.GetValues<TemplateCategory>().ToList();

    [ObservableProperty]
    private TemplateCategory _selectedCategory = TemplateCategory.SoftwareDevelopment;

    public ObservableCollection<TemplateCardViewModel> Cards { get; } = new();

    [ObservableProperty]
    private TemplateCardViewModel? _selectedCard;

    [ObservableProperty]
    private bool _isLoading;

    partial void OnSelectedCategoryChanged(TemplateCategory value) => ApplyCategoryFilter();

    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var templates = await _templates.GetTemplatesAsync();
            Cards.Clear();
            foreach (var template in templates)
            {
                var card = new TemplateCardViewModel(template, Localization);
                Cards.Add(card);
            }

            await RefreshDependenciesAsync();
            ApplyCategoryFilter();
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task RefreshDependenciesAsync()
    {
        foreach (var card in Cards)
        {
            var dependencies = await _templates.CheckDependenciesAsync(card.Template);
            card.DependenciesAvailable = dependencies.All(d => d.IsAvailable);
            var missing = dependencies.Where(d => !d.IsAvailable).Select(d => d.Name).ToList();
            card.DependencyText = missing.Count == 0
                ? Loc["templates.dependenciesOk"]
                : Loc.Format("templates.dependenciesMissing", string.Join(", ", missing));
        }
    }

    private void ApplyCategoryFilter()
    {
        // Grouping by SelectedCategory is applied in the view through a CollectionView.
        var view = CollectionViewSource.GetDefaultView(Cards);
        view.Filter = o => o is TemplateCardViewModel card && card.Template.Category == SelectedCategory;
    }

    [RelayCommand]
    private async Task InstallAsync(TemplateCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        if (!card.DependenciesAvailable)
        {
            _dialogs.Warning(Loc["templates.missingTitle"], card.DependencyText);
            return;
        }

        var result = await _templates.InstallAsync(card.Template, card.Template.DefaultLocations);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        card.IsInstalled = true;
        _main.ShowToast(Loc.Format("templates.installedToast", card.Name));
    }

    [RelayCommand]
    private async Task UninstallAsync(TemplateCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        if (!_dialogs.Confirm(Loc["templates.uninstallTitle"], Loc.Format("templates.uninstallConfirm", card.Name)))
        {
            return;
        }

        var result = await _templates.UninstallAsync(card.Template);
        if (!result.Success)
        {
            _dialogs.Warning(Loc["common.warning"], result.Message ?? Loc["error.generic"]);
            return;
        }

        card.IsInstalled = false;
        _main.ShowToast(Loc.Format("templates.uninstalledToast", card.Name));
    }

    public void OnNavigatedTo(string globalSearch) { }
}
