using System.IO;
using ContextMenuStudio.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.App.Localization;

/// <summary>
/// JSON language packs loaded from the Languages folder next to the executable.
/// Adding a language means dropping in a new .json file - no recompile needed.
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    private readonly string _languagesDirectory;
    private readonly ILogger<LocalizationService>? _logger;
    private readonly object _lock = new();

    private Dictionary<string, string> _strings = new(StringComparer.OrdinalIgnoreCase);
    private string _currentLanguage = "en";

    public LocalizationService(ILogger<LocalizationService>? logger = null)
    {
        _languagesDirectory = Path.Combine(AppContext.BaseDirectory, "Languages");
        _logger = logger;
        Directory.CreateDirectory(_languagesDirectory);
        LoadLanguage("en");
    }

    public string CurrentLanguage => _currentLanguage;

    public IReadOnlyList<LanguageInfo> AvailableLanguages
    {
        get
        {
            lock (_lock)
            {
                var list = new List<LanguageInfo>();
                foreach (var file in Directory.EnumerateFiles(_languagesDirectory, "*.json").OrderBy(f => f))
                {
                    try
                    {
                        var meta = System.Text.Json.JsonSerializer.Deserialize<LanguageFileMeta>(
                            File.ReadAllText(file), LanguageJson.Options);
                        if (meta?.Language is null)
                        {
                            continue;
                        }

                        list.Add(new LanguageInfo
                        {
                            Code = meta.Language,
                            DisplayName = meta.Name ?? meta.Language,
                            NativeName = meta.NativeName ?? meta.Language,
                        });
                    }
                    catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
                    {
                        _logger?.LogWarning(ex, "Language file unreadable: {File}", file);
                    }
                }

                return list;
            }
        }
    }

    public event EventHandler? LanguageChanged;

    public void SetLanguage(string code)
    {
        if (code.Equals(_currentLanguage, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (LoadLanguage(code))
        {
            LanguageChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string this[string key]
    {
        get
        {
            lock (_lock)
            {
                return _strings.TryGetValue(key, out var value) ? value : key;
            }
        }
    }

    public string Format(string key, params object[] args)
    {
        var template = this[key];
        try
        {
            return string.Format(template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    private bool LoadLanguage(string code)
    {
        var file = Path.Combine(_languagesDirectory, code + ".json");
        if (!File.Exists(file))
        {
            _logger?.LogWarning("Language not found: {Code}", code);
            return false;
        }

        try
        {
            var json = File.ReadAllText(file);
            var doc = System.Text.Json.JsonSerializer.Deserialize<LanguageFile>(json, LanguageJson.Options);
            if (doc?.Strings is null)
            {
                return false;
            }

            lock (_lock)
            {
                _strings = new Dictionary<string, string>(doc.Strings, StringComparer.OrdinalIgnoreCase);
                _currentLanguage = doc.Language ?? code;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            _logger?.LogError(ex, "Failed to load language {Code}", code);
            return false;
        }
    }

    private sealed class LanguageFile
    {
        public string? Language { get; set; }
        public string? Name { get; set; }
        public string? NativeName { get; set; }
        public Dictionary<string, string>? Strings { get; set; }
    }

    private sealed class LanguageFileMeta
    {
        public string? Language { get; set; }
        public string? Name { get; set; }
        public string? NativeName { get; set; }
    }
}

internal static class LanguageJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
}
