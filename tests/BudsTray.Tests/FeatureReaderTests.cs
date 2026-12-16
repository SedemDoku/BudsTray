using System.Diagnostics;
using BudsTray.Core.Features;

namespace BudsTray.Tests;

public class FeatureReaderTests
{
    [Fact]
    public async Task ReadAll_HidesRejectedAndSilent()
    {
        var buds = new FakeBuds();
        buds.Configs[SettingIds.LowLatency] = [0x01];
        buds.Configs[SettingIds.DualConnection] = [0x01];
        buds.Reject(SettingIds.SpatialRead, 0x02);
        buds.Silence(SettingIds.Scene);
        await using var session = await BudsSessionTests.Open(buds);

        var watch = Stopwatch.StartNew();
        var state = await FeatureReader.ReadAllAsync(session, CancellationToken.None);

        Assert.True(state.LowLatency);
        Assert.True(state.DualConnection);
        Assert.Null(state.Spatial);
        Assert.Null(state.Scene);
        Assert.Null(state.Noise);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task ReadAll_ParsesIdentity()
    {
        await using var session = await BudsSessionTests.Open(new FakeBuds());
        var state = await FeatureReader.ReadAllAsync(session, CancellationToken.None);
        Assert.Equal((ushort)0x509D, state.Info!.Pid);
        Assert.Equal(90, state.Battery!.Left!.Value.Percent);
    }

    [Fact]
    public void ReadIds_CoverEverySetting() =>
        Assert.Equal(
            new ushort[] { SettingIds.Touch, SettingIds.DualConnection, SettingIds.FitResult, SettingIds.EqPreset, SettingIds.Noise,
                           SettingIds.SpatialRead, SettingIds.AdaptiveAnc, SettingIds.LowLatency, SettingIds.Scene,
                           SettingIds.AutoAnswer, SettingIds.AdaptiveSound, SettingIds.PersonalizedAnc },
            FeatureReader.ReadIds);
}
