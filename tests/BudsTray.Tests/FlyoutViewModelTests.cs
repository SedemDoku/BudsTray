using BudsTray.Core;
using BudsTray.Core.Features;
using BudsTray.Core.Transport;
using BudsTray.ViewModels;

namespace BudsTray.Tests;

public class FlyoutViewModelTests
{
    internal static FakeBuds AllSettings()
    {
        var buds = new FakeBuds();
        buds.Configs[SettingIds.LowLatency] = [0x01];
        buds.Configs[SettingIds.DualConnection] = [0x00];
        buds.Configs[SettingIds.FitResult] = [0x00, 0x00];
        buds.Configs[SettingIds.EqPreset] = [0x05];
        buds.Configs[SettingIds.Noise] = [0x01, 0x07];
        buds.Configs[SettingIds.AdaptiveAnc] = [0x00];
        buds.Configs[SettingIds.SpatialRead] = [0x09];
        buds.Configs[SettingIds.Scene] = [0x01, 0x02];
        buds.Configs[SettingIds.Touch] = [0x04, 0x01, 0x01, 0x01, 0x03, 0x03, 0x03, 0x06, 0x06];
        return buds;
    }

    internal static async Task<BudsController> Connected(FakeBuds buds)
    {
        var controller = new BudsController(_ => buds, () => [new PairedBuds(1, "REDMI Buds 6 Pro", true)], TimeProvider.System, null)
        {
            CommandTimeout = TimeSpan.FromMilliseconds(500),
        };
        _ = controller.RunAsync(CancellationToken.None);
        await Until(() => controller.Status == ConnectionStatus.Connected && controller.State.Gestures is not null, "connected");
        return controller;
    }

