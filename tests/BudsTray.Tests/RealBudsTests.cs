using BudsTray.Core.Features;
using BudsTray.Core.Protocol;

namespace BudsTray.Tests;

/// <summary>Values read from the owner's REDMI Buds 6 Pro (509D, fw 1.1.9.9) on 2026-12-16; see Fixtures/probe-2026-12-16.txt.</summary>
public class RealBudsTests
{
    public const string IdentityFields = "11005245444D49204275647320362050726F0501119911990202DA05032717509D020401020500030611990208010407DADA5A020D01020E03020F01";

    public static readonly Dictionary<ushort, byte[]> Settings = new()
    {
        [SettingIds.Touch] = Hex.Parse("04 08 08 01 01 01 02 03 03 03 06 06 05 0B 0B"),
        [SettingIds.DualConnection] = Hex.Parse("01"),
        [SettingIds.FitResult] = Hex.Parse("00 00"),
        [SettingIds.EqPreset] = Hex.Parse("00"),
        [SettingIds.Noise] = Hex.Parse("01 07"),
        [SettingIds.SpatialRead] = Hex.Parse("00"),
        [SettingIds.AdaptiveAnc] = Hex.Parse("01"),
        [SettingIds.LowLatency] = Hex.Parse("00"),
        [SettingIds.Scene] = Hex.Parse("00 01"),
    };

    [Fact]
    public void Identity_RealReply()
    {
        var info = TargetInfo.ParseFields(Hex.Parse(IdentityFields));
        Assert.Equal("REDMI Buds 6 Pro", info.Name);
        Assert.Equal((ushort)0x509D, info.Pid);
        Assert.Equal("1.1.9.9", info.Firmware);
        Assert.Equal(new BatteryLevel(90, true), info.Battery!.Left);
        Assert.Equal(new BatteryLevel(90, false), info.Battery.Case);
    }

    [Fact]
    public void Settings_RealValues_DecodeToExpectedState()
    {
        var s = BudsState.Empty.Apply(Settings);
        Assert.Equal(new NoiseState(SettingIds.NoiseAnc, 7), s.Noise);
        Assert.True(s.AdaptiveAnc);
        Assert.False(s.LowLatency);
        Assert.True(s.DualConnection);
        Assert.Equal((byte)0, s.EqPreset);
        Assert.Equal(new SpatialState(false, 0, false, false), s.Spatial);
        Assert.Equal(new SceneState(false, 1), s.Scene);
        Assert.Equal(new FitResult(FitStatus.NotTested, FitStatus.NotTested), s.Fit); // 0x0006 is the fit result, not ear detection
        Assert.Equal(5, s.Gestures!.Map.Count);
        Assert.Equal((Left: (byte)8, Right: (byte)8), s.Gestures.Map[4]);
        Assert.Equal((Left: (byte)11, Right: (byte)11), s.Gestures.Map[5]);
    }

    [Fact]
    public void Settings_RealValues_ShowEveryPanelRow() =>
        Assert.Equal(8, BudsTray.PanelRows.For(BudsState.Empty.Apply(Settings) with { EarDetection = true }).Count); // ear detection comes from the switch list (opcode 09)

    [Fact]
    public void Gestures_RealValues_AreAllOfferedChoices()
    {
        foreach (var (gesture, (left, right)) in BudsState.Empty.Apply(Settings).Gestures!.Map)
        {
            Assert.Contains(left, SettingIds.AllowedActions[gesture]);
            Assert.Contains(right, SettingIds.AllowedActions[gesture]);
        }
    }
}
