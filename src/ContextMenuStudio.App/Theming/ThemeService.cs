using System.Windows;
using System.Windows.Media;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ThemeMode = ContextMenuStudio.Core.Models.ThemeMode;
using Microsoft.Win32;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.App.Theming;

/// <summary>
/// Applies theme (dark/light/system) and the user accent color by swapping merged
/// resource dictionaries at runtime. System theme follows the Windows personalization setting.
/// </summary>
public sealed class ThemeService
{
    private const string ColorsDarkSource = "pack://application:,,,/Themes/Colors.Dark.xaml";
    private const string ColorsLightSource = "pack://application:,,,/Themes/Colors.Light.xaml";

    private readonly ISettingsService _settings;
    private readonly ILogger<ThemeService>? _logger;

    public ThemeService(ISettingsService settings, ILogger<ThemeService>? logger = null)
    {
        _settings = settings;
        _logger = logger;
    }

    public bool IsDarkThemeEffective { get; private set; } = true;

    public void ApplyTheme()
    {
        var mode = _settings.Settings.Theme;
        var dark = mode switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            _ => IsSystemThemeDark(),
        };

        ApplyColors(dark);
        ApplyAccent(_settings.Settings.AccentColorHex);
        IsDarkThemeEffective = dark;
    }

    public void ApplyAccent(string? accentHex)
    {
        if (string.IsNullOrWhiteSpace(accentHex))
        {
            return;
        }

        try
        {
            var baseColor = (Color)ColorConverter.ConvertFromString(accentHex);
            var palette = (Application.Current?.Resources as ResourceDictionary);
            if (palette is null)
            {
                return;
            }

            palette["AccentColor"] = baseColor;
            palette["AccentHoverColor"] = Lighten(baseColor, 0.12);
            palette["AccentPressedColor"] = Darken(baseColor, 0.12);
            palette["AccentTextColor"] = ContrastText(baseColor);
            palette["AccentSubtleColor"] = Color.FromArgb(0x2E, baseColor.R, baseColor.G, baseColor.B);
            palette["AccentBorderColor"] = Color.FromArgb(0x66, baseColor.R, baseColor.G, baseColor.B);
        }
        catch (FormatException)
        {
            _logger?.LogWarning("Invalid accent color: {Color}", accentHex);
        }
    }

    private void ApplyColors(bool dark)
    {
        var uri = dark ? ColorsDarkSource : ColorsLightSource;
        var merged = Application.Current.Resources.MergedDictionaries;
        var existing = merged.FirstOrDefault(d => d.Source is not null
            && (d.Source.OriginalString == ColorsDarkSource || d.Source.OriginalString == ColorsLightSource));
        var dictionary = new ResourceDictionary { Source = new Uri(uri) };

        if (existing is null)
        {
            // Colors must come before control styles so style setters resolve.
            merged.Insert(0, dictionary);
        }
        else
        {
            var index = merged.IndexOf(existing);
            merged[index] = dictionary;
        }
    }

    public static bool IsSystemThemeDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppUseLightTheme");
            return value is int i && i == 0;
        }
        catch (System.Security.SecurityException)
        {
            return true;
        }
    }

    private static Color Lighten(Color color, double amount) => Color.FromArgb(
        color.A,
        (byte)Math.Clamp(color.R + 255 * amount, 0, 255),
        (byte)Math.Clamp(color.G + 255 * amount, 0, 255),
        (byte)Math.Clamp(color.B + 255 * amount, 0, 255));

    private static Color Darken(Color color, double amount) => Color.FromArgb(
        color.A,
        (byte)Math.Clamp(color.R - 255 * amount, 0, 255),
        (byte)Math.Clamp(color.G - 255 * amount, 0, 255),
        (byte)Math.Clamp(color.B - 255 * amount, 0, 255));

    private static Color ContrastText(Color background) =>
        (background.R * 0.299 + background.G * 0.587 + background.B * 0.114) > 150
            ? Colors.Black
            : Colors.White;
}
