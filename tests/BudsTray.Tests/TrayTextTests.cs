using BudsTray.Core;
using BudsTray.Core.Protocol;

namespace BudsTray.Tests;

public class TrayTextTests
{
    private static BatteryLevels Levels(int? l, int? r, int? c, bool lCharging = false) => new(
        l is { } lv ? new BatteryLevel(lv, lCharging) : null,
        r is { } rv ? new BatteryLevel(rv, false) : null,
        c is { } cv ? new BatteryLevel(cv, false) : null);

    [Fact]
    public void Tooltip_Connected() =>
        Assert.Equal("L 90% · R 75% · Case 40%", TrayText.Tooltip(ConnectionStatus.Connected, Levels(90, 75, 40)));

    [Fact]
    public void Tooltip_UnknownAndCharging() =>
        Assert.Equal("L 80%⚡ · R --% · Case --%", TrayText.Tooltip(ConnectionStatus.Connected, Levels(80, null, null, lCharging: true)));

    [Fact]
    public void Tooltip_ConnectedWithoutBattery() =>
        Assert.Equal("L --% · R --% · Case --%", TrayText.Tooltip(ConnectionStatus.Connected, null));

    [Theory]
    [InlineData(ConnectionStatus.NotConnected, "Not connected")]
    [InlineData(ConnectionStatus.Searching, "Not connected")]
    [InlineData(ConnectionStatus.Connecting, "Connecting…")]
    [InlineData(ConnectionStatus.ChannelBusy, "Channel busy: close MiBudsClient")]
    public void Tooltip_Status(ConnectionStatus status, string expected) =>
        Assert.Equal(expected, TrayText.Tooltip(status, Levels(90, 90, 90)));

    [Fact]
    public void IconNumber_LowestBud()
    {
        Assert.Equal(75, TrayText.IconNumber(Levels(90, 75, 10)));
        Assert.Null(TrayText.IconNumber(Levels(null, null, 40)));
        Assert.Null(TrayText.IconNumber(null));
        Assert.Equal(60, TrayText.IconNumber(Levels(null, 60, null)));
    }

    [Fact]
    public void Tooltip_FitsNotifyIconLimit() =>
        Assert.True(TrayText.Tooltip(ConnectionStatus.Connected, Levels(100, 100, 100, true)).Length < 128);
}
