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

    /// <summary>
    /// Draws on the CPU. With GPU drawing, WPF sets up Direct3D on every graphics driver (both GPUs on a hybrid laptop,
    /// with their shader compilers): about 150 MB of private memory for one small panel. Measured on the owner's
    /// laptop with the flyout shown: about 175 MB private with GPU drawing, about 80 MB with this, similar CPU.
    /// </summary>
    public static void ConfigureRendering() =>
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ConfigureRendering();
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
