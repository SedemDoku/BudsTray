using System.Net.Sockets;
using BudsTray.Core;
using BudsTray.Core.Features;
using BudsTray.Core.Protocol;
using BudsTray.Core.Transport;

namespace BudsTray.Tests;

public sealed class BudsControllerTests : IAsyncDisposable
{
    private const ulong Address = 0x54845008C9F7UL;
    private readonly ManualTime _time = new();
    private readonly List<FakeBuds> _instances = new();
    private readonly CancellationTokenSource _stop = new();
    private Action<FakeBuds> _configure = _ => { };
    private Func<IReadOnlyList<PairedBuds>> _find = () => [new PairedBuds(Address, "REDMI Buds 6 Pro", true)];
    private int _findCalls;
    private BudsController? _controller;
    private Task? _run;

    private FakeBuds Current { get { lock (_instances) return _instances[^1]; } }

    private int InstanceCount { get { lock (_instances) return _instances.Count; } }

    private BudsController Start(Action<FakeBuds>? configure = null)
    {
        if (configure is not null) _configure = configure;
        _controller = new BudsController(
            _ =>
            {
                var buds = new FakeBuds();
                buds.Configs[SettingIds.LowLatency] = [0x00];
                buds.Configs[SettingIds.DualConnection] = [0x01];
                _configure(buds);
                lock (_instances) _instances.Add(buds);
                return buds;
            },
            () => { Interlocked.Increment(ref _findCalls); return _find(); },
            _time,
            fixedAddress: null) { CommandTimeout = TimeSpan.FromMilliseconds(300) };
        _run = _controller.RunAsync(_stop.Token);
        return _controller;
    }

