using BudsTray.Core;
using BudsTray.Core.Features;
using BudsTray.Core.Transport;

namespace BudsTray.Tests;

/// <summary>The opt-in traffic log (BUDSTRAY_TRACE) used to see what the real buds answer.</summary>
public class TracingTransportTests
{
    [Fact]
    public async Task LogsEveryByteBothWays_AndPassesThemThrough()
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        var log = new StringWriter();
        await using var c = new BudsController(_ => new TracingTransport(buds, log), () => [new PairedBuds(1, "REDMI Buds 6 Pro", true)],
            TimeProvider.System, null) { CommandTimeout = TimeSpan.FromMilliseconds(500) };
        _ = c.RunAsync(CancellationToken.None);
        await FlyoutViewModelTests.Until(() => c.Status == ConnectionStatus.Connected && c.State.AutoAnswer is not null, "connected");

        Assert.Equal(CommandResult.Ok, await c.SetAutoAnswerAsync(true));
        Assert.Equal(new byte[] { 1 }, buds.Configs[SettingIds.AutoAnswer]); // the write went through the wrapper

        var lines = log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains(lines, l => l.Contains("connect"));
        // The auto-answer record [len 03, id 00 03, value 01] as it went on the wire.
        Assert.Contains(lines, l => l.Contains(" -> ") && l.Contains("03000301"));
        Assert.Contains(lines, l => l.Contains(" <- "));
    }
}
