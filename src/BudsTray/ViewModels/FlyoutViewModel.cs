using System.Collections.ObjectModel;
using BudsTray.Core;
using BudsTray.Core.Features;

namespace BudsTray.ViewModels;

public enum FlyoutPage { Main, Touch, More }

/// <summary>
/// Everything the flyout shows, read from the controller. Commands write through the controller and
/// then show the read-back state. While a command runs, refreshes from notices wait until it is done.
/// </summary>
public sealed class FlyoutViewModel : Observable
{
    public const string RefusedDetail = "The buds refused it. Your setting is unchanged.";
    public const string UnconfirmedDetail = "The buds didn't confirm it. Showing what they report.";
    public const string FailedDetail = "BudsTray couldn't reach the buds.";

    private readonly BudsController _controller;
    private readonly Action<Action> _post;
    private int _busy;
    private int _refreshQueued;
    private int? _pendingLevel;

    private string _name = "Your buds", _statusText = "", _firmware = "", _offlineTitle = "", _offlineDetail = "";
    private bool _isConnected, _isConnecting, _hasNoise, _hasLevel, _showAdaptive, _adaptiveOn, _headTracking;
    private bool _hasEq, _hasScene, _hasTouch;
    private byte? _noiseMode;
    private int _levelMax, _levelIndex;
    private string _levelText = "";
    private IReadOnlyList<Choice> _eqChoices = [];
    private Choice? _eqSelected, _sceneSelected;
    private string? _toastTitle, _toastDetail;
    private FlyoutPage _page;
    private Side _touchSide;
    private string _gestureKey = "";

    public FlyoutViewModel(BudsController controller, Action<Action> post)
    {
        _controller = controller;
        _post = post;
        Tiles =
        [
            new TileViewModel(TileKind.GameMode, "Game mode", "Icon.Game"),
            new TileViewModel(TileKind.Spatial, "Spatial audio", "Icon.Spatial"),
            new TileViewModel(TileKind.TwoDevices, "Two devices", "Icon.TwoDevices"),
            new TileViewModel(TileKind.EarDetection, "Ear detection", "Icon.Ear"),
        ];
        SceneChoices = [new Choice(0, "Off"), .. PanelRows.SceneChoices()];
    }

    /// <summary>Hooks the controller's change event; refreshes are posted to the UI thread.</summary>
    public void Attach() => _controller.Changed += QueueRefresh;

    public void Detach() => _controller.Changed -= QueueRefresh;

    public BatteryViewModel Left { get; } = new("Left");
    public BatteryViewModel Case { get; } = new("Case");
    public BatteryViewModel Right { get; } = new("Right");
    public IReadOnlyList<TileViewModel> Tiles { get; }
    public ObservableCollection<GestureRowViewModel> GestureRows { get; } = [];
    public IReadOnlyList<Choice> SceneChoices { get; }

