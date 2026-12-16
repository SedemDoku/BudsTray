using BudsTray.Core.Features;

namespace BudsTray.Tests;

public class PanelRowsTests
{
    [Fact]
    public void Rows_OnlyForAnsweredSettings()
    {
        var state = BudsState.Empty with { LowLatency = false, EqPreset = 0 };
        Assert.Equal(new[] { PanelRow.GameMode, PanelRow.Eq }, PanelRows.For(state));
    }

    [Fact]
    public void Rows_AllInSpecOrder()
    {
        var state = BudsState.Empty with
        {
            Noise = new NoiseState(1, 5), AdaptiveAnc = false, LowLatency = true, DualConnection = true, EqPreset = 5,
            Spatial = new SpatialState(true, 0, false, false), Scene = new SceneState(true, 1), EarDetectionRaw = [0, 0],
            Gestures = new GestureMap(new Dictionary<byte, (byte, byte)> { [4] = (1, 1) }),
        };
        Assert.Equal(
            new[] { PanelRow.Noise, PanelRow.GameMode, PanelRow.Eq, PanelRow.Spatial, PanelRow.Scene, PanelRow.DualConnection, PanelRow.EarDetection, PanelRow.Touch },
            PanelRows.For(state));
    }

    [Fact]
    public void LevelChoices_PerNoiseMode()
    {
        Assert.Equal(20, PanelRows.LevelChoices(SettingIds.NoiseAnc).Count);
        Assert.Equal(new[] { "Standard", "Voice", "Ambient" }, PanelRows.LevelChoices(SettingIds.NoiseTransparency).Select(c => c.Name));
        Assert.Empty(PanelRows.LevelChoices(SettingIds.NoiseOff));
    }

    [Fact]
    public void ActionChoices_IncludeCurrentEvenIfNotAllowed()
    {
        var choices = PanelRows.ActionChoices(gesture: 3, current: 1);
        Assert.Equal(new byte[] { 0, 6, 1 }, choices.Select(c => c.Value));
        Assert.Equal(new byte[] { 0, 6 }, PanelRows.ActionChoices(3, 6).Select(c => c.Value));
    }

    [Fact]
    public void EqChoices_ShowCustomOnlyWhenCurrent()
    {
        Assert.DoesNotContain(PanelRows.EqChoices(0), c => c.Value == SettingIds.CustomEq);
        Assert.Contains(PanelRows.EqChoices(SettingIds.CustomEq), c => c.Name == "Custom");
    }

    [Fact]
    public void EarDetectionLabel() => Assert.Equal("raw: 00 00 (unconfirmed)", PanelRows.EarDetectionLabel([0, 0]));
}
