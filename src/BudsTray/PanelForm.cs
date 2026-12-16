using BudsTray.Core;
using BudsTray.Core.Features;

namespace BudsTray;

/// <summary>
/// The small borderless panel above the tray. Rows appear only for settings the buds answered.
/// Layout is rebuilt only when the set of rows changes; otherwise controls are re-bound in place,
/// so an open dropdown isn't closed by a battery notice.
/// </summary>
public sealed class PanelForm : Form
{
    private readonly BudsController _controller;
    private readonly TableLayoutPanel _root;
    private readonly Label _header = new() { AutoSize = true, Font = new Font("Segoe UI Semibold", 10.5f) };
    private readonly Label _battery = new() { AutoSize = true, Margin = new Padding(3, 0, 3, 8) };
    private readonly Label _status = new() { AutoSize = true, ForeColor = Color.IndianRed, Margin = new Padding(3, 8, 3, 0) };
    private readonly List<Action<BudsState>> _binders = new();
    private string _shape = "";
    private bool _binding;
    private bool _touchExpanded;
    private int _busy;
    private Color _fore, _back, _field;

    public PanelForm(BudsController controller)
    {
        _controller = controller;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9f);
        Padding = new Padding(14, 12, 14, 12);
        MinimumSize = new Size(300, 0);

