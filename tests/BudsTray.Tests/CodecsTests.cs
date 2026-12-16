using BudsTray.Core.Features;

namespace BudsTray.Tests;

public class CodecsTests
{
    [Fact]
    public void ParseBool_Golden()
    {
        Assert.False(Codecs.ParseBool([0x00]));
        Assert.True(Codecs.ParseBool([0x01]));
        Assert.Throws<FormatException>(() => Codecs.ParseBool([0x02]));
        Assert.Throws<FormatException>(() => Codecs.ParseBool([]));
        Assert.Equal(new byte[] { 0x01 }, Codecs.Bool(true));
    }

    [Fact]
    public void NoiseModeCommand_Anc()
    {
        var (opcode, payload) = Codecs.NoiseModeCommand(1);
        Assert.Equal(0x08, opcode);
        Assert.Equal(Hex.Parse("02 04 01"), payload);
        Assert.Throws<ArgumentOutOfRangeException>(() => Codecs.NoiseModeCommand(3));
    }

    [Fact]
    public void NoiseLevelValue() => Assert.Equal(Hex.Parse("01 0A"), Codecs.NoiseLevelValue(1, 10));

    [Fact]
    public void ParseNoise_ModeAndLevel()
    {
        Assert.Equal(new NoiseState(1, 7), Codecs.ParseNoise(Hex.Parse("01 07")));
        Assert.Equal(new NoiseState(2, 1), Codecs.ParseNoise(Hex.Parse("02 01 00 00")));
        Assert.Throws<FormatException>(() => Codecs.ParseNoise([0x01]));
    }

    [Fact]
    public void Spatial_RoundTrip_AllBits()
    {
        for (var b = 0; b <= 0x1F; b++)
            Assert.Equal(new[] { (byte)b }, Codecs.Spatial(Codecs.ParseSpatial([(byte)b])));
        Assert.Equal(new SpatialState(true, 1, true, false), Codecs.ParseSpatial([0x0B]));
    }

    [Fact]
    public void Scene_Encode()
    {
        Assert.Equal(Hex.Parse("01 03"), Codecs.Scene(new SceneState(true, 3)));
        Assert.Equal(Hex.Parse("00"), Codecs.Scene(new SceneState(false, 3)));
        Assert.Equal(new SceneState(true, 2), Codecs.ParseScene(Hex.Parse("01 02")));
        Assert.Equal(new SceneState(false, 255), Codecs.ParseScene(Hex.Parse("00")));
    }

    [Fact]
    public void Gesture_EncodeLeftDoubleTap()
    {
        Assert.Equal(Hex.Parse("01 01 FF"), Codecs.Gesture(1, Side.Left, 1));
        Assert.Equal(Hex.Parse("03 FF 06"), Codecs.Gesture(3, Side.Right, 6));
    }

    [Fact]
    public void ParseGestures_Groups()
    {
        var map = Codecs.ParseGestures(Hex.Parse("04 01 01 01 03 03 03 06 06"));
        Assert.Equal((Left: (byte)1, Right: (byte)1), map.Map[4]);
        Assert.Equal((Left: (byte)6, Right: (byte)6), map.Map[3]);
        Assert.All(map.Map.Keys, k => Assert.Contains(k, SettingIds.Gestures.Keys));
        Assert.Throws<FormatException>(() => Codecs.ParseGestures(Hex.Parse("04 01")));
    }

    [Fact]
    public void AllowedActions_PerSpec()
    {
        Assert.Equal(new byte[] { 8, 2, 3, 4, 5, 1 }, SettingIds.AllowedActions[1]);
        Assert.Equal(new byte[] { 0, 6 }, SettingIds.AllowedActions[3]);
        Assert.Equal(new byte[] { 11, 8 }, SettingIds.AllowedActions[5]);
        Assert.Equal(new byte[] { 0, 5, 6, 1 }, SettingIds.EqPresets.Keys.ToArray());
    }
}
