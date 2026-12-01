namespace ContextMenuStudio.Core.Abstractions;

/// <summary>
/// JSON file based localization. Language packs live next to the executable
/// (Languages/*.json) and are completely independent from compiled resources,
/// so users can drop in new translations without rebuilding.
/// </summary>
public interface ILocalizationService
{
    string CurrentLanguage { get; }

    IReadOnlyList<LanguageInfo> AvailableLanguages { get; }

    void SetLanguage(string code);

    /// <summary>Format string lookup: Loc["nav.overview"] etc. Returns the key when missing.</summary>
    string this[string key] { get; }

    string Format(string key, params object[] args);

    event EventHandler? LanguageChanged;
}

public sealed class LanguageInfo
{
    public required string Code { get; init; }
    public required string DisplayName { get; init; }
    public required string NativeName { get; init; }
    public bool IsRightToLeft { get; init; }
}
