using System.Windows;
using System.Windows.Media;

namespace BudsTray.Themes;

/// <summary>Swaps the Dark/Light token dictionary and the built-in Fluent theme to match Windows.</summary>
public static class ThemeManager
{
    private const string Marker = "BgFlyout";
    private static (Application App, bool Dark, Color? Accent)? _applied;

    public static void Apply(Application app, bool dark)
    {
        var accent = SystemAccent(dark);
        app.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
        var tokens = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/BudsTray;component/Themes/{(dark ? "Dark" : "Light")}.xaml"),
        };
        if (accent is { } a) tokens["Accent"] = Frozen(a);

        var merged = app.Resources.MergedDictionaries;
        foreach (var old in merged.Where(d => d.Contains(Marker)).ToList()) merged.Remove(old);
        merged.Add(tokens);
        _applied = (app, dark, accent);
    }

    /// <summary>
    /// Applies the theme only if light/dark or the accent colour differs from what is applied. Windows raises its
    /// preference-changed event for many unrelated settings; rebuilding the tokens each time re-resolves every brush.
    /// </summary>
    public static bool ApplyIfChanged(Application app, bool dark)
    {
        if (_applied is { } now && now.App == app && now.Dark == dark && now.Accent == SystemAccent(dark)) return false;
        Apply(app, dark);
        return true;
    }

    /// <summary>The Windows accent in the shade Windows 11 uses on this background, if the system reports one.</summary>
    private static Color? SystemAccent(bool dark)
    {
        try
        {
            var color = dark ? SystemColors.AccentColorLight2 : SystemColors.AccentColorDark1;
            return color.A == 0 ? null : color;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
