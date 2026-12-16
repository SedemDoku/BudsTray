namespace BudsTray.Core.Features;

/// <summary>Setting IDs on the wire and the fixed value tables for REDMI Buds 6 Pro.</summary>
public static class SettingIds
{
    public const ushort Touch = 0x0002;
    public const ushort DualConnection = 0x0004;
    public const ushort EarDetection = 0x0006;
    public const ushort EqPreset = 0x0007;
    public const ushort Noise = 0x000B;
    public const ushort Wear = 0x000C;
    public const ushort SpatialWrite = 0x001D;
    public const ushort SpatialRead = 0x001E;
    public const ushort AdaptiveAnc = 0x0025;
    public const ushort LowLatency = 0x002F;
    public const ushort Scene = 0x0036;

    public const byte CustomEq = 10;

    /// <summary>Presets offered in the menu, in order. 10 (Custom) is shown only when it is current.</summary>
    public static readonly IReadOnlyDictionary<byte, string> EqPresets = new Dictionary<byte, string>
    {
        [0] = "Default", [5] = "Bass boost", [6] = "Treble boost", [1] = "Vocal",
    };

    public static string EqName(byte preset) =>
        EqPresets.TryGetValue(preset, out var name) ? name : preset == CustomEq ? "Custom" : $"Preset {preset}";

    public const byte NoiseOff = 0, NoiseAnc = 1, NoiseTransparency = 2;

    public static readonly IReadOnlyList<byte> AncLevels = Enumerable.Range(0, 20).Select(i => (byte)i).ToArray();

    public static readonly IReadOnlyDictionary<byte, string> TransparencyLevels = new Dictionary<byte, string>
    {
        [0] = "Standard", [1] = "Voice", [2] = "Ambient",
    };

    public static readonly IReadOnlyDictionary<byte, string> Scenes = new Dictionary<byte, string>
    {
        [1] = "Standard", [2] = "Music", [3] = "Video", [4] = "Game", [5] = "Audiobook",
    };

    public static readonly IReadOnlyDictionary<byte, string> Gestures = new Dictionary<byte, string>
    {
        [4] = "Single tap", [1] = "Double tap", [2] = "Triple tap", [3] = "Long press", [5] = "Swipe",
    };

    /// <summary>Global o76 catalog lists; unconfirmed for the China model until a phone capture confirms them.</summary>
    public static readonly IReadOnlyDictionary<byte, byte[]> AllowedActions = new Dictionary<byte, byte[]>
    {
        [4] = [8, 2, 3, 4, 5, 1],
        [1] = [8, 2, 3, 4, 5, 1],
        [2] = [8, 2, 3, 4, 5, 1],
        [3] = [0, 6],
        [5] = [11, 8],
    };

    public static readonly IReadOnlyDictionary<byte, string> Actions = new Dictionary<byte, string>
    {
        [0] = "Voice assistant", [1] = "Play / pause", [2] = "Previous track", [3] = "Next track",
        [4] = "Volume up", [5] = "Volume down", [6] = "Noise control", [7] = "Game mode",
        [8] = "Unassigned", [11] = "Volume control",
    };

    public static string ActionName(byte action) => Actions.TryGetValue(action, out var name) ? name : $"Action {action}";

    public static string Name(ushort id) => id switch
    {
        Touch => "Touch",
        DualConnection => "DualConnection",
        EarDetection => "EarDetection",
        EqPreset => "EqPreset",
        Noise => "Noise",
        Wear => "Wear",
        SpatialWrite => "SpatialWrite",
        SpatialRead => "Spatial",
        AdaptiveAnc => "AdaptiveAnc",
        LowLatency => "LowLatency",
        Scene => "Scene",
        _ => "",
    };
}
