using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using ContextMenuStudio.Core.Abstractions;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>
/// Binding proxy for localization. Raises Item[] on language change so every
/// Loc[key] binding in the visual tree refreshes without code behind.
/// </summary>
public sealed class LocalizationProxy : INotifyPropertyChanged
{
    private readonly ILocalizationService _localization;

    public LocalizationProxy(ILocalizationService localization)
    {
        _localization = localization;
        WeakEventManager<ILocalizationService, EventArgs>.AddHandler(_localization,
            nameof(ILocalizationService.LanguageChanged), OnLanguageChanged);
    }

    public string this[string key] => _localization[key];

    public string Format(string key, params object[] args) => _localization.Format(key, args);

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnLanguageChanged(object? sender, EventArgs e) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
}

/// <summary>Base class for page view models that need localized strings.</summary>
public abstract class LocalizableViewModel : ObservableObject
{
    protected LocalizableViewModel(ILocalizationService localization)
    {
        Localization = localization;
        Loc = new LocalizationProxy(localization);
    }

    /// <summary>The raw service for programmatic lookups (Format etc).</summary>
    protected ILocalizationService Localization { get; }

    public LocalizationProxy Loc { get; }
}
