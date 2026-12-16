using System.Diagnostics;
using BudsTray.Core.Auth;
using BudsTray.Core.Protocol;
using BudsTray.Core.Session;

namespace BudsTray.Tests;

public class BudsSessionTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

    internal static Task<BudsSession> Open(FakeBuds buds, int authMs = 3000) =>
        BudsSession.OpenAsync(buds, n => new byte[n], TimeSpan.FromMilliseconds(authMs), CancellationToken.None);

    [Fact]
    public async Task Open_Authenticates_ThenReadsConfig()
    {
        var buds = new FakeBuds();
        buds.Configs[0x002F] = [0x00];
        await using var session = await Open(buds);
        Assert.True(buds.Authenticated);
        var result = await session.ReadConfigAsync(0x002F, Long, CancellationToken.None);
        Assert.Equal(ReadOutcome.Ok, result.Outcome);
        Assert.Equal(new byte[] { 0x00 }, result.Value);
    }

    [Fact]
    public async Task Read_Rejected()
    {
        var buds = new FakeBuds();
        buds.Reject(0x002F, 0x02);
        await using var session = await Open(buds);
        var result = await session.ReadConfigAsync(0x002F, Long, CancellationToken.None);
        Assert.Equal(new ReadResult(ReadOutcome.Rejected, null, 0x02), result);
    }

    [Fact]
    public async Task Read_Missing()
    {
        await using var session = await Open(new FakeBuds());
        Assert.Equal(ReadOutcome.Missing, (await session.ReadConfigAsync(0x0099, Long, CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task Read_Timeout()
    {
        var buds = new FakeBuds();
        buds.Silence(0x002F);
        await using var session = await Open(buds);
        var watch = Stopwatch.StartNew();
        var result = await session.ReadConfigAsync(0x002F, TimeSpan.FromMilliseconds(200), CancellationToken.None);
        Assert.Equal(ReadOutcome.Timeout, result.Outcome);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Write_Ok_ThenReadBack()
    {
        var buds = new FakeBuds();
        buds.Configs[0x002F] = [0x00];
        await using var session = await Open(buds);
        Assert.Equal(WriteOutcome.Ok, await session.WriteConfigAsync(0x002F, new byte[] { 0x01 }, Long, CancellationToken.None));
        Assert.Equal(new byte[] { 0x01 }, buds.Configs[0x002F]);
        Assert.Equal(new byte[] { 0x01 }, (await session.ReadConfigAsync(0x002F, Long, CancellationToken.None)).Value);
    }

    [Fact]
    public async Task Write_Rejected()
    {
        var buds = new FakeBuds();
        buds.Reject(0x002F, 0x05);
        await using var session = await Open(buds);
        Assert.Equal(WriteOutcome.Rejected, await session.WriteConfigAsync(0x002F, new byte[] { 0x01 }, Long, CancellationToken.None));
    }

    [Fact]
    public async Task Request_IgnoresInterleavedNotice_AndRaisesIt()
    {
        var buds = new FakeBuds();
        buds.Configs[0x002F] = [0x01];
        await using var session = await Open(buds);
        var notices = new List<Frame>();
        session.Notice += f => { lock (notices) notices.Add(f); };
        buds.NoticeBeforeNextReply(Hex.Parse(Golden.NoticeF4));

        var result = await session.ReadConfigAsync(0x002F, Long, CancellationToken.None);

        Assert.Equal(ReadOutcome.Ok, result.Outcome);
        Assert.Equal(new byte[] { 0x01 }, result.Value);
        lock (notices) Assert.Equal(0xF4, Assert.Single(notices).Opcode);
    }

    [Fact]
    public async Task ConcurrentRequests_AreSerialized_AndMatchedByCounter()
    {
        var buds = new FakeBuds();
        ushort[] ids = [0x0004, 0x0006, 0x0007, 0x002F];
        foreach (var id in ids) buds.Configs[id] = [(byte)id];
        await using var session = await Open(buds);

        var reads = Enumerable.Range(0, 20).Select(i => ids[i % 4])
            .Select(async id => (id, result: await session.ReadConfigAsync(id, Long, CancellationToken.None)))
            .ToList();
        foreach (var (id, result) in await Task.WhenAll(reads))
            Assert.Equal(new[] { (byte)id }, result.Value);

        var counters = buds.SentWith(0xF3).Select(f => f.Payload[0]).ToList();
        Assert.Equal(20, counters.Count);
        Assert.Equal(20, counters.Distinct().Count());
    }

    [Fact]
    public async Task Request_FailsFast_WhenTransportDrops()
    {
        var buds = new FakeBuds();
        buds.Silence(0x002F);
        await using var session = await Open(buds);
        var closed = new TaskCompletionSource();
        session.Closed += _ => closed.TrySetResult();

        var watch = Stopwatch.StartNew();
        var read = session.ReadConfigAsync(0x002F, TimeSpan.FromSeconds(10), CancellationToken.None);
        await Task.Delay(50);
        buds.Drop();

        await Assert.ThrowsAnyAsync<IOException>(() => read);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1));
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAnyAsync<IOException>(() => session.ReadConfigAsync(0x002F, Long, CancellationToken.None));
    }

    [Fact]
    public async Task Open_Throws_OnAuthTimeout()
    {
        var watch = Stopwatch.StartNew();
        await Assert.ThrowsAsync<AuthException>(() => Open(new FakeBuds(silentAuth: true), authMs: 300));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Request_ReturnsRawReply()
    {
        await using var session = await Open(new FakeBuds());
        var reply = await session.RequestAsync(TargetInfo.Opcode, TargetInfo.RequestAll, Long, CancellationToken.None);
        Assert.Equal(0, reply.Status);
        Assert.Equal((ushort)0x509D, TargetInfo.ParseFields(reply.Data).Pid);
    }
}
