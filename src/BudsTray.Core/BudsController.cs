using System.Net.Sockets;
using System.Security.Cryptography;
using BudsTray.Core.Features;
using BudsTray.Core.Protocol;
using BudsTray.Core.Session;
using BudsTray.Core.Transport;

namespace BudsTray.Core;

public enum ConnectionStatus { Searching, Connecting, Connected, NotConnected, ChannelBusy }

public enum CommandResult { Ok, Rejected, Unconfirmed, Failed }

/// <summary>
/// Owns the connection: finds the buds, connects, keeps state current from notices and a slow battery poll,
/// reconnects with backoff, and runs user commands (write once, then read back).
/// </summary>
public sealed class BudsController : IAsyncDisposable
{
    public static readonly TimeSpan NoBudsPoll = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan BusyRetry = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan BatteryRefresh = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan AuthTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    private readonly Func<ulong, IBudsTransport> _transportFactory;
    private readonly Func<IReadOnlyList<PairedBuds>> _findBuds;
    private readonly TimeProvider _time;
    private readonly ulong? _fixedAddress;
    private readonly object _lock = new();
    private BudsSession? _session;
    private BudsState _state = BudsState.Empty;
    private ConnectionStatus _status = ConnectionStatus.Searching;
    private TaskCompletionSource _kick = NewKick();
    private int _timeouts;

    /// <summary>Unanswered requests in a row before a link that is still "up" is treated as dead.</summary>
    public const int DeadLinkTimeouts = 2;

    public BudsController(Func<ulong, IBudsTransport> transportFactory, Func<IReadOnlyList<PairedBuds>> findBuds,
        TimeProvider time, ulong? fixedAddress)
    {
        _transportFactory = transportFactory;
        _findBuds = findBuds;
        _time = time;
        _fixedAddress = fixedAddress;
    }

    /// <summary>The real thing: Winsock transport, Windows paired-device list, system clock.</summary>
    public static BudsController CreateDefault(ulong? fixedAddress) =>
        new(TracingTransport.FromEnvironment(address => new BluetoothSocketTransport(address)), () => PairedDevices.Find(), TimeProvider.System, fixedAddress);

    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Raised on a background thread after State or Status changes.</summary>
    public event Action? Changed;

    public BudsState State { get { lock (_lock) return _state; } }

    public ConnectionStatus Status { get { lock (_lock) return _status; } }

