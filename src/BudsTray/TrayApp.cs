using System.Windows;
using BudsTray.Core;
using BudsTray.Core.Features;
using BudsTray.Core.Transport;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace BudsTray;

/// <summary>The tray icon, its menu, and the wiring to the controller. Everything here runs on the WPF UI thread.</summary>
public sealed class TrayApp : Views.IFlyoutHost
{
    private readonly Application _app;
    private readonly BudsController _controller;
    private readonly CancellationTokenSource _stop = new();
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _gameMode;
    private readonly Forms.ToolStripMenuItem _noise;
    private readonly Forms.ToolStripMenuItem _noiseOff, _noiseTransparency, _noiseAnc;
    private readonly Forms.ToolStripMenuItem _startup;
    private readonly Task _run;
    private System.Drawing.Icon? _currentIcon;
    private int _refreshQueued;
    private Views.FlyoutWindow? _flyout;
    private ViewModels.FlyoutViewModel? _vm;

    public TrayApp(Application app)
    {
        _app = app;
        var settings = AppSettings.Load();
        ulong? fixedAddress = null;
        if (settings.DeviceAddress is { } text)
        {
            try { fixedAddress = BluetoothEndPoint.ParseAddress(text); } catch (FormatException) { }
        }
        _controller = BudsController.CreateDefault(fixedAddress);

        _gameMode = new("Game mode", null, async (_, _) => await RunCommand(c => c.SetLowLatencyAsync(!(c.State.LowLatency ?? false))));
        _noiseOff = new("Off", null, async (_, _) => await RunCommand(c => c.SetNoiseModeAsync(SettingIds.NoiseOff)));
        _noiseTransparency = new("Transparency", null, async (_, _) => await RunCommand(c => c.SetNoiseModeAsync(SettingIds.NoiseTransparency)));
        _noiseAnc = new("Noise cancelling", null, async (_, _) => await RunCommand(c => c.SetNoiseModeAsync(SettingIds.NoiseAnc)));
        _noise = new("Noise control", null, _noiseOff, _noiseTransparency, _noiseAnc);
        _startup = new("Start with Windows", null, (_, _) => ToggleStartup());

        var menu = new Forms.ContextMenuStrip();
        menu.Items.AddRange([
            _gameMode,
            _noise,
            new Forms.ToolStripSeparator(),
            new Forms.ToolStripMenuItem("Open BudsTray", null, (_, _) => OpenFlyout()),
            _startup,
            new Forms.ToolStripMenuItem("Reconnect", null, async (_, _) => await _controller.ReconnectAsync()),
            new Forms.ToolStripSeparator(),
            new Forms.ToolStripMenuItem("Exit", null, (_, _) => Exit()),
        ]);
        menu.Opening += (_, _) => Refresh();

        _icon = new Forms.NotifyIcon { ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) OpenFlyout(); };

        _controller.Changed += QueueRefresh;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Refresh();
        _run = Task.Run(() => _controller.RunAsync(_stop.Token));
    }

    public BudsController Controller => _controller;

    public void OpenFlyout()
    {
        if (_flyout is null)
        {
            _vm = new ViewModels.FlyoutViewModel(_controller, a => _app.Dispatcher.BeginInvoke(a));
            _vm.Attach();
            _flyout = new Views.FlyoutWindow(_vm, this);
        }
        if (_flyout.IsVisible) { _flyout.HideNow(); return; }
        // Clicking the tray icon deactivates (and hides) an open flyout first; don't reopen it on the same click.
        if (Environment.TickCount64 - _flyout.HiddenAt < 300) return;
        _flyout.ShowNearTray();
    }

    public bool StartupEnabled => StartupRegistration.IsEnabled();

    private async Task RunCommand(Func<BudsController, Task<CommandResult>> command)
    {
        var result = await command(_controller);
        if (TrayText.CommandError(result) is { } error)
            _icon.ShowBalloonTip(3000, "BudsTray", error, Forms.ToolTipIcon.Warning);
        Refresh();
    }

    private void QueueRefresh()
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 1) return;
        _app.Dispatcher.BeginInvoke(() =>
        {
            Volatile.Write(ref _refreshQueued, 0);
            Refresh();
        });
    }

    public void Refresh()
    {
        var status = _controller.Status;
        var state = _controller.State;
        var connected = status == ConnectionStatus.Connected;

        _icon.Text = TrayText.Tooltip(status, state.Battery);
        var icon = TrayIconRenderer.Render(TrayGlyph.From(status, state.Battery), Theme.TaskbarDark,
            Forms.SystemInformation.SmallIconSize.Width);
        _icon.Icon = icon;
        _currentIcon?.Dispose();
        _currentIcon = icon;

        _gameMode.Visible = connected && state.LowLatency is not null;
        _gameMode.Checked = state.LowLatency == true;
        _noise.Visible = connected && state.Noise is not null;
        _noiseOff.Checked = state.Noise?.Mode == SettingIds.NoiseOff;
        _noiseTransparency.Checked = state.Noise?.Mode == SettingIds.NoiseTransparency;
        _noiseAnc.Checked = state.Noise?.Mode == SettingIds.NoiseAnc;
        _startup.Checked = StartupRegistration.IsEnabled();
    }

    public void ToggleStartup()
    {
        StartupRegistration.Set(!StartupRegistration.IsEnabled());
        Refresh();
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) _ = _controller.ReconnectAsync();
    }

    public void Exit()
    {
        _stop.Cancel();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _controller.Changed -= QueueRefresh;
        try
        {
            Task.WhenAll(_run, _controller.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException)
        {
            // Shutting down anyway.
        }
        _vm?.Detach();
        _flyout?.Close();
        _icon.Visible = false;
        _icon.Dispose();
        _currentIcon?.Dispose();
        _app.Shutdown();
    }
}
