using BudsTray.Core.Features;

namespace BudsTray.Tests;

public class BudsStateTests
{
    private static Dictionary<ushort, byte[]> R(ushort id, params byte[] value) => new() { [id] = value };

    [Fact]
    public void Apply_NoticeF4_IgnoresUnknown() =>
        Assert.Same(BudsState.Empty, BudsState.Empty.Apply(R(SettingIds.Wear, 0x00)));

    [Fact]
    public void Apply_UpdatesLowLatency() =>
        Assert.True(BudsState.Empty.Apply(R(SettingIds.LowLatency, 0x01)).LowLatency);

    [Fact]
    public void Apply_MalformedKeepsOld()
    {
        var state = BudsState.Empty with { LowLatency = true };
        Assert.True(state.Apply(R(SettingIds.LowLatency, 0x07)).LowLatency);
    }

    [Fact]
    public void Apply_ReadsEveryKnownSetting()
    {
        var records = new Dictionary<ushort, byte[]>
        {
            [SettingIds.DualConnection] = [0x01],
            [SettingIds.FitResult] = [0x00, 0x00],
            [SettingIds.EqPreset] = [0x05],
            [SettingIds.Noise] = [0x01, 0x07],
            [SettingIds.AdaptiveAnc] = [0x00],
            [SettingIds.SpatialRead] = [0x09],
            [SettingIds.Scene] = [0x01, 0x04],
            [SettingIds.Touch] = [0x04, 0x01, 0x01],
        };
        var s = BudsState.Empty.Apply(records);
        Assert.True(s.DualConnection);
        Assert.Equal(new FitResult(FitStatus.NotTested, FitStatus.NotTested), s.Fit); // 0x0006 is the fit result, not ear detection
        Assert.Equal((byte)5, s.EqPreset);
        Assert.Equal(new NoiseState(1, 7), s.Noise);
        Assert.False(s.AdaptiveAnc);
        Assert.Equal(new SpatialState(true, 0, true, false), s.Spatial);
        Assert.Equal(new SceneState(true, 4), s.Scene);
        Assert.Equal((Left: (byte)1, Right: (byte)1), s.Gestures!.Map[4]);
    }

    [Fact]
    public void Apply_SpatialWriteIdAlsoUpdatesSpatial() =>
        Assert.Equal(new SpatialState(true, 0, false, false), BudsState.Empty.Apply(R(SettingIds.SpatialWrite, 0x01)).Spatial);

    [Fact]
    public void Apply_GestureMergesIntoExistingMap()
    {
        var state = BudsState.Empty.Apply(R(SettingIds.Touch, 0x04, 0x01, 0x01, 0x01, 0x03, 0x03));
        var merged = state.Apply(R(SettingIds.Touch, 0x01, 0x05, 0xFF));
        Assert.Equal((Left: (byte)1, Right: (byte)1), merged.Gestures!.Map[4]);
        Assert.Equal((Left: (byte)5, Right: (byte)3), merged.Gestures.Map[1]);
    }
}
