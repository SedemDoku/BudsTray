using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using BudsTray.Core;
using BudsTray.Core.Features;
using BudsTray.Core.Transport;
using BudsTray.Themes;
using BudsTray.ViewModels;
using BudsTray.Views;

namespace BudsTray.Tests;

/// <summary>The five small issues left after the UI review.</summary>
public class UiMinorTests
{
    [Fact]
    public async Task StatusDot_FollowsLiveThemeSwitch()
    {
        await using var c = await FlyoutViewModelTests.Connected(FlyoutViewModelTests.AllSettings());
        WpfHost.Run(() =>
        {
            ThemeManager.Apply(Application.Current, dark: true);
            var vm = new FlyoutViewModel(c, a => a());
            vm.Refresh();
            var view = new FlyoutView { DataContext = vm };
            var host = new Window { Content = view }; // theme changes reach elements through their window, as in the app
            var dot = (Ellipse)view.FindName("StatusDot");
            Assert.Equal("#FF6CCB5F", ((SolidColorBrush)dot.Fill).Color.ToString());
            ThemeManager.Apply(Application.Current, dark: false);
            Assert.Equal("#FF0F7B0F", ((SolidColorBrush)dot.Fill).Color.ToString());
            ThemeManager.Apply(Application.Current, dark: true);
            host.Close();
        });
    }

    [Fact]
    public async Task Connecting_ShowsConnectingText_NotTakeOutOfCase()
    {
        var buds = new FakeBuds(silentAuth: true); // stays in the handshake
        await using var c = new BudsController(_ => buds, () => [new PairedBuds(1, "REDMI Buds 6 Pro", true)], TimeProvider.System, null);
        _ = c.RunAsync(CancellationToken.None);
        await FlyoutViewModelTests.Until(() => c.Status == ConnectionStatus.Connecting, "connecting");
        var vm = new FlyoutViewModel(c, a => a());
        vm.Refresh();
        Assert.True(vm.IsConnecting);
        Assert.Equal("Connecting to your buds…", vm.OfflineTitle);
    }

    [Fact]
    public void Searching_IsNotConnecting()
    {
        var c = new BudsController(_ => new FakeBuds(), () => [], TimeProvider.System, null);
        var vm = new FlyoutViewModel(c, a => a());
        vm.Refresh();
        Assert.False(vm.IsConnecting);
        Assert.Equal("Take your buds out of the case", vm.OfflineTitle);
    }

    [Fact]
    public void Theme_IsReappliedOnlyWhenItChanges()
    {
        WpfHost.Run(() =>
        {
            var app = Application.Current;
            ThemeManager.Apply(app, dark: false);
            Assert.True(ThemeManager.ApplyIfChanged(app, dark: true));
            var tokens = app.Resources.MergedDictionaries.Single(d => d.Contains("BgFlyout"));
            Assert.False(ThemeManager.ApplyIfChanged(app, dark: true));
            Assert.Same(tokens, app.Resources.MergedDictionaries.Single(d => d.Contains("BgFlyout")));
        });
    }

    [Fact]
    public async Task UnknownLevel_SitsAtNearest_AndAnUnmovedCommitWritesNothing()
    {
        var buds = FlyoutViewModelTests.AllSettings();
        buds.Configs[SettingIds.Noise] = [0x01, 0x19]; // level 25: outside 0..19
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var vm = new FlyoutViewModel(c, a => a());
        vm.Refresh();
        Assert.Equal(19, vm.LevelIndex);
        var before = buds.SentWith(0xF2).Count;
        await vm.CommitLevelAsync(vm.LevelIndex); // a click on the thumb without moving it
        Assert.Equal(before, buds.SentWith(0xF2).Count);
    }
}
