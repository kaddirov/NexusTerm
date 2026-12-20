using System;
using System.Linq;
using System.Windows;

namespace NexusTerm.Presentation.Services;

/// <summary>
/// Service responsibe for managing and applying application-wide WPF themes dynamically.
/// </summary>
public static class ThemeManager
{
    private const string ThemeDictionaryPrefix = "pack://application:,,,/NexusTerm;component/Themes/";

    /// <summary>
    /// Applies the specified theme to the application's global resource dictionaries.
    /// Because the application views now use '{DynamicResource ...}', simply swapping
    /// the dictionary automatically and instantly updates all open windows.
    /// </summary>
    public static void ApplyTheme(string themeName)
    {
        string dictionaryName = themeName switch
        {
            "Oceanic Deep" => "OceanicDeepTheme.xaml",
            "Modern Clean Light" => "ModernCleanLightTheme.xaml",
            "Solarized" => "SolarizedTheme.xaml",
            "Nord" => "NordTheme.xaml",
            "GitHub Light" => "GitHubLightTheme.xaml",
            "Mint Light" => "MintLightTheme.xaml",
            "Lavender Light" => "LavenderLightTheme.xaml",
            "Sable / Parchemin" => "SableTheme.xaml",
            "Polaire / Glacier" => "PolaireTheme.xaml",
            "Matcha / Thé Vert" => "MatchaTheme.xaml",
            "Sable Rose / Champagne" => "SableRoseTheme.xaml",
            _ => "MintLightTheme.xaml"
        };

        var uri = new Uri($"{ThemeDictionaryPrefix}{dictionaryName}", UriKind.Absolute);

        var mergedDicts = System.Windows.Application.Current.Resources.MergedDictionaries;
        var existingThemeDict = mergedDicts
            .FirstOrDefault(d => d.Source != null && d.Source.OriginalString.Contains("Theme.xaml"));

        var newThemeDict = new ResourceDictionary { Source = uri };

        if (existingThemeDict != null)
        {
            // Simple replace triggers DynamicResource updates natively in WPF
            int index = mergedDicts.IndexOf(existingThemeDict);
            mergedDicts[index] = newThemeDict;
        }
        else
        {
            mergedDicts.Insert(0, newThemeDict);
        }
    }
}
