namespace BudsTray.Core.Features;

/// <summary>Noise control: Mode 0 off, 1 ANC, 2 transparency; Level depends on the mode.</summary>
public sealed record NoiseState(byte Mode, byte Level);

public sealed record SpatialState(bool Enabled, byte Preference, bool HeadTracking, bool VirtualSurround);

public sealed record SceneState(bool Enabled, byte Scene);

public enum Side { Left, Right }

/// <summary>Gesture type → action per bud.</summary>
public sealed record GestureMap(IReadOnlyDictionary<byte, (byte Left, byte Right)> Map)
{
    public bool Equals(GestureMap? other) =>
        other is not null && Map.Count == other.Map.Count &&
        Map.All(kv => other.Map.TryGetValue(kv.Key, out var v) && v == kv.Value);

    public override int GetHashCode() => Map.Count;
}

/// <summary>Value formats for each setting, as MiBudsClient decodes them.</summary>
public static class Codecs
{
    public const byte NoiseModeOpcode = 0x08;
    public const byte Unchanged = 0xFF;

    public static bool ParseBool(byte[] v) => v is [0x00] ? false : v is [0x01] ? true : throw new FormatException("Not a 00/01 switch value");

    public static byte[] Bool(bool b) => [b ? (byte)1 : (byte)0];

    public static NoiseState ParseNoise(byte[] v) =>
        v.Length >= 2 ? new NoiseState(v[0], v[1]) : throw new FormatException("Noise value too short");

    public static (byte Opcode, byte[] Payload) NoiseModeCommand(byte mode)
    {
        if (mode > 2) throw new ArgumentOutOfRangeException(nameof(mode), "Noise mode is 0, 1 or 2");
        return (NoiseModeOpcode, [2, 4, mode]);
    }

    /// <summary>Ear detection uses the switch command, like noise mode: [02, 06, 00 on / 01 off].</summary>
    public static (byte Opcode, byte[] Payload) EarDetectionCommand(bool on) =>
        (SettingIds.SwitchSetOpcode, [2, SettingIds.SwitchEarDetection, (byte)(on ? 0 : 1)]);

    /// <summary>The switch list from opcode 09: records of [len, type, value...], where len counts the type byte.</summary>
    public static Dictionary<byte, byte[]> ParseSwitches(ReadOnlySpan<byte> data)
    {
        var switches = new Dictionary<byte, byte[]>();
        for (var i = 0; i < data.Length;)
        {
            var len = data[i];
            if (len < 1 || i + 1 + len > data.Length) throw new FormatException("Truncated switch record");
            switches[data[i + 1]] = data.Slice(i + 2, len - 1).ToArray();
            i += 1 + len;
        }
        return switches;
    }

    public static readonly byte[] AllSwitches = [0xFF, 0xFF, 0xFF, 0xFF];

    public static byte[] FindBuds(BudSide side, bool on) => [(byte)(on ? 1 : 0), (byte)side];

    public static byte[] NoiseLevelValue(byte mode, byte level) => [mode, level];

    public static SpatialState ParseSpatial(byte[] v)
    {
        if (v.Length < 1) throw new FormatException("Empty spatial value");
        var b = v[0];
        return new SpatialState((b & 0x01) != 0, (byte)((b >> 1) & 0x03), (b & 0x08) != 0, (b & 0x10) != 0);
    }

    public static byte[] Spatial(SpatialState s) =>
    [
        (byte)((s.VirtualSurround ? 0x10 : 0) | (s.HeadTracking ? 0x08 : 0) | ((s.Preference & 0x03) << 1) | (s.Enabled ? 0x01 : 0)),
    ];

    public static SceneState ParseScene(byte[] v)
    {
        if (v.Length < 1) throw new FormatException("Empty scene value");
        return new SceneState(v[0] == 1, v.Length > 1 ? v[1] : (byte)255);
    }

    public static byte[] Scene(SceneState s) => s.Enabled ? [1, s.Scene] : [0];

    public static GestureMap ParseGestures(byte[] v)
    {
        if (v.Length == 0 || v.Length % 3 != 0) throw new FormatException("Touch value must be groups of 3 bytes");
        var map = new Dictionary<byte, (byte, byte)>();
        for (var i = 0; i < v.Length; i += 3) map[v[i]] = (v[i + 1], v[i + 2]);
        return new GestureMap(map);
    }

    /// <summary>Sets one side; the other side is sent as 0xFF (leave unchanged).</summary>
    public static byte[] Gesture(byte gesture, Side side, byte action) =>
        side == Side.Left ? [gesture, action, Unchanged] : [gesture, Unchanged, action];
}