    public async Task RunAsync(CancellationToken ct)
    {
        var failures = 0;
        while (!ct.IsCancellationRequested)
        {
            var address = PickAddress();
            if (address is null)
            {
                Set(status: ConnectionStatus.NotConnected);
                if (!await WaitAsync(NoBudsPoll, ct)) return;
                continue;
            }

            Set(status: ConnectionStatus.Connecting);
            BudsSession session;
            try
            {
                session = await BudsSession.OpenAsync(_transportFactory(address.Value), RandomNumberGenerator.GetBytes, AuthTimeout, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException) when (BudsConnected(address.Value))
            {
                // Windows sees the buds, but the control channel won't open: another app holds it.
                Set(status: ConnectionStatus.ChannelBusy);
                if (!await WaitAsync(BusyRetry, ct)) return;
                continue;
            }
            catch (Exception)
            {
                Set(status: ConnectionStatus.NotConnected);
                if (!await WaitAsync(Backoff[Math.Min(failures++, Backoff.Length - 1)], ct)) return;
                continue;
            }

            failures = 0;
            try
            {
                await RunSessionAsync(session, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Nothing may end the reconnect loop except shutdown.
                Set(status: ConnectionStatus.NotConnected);
            }
            if (ct.IsCancellationRequested) return;
            if (!await WaitAsync(Backoff[0], ct)) return;
        }
    }

    /// <summary>Drop the current connection (if any) and try again now.</summary>
    public async Task ReconnectAsync()
    {
        BudsSession? session;
        lock (_lock) session = _session;
        if (session is not null) await session.DisposeAsync();
        Kick();
    }

    public async Task RefreshBatteryAsync()
    {
        var session = CurrentSession();
        if (session is null) return;
        try
        {
            var reply = await session.RequestAsync(TargetInfo.Opcode, TargetInfo.RequestAll, CommandTimeout, CancellationToken.None);
            Answered();
            if (reply.Status == 0 && TargetInfo.ParseFields(reply.Data).Battery is { } battery) Update(s => s with { Battery = battery });
        }
        catch (TimeoutException)
        {
            TimedOut(session);
        }
        catch (Exception e) when (e is IOException or FormatException)
        {
            // IOException: the session's Closed handler takes it from here. FormatException: keep the last battery.
        }
    }

    public Task<CommandResult> SetLowLatencyAsync(bool on) =>
        WriteAsync(SettingIds.LowLatency, Codecs.Bool(on), SettingIds.LowLatency, s => s.LowLatency == on);

    public Task<CommandResult> SetDualConnectionAsync(bool on) =>
        WriteAsync(SettingIds.DualConnection, Codecs.Bool(on), SettingIds.DualConnection, s => s.DualConnection == on);

    public Task<CommandResult> SetAdaptiveAncAsync(bool on) =>
        WriteAsync(SettingIds.AdaptiveAnc, Codecs.Bool(on), SettingIds.AdaptiveAnc, s => s.AdaptiveAnc == on);

    public Task<CommandResult> SetEqPresetAsync(byte preset) =>
        WriteAsync(SettingIds.EqPreset, [preset], SettingIds.EqPreset, s => s.EqPreset == preset);

    public Task<CommandResult> SetNoiseLevelAsync(byte mode, byte level) =>
        WriteAsync(SettingIds.Noise, Codecs.NoiseLevelValue(mode, level), SettingIds.Noise, s => s.Noise == new NoiseState(mode, level));

    /// <summary>
    /// Writes spatial audio the way the phone does: always with preference 1 (on = 03, off = 02).
    /// With preference 0 (01) the buds accept and store it, but you hear no effect. The read-back
    /// checks only on/off, head tracking and surround, not the preference bits.
    /// </summary>
    public Task<CommandResult> SetSpatialAsync(SpatialState spatial)
    {
        var write = spatial with { Preference = SettingIds.SpatialPreferencePhone };
        return WriteAsync(SettingIds.SpatialWrite, Codecs.Spatial(write), SettingIds.SpatialRead,
            s => s.Spatial is { } now && now.Enabled == write.Enabled && now.HeadTracking == write.HeadTracking
                 && now.VirtualSurround == write.VirtualSurround);
    }

    public Task<CommandResult> SetSceneAsync(SceneState scene) =>
        WriteAsync(SettingIds.Scene, Codecs.Scene(scene), SettingIds.Scene,
            s => s.Scene is { } now && now.Enabled == scene.Enabled && (!scene.Enabled || now.Scene == scene.Scene));

    public Task<CommandResult> SetGestureAsync(byte gesture, Side side, byte action) =>
        WriteAsync(SettingIds.Touch, Codecs.Gesture(gesture, side, action), SettingIds.Touch,
            s => s.Gestures?.Map.TryGetValue(gesture, out var v) == true && (side == Side.Left ? v.Left : v.Right) == action);

    public Task<CommandResult> SetAutoAnswerAsync(bool on) =>
        WriteAsync(SettingIds.AutoAnswer, Codecs.Bool(on), SettingIds.AutoAnswer, s => s.AutoAnswer == on);

    public Task<CommandResult> SetAdaptiveSoundAsync(bool on) =>
        WriteAsync(SettingIds.AdaptiveSound, Codecs.Bool(on), SettingIds.AdaptiveSound, s => s.AdaptiveSound == on);

    public Task<CommandResult> SetPersonalizedAncAsync(bool on) =>
        WriteAsync(SettingIds.PersonalizedAnc, Codecs.Bool(on), SettingIds.PersonalizedAnc, s => s.PersonalizedAnc == on);

    /// <summary>Rings one or both buds, or stops. Nothing is stored to read back: the buds' acknowledgement confirms it.</summary>
    public Task<CommandResult> FindBudsAsync(BudSide side, bool on) => WriteAckedAsync(SettingIds.FindBuds, Codecs.FindBuds(side, on));

    /// <summary>Starts the fit test. The result arrives as notices and lands in <see cref="BudsState.Fit"/>.</summary>
    public Task<CommandResult> StartFitTestAsync() => WriteAckedAsync(SettingIds.FitStart, [0x01]);

    public async Task<CommandResult> SetEarDetectionAsync(bool on)
    {
        var session = CurrentSession();
        if (session is null) return CommandResult.Failed;
        var (opcode, payload) = Codecs.EarDetectionCommand(on);
        try
        {
            var reply = await session.RequestAsync(opcode, payload, CommandTimeout, CancellationToken.None);
            Answered();
            if (reply.Status != 0) return CommandResult.Rejected;
            var now = await FeatureReader.ReadEarDetectionAsync(session, CancellationToken.None);
            if (now is not null) Update(s => s with { EarDetection = now });
            return now == on ? CommandResult.Ok : CommandResult.Unconfirmed;
        }
        catch (TimeoutException)
        {
            TimedOut(session);
            return CommandResult.Failed;
        }
        catch (IOException)
        {
            return CommandResult.Failed;
        }
    }

    public async Task<CommandResult> SetNoiseModeAsync(byte mode)
    {
        var session = CurrentSession();
        if (session is null) return CommandResult.Failed;
        var (opcode, payload) = Codecs.NoiseModeCommand(mode);
        try
        {
            var reply = await session.RequestAsync(opcode, payload, CommandTimeout, CancellationToken.None);
            Answered();
            if (reply.Status != 0) return CommandResult.Rejected;
            return await ReadBackAsync(session, SettingIds.Noise, s => s.Noise?.Mode == mode);
        }
        catch (TimeoutException)
        {
            TimedOut(session);
            return CommandResult.Failed;
        }
        catch (IOException)
        {
            return CommandResult.Failed;
        }
    }

    public async ValueTask DisposeAsync()
    {
        BudsSession? session;
        lock (_lock) { session = _session; _session = null; }
        if (session is not null) await session.DisposeAsync();
    }

    private async Task<CommandResult> WriteAsync(ushort writeId, byte[] value, ushort readId, Func<BudsState, bool> applied)
    {
        var session = CurrentSession();
        if (session is null) return CommandResult.Failed;
        try
        {
            var outcome = await session.WriteConfigAsync(writeId, value, CommandTimeout, CancellationToken.None);
            if (outcome == WriteOutcome.Rejected) return CommandResult.Rejected;
            if (outcome == WriteOutcome.Timeout)
            {
                TimedOut(session);
                return CommandResult.Failed;
            }
            Answered();
            return await ReadBackAsync(session, readId, applied);
        }
        catch (IOException)
        {
            return CommandResult.Failed;
        }
    }

    private async Task<CommandResult> WriteAckedAsync(ushort id, byte[] value)
    {
        var session = CurrentSession();
        if (session is null) return CommandResult.Failed;
        try
        {
            var outcome = await session.WriteConfigAsync(id, value, CommandTimeout, CancellationToken.None);
            if (outcome == WriteOutcome.Timeout)
            {
                TimedOut(session);
                return CommandResult.Failed;
            }
            Answered();
            return outcome == WriteOutcome.Rejected ? CommandResult.Rejected : CommandResult.Ok;
        }
        catch (IOException)
        {
            return CommandResult.Failed;
        }
    }

    private async Task<CommandResult> ReadBackAsync(BudsSession session, ushort readId, Func<BudsState, bool> applied)
    {
        var read = await session.ReadConfigAsync(readId, CommandTimeout, CancellationToken.None);
        if (read.Outcome == ReadOutcome.Timeout) TimedOut(session); else Answered();
        if (read.Outcome == ReadOutcome.Ok) Update(s => s.Apply(new Dictionary<ushort, byte[]> { [readId] = read.Value! }));
        return applied(State) ? CommandResult.Ok : CommandResult.Unconfirmed;
    }

    private void Answered() => Interlocked.Exchange(ref _timeouts, 0);

    /// <summary>
    /// A request went unanswered. After <see cref="DeadLinkTimeouts"/> in a row the link is treated as dead and closed,
    /// so the reconnect loop takes over. This retries the connection, never a write.
    /// </summary>
    private void TimedOut(BudsSession session)
    {
        if (Interlocked.Increment(ref _timeouts) < DeadLinkTimeouts) return;
        Interlocked.Exchange(ref _timeouts, 0);
        _ = session.DisposeAsync().AsTask();
    }

    private async Task RunSessionAsync(BudsSession session, CancellationToken ct)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Closed += _ => closed.TrySetResult();
        session.Notice += OnNotice;
        lock (_lock) _session = session;
        Interlocked.Exchange(ref _timeouts, 0);
        try
        {
            if (session.IsClosed) return;
            var state = await FeatureReader.ReadAllAsync(session, ct);
            lock (_lock) _state = state;
            Set(status: ConnectionStatus.Connected);

            // The poll timer is cancelled with the session, so a closed session leaves no timer behind.
            using var poll = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _ = closed.Task.ContinueWith(_ => poll.Cancel(), TaskScheduler.Default);
            while (!closed.Task.IsCompleted && !ct.IsCancellationRequested)
            {
                var tick = Task.Delay(BatteryRefresh, _time, poll.Token);
                await Task.WhenAny(closed.Task, tick);
                if (tick.IsCompletedSuccessfully && !closed.Task.IsCompleted) await RefreshBatteryAsync();
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException)
        {
            // Connection lost or shutting down.
        }
        finally
        {
            lock (_lock) { _session = null; _state = BudsState.Empty; }
            await session.DisposeAsync();
            if (!ct.IsCancellationRequested) Set(status: ConnectionStatus.NotConnected);
        }
    }

    private void OnNotice(Frame frame)
    {
        if (frame.Opcode == TargetInfo.BatteryNoticeOpcode)
        {
            if (TargetInfo.ParseBatteryNotice(frame) is { } battery) Update(s => s with { Battery = battery });
            return;
        }
        if (frame.Opcode != 0xF4) return;
        var offset = frame.FromBuds ? 1 : 2;
        if (frame.Payload.Length < offset || (!frame.FromBuds && frame.Payload[0] != 0)) return;
        try
        {
            var records = ConfigRecords.Parse(frame.Payload.AsSpan(offset));
            Update(s => s.Apply(records));
        }
        catch (FormatException)
        {
            // Ignore malformed notices.
        }
    }

    private ulong? PickAddress()
    {
        if (_fixedAddress is { } fixedAddress) return fixedAddress;
        try
        {
            return _findBuds().FirstOrDefault(b => b.Connected)?.Address;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private bool BudsConnected(ulong address)
    {
        try
        {
            return _findBuds().Any(b => b.Address == address && b.Connected);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private BudsSession? CurrentSession() { lock (_lock) return _session; }

    private void Update(Func<BudsState, BudsState> change)
    {
        bool changed;
        lock (_lock)
        {
            var next = change(_state);
            changed = !ReferenceEquals(next, _state);
            _state = next;
        }
        if (changed) RaiseChanged();
    }

    private void Set(ConnectionStatus status)
    {
        lock (_lock)
        {
            if (_status == status) return;
            _status = status;
        }
        RaiseChanged();
    }

    private void RaiseChanged()
    {
        try { Changed?.Invoke(); } catch { /* a faulty subscriber must not break the connection loop */ }
    }

    /// <summary>Waits for the delay or a reconnect request. Returns false when shutting down.</summary>
    private async Task<bool> WaitAsync(TimeSpan delay, CancellationToken ct)
    {
        Task kick;
        lock (_lock) kick = _kick.Task;
        try
        {
            await Task.WhenAny(Task.Delay(delay, _time, ct), kick);
        }
        catch (OperationCanceledException)
        {
        }
        lock (_lock) if (_kick.Task.IsCompleted) _kick = NewKick();
        return !ct.IsCancellationRequested;
    }

    private void Kick() { lock (_lock) _kick.TrySetResult(); }

    private static TaskCompletionSource NewKick() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