    public string Name { get => _name; private set => Set(ref _name, value); }
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }
    public string Firmware { get => _firmware; private set => Set(ref _firmware, value); }
    public bool IsConnected { get => _isConnected; private set => Set(ref _isConnected, value); }
    public bool IsConnecting { get => _isConnecting; private set => Set(ref _isConnecting, value); }
    public string OfflineTitle { get => _offlineTitle; private set => Set(ref _offlineTitle, value); }
    public string OfflineDetail { get => _offlineDetail; private set => Set(ref _offlineDetail, value); }

    public bool HasNoise { get => _hasNoise; private set => Set(ref _hasNoise, value); }
    public byte? NoiseMode { get => _noiseMode; private set => Set(ref _noiseMode, value); }
    public bool HasLevel { get => _hasLevel; private set => Set(ref _hasLevel, value); }
    public int LevelMax { get => _levelMax; private set => Set(ref _levelMax, value); }
    public int LevelIndex { get => _levelIndex; private set => Set(ref _levelIndex, value); }
    public string LevelText { get => _levelText; private set => Set(ref _levelText, value); }
    public bool ShowAdaptive { get => _showAdaptive; private set => Set(ref _showAdaptive, value); }
    public bool AdaptiveOn { get => _adaptiveOn; private set => Set(ref _adaptiveOn, value); }
    public bool HeadTracking { get => _headTracking; private set => Set(ref _headTracking, value); }

    public bool HasEq { get => _hasEq; private set => Set(ref _hasEq, value); }
    public IReadOnlyList<Choice> EqChoices { get => _eqChoices; private set => Set(ref _eqChoices, value); }
    public Choice? EqSelected { get => _eqSelected; private set => Set(ref _eqSelected, value); }
    public bool HasScene { get => _hasScene; private set => Set(ref _hasScene, value); }
    public Choice? SceneSelected { get => _sceneSelected; private set => Set(ref _sceneSelected, value); }
    public bool HasTouch { get => _hasTouch; private set => Set(ref _hasTouch, value); }

    // More settings page: the features from the phone capture.
    private bool _hasMore, _hasAutoAnswer, _autoAnswerOn, _hasAdaptiveSound, _adaptiveSoundOn, _hasPersonalizedAnc, _personalizedAncOn;
    private bool _hasFitTest, _isFitTesting;
    private string _fitLeftText = "", _fitRightText = "";
    private BudSide? _ringing;
    private CancellationTokenSource? _findTimer;

    public bool HasMore { get => _hasMore; private set => Set(ref _hasMore, value); }
    public bool HasAutoAnswer { get => _hasAutoAnswer; private set => Set(ref _hasAutoAnswer, value); }
    public bool AutoAnswerOn { get => _autoAnswerOn; private set => Set(ref _autoAnswerOn, value); }
    public bool HasAdaptiveSound { get => _hasAdaptiveSound; private set => Set(ref _hasAdaptiveSound, value); }
    public bool AdaptiveSoundOn { get => _adaptiveSoundOn; private set => Set(ref _adaptiveSoundOn, value); }
    public bool HasPersonalizedAnc { get => _hasPersonalizedAnc; private set => Set(ref _hasPersonalizedAnc, value); }
    public bool PersonalizedAncOn { get => _personalizedAncOn; private set => Set(ref _personalizedAncOn, value); }
    public bool HasFitTest { get => _hasFitTest; private set => Set(ref _hasFitTest, value); }
    public bool IsFitTesting { get => _isFitTesting; private set => Set(ref _isFitTesting, value); }
    public string FitLeftText { get => _fitLeftText; private set => Set(ref _fitLeftText, value); }
    public string FitRightText { get => _fitRightText; private set => Set(ref _fitRightText, value); }

    /// <summary>Which side Find my buds is ringing, or null when quiet.</summary>
    public BudSide? Ringing
    {
        get => _ringing;
        private set { if (Set(ref _ringing, value)) Raise(nameof(IsRinging)); }
    }

    public bool IsRinging => Ringing is not null;

    /// <summary>Find my buds stops by itself after this long, so the buds are never left beeping.</summary>
    public TimeSpan FindTimeout { get; init; } = TimeSpan.FromSeconds(30);

    public static string FitText(FitStatus status) => status switch
    {
        FitStatus.Testing => "Testing…",
        FitStatus.Good => "Good seal",
        FitStatus.CheckFit => "Check the fit",
        _ => "Not tested",
    };

    public string? ToastTitle { get => _toastTitle; private set => Set(ref _toastTitle, value); }
    public string? ToastDetail { get => _toastDetail; private set => Set(ref _toastDetail, value); }

    public FlyoutPage Page
    {
        get => _page;
        set { if (Set(ref _page, value)) Refresh(); }
    }

    public Side TouchSide
    {
        get => _touchSide;
        set { if (Set(ref _touchSide, value)) Refresh(); }
    }

    private void QueueRefresh()
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 1) return;
        _post(() =>
        {
            Volatile.Write(ref _refreshQueued, 0);
            Refresh();
        });
    }

    /// <summary>Re-reads controller state. Call on the UI thread.</summary>
    public void Refresh()
    {
        if (_busy > 0) return; // the running command refreshes when it finishes
        var status = _controller.Status;
        var s = _controller.State;
        var connected = status == ConnectionStatus.Connected;

        IsConnected = connected;
        IsConnecting = status == ConnectionStatus.Connecting;
        Name = s.Info?.Name ?? "Your buds";
        StatusText = status switch
        {
            ConnectionStatus.Connected => "Connected",
            ConnectionStatus.Connecting => "Connecting…",
            ConnectionStatus.Searching => "Looking for your buds…",
            ConnectionStatus.ChannelBusy => "Another app is using your buds",
            _ => "Not connected",
        };
        (OfflineTitle, OfflineDetail) = status switch
        {
            ConnectionStatus.ChannelBusy => ("Another app is using your buds", "Close MiBudsClient or any other buds app, then try again."),
            ConnectionStatus.Connecting => ("Connecting to your buds…", "This takes a few seconds."),
            _ => ("Take your buds out of the case", "BudsTray connects on its own when they wake up.\nIf another app is using them, close it first."),
        };
        Firmware = s.Info?.Firmware is { } fw ? $"Firmware {fw}" : "";

        Left.Update(connected ? s.Battery?.Left : null);
        Case.Update(connected ? s.Battery?.Case : null);
        Right.Update(connected ? s.Battery?.Right : null);

        RefreshNoise(connected ? s : BudsState.Empty);
        RefreshTiles(connected ? s : BudsState.Empty);

        HasEq = connected && s.EqPreset is not null;
        if (s.EqPreset is { } eq)
        {
            var choices = PanelRows.EqChoices(eq);
            if (!choices.SequenceEqual(EqChoices)) EqChoices = choices;
            EqSelected = EqChoices.FirstOrDefault(c => c.Value == eq);
        }
        HasScene = connected && s.Scene is not null;
        SceneSelected = s.Scene is { } scene
            ? SceneChoices.FirstOrDefault(c => c.Value == (scene.Enabled ? scene.Scene : 0)) : null;

        HasTouch = connected && s.Gestures is { Map.Count: > 0 };
        if (!HasTouch && Page == FlyoutPage.Touch) Set(ref _page, FlyoutPage.Main, nameof(Page));
        RefreshGestures(HasTouch ? s.Gestures! : null);

        HasMore = connected;
        if (!HasMore && Page == FlyoutPage.More) Set(ref _page, FlyoutPage.Main, nameof(Page));
        HasAutoAnswer = connected && s.AutoAnswer is not null;
        AutoAnswerOn = s.AutoAnswer == true;
        HasAdaptiveSound = connected && s.AdaptiveSound is not null;
        AdaptiveSoundOn = s.AdaptiveSound == true;
        HasPersonalizedAnc = connected && s.PersonalizedAnc is not null;
        PersonalizedAncOn = s.PersonalizedAnc == true;
        HasFitTest = connected && s.Fit is not null;
        FitLeftText = FitText(s.Fit?.Left ?? FitStatus.NotTested);
        FitRightText = FitText(s.Fit?.Right ?? FitStatus.NotTested);
        IsFitTesting = s.Fit is { } fit && (fit.Left == FitStatus.Testing || fit.Right == FitStatus.Testing);
        if (!connected) Ringing = null;
    }

    private void RefreshNoise(BudsState s)
    {
        HasNoise = s.Noise is not null;
        NoiseMode = s.Noise?.Mode;
        var choices = s.Noise is { } n ? PanelRows.LevelChoices(n.Mode) : [];
        HasLevel = choices.Count > 0;
        if (HasLevel)
        {
            var index = choices.ToList().FindIndex(c => c.Value == s.Noise!.Level);
            LevelMax = choices.Count - 1;
            // A level outside the list sits at the nearest choice instead of jumping to the start.
            LevelIndex = index >= 0 ? index
                : choices.Select((c, i) => (i, d: Math.Abs(c.Value - s.Noise!.Level))).MinBy(x => x.d).i;
            LevelText = index < 0 ? $"Level {s.Noise!.Level}"
                : s.Noise!.Mode == SettingIds.NoiseAnc ? $"Level {choices[index].Name}" : choices[index].Name;
        }
        ShowAdaptive = s.Noise?.Mode == SettingIds.NoiseAnc && s.AdaptiveAnc is not null;
        AdaptiveOn = s.AdaptiveAnc == true;
    }

    private void RefreshTiles(BudsState s)
    {
        foreach (var tile in Tiles)
        {
            switch (tile.Kind)
            {
                case TileKind.GameMode:
                    tile.IsVisible = s.LowLatency is not null;
                    tile.IsOn = s.LowLatency == true;
                    tile.IsEnabled = true;
                    tile.Status = tile.IsOn ? "Low latency" : "Off";
                    break;
                case TileKind.Spatial:
                    tile.IsVisible = s.Spatial is not null;
                    tile.IsOn = s.Spatial?.Enabled == true;
                    tile.IsEnabled = true;
                    tile.Status = !tile.IsOn ? "Off" : s.Spatial!.HeadTracking ? "On · head tracking" : "On";
                    HeadTracking = s.Spatial?.HeadTracking == true;
                    break;
                case TileKind.TwoDevices:
                    tile.IsVisible = s.DualConnection is not null;
                    tile.IsOn = s.DualConnection == true;
                    tile.IsEnabled = true;
                    tile.Status = tile.IsOn ? "On" : "Off";
                    break;
                case TileKind.EarDetection:
                    tile.IsVisible = s.EarDetection is not null;
                    tile.IsOn = s.EarDetection == true;
                    tile.IsEnabled = true;
                    tile.Status = tile.IsOn ? "On" : "Off";
                    break;
            }
        }
    }

    private void RefreshGestures(GestureMap? gestures)
    {
        if (gestures is null)
        {
            GestureRows.Clear();
            _gestureKey = "";
            return;
        }
        var rows = SettingIds.Gestures
            .Where(g => gestures.Map.ContainsKey(g.Key))
            .Select(g =>
            {
                var (left, right) = gestures.Map[g.Key];
                var current = TouchSide == Side.Left ? left : right;
                return (Gesture: g.Key, g.Value, Current: current, Choices: PanelRows.ActionChoices(g.Key, current));
            })
            .ToList();
        var key = TouchSide + "|" + string.Join(";", rows.Select(r => r.Gesture + ":" + string.Join(",", r.Choices.Select(c => c.Value))));
        if (key != _gestureKey)
        {
            _gestureKey = key;
            GestureRows.Clear();
            foreach (var r in rows) GestureRows.Add(new GestureRowViewModel(r.Gesture, r.Value, r.Choices));
        }
        for (var i = 0; i < rows.Count; i++)
            GestureRows[i].Selected = GestureRows[i].Choices.FirstOrDefault(c => c.Value == rows[i].Current);
    }

    // ---- commands ----

    public Task SetNoiseModeAsync(byte mode) =>
        NoiseMode == mode ? Task.CompletedTask : Run("Noise control", c => c.SetNoiseModeAsync(mode));

    public Task CommitLevelAsync(int index)
    {
        if (_controller.State.Noise is not { } noise) return Task.CompletedTask;
        var choices = PanelRows.LevelChoices(noise.Mode);
        if (index < 0 || index >= choices.Count || choices[index].Value == noise.Level) return Task.CompletedTask;
        if (index == LevelIndex || index == _pendingLevel) return Task.CompletedTask; // not moved, or the same drag committed twice (mouse-up and lost capture)
        return CommitLevelCoreAsync(noise.Mode, index, choices[index].Value);
    }

    private async Task CommitLevelCoreAsync(byte mode, int index, byte level)
    {
        _pendingLevel = index;
        try
        {
            await Run("Strength", c => c.SetNoiseLevelAsync(mode, level));
        }
        finally
        {
            if (_pendingLevel == index) _pendingLevel = null;
        }
    }

    public Task SetAdaptiveAsync(bool on) => Run("Adaptive noise cancelling", c => c.SetAdaptiveAncAsync(on));

    public Task ToggleTileAsync(TileViewModel tile)
    {
        if (!tile.IsEnabled) return Task.CompletedTask;
        var state = _controller.State;
        return tile.Kind switch
        {
            TileKind.GameMode => Run(tile.Label, c => c.SetLowLatencyAsync(!(state.LowLatency ?? false)), tile),
            TileKind.TwoDevices => Run(tile.Label, c => c.SetDualConnectionAsync(!(state.DualConnection ?? false)), tile),
            TileKind.EarDetection => Run(tile.Label, c => c.SetEarDetectionAsync(!(state.EarDetection ?? false)), tile),
            TileKind.Spatial when state.Spatial is { } sp => Run(tile.Label, c => c.SetSpatialAsync(sp with { Enabled = !sp.Enabled }), tile),
            _ => Task.CompletedTask,
        };
    }

    public Task SetHeadTrackingAsync(bool on) =>
        _controller.State.Spatial is { } sp
            ? Run("Head tracking", c => c.SetSpatialAsync(sp with { HeadTracking = on }))
            : Task.CompletedTask;

    public Task SetEqAsync(Choice? choice) =>
        choice is null || choice == EqSelected // the dropdown echoing what it is shown is not a user choice
            ? Task.CompletedTask : Run("Equalizer", c => c.SetEqPresetAsync(choice.Value));

    public Task SetSceneAsync(Choice? choice)
    {
        if (choice is null || choice == SceneSelected) return Task.CompletedTask;
        var last = _controller.State.Scene?.Scene ?? 1;
        var scene = choice.Value == 0 ? new SceneState(false, last) : new SceneState(true, choice.Value);
        return Run("Sound scene", c => c.SetSceneAsync(scene));
    }

    public Task SetGestureAsync(GestureRowViewModel row, Choice? choice)
    {
        if (choice is null) return Task.CompletedTask;
        var map = _controller.State.Gestures?.Map;
        if (map is null || !map.TryGetValue(row.Gesture, out var now)) return Task.CompletedTask;
        if (choice == row.Selected || (TouchSide == Side.Left ? now.Left : now.Right) == choice.Value) return Task.CompletedTask;
        var side = TouchSide;
        return Run(row.Name, c => c.SetGestureAsync(row.Gesture, side, choice.Value));
    }

    public Task SetAutoAnswerAsync(bool on) =>
        on == AutoAnswerOn ? Task.CompletedTask : Run("Auto-answer calls", c => c.SetAutoAnswerAsync(on));

    public Task SetAdaptiveSoundAsync(bool on) =>
        on == AdaptiveSoundOn ? Task.CompletedTask : Run("Adaptive sound", c => c.SetAdaptiveSoundAsync(on));

    public Task SetPersonalizedAncAsync(bool on) =>
        on == PersonalizedAncOn ? Task.CompletedTask : Run("Personalized noise cancelling", c => c.SetPersonalizedAncAsync(on));

    public async Task FindAsync(BudSide side)
    {
        _findTimer?.Cancel();
        if (await Run("Find my buds", c => c.FindBudsAsync(side, on: true)) != CommandResult.Ok) return;
        Ringing = side;
        var timer = _findTimer = new CancellationTokenSource();
        _ = StopLaterAsync(timer.Token);
    }

    private async Task StopLaterAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(FindTimeout, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        _post(() => _ = StopFindingIfRingingAsync());
    }

    public async Task StopFindingAsync()
    {
        _findTimer?.Cancel();
        _findTimer = null;
        if (await Run("Find my buds", c => c.FindBudsAsync(BudSide.Both, on: false)) == CommandResult.Ok) Ringing = null;
    }

    /// <summary>Stops the beeping if this app started it; called when the flyout closes.</summary>
    public Task StopFindingIfRingingAsync() => Ringing is null ? Task.CompletedTask : StopFindingAsync();

    public Task RunFitTestAsync() => Run("Fit test", c => c.StartFitTestAsync());

    public Task ReconnectAsync() => _controller.ReconnectAsync();

    public void DismissToast()
    {
        ToastTitle = null;
        ToastDetail = null;
    }

    private async Task<CommandResult> Run(string setting, Func<BudsController, Task<CommandResult>> command, TileViewModel? tile = null)
    {
        _busy++;
        if (tile is not null) tile.IsBusy = true;
        DismissToast();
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
            if (tile is not null) tile.IsBusy = false;
        }
        if (result != CommandResult.Ok)
        {
            ToastTitle = $"{setting} didn't change";
            ToastDetail = result switch
            {
                CommandResult.Rejected => RefusedDetail,
                CommandResult.Unconfirmed => UnconfirmedDetail,
                _ => FailedDetail,
            };
        }
        if (_busy > 0) return result; // another command is still running: it refreshes, and snaps controls back, when it ends
        Refresh();
        RaiseAll();
        foreach (var t in Tiles) t.RaiseAll();
        foreach (var r in GestureRows) r.RaiseAll();
        return result;
    }
}
