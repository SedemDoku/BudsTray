using BudsTray.Core.Features;

namespace BudsTray;

public enum PanelRow { Noise, GameMode, Eq, Spatial, Scene, DualConnection, EarDetection, Touch }

public sealed record Choice(byte Value, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Which panel rows show, and the choices in each list. Pure, so it can be tested without a window.</summary>
public static class PanelRows
{
    public static IReadOnlyList<PanelRow> For(BudsState s)
    {
        var rows = new List<PanelRow>();
        if (s.Noise is not null) rows.Add(PanelRow.Noise);
        if (s.LowLatency is not null) rows.Add(PanelRow.GameMode);
        if (s.EqPreset is not null) rows.Add(PanelRow.Eq);
        if (s.Spatial is not null) rows.Add(PanelRow.Spatial);
        if (s.Scene is not null) rows.Add(PanelRow.Scene);
        if (s.DualConnection is not null) rows.Add(PanelRow.DualConnection);
        if (s.EarDetectionRaw is not null) rows.Add(PanelRow.EarDetection);
        if (s.Gestures is { Map.Count: > 0 }) rows.Add(PanelRow.Touch);
        return rows;
    }

    public static IReadOnlyList<Choice> LevelChoices(byte noiseMode) => noiseMode switch
    {
        SettingIds.NoiseAnc => SettingIds.AncLevels.Select(l => new Choice(l, (l + 1).ToString())).ToList(),
        SettingIds.NoiseTransparency => SettingIds.TransparencyLevels.Select(kv => new Choice(kv.Key, kv.Value)).ToList(),
        _ => [],
    };

    public static IReadOnlyList<Choice> EqChoices(byte current)
    {
        var list = SettingIds.EqPresets.Select(kv => new Choice(kv.Key, kv.Value)).ToList();
        if (!SettingIds.EqPresets.ContainsKey(current)) list.Add(new Choice(current, SettingIds.EqName(current)));
        return list;
    }

    public static IReadOnlyList<Choice> SceneChoices() =>
        SettingIds.Scenes.Select(kv => new Choice(kv.Key, kv.Value)).ToList();

    /// <summary>Allowed actions for the gesture, plus whatever the buds report now (so nothing is hidden).</summary>
    public static IReadOnlyList<Choice> ActionChoices(byte gesture, byte current)
    {
        var allowed = SettingIds.AllowedActions.TryGetValue(gesture, out var a) ? a : [];
        var values = allowed.Contains(current) ? allowed : [.. allowed, current];
        return values.Select(v => new Choice(v, SettingIds.ActionName(v))).ToList();
    }

    public static string EarDetectionLabel(byte[] raw) =>
        $"raw: {Convert.ToHexString(raw).Chunk(2).Select(c => new string(c)).Aggregate((x, y) => x + " " + y)} (unconfirmed)";
}
