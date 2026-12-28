using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace RPClient.App;

/// <summary>Colores propios de la aplicación, en claro, oscuro y contraste alto.</summary>
public static class Palette
{
    private static readonly (string Key, string Light, string Dark, Func<Color> HighContrast)[] Colors =
    [
        ("Stage", "#F3F3F3", "#1C1C1C", () => SystemColors.WindowColor),
        ("Panel", "#FFFFFF", "#272727", () => SystemColors.WindowColor),
        ("Text", "#1B1B1B", "#F5F5F5", () => SystemColors.WindowTextColor),
        ("Muted", "#5D5D5D", "#B8B8B8", () => SystemColors.WindowTextColor),
        ("Line", "#E2E2E2", "#3B3B3B", () => SystemColors.WindowTextColor),
        ("Edge", "#8A8A8A", "#9A9A9A", () => SystemColors.WindowTextColor),
        ("Hover", "#EDEDED", "#353535", () => SystemColors.WindowColor),
        ("Accent", "#005FB8", "#60CDFF", () => SystemColors.HighlightColor),
        ("AccentHover", "#1A6FBF", "#5ABDEA", () => SystemColors.HighlightColor),
        ("OnAccent", "#FFFFFF", "#00243A", () => SystemColors.HighlightTextColor),
        ("Bad", "#B3261E", "#FF99A4", () => SystemColors.WindowTextColor),
        ("Good", "#0F7B0F", "#6CCB5F", () => SystemColors.WindowTextColor),
        ("Card", "#FFFFFF", "#232428", () => SystemColors.WindowColor),
        ("CardLine", "#D8D8DD", "#3A3C43", () => SystemColors.WindowTextColor),
        ("CardText", "#1F2024", "#F2F3F5", () => SystemColors.WindowTextColor),
        ("CardMuted", "#55565E", "#B9BDC5", () => SystemColors.WindowTextColor),
        ("CardButton", "#E6E7EA", "#3D3F47", () => SystemColors.WindowColor),
    ];

    /// <summary>Preferencia de Windows para las aplicaciones.</summary>
    public static bool IsSystemDark
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is 0;
        }
    }

    public static void Apply(ResourceDictionary resources, bool dark)
    {
        foreach (var (key, light, darkColor, highContrast) in Colors)
        {
            var themed = dark ? darkColor : light;
            var color = SystemParameters.HighContrast ? highContrast() : (Color)ColorConverter.ConvertFromString(themed);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
        }
    }
}
