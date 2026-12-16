using BudsTray.Core.Protocol;

namespace BudsTray.Core.Features;

/// <summary>What the app knows about the buds. A null member means unsupported or not answered.</summary>
public sealed record BudsState(
    TargetInfo? Info = null,
    BatteryLevels? Battery = null,
    bool? LowLatency = null,
    bool? DualConnection = null,
    bool? EarDetection = null,
    bool? AutoAnswer = null,
    bool? AdaptiveSound = null,
    bool? PersonalizedAnc = null,
    FitResult? Fit = null,
    FindState? Finding = null,
    byte? EqPreset = null,
    NoiseState? Noise = null,
    bool? AdaptiveAnc = null,
    SpatialState? Spatial = null,
    SceneState? Scene = null,
    GestureMap? Gestures = null)
{
    public static readonly BudsState Empty = new();

    /// <summary>Folds setting records in. Unknown IDs are ignored; a malformed value keeps the old one.</summary>
    public BudsState Apply(IReadOnlyDictionary<ushort, byte[]> records)
    {
        var state = this;
        foreach (var (id, value) in records)
        {
            try
            {
                state = id switch
                {
                    SettingIds.LowLatency => state with { LowLatency = Codecs.ParseBool(value) },
                    SettingIds.DualConnection => state with { DualConnection = Codecs.ParseBool(value) },
                    SettingIds.AdaptiveAnc => state with { AdaptiveAnc = Codecs.ParseBool(value) },
                    SettingIds.AutoAnswer => state with { AutoAnswer = Codecs.ParseBool(value) },
                    SettingIds.AdaptiveSound => state with { AdaptiveSound = Codecs.ParseBool(value) },
                    SettingIds.PersonalizedAnc => state with { PersonalizedAnc = Codecs.ParseBool(value) },
                    SettingIds.FitResult => state with { Fit = FitResult.Parse(value) },
                    SettingIds.FindBuds => state with { Finding = FindState.Parse(value) },
                    SettingIds.EqPreset when value.Length == 1 => state with { EqPreset = value[0] },
                    SettingIds.Noise => state with { Noise = Codecs.ParseNoise(value) },
                    SettingIds.SpatialRead or SettingIds.SpatialWrite => state with { Spatial = Codecs.ParseSpatial(value) },
                    SettingIds.Scene => state with { Scene = Codecs.ParseScene(value) },
                    SettingIds.Touch => state with { Gestures = Merge(state.Gestures, Codecs.ParseGestures(value)) },
                    _ => state,
                };
            }
            catch (FormatException)
            {
                // Keep the previous value.
            }
        }
        return state == this ? this : state;
    }

    private static GestureMap Merge(GestureMap? old, GestureMap update)
    {
        var map = old is null ? new Dictionary<byte, (byte, byte)>() : new Dictionary<byte, (byte, byte)>(old.Map);
        foreach (var (gesture, (left, right)) in update.Map)
        {
            map.TryGetValue(gesture, out var current);
            map[gesture] = (left == Codecs.Unchanged && old is not null ? current.Item1 : left,
                            right == Codecs.Unchanged && old is not null ? current.Item2 : right);
        }
        return new GestureMap(map);
    }
}
