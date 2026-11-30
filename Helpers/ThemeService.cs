using System.Windows;
using System.Windows.Media;

namespace MultiAI.Helpers;

/// <summary>
/// Applies the selected theme palette and global font settings to the
/// application's resource dictionary. XAML looks these brushes up with
/// {DynamicResource ...}, code-created UI uses <see cref="Brush"/>.
/// </summary>
public static class ThemeService
{
    public static readonly string[] ThemeNames = { "Dark", "Light", "Midnight" };

    private static readonly Dictionary<string, string> Dark = new()
    {
        ["WindowBackground"] = "#1e1e1e",
        ["WindowBorder"] = "#444444",
        ["ToolbarBackground"] = "#2d2d2d",
        ["ToolbarBorder"] = "#444444",
        ["GridBackground"] = "#1a1a1a",
        ["PanelBackground"] = "#2d2d2d",
        ["PanelBorder"] = "#444444",
        ["ControlBackground"] = "#3d3d3d",
        ["ControlBorder"] = "#555555",
        ["ControlForeground"] = "#cccccc",
        ["MutedForeground"] = "#888888",
        ["FaintForeground"] = "#666666",
        ["HeaderForeground"] = "#dddddd",
        ["AccentForeground"] = "#4ec9b0",
        ["AccentBackground"] = "#2d6d5d",
        ["AccentContrast"] = "#1e1e1e",
        ["SelectedBackground"] = "#2d5d8d",
        ["MenuBackground"] = "#2d2d2d",
        ["MenuBorder"] = "#555555",
        ["MenuHighlight"] = "#2d5d8d",
        ["TabSelectedBackground"] = "#2d5d8d",
        ["TabIdleBackground"] = "#2d2d2d",
        ["WindowButtonHover"] = "#505050",
        ["CloseButtonHover"] = "#c42b1c",
        ["SuccessBackground"] = "#2d6d2d",
        ["SuccessBorder"] = "#3a8a3a",
        ["SuccessForeground"] = "#7ad47a",
        ["DangerBackground"] = "#8d2d2d",
        ["DangerBorder"] = "#aa3a3a",
        ["StarForeground"] = "#e5c07b",
    };

    private static readonly Dictionary<string, string> Light = new()
    {
        ["WindowBackground"] = "#f5f5f5",
        ["WindowBorder"] = "#b0b0b0",
        ["ToolbarBackground"] = "#eaeaea",
        ["ToolbarBorder"] = "#c8c8c8",
        ["GridBackground"] = "#dcdcdc",
        ["PanelBackground"] = "#e8e8e8",
        ["PanelBorder"] = "#c8c8c8",
        ["ControlBackground"] = "#ffffff",
        ["ControlBorder"] = "#a8a8a8",
        ["ControlForeground"] = "#2f2f2f",
        ["MutedForeground"] = "#5f5f5f",
        ["FaintForeground"] = "#8a8a8a",
        ["HeaderForeground"] = "#1f1f1f",
        ["AccentForeground"] = "#00756a",
        ["AccentBackground"] = "#167a63",
        ["AccentContrast"] = "#ffffff",
        ["SelectedBackground"] = "#cfe2f3",
        ["MenuBackground"] = "#ffffff",
        ["MenuBorder"] = "#b8b8b8",
        ["MenuHighlight"] = "#d6e6f5",
        ["TabSelectedBackground"] = "#cfe2f3",
        ["TabIdleBackground"] = "#ededed",
        ["WindowButtonHover"] = "#d6d6d6",
        ["CloseButtonHover"] = "#c42b1c",
        ["SuccessBackground"] = "#2d6d2d",
        ["SuccessBorder"] = "#3a8a3a",
        ["SuccessForeground"] = "#1e7a3a",
        ["DangerBackground"] = "#b03a3a",
        ["DangerBorder"] = "#c45050",
        ["StarForeground"] = "#b7791f",
    };

    private static readonly Dictionary<string, string> Midnight = new()
    {
        ["WindowBackground"] = "#12161f",
        ["WindowBorder"] = "#2c3a4f",
        ["ToolbarBackground"] = "#1a2230",
        ["ToolbarBorder"] = "#2c3a4f",
        ["GridBackground"] = "#0d1118",
        ["PanelBackground"] = "#1a2230",
        ["PanelBorder"] = "#2c3a4f",
        ["ControlBackground"] = "#263042",
        ["ControlBorder"] = "#3a4a63",
        ["ControlForeground"] = "#c9d6e8",
        ["MutedForeground"] = "#8497ad",
        ["FaintForeground"] = "#64768c",
        ["HeaderForeground"] = "#e6eef8",
        ["AccentForeground"] = "#5ad1c0",
        ["AccentBackground"] = "#1f5f57",
        ["AccentContrast"] = "#0d1118",
        ["SelectedBackground"] = "#2a4a6b",
        ["MenuBackground"] = "#1c2635",
        ["MenuBorder"] = "#3a4a63",
        ["MenuHighlight"] = "#2a4a6b",
        ["TabSelectedBackground"] = "#2a4a6b",
        ["TabIdleBackground"] = "#1c2635",
        ["WindowButtonHover"] = "#2c3a4f",
        ["CloseButtonHover"] = "#c42b1c",
        ["SuccessBackground"] = "#25602f",
        ["SuccessBorder"] = "#2f7a3c",
        ["SuccessForeground"] = "#7ad47a",
        ["DangerBackground"] = "#7a2b2b",
        ["DangerBorder"] = "#a03838",
        ["StarForeground"] = "#e5c07b",
    };

    private static Dictionary<string, string> PaletteFor(string theme) => theme switch
    {
        "Light" => Light,
        "Midnight" => Midnight,
        _ => Dark
    };

    /// <summary>Pushes the palette and font resources into the application.</summary>
    public static void Apply(AppSettingsData settings)
    {
        var app = System.Windows.Application.Current;
        if (app == null) return;

        var resources = app.Resources;
        foreach (var (key, hex) in PaletteFor(settings.Theme))
            resources[key] = new SolidColorBrush(ParseHex(hex));

        var family = SafeFontFamily(settings.UiFontFamily);
        double size = settings.UiFontSize;
        resources["AppFontFamily"] = family;
        resources["AppBodyFontSize"] = size;
        resources["AppSmallFontSize"] = Math.Max(9, size - 1);
        resources["AppHeaderFontSize"] = size;
        resources["AppTitleFontSize"] = size + 3;
    }

    private static FontFamily SafeFontFamily(string name)
    {
        try { return new FontFamily(string.IsNullOrWhiteSpace(name) ? "Segoe UI" : name); }
        catch { return new FontFamily("Segoe UI"); }
    }

    private static Color ParseHex(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex)!; }
        catch { return Colors.Magenta; }
    }

    /// <summary>Looks up a themed brush; falls back to magenta so gaps are obvious.</summary>
    public static Brush Brush(string key)
    {
        if (System.Windows.Application.Current?.TryFindResource(key) is Brush brush)
            return brush;
        return Brushes.Magenta;
    }
}
