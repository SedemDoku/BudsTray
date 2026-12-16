using BudsTray.Core;
using BudsTray.Core.Features;

namespace BudsTray.Tests;

/// <summary>Spatial audio as the phone sets it (capture 16 Dec, 11:51): on = 03, off = 02, never 01/00.</summary>
public class SpatialTests
{
    private static async Task<(FakeBuds Buds, BudsController C)> Start(byte reported, bool dropsPreference = false)
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        buds.Configs[SettingIds.SpatialRead] = [reported];
        buds.SpatialReadDropsPreference = dropsPreference;
        return (buds, await FlyoutViewModelTests.Connected(buds));
    }

    private static byte LastSpatialWrite(FakeBuds buds) =>
        buds.SentWith(0xF2).Last(f => ((f.Payload[2] << 8) | f.Payload[3]) == SettingIds.SpatialWrite).Payload[4];

    [Fact]
    public async Task On_And_Off_SendWhatThePhoneSends()
    {
        var (buds, c) = await Start(0x00); // the buds reported 00 before the phone touched it
        await using var _ = c;
        Assert.Equal(CommandResult.Ok, await c.SetSpatialAsync(c.State.Spatial! with { Enabled = true }));
        Assert.Equal(0x03, LastSpatialWrite(buds));
        Assert.Equal(CommandResult.Ok, await c.SetSpatialAsync(c.State.Spatial! with { Enabled = false }));
        Assert.Equal(0x02, LastSpatialWrite(buds));
    }

    [Fact]
    public async Task HeadTracking_KeepsThePhonesPreference()
    {
        var (buds, c) = await Start(0x03);
        await using var _ = c;
        Assert.Equal(CommandResult.Ok, await c.SetSpatialAsync(c.State.Spatial! with { HeadTracking = true }));
        Assert.Equal(0x0B, LastSpatialWrite(buds));
    }

    [Fact]
    public async Task ReadBack_DoesNotDependOnThePreferenceBits()
    {
        var (_, c) = await Start(0x00, dropsPreference: true);
        await using var __ = c;
        Assert.Equal(CommandResult.Ok, await c.SetSpatialAsync(c.State.Spatial! with { Enabled = true }));
        Assert.True(c.State.Spatial!.Enabled);
    }
}
