using BudsTray.Core.Protocol;
using BudsTray.Core.Session;

namespace BudsTray.Core.Features;

/// <summary>Asks the buds for every known setting; whatever they answer becomes a control. No catalog.</summary>
public static class FeatureReader
{
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(1.5);

    public static readonly ushort[] ReadIds =
    [
        SettingIds.Touch, SettingIds.DualConnection, SettingIds.EarDetection, SettingIds.EqPreset, SettingIds.Noise,
        SettingIds.SpatialRead, SettingIds.AdaptiveAnc, SettingIds.LowLatency, SettingIds.Scene,
    ];

    public static async Task<BudsState> ReadAllAsync(BudsSession session, CancellationToken ct)
    {
        var state = BudsState.Empty;
        var info = await ReadInfoAsync(session, ct);
        if (info is not null) state = state with { Info = info, Battery = info.Battery };

        foreach (var id in ReadIds)
        {
            var result = await session.ReadConfigAsync(id, ReadTimeout, ct);
            if (result.Outcome == ReadOutcome.Ok)
                state = state.Apply(new Dictionary<ushort, byte[]> { [id] = result.Value! });
        }
        return state;
    }

    /// <summary>Identity and battery (opcode 02). Null if the buds don't answer in time or answer badly.</summary>
    public static async Task<TargetInfo?> ReadInfoAsync(BudsSession session, CancellationToken ct)
    {
        try
        {
            var reply = await session.RequestAsync(TargetInfo.Opcode, TargetInfo.RequestAll, ReadTimeout, ct);
            return reply.Status == 0 ? TargetInfo.ParseFields(reply.Data) : null;
        }
        catch (Exception e) when (e is TimeoutException or FormatException)
        {
            return null;
        }
    }
}
