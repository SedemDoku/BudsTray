using System.Windows;
using BudsTray.Themes;
using Microsoft.Win32;

namespace BudsTray;

/// <summary>The WPF application: theme tokens, and the tray icon that owns everything else.</summary>
public sealed class App : Application
{
    private TrayApp? _tray;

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
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        base.OnExit(e);
    }

    private void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() =>
        {
            ThemeManager.Apply(this, Theme.AppsDark);
            _tray?.Refresh();
        });
}
