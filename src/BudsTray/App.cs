using System.Windows;
using BudsTray.Themes;
using Microsoft.Win32;

namespace BudsTray;

/// <summary>The WPF application: theme tokens, and the tray icon that owns everything else.</summary>
public sealed class App : Application
{
    private TrayApp? _tray;

    /// <summary>Open the flyout right after start (`BudsTray.exe --show`).</summary>
    public bool ShowAtStart { get; init; }

    public App()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeManager.Apply(this, Theme.AppsDark);
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        _tray = new TrayApp(this);
        if (ShowAtStart) Dispatcher.BeginInvoke(_tray.OpenFlyout, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        base.OnExit(e);
    }

    private void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() =>
        {
            ThemeManager.ApplyIfChanged(this, Theme.AppsDark);
            _tray?.Refresh(); // the tray icon follows the taskbar theme, which can change on its own
        });
}