        _root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
        Controls.Add(_root);
        Deactivate += (_, _) => { HiddenAt = Environment.TickCount64; Hide(); };
    }

    /// <summary>When the panel last hid itself; lets the tray ignore the click that caused it.</summary>
    public long HiddenAt { get; private set; }

    public void ShowNearTray()
    {
        Bind();
        var cursor = Cursor.Position;
        var area = Screen.FromPoint(cursor).WorkingArea;
        PerformLayout();
        var x = Math.Clamp(cursor.X - Width / 2, area.Left + 8, area.Right - Width - 8);
        var y = cursor.Y < area.Top + area.Height / 2 ? area.Top + 8 : area.Bottom - Height - 8;
        Location = new Point(x, y);
        Show();
        Activate();
    }

    /// <summary>Re-reads controller state into the panel. Call on the UI thread.</summary>
    public void Bind()
    {
        if (_busy > 0) return; // a command is running; it re-binds when done
        var state = _controller.State;
        var status = _controller.Status;
        ApplyTheme();

        var shape = Shape(status, state);
        if (shape != _shape)
        {
            _shape = shape;
            Rebuild(status, state);
        }

        _binding = true;
        try
        {
            _header.Text = state.Info?.Name ?? "BudsTray";
            _battery.Text = TrayText.Tooltip(status, state.Battery);
            if (status == ConnectionStatus.Connected) foreach (var bind in _binders) bind(state);
        }
        finally
        {
            _binding = false;
        }
    }

    private string Shape(ConnectionStatus status, BudsState state) =>
        status != ConnectionStatus.Connected
            ? "off"
            : string.Join(",", PanelRows.For(state)) + $"|n{state.Noise?.Mode}|a{state.AdaptiveAnc is not null}|t{_touchExpanded}|g" +
              string.Join(",", state.Gestures?.Map.Keys.Order() ?? Enumerable.Empty<byte>()) + $"|e{state.EqPreset == SettingIds.CustomEq}";

    private void Rebuild(ConnectionStatus status, BudsState state)
    {
        SuspendLayout();
        _root.Controls.Clear();
        _binders.Clear();
        _root.Controls.Add(_header);
        _root.Controls.Add(_battery);

        if (status == ConnectionStatus.Connected)
        {
            foreach (var row in PanelRows.For(state))
            {
                switch (row)
                {
                    case PanelRow.Noise: AddNoise(state); break;
                    case PanelRow.GameMode: AddCheck("Game Mode (low latency)", s => s.LowLatency == true, (c, on) => c.SetLowLatencyAsync(on)); break;
                    case PanelRow.Eq: AddEq(state); break;
                    case PanelRow.Spatial: AddSpatial(); break;
                    case PanelRow.Scene: AddScene(); break;
                    case PanelRow.DualConnection: AddCheck("Connect to two devices", s => s.DualConnection == true, (c, on) => c.SetDualConnectionAsync(on)); break;
                    case PanelRow.EarDetection: AddEarDetection(); break;
                    case PanelRow.Touch: AddTouch(state); break;
                }
            }
        }

        _root.Controls.Add(_status);
        Style(this);
        ResumeLayout(true);
    }

    private void AddNoise(BudsState state)
    {
        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 4, 0, 0), WrapContents = false };
        var modes = new (byte Mode, string Name)[] { (SettingIds.NoiseOff, "Off"), (SettingIds.NoiseTransparency, "Transparency"), (SettingIds.NoiseAnc, "Noise cancelling") };
        foreach (var (mode, name) in modes)
        {
            var button = new RadioButton { Text = name, Appearance = Appearance.Button, AutoSize = true, FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 0, 4, 0) };
            button.CheckedChanged += (_, _) => { if (!_binding && button.Checked) Run(buttons, c => c.SetNoiseModeAsync(mode)); };
            buttons.Controls.Add(button);
            _binders.Add(s => button.Checked = s.Noise?.Mode == mode);
        }
        AddLabel("Noise control");
        _root.Controls.Add(buttons);

        var mode0 = state.Noise!.Mode;
        var choices = PanelRows.LevelChoices(mode0);
        if (choices.Count > 0)
        {
            var label = new Label { AutoSize = true, Margin = new Padding(3, 6, 3, 0) };
            var bar = new TrackBar { Minimum = 0, Maximum = choices.Count - 1, TickStyle = TickStyle.None, Width = 270, AutoSize = false, Height = 30 };
            void Commit()
            {
                if (_binding || _controller.State.Noise is not { } now || now.Level == choices[bar.Value].Value) return;
                Run(bar, c => c.SetNoiseLevelAsync(mode0, choices[bar.Value].Value));
            }
            bar.ValueChanged += (_, _) => label.Text = $"Level: {choices[bar.Value].Name}";
            bar.MouseUp += (_, _) => Commit();
            bar.KeyUp += (_, _) => Commit();
            _binders.Add(s =>
            {
                var index = choices.ToList().FindIndex(c => c.Value == s.Noise?.Level);
                if (index >= 0) bar.Value = index;
                label.Text = index >= 0 ? $"Level: {choices[index].Name}" : $"Level: {s.Noise?.Level} (unknown)";
            });
            _root.Controls.Add(label);
            _root.Controls.Add(bar);
        }

        if (mode0 == SettingIds.NoiseAnc && state.AdaptiveAnc is not null)
            AddCheck("Adaptive noise cancelling", s => s.AdaptiveAnc == true, (c, on) => c.SetAdaptiveAncAsync(on));
    }

    private void AddEq(BudsState state)
    {
        AddLabel("Sound (EQ)");
        var box = AddCombo(PanelRows.EqChoices(state.EqPreset!.Value), s => s.EqPreset, (c, v) => c.SetEqPresetAsync(v));
        box.Margin = new Padding(3, 2, 3, 4);
    }

    private void AddSpatial()
    {
        var spatial = new CheckBox { Text = "Spatial audio", AutoSize = true, Margin = new Padding(3, 8, 3, 0) };
        var tracking = new CheckBox { Text = "Head tracking", AutoSize = true, Margin = new Padding(23, 2, 3, 0) };
        spatial.CheckedChanged += (_, _) =>
        {
            if (!_binding && _controller.State.Spatial is { } s) Run(spatial, c => c.SetSpatialAsync(s with { Enabled = spatial.Checked }));
        };
        tracking.CheckedChanged += (_, _) =>
        {
            if (!_binding && _controller.State.Spatial is { } s) Run(tracking, c => c.SetSpatialAsync(s with { HeadTracking = tracking.Checked }));
        };
        _binders.Add(s =>
        {
            spatial.Checked = s.Spatial?.Enabled == true;
            tracking.Checked = s.Spatial?.HeadTracking == true;
            tracking.Enabled = spatial.Checked;
        });
        _root.Controls.Add(spatial);
        _root.Controls.Add(tracking);
    }

    private void AddScene()
    {
        AddLabel("Sound scene");
        var choices = new List<Choice> { new(0, "Off") };
        choices.AddRange(PanelRows.SceneChoices());
        AddCombo(choices, s => s.Scene is { Enabled: true } sc ? sc.Scene : (byte)0,
            (c, v) => c.SetSceneAsync(v == 0 ? new SceneState(false, c.State.Scene?.Scene ?? 1) : new SceneState(true, v)));
    }

    private void AddEarDetection()
    {
        AddLabel("Ear detection");
        var value = new Label { AutoSize = true, Margin = new Padding(3, 2, 3, 4) };
        _binders.Add(s => value.Text = PanelRows.EarDetectionLabel(s.EarDetectionRaw ?? []));
        _root.Controls.Add(value);
    }

    private void AddTouch(BudsState state)
    {
        var more = new LinkLabel { Text = _touchExpanded ? "Less ▾" : "More ▸", AutoSize = true, Margin = new Padding(3, 10, 3, 0) };
        more.LinkClicked += (_, _) => { _touchExpanded = !_touchExpanded; _shape = ""; Bind(); };
        _root.Controls.Add(more);
        if (!_touchExpanded) return;

        AddLabel("Touch controls (unconfirmed)");
        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Margin = new Padding(0, 2, 0, 0) };
        grid.Controls.Add(new Label { Text = "", AutoSize = true });
        grid.Controls.Add(new Label { Text = "Left", AutoSize = true });
        grid.Controls.Add(new Label { Text = "Right", AutoSize = true });
        foreach (var (gesture, name) in SettingIds.Gestures)
        {
            if (!state.Gestures!.Map.TryGetValue(gesture, out var current)) continue;
            grid.Controls.Add(new Label { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 8, 0) });
            grid.Controls.Add(GestureBox(gesture, Side.Left, current.Left));
            grid.Controls.Add(GestureBox(gesture, Side.Right, current.Right));
        }
        _root.Controls.Add(grid);
    }

    private ComboBox GestureBox(byte gesture, Side side, byte current)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120, FlatStyle = FlatStyle.Flat };
        box.Items.AddRange(PanelRows.ActionChoices(gesture, current).ToArray<object>());
        box.SelectedIndexChanged += (_, _) =>
        {
            if (!_binding && box.SelectedItem is Choice choice) Run(box, c => c.SetGestureAsync(gesture, side, choice.Value));
        };
        _binders.Add(s =>
        {
            if (s.Gestures?.Map.TryGetValue(gesture, out var v) != true) return;
            Select(box, side == Side.Left ? v.Left : v.Right);
        });
        return box;
    }

    private void AddCheck(string text, Func<BudsState, bool> get, Func<BudsController, bool, Task<CommandResult>> set)
    {
        var box = new CheckBox { Text = text, AutoSize = true, Margin = new Padding(3, 8, 3, 0) };
        box.CheckedChanged += (_, _) => { if (!_binding) Run(box, c => set(c, box.Checked)); };
        _binders.Add(s => box.Checked = get(s));
        _root.Controls.Add(box);
    }

    private ComboBox AddCombo(IReadOnlyList<Choice> choices, Func<BudsState, byte?> get, Func<BudsController, byte, Task<CommandResult>> set)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, FlatStyle = FlatStyle.Flat };
        box.Items.AddRange(choices.ToArray<object>());
        box.SelectedIndexChanged += (_, _) =>
        {
            if (!_binding && box.SelectedItem is Choice choice) Run(box, c => set(c, choice.Value));
        };
        _binders.Add(s => { if (get(s) is { } v) Select(box, v); });
        _root.Controls.Add(box);
        return box;
    }

    private void AddLabel(string text) =>
        _root.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(3, 10, 3, 0), Font = new Font(Font, FontStyle.Bold) });

    private static void Select(ComboBox box, byte value)
    {
        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is Choice c && c.Value == value) { box.SelectedIndex = i; return; }
        }
    }

    /// <summary>Runs one user command: the control is disabled meanwhile, and the panel re-binds to the read-back state after.</summary>
    private async void Run(Control control, Func<BudsController, Task<CommandResult>> command)
    {
        _busy++;
        control.Enabled = false;
        _status.Text = "";
        CommandResult result;
        try
        {
            result = await command(_controller);
        }
        catch (Exception)
        {
            result = CommandResult.Failed;
        }
        finally
        {
            _busy--;
            if (!control.IsDisposed) control.Enabled = true;
        }
        _status.Text = TrayText.CommandError(result) ?? "";
        if (!IsDisposed) Bind();
    }

    private void ApplyTheme()
    {
        var dark = Theme.AppsDark;
        _fore = dark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(25, 25, 25);
        _back = dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(249, 249, 249);
        _field = dark ? Color.FromArgb(45, 45, 45) : Color.White;
        if (BackColor != _back) Style(this);
    }

    private void Style(Control control)
    {
        control.BackColor = control is ComboBox or TrackBar ? _field : _back;
        if (control != _status) control.ForeColor = _fore;
        if (control is LinkLabel link) link.LinkColor = link.ActiveLinkColor = Color.FromArgb(76, 160, 255);
        if (control is RadioButton { Appearance: Appearance.Button } button)
        {
            button.FlatAppearance.CheckedBackColor = Color.FromArgb(0, 120, 212);
            button.FlatAppearance.BorderColor = Color.FromArgb(110, 110, 110);
        }
        foreach (Control child in control.Controls) Style(child);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            const int CS_DROPSHADOW = 0x00020000;
            var p = base.CreateParams;
            p.ClassStyle |= CS_DROPSHADOW;
            return p;
        }
    }
}