    private static async Task WaitUntil(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out waiting for: {what}");
            await Task.Delay(10);
        }
    }

    private async Task<BudsController> StartConnected(Action<FakeBuds>? configure = null)
    {
        var c = Start(configure);
        await WaitUntil(() => c.Status == ConnectionStatus.Connected, "Connected");
        return c;
    }

    [Fact]
    public async Task Run_ConnectsAndPublishesState()
    {
        var statuses = new List<ConnectionStatus>();
        var c = Start();
        c.Changed += () => { lock (statuses) if (statuses.Count == 0 || statuses[^1] != c.Status) statuses.Add(c.Status); };
        await WaitUntil(() => c.Status == ConnectionStatus.Connected, "Connected");
        Assert.False(c.State.LowLatency);
        Assert.Equal((ushort)0x509D, c.State.Info!.Pid);
        lock (statuses) Assert.Equal(ConnectionStatus.Connected, statuses[^1]);
    }

    [Fact]
    public async Task Notice_UpdatesState()
    {
        var c = await StartConnected();
        var changed = 0;
        c.Changed += () => Interlocked.Increment(ref changed);
        Current.Push(Frame.Encode(0x87, 0xF4, [0x02, 0x03, 0x00, 0x2F, 0x01]));
        await WaitUntil(() => c.State.LowLatency == true, "LowLatency from notice");
        await WaitUntil(() => Volatile.Read(ref changed) > 0, "Changed raised");
    }

    [Fact]
    public async Task BatteryNotice_UpdatesBattery()
    {
        var c = await StartConnected();
        Current.Push(Hex.Parse("FE DC BA C4 0E 00 06 07 04 00 50 52 FF EF"));
        await WaitUntil(() => c.State.Battery?.Left?.Percent == 80, "battery from notice");
        Assert.Equal(82, c.State.Battery!.Right!.Value.Percent);
    }

    [Fact]
    public async Task SetLowLatency_WritesThenReadsBack()
    {
        var c = await StartConnected();
        var before = Current.Sent.Count;
        Assert.Equal(CommandResult.Ok, await c.SetLowLatencyAsync(true));
        Assert.True(c.State.LowLatency);
        var after = Current.Sent.Skip(before).ToList();
        Assert.Equal(new byte[] { 0xF2, 0xF3 }, after.Select(f => f.Opcode).ToArray());
        Assert.All(after, f => Assert.Equal(0x2F, f.Payload[^(f.Opcode == 0xF2 ? 2 : 1)]));
    }

    [Fact]
    public async Task Write_ReportsUnconfirmed_WhenReadBackDiffers()
    {
        var c = await StartConnected();
        Current.IgnoreWrite(SettingIds.LowLatency);
        Assert.Equal(CommandResult.Unconfirmed, await c.SetLowLatencyAsync(true));
        Assert.False(c.State.LowLatency);
    }

    [Fact]
    public async Task Write_Rejected()
    {
        var c = await StartConnected();
        Current.Reject(SettingIds.LowLatency, 0x03);
        Assert.Equal(CommandResult.Rejected, await c.SetLowLatencyAsync(true));
        Assert.False(c.State.LowLatency);
    }

    [Fact]
    public async Task Write_NeverRetries()
    {
        var c = await StartConnected();
        Current.Silence(SettingIds.LowLatency);
        Assert.Equal(CommandResult.Failed, await c.SetLowLatencyAsync(true));
        Assert.Single(Current.SentWith(0xF2));
    }

    [Fact]
    public async Task SetNoiseMode_UsesModeCommandThenReadsNoise()
    {
        var c = await StartConnected(b => b.Configs[SettingIds.Noise] = [0x00, 0x00]);
        Assert.Equal(CommandResult.Ok, await c.SetNoiseModeAsync(SettingIds.NoiseAnc));
        Assert.Equal(SettingIds.NoiseAnc, c.State.Noise!.Mode);
        Assert.Equal(Hex.Parse("02 04 01"), Current.SentWith(0x08).Single().Payload[1..]);
    }

    [Fact]
    public async Task SetGesture_WritesOneSide()
    {
        var c = await StartConnected(b => b.Configs[SettingIds.Touch] = [0x01, 0x01, 0x01]);
        Current.IgnoreWrite(SettingIds.Touch); // fake stores raw value; verify the bytes instead
        await c.SetGestureAsync(1, Side.Left, 3);
        Assert.Equal(Hex.Parse("05 00 02 01 03 FF"), Current.SentWith(0xF2).Single().Payload[1..]);
    }

    [Fact]
    public async Task Command_FailsWhenNotConnected()
    {
        _find = () => [];
        var c = Start();
        await WaitUntil(() => c.Status == ConnectionStatus.NotConnected, "NotConnected");
        Assert.Equal(CommandResult.Failed, await c.SetLowLatencyAsync(true));
    }

    [Fact]
    public async Task Controller_Reconnects_AfterDrop()
    {
        var c = await StartConnected();
        Current.Drop();
        await WaitUntil(() => c.Status == ConnectionStatus.NotConnected, "NotConnected after drop");
        Assert.Null(c.State.LowLatency);
        await WaitUntil(() => _time.HasTimerDueWithin(TimeSpan.FromSeconds(2.5)), "backoff timer"); // not the old battery timer
        _time.Advance(TimeSpan.FromSeconds(1.9));
        await Task.Delay(100);
        Assert.Equal(1, InstanceCount);
        _time.Advance(TimeSpan.FromSeconds(0.2));
        await WaitUntil(() => c.Status == ConnectionStatus.Connected && InstanceCount == 2, "reconnected");
    }

    [Fact]
    public async Task Controller_ReportsChannelBusy_WhenConnectRefusedButBudsConnected()
    {
        var c = Start(b => b.RefuseConnect(new SocketException(10061)));
        await WaitUntil(() => c.Status == ConnectionStatus.ChannelBusy, "ChannelBusy");
        await WaitUntil(() => _time.PendingTimers > 0, "retry timer");
        _time.Advance(TimeSpan.FromSeconds(29));
        await Task.Delay(100);
        Assert.Equal(1, InstanceCount);
        _time.Advance(TimeSpan.FromSeconds(1));
        await WaitUntil(() => InstanceCount == 2, "second attempt");
    }

    [Fact]
    public async Task Controller_NotConnected_WhenNoBuds()
    {
        _find = () => [];
        var c = Start();
        await WaitUntil(() => c.Status == ConnectionStatus.NotConnected, "NotConnected");
        await WaitUntil(() => _time.PendingTimers > 0, "poll timer");
        var calls = _findCalls;
        _time.Advance(TimeSpan.FromSeconds(10));
        await WaitUntil(() => _findCalls == calls + 1, "polled again");
        Assert.Equal(0, InstanceCount);
    }

    [Fact]
    public async Task Battery_RefreshesEvery5Minutes()
    {
        await StartConnected();
        await WaitUntil(() => _time.PendingTimers > 0, "battery timer");
        Assert.Single(Current.SentWith(TargetInfo.Opcode));
        _time.Advance(TimeSpan.FromMinutes(5));
        await WaitUntil(() => Current.SentWith(TargetInfo.Opcode).Count == 2, "battery refresh");
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        if (_run is not null) await _run.WaitAsync(TimeSpan.FromSeconds(5));
        if (_controller is not null) await _controller.DisposeAsync();
    }
}
