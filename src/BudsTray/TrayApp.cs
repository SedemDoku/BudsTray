using BudsTray.Core;
using BudsTray.Core.Features;
using BudsTray.Core.Transport;
using Microsoft.Win32;

namespace BudsTray;

/// <summary>The tray icon, its menu, and the wiring to the controller. Everything here runs on the UI thread.</summary>
public sealed class TrayApp : ApplicationContext
{
    private readonly BudsController _controller;
    private readonly CancellationTokenSource _stop = new();
    private readonly SynchronizationContext _ui;
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _gameMode;
    private readonly ToolStripMenuItem _noise;
    private readonly ToolStripMenuItem _noiseOff, _noiseTransparency, _noiseAnc;
    private readonly ToolStripMenuItem _startup;
    private readonly Task _run;
    private Icon? _currentIcon;
    private PanelForm? _panel;
    private bool _refreshQueued;

    public TrayApp()
    {
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        var settings = AppSettings.Load();
        ulong? fixedAddress = null;
        if (settings.DeviceAddress is { } text)
        {
            try { fixedAddress = BluetoothEndPoint.ParseAddress(text); } catch (FormatException) { }
        }
        _controller = BudsController.CreateDefault(fixedAddress);

        _gameMode = new ToolStripMenuItem("Game Mode", null, async (_, _) => await RunCommand(c => c.SetLowLatencyAsync(!(c.State.LowLatency ?? false))));
        _noiseOff = new ToolStripMenuItem("Off", null, async (_, _) => await RunCommand(c => c.SetNoiseModeAsync(SettingIds.NoiseOff)));
        _noiseTransparency = new ToolStripMenuItem("Transparency", null, async (_, _) => await RunCommand(c => c.SetNoiseModeAsync(SettingIds.NoiseTransparency)));
        _noiseAnc = new ToolStripMenuItem("ANC", null, async (_, _) => await RunCommand(c => c.SetNoiseModeAsync(SettingIds.NoiseAnc)));
        _noise = new ToolStripMenuItem("Noise", null, _noiseOff, _noiseTransparency, _noiseAnc);
        _startup = new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleStartup());

        var menu = new ContextMenuStrip();
        menu.Items.AddRange([
            _gameMode,
            _noise,
            new ToolStripSeparator(),
            new ToolStripMenuItem("Open panel", null, (_, _) => OpenPanel()),
            _startup,
            new ToolStripMenuItem("Reconnect", null, async (_, _) => await _controller.ReconnectAsync()),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Exit", null, (_, _) => Exit()),
        ]);
        menu.Opening += (_, _) => Refresh();

        _icon = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenPanel(); };

        _controller.Changed += QueueRefresh;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Refresh();
        _run = Task.Run(() => _controller.RunAsync(_stop.Token));
    }

    private void OpenPanel()
    {
        _panel ??= new PanelForm(_controller);
        if (_panel.Visible) { _panel.Hide(); return; }
        // Clicking the tray icon deactivates (and hides) an open panel first; don't reopen it on the same click.
        if (Environment.TickCount64 - _panel.HiddenAt < 300) return;
        _panel.ShowNearTray();
    }

    private async Task RunCommand(Func<BudsController, Task<CommandResult>> command)
    {
        var result = await command(_controller);
        if (TrayText.CommandError(result) is { } error)
            _icon.ShowBalloonTip(3000, "BudsTray", error, ToolTipIcon.Warning);
        Refresh();
    }

    private void QueueRefresh()
    {
        lock (this)
        {
            if (_refreshQueued) return;
            _refreshQueued = true;
        }
        _ui.Post(_ =>
        {
            lock (this) _refreshQueued = false;
            Refresh();
        }, null);
    }

    private void Refresh()
    {
        var status = _controller.Status;
        var state = _controller.State;
        var connected = status == ConnectionStatus.Connected;

        _icon.Text = TrayText.Tooltip(status, state.Battery);
        var icon = TrayIconRenderer.Render(TrayText.IconNumber(state.Battery), connected, Theme.TaskbarDark,
            SystemInformation.SmallIconSize.Width);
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
        if (_panel is { Visible: true }) _panel.Bind();
    }

    private void ToggleStartup()
    {
        StartupRegistration.Set(!StartupRegistration.IsEnabled());
        Refresh();
    }

    private void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) => QueueRefresh();

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) _ = _controller.ReconnectAsync();
    }

    private void Exit()
    {
        _stop.Cancel();
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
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
        _icon.Visible = false;
        _icon.Dispose();
        _currentIcon?.Dispose();
        _panel?.Dispose();
        ExitThread();
    }
}