    internal static async Task Until(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out waiting for: {what}");
            await Task.Delay(10);
        }
    }

    private static FlyoutViewModel Vm(BudsController c)
    {
        var vm = new FlyoutViewModel(c, a => a());
        vm.Refresh();
        return vm;
    }

    private static TileViewModel Tile(FlyoutViewModel vm, TileKind kind) => vm.Tiles.Single(t => t.Kind == kind);

    [Fact]
    public async Task Maps_AllSettings()
    {
        await using var c = await Connected(AllSettings());
        var vm = Vm(c);

        Assert.True(vm.IsConnected);
        Assert.Equal("Connected", vm.StatusText);
        Assert.False(string.IsNullOrEmpty(vm.Name));
        Assert.Equal("90", vm.Left.Text);
        Assert.Equal(BatteryLevelKind.Good, vm.Left.Level);
        Assert.Equal("--", vm.Case.Text);
        Assert.Equal(BatteryLevelKind.Unknown, vm.Case.Level);

        Assert.True(vm.HasNoise);
        Assert.Equal(SettingIds.NoiseAnc, vm.NoiseMode);
        Assert.True(vm.HasLevel);
        Assert.Equal(19, vm.LevelMax);
        Assert.Equal(7, vm.LevelIndex);
        Assert.Equal("Level 8", vm.LevelText);
        Assert.True(vm.ShowAdaptive);
        Assert.False(vm.AdaptiveOn);

        var game = Tile(vm, TileKind.GameMode);
        Assert.True(game.IsVisible && game.IsOn && game.IsEnabled);
        Assert.Equal("Low latency", game.Status);
        var spatial = Tile(vm, TileKind.Spatial);
        Assert.True(spatial.IsOn);
        Assert.Equal("On · head tracking", spatial.Status);
        Assert.True(vm.HeadTracking);
        var two = Tile(vm, TileKind.TwoDevices);
        Assert.False(two.IsOn);
        Assert.Equal("Off", two.Status);
        var ear = Tile(vm, TileKind.EarDetection);
        Assert.True(ear.IsVisible);
        Assert.True(ear.IsEnabled);
        Assert.True(ear.IsOn); // switch type 6 = 00 means on
        Assert.Equal("On", ear.Status);

        Assert.True(vm.HasEq);
        Assert.Equal("Bass boost", vm.EqSelected?.Name);
        Assert.True(vm.HasScene);
        Assert.Equal("Music", vm.SceneSelected?.Name);
        Assert.True(vm.HasTouch);
        Assert.StartsWith("Firmware ", vm.Firmware);
    }

    [Theory]
    [InlineData(100, BatteryLevelKind.Good)]
    [InlineData(40, BatteryLevelKind.Good)]
    [InlineData(39, BatteryLevelKind.Low)]
    [InlineData(20, BatteryLevelKind.Low)]
    [InlineData(19, BatteryLevelKind.Critical)]
    [InlineData(0, BatteryLevelKind.Critical)]
    public void Battery_Thresholds(int percent, BatteryLevelKind expected) =>
        Assert.Equal(expected, BatteryViewModel.Classify(percent));

    [Fact]
    public async Task Transparency_LevelText_IsName()
    {
        var buds = AllSettings();
        buds.Configs[SettingIds.Noise] = [0x02, 0x01];
        await using var c = await Connected(buds);
        var vm = Vm(c);
        Assert.Equal("Voice", vm.LevelText);
        Assert.Equal(2, vm.LevelMax);
        Assert.False(vm.ShowAdaptive);
    }

    [Fact]
    public async Task NoiseOff_HasNoLevel()
    {
        var buds = AllSettings();
        buds.Configs[SettingIds.Noise] = [0x00, 0x00];
        await using var c = await Connected(buds);
        Assert.False(Vm(c).HasLevel);
    }

    [Fact]
    public async Task ToggleGameMode_WritesAndReadsBack()
    {
        var buds = AllSettings();
        await using var c = await Connected(buds);
        var vm = Vm(c);
        await vm.ToggleTileAsync(Tile(vm, TileKind.GameMode));
        Assert.Equal([0x00], buds.Configs[SettingIds.LowLatency]);
        Assert.False(Tile(vm, TileKind.GameMode).IsOn);
        Assert.Null(vm.ToastTitle);
    }

    [Fact]
    public async Task RejectedCommand_ShowsToast()
    {
        var buds = AllSettings();
        await using var c = await Connected(buds);
        buds.Reject(SettingIds.LowLatency, 0x03);
        var vm = Vm(c);
        await vm.ToggleTileAsync(Tile(vm, TileKind.GameMode));
        Assert.Equal("Game mode didn't change", vm.ToastTitle);
        Assert.Equal("The buds refused it. Your setting is unchanged.", vm.ToastDetail);
        Assert.True(Tile(vm, TileKind.GameMode).IsOn);
        vm.DismissToast();
        Assert.Null(vm.ToastTitle);
    }

    [Fact]
    public async Task EarDetectionTile_DoesNothing()
    {
        var buds = AllSettings();
        await using var c = await Connected(buds);
        var vm = Vm(c);
        var before = buds.SentWith(0xF2).Count;
        await vm.ToggleTileAsync(Tile(vm, TileKind.EarDetection));
        Assert.Equal(before, buds.SentWith(0xF2).Count);
    }

    [Fact]
    public async Task CommitLevel_WritesChosenLevel()
    {
        var buds = AllSettings();
        await using var c = await Connected(buds);
        var vm = Vm(c);
        await vm.CommitLevelAsync(12);
        Assert.Equal([0x01, 0x0C], buds.Configs[SettingIds.Noise]);
        Assert.Equal("Level 13", vm.LevelText);
    }

    [Fact]
    public async Task Gestures_FollowSelectedSide()
    {
        var buds = AllSettings();
        buds.Configs[SettingIds.Touch] = [0x04, 0x08, 0x03, 0x01, 0x01, 0x01];
        await using var c = await Connected(buds);
        var vm = Vm(c);
        Assert.Equal(["Single tap", "Double tap"], vm.GestureRows.Select(r => r.Name));
        Assert.Equal("Unassigned", vm.GestureRows[0].Selected?.Name);
        vm.TouchSide = Side.Right;
        Assert.Equal("Next track", vm.GestureRows[0].Selected?.Name);
    }

    [Fact]
    public async Task NotConnected_ShowsStatus()
    {
        var c = new BudsController(_ => new FakeBuds(), () => [], TimeProvider.System, null);
        var vm = Vm(c);
        Assert.False(vm.IsConnected);
        Assert.Equal("Take your buds out of the case", vm.OfflineTitle);
        Assert.All(vm.Tiles, t => Assert.False(t.IsVisible));
        Assert.False(vm.HasNoise);
        await c.DisposeAsync();
    }

    [Fact]
    public async Task Disconnect_OnTouchPage_ReturnsToMain()
    {
        var buds = AllSettings();
        await using var c = await Connected(buds);
        var vm = Vm(c);
        vm.Page = FlyoutPage.Touch;
        buds.Drop();
        await Until(() => c.Status != ConnectionStatus.Connected, "disconnect");
        vm.Refresh();
        Assert.Equal(FlyoutPage.Main, vm.Page);
        Assert.Empty(vm.GestureRows);
    }
}
