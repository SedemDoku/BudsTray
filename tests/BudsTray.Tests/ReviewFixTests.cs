using BudsTray.Core;
using BudsTray.Core.Auth;
using BudsTray.Core.Features;
using BudsTray.Core.Protocol;
using BudsTray.Core.Transport;

namespace BudsTray.Tests;

/// <summary>Regression tests for the final whole-branch review's Critical and Important findings.</summary>
public class ReviewFixTests
{
    private static async Task WaitUntil(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out waiting for: {what}");
            await Task.Delay(10);
        }
    }

    // Finding 1
    [Fact]
    public async Task Session_DisposeTwice_DoesNotThrow()
    {
        var session = await BudsSessionTests.Open(new FakeBuds());
        await session.DisposeAsync();
        await session.DisposeAsync();
    }

    // Finding 1
    [Fact]
    public async Task Controller_RepeatedReconnect_KeepsLoopAlive()
    {
        var instances = 0;
        using var stop = new CancellationTokenSource();
        await using var controller = new BudsController(
            _ => { Interlocked.Increment(ref instances); return new FakeBuds(); },
            () => [new PairedBuds(1, "REDMI Buds 6 Pro", true)],
            TimeProvider.System, null);
        var run = controller.RunAsync(stop.Token);
        await WaitUntil(() => controller.Status == ConnectionStatus.Connected, "first connect");

        for (var i = 0; i < 10; i++)
        {
            await controller.ReconnectAsync();
            await Task.Delay(5);
        }

        await WaitUntil(() => run.IsFaulted || (controller.Status == ConnectionStatus.Connected && controller.State.Info is not null && instances > 1), "reconnected");
        Assert.False(run.IsFaulted, run.Exception?.ToString());
        stop.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    // Finding 2
    [Fact]
    public async Task Open_DisposesTransport_WhenHandshakeFails()
    {
        var buds = new FakeBuds(silentAuth: true);
        await Assert.ThrowsAsync<AuthException>(() => BudsSessionTests.Open(buds, authMs: 200));
        Assert.Equal(1, buds.DisposeCount);
    }

    // Finding 3
    [Fact]
    public async Task Notice_AskingForAck_IsAcknowledged()
    {
        var buds = new FakeBuds();
        await using var session = await BudsSessionTests.Open(buds);
        buds.Push(Hex.Parse("FE DC BA C4 0E 00 06 07 04 00 50 52 FF EF"));
        await WaitUntil(() => buds.SentWith(0x0E).Count == 1, "ACK of battery notice");
        Assert.Equal(Hex.Parse("FE DC BA 04 0E 00 02 00 07 EF"), buds.SentWith(0x0E)[0].ToBytes());
    }

    // Finding 3
    [Fact]
    public async Task Notice_WithoutAckBit_IsNotAcknowledged()
    {
        var buds = new FakeBuds();
        await using var session = await BudsSessionTests.Open(buds);
        var seen = new TaskCompletionSource();
        session.Notice += _ => seen.TrySetResult();
        buds.Push(Hex.Parse(Golden.NoticeF4));
        await seen.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(50);
        Assert.Empty(buds.SentWith(0xF4));
    }

    // Finding 4
    [Fact]
    public async Task F4WithReplyFlags_Unmatched_IsRaisedAsNotice()
    {
        var buds = new FakeBuds();
        await using var session = await BudsSessionTests.Open(buds);
        var notice = new TaskCompletionSource<Frame>();
        session.Notice += f => notice.TrySetResult(f);
        buds.Push(Frame.Encode(0x04, 0xF4, [0x00, 0x09, 0x03, 0x00, 0x2F, 0x01]));
        var frame = await notice.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0xF4, frame.Opcode);
    }

    // Finding 4, end to end
    [Fact]
    public async Task Controller_AppliesF4WithReplyFlags()
    {
        FakeBuds? buds = null;
        using var stop = new CancellationTokenSource();
        await using var controller = new BudsController(
            _ => buds = new FakeBuds(), () => [new PairedBuds(1, "x", true)], TimeProvider.System, null);
        var run = controller.RunAsync(stop.Token);
        await WaitUntil(() => controller.Status == ConnectionStatus.Connected, "connected");
        buds!.Push(Frame.Encode(0x04, 0xF4, [0x00, 0x09, 0x03, 0x00, 0x2F, 0x01]));
        await WaitUntil(() => controller.State.LowLatency == true, "LowLatency from 04-flag F4");
        stop.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    // Finding 5
    [Fact]
    public async Task Controller_DropsSilentLink_AfterTwoTimeouts()
    {
        var instances = new List<FakeBuds>();
        var time = new ManualTime();
        using var stop = new CancellationTokenSource();
        await using var controller = new BudsController(
            _ => { var b = new FakeBuds(); b.Configs[SettingIds.LowLatency] = [0]; lock (instances) instances.Add(b); return b; },
            () => [new PairedBuds(1, "x", true)], time, null) { CommandTimeout = TimeSpan.FromMilliseconds(100) };
        var run = controller.RunAsync(stop.Token);
        await WaitUntil(() => controller.Status == ConnectionStatus.Connected, "connected");

        lock (instances) instances[0].SilenceAll();
        Assert.Equal(CommandResult.Failed, await controller.SetLowLatencyAsync(true));
        Assert.Equal(ConnectionStatus.Connected, controller.Status);
        Assert.Equal(CommandResult.Failed, await controller.SetLowLatencyAsync(true));

        await WaitUntil(() => controller.Status == ConnectionStatus.NotConnected, "link dropped");
        Assert.Equal(1, instances[0].DisposeCount);
        // Wait for the 2 s reconnect timer itself: just after the drop, the old link's 5 min battery timer can
        // still be pending, and advancing then would run before the reconnect timer exists.
        await WaitUntil(() => time.HasTimerDueWithin(TimeSpan.FromSeconds(2.5)), "backoff timer");
        time.Advance(TimeSpan.FromSeconds(2));
        await WaitUntil(() => controller.Status == ConnectionStatus.Connected && instances.Count == 2, "reconnected");
        stop.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    // Finding 5: a single timeout is not enough (one slow reply must not drop a good link)
    [Fact]
    public async Task Controller_KeepsLink_AfterOneTimeoutThenSuccess()
    {
        FakeBuds? buds = null;
        using var stop = new CancellationTokenSource();
        await using var controller = new BudsController(
            _ => { buds = new FakeBuds(); buds.Configs[SettingIds.LowLatency] = [0]; buds.Configs[SettingIds.EqPreset] = [0]; return buds; },
            () => [new PairedBuds(1, "x", true)], TimeProvider.System, null) { CommandTimeout = TimeSpan.FromMilliseconds(100) };
        var run = controller.RunAsync(stop.Token);
        await WaitUntil(() => controller.Status == ConnectionStatus.Connected, "connected");

        buds!.Silence(SettingIds.LowLatency);
        Assert.Equal(CommandResult.Failed, await controller.SetLowLatencyAsync(true));
        Assert.Equal(CommandResult.Ok, await controller.SetEqPresetAsync(5));
        buds.Silence(SettingIds.DualConnection);
        Assert.Equal(CommandResult.Failed, await controller.SetDualConnectionAsync(true));
        await Task.Delay(100);
        Assert.Equal(ConnectionStatus.Connected, controller.Status);
        Assert.Equal(0, buds.DisposeCount);
        stop.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
