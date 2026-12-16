using BudsTray.Core;
using BudsTray.Core.Protocol;

namespace BudsTray;

/// <summary>Pure text and number choices for the tray icon, kept apart from WinForms so they can be tested.</summary>
public static class TrayText
{
    public const string NotConnected = "Not connected";
    public const string ChannelBusy = "Channel busy: close MiBudsClient";
    public const string Connecting = "Connecting…";
    public const string Rejected = "Buds didn't accept that";
    public const string Unconfirmed = "Buds didn't apply that";

    public static string Tooltip(ConnectionStatus status, BatteryLevels? battery) => status switch
    {
        ConnectionStatus.Connected => $"L {Level(battery?.Left)} · R {Level(battery?.Right)} · Case {Level(battery?.Case)}",
        ConnectionStatus.Connecting => Connecting,
        ConnectionStatus.ChannelBusy => ChannelBusy,
        _ => NotConnected,
    };

    /// <summary>The lowest known bud level; the case doesn't count.</summary>
    public static int? IconNumber(BatteryLevels? battery)
    {
        var levels = new[] { battery?.Left, battery?.Right }.Where(l => l is not null).Select(l => l!.Value.Percent).ToList();
        return levels.Count == 0 ? null : levels.Min();
    }

    public static string? CommandError(CommandResult result) => result switch
    {
        CommandResult.Ok => null,
        CommandResult.Unconfirmed => Unconfirmed,
        _ => Rejected,
    };

    private static string Level(BatteryLevel? level) =>
        level is { } l ? $"{l.Percent}%{(l.Charging ? "⚡" : "")}" : "--%";
}
