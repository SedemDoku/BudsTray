using BudsTray.Core;
using BudsTray.Core.Features;
using BudsTray.ViewModels;

namespace BudsTray.Tests;

/// <summary>The "More settings" page: the switches, Find my buds and Fit test from the phone capture.</summary>
public class MoreSettingsTests
{
    private static int Writes(FakeBuds buds, ushort id) =>
        buds.SentWith(0xF2).Count(f => ((f.Payload[2] << 8) | f.Payload[3]) == id);

    private static FlyoutViewModel Vm(BudsController c, TimeSpan? findTimeout = null)
    {
        var vm = new FlyoutViewModel(c, a => a()) { FindTimeout = findTimeout ?? TimeSpan.FromSeconds(30) };
        vm.Refresh();
        return vm;
    }

    [Fact]
    public async Task ShowsTheSwitchesTheBudsAnswer_WithTheirValues()
    {
        await using var c = await FlyoutViewModelTests.Connected(CapturedFeaturesTests.WithCapturedSettings());
        var vm = Vm(c);
        Assert.True(vm.HasMore);
        Assert.True(vm.HasAutoAnswer);
        Assert.False(vm.AutoAnswerOn);
        Assert.True(vm.HasAdaptiveSound);
        Assert.False(vm.AdaptiveSoundOn);
        Assert.True(vm.HasPersonalizedAnc);
        Assert.True(vm.PersonalizedAncOn);
        Assert.True(vm.HasFitTest);
        Assert.Equal("Not tested", vm.FitLeftText);
    }

    [Fact]
    public async Task HidesSwitchesTheBudsDontAnswer()
    {
        await using var c = await FlyoutViewModelTests.Connected(FlyoutViewModelTests.AllSettings());
        var vm = Vm(c);
        Assert.False(vm.HasAutoAnswer);
        Assert.False(vm.HasAdaptiveSound);
        Assert.False(vm.HasPersonalizedAnc);
    }

    [Fact]
    public async Task NotConnected_NoMorePage_AndLeavesIt()
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var vm = Vm(c);
        vm.Page = FlyoutPage.More;
        buds.Drop();
        await FlyoutViewModelTests.Until(() => c.Status != ConnectionStatus.Connected, "dropped");
        vm.Refresh();
        Assert.False(vm.HasMore);
        Assert.Equal(FlyoutPage.Main, vm.Page);
    }

    [Fact]
    public async Task Switches_WriteWhatTheUserPicked()
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var vm = Vm(c);
        await vm.SetAutoAnswerAsync(true);
        await vm.SetAdaptiveSoundAsync(true);
        await vm.SetPersonalizedAncAsync(false);
        Assert.Equal(new byte[] { 1 }, buds.Configs[SettingIds.AutoAnswer]);
        Assert.Equal(new byte[] { 1 }, buds.Configs[SettingIds.AdaptiveSound]);
        Assert.Equal(new byte[] { 0 }, buds.Configs[SettingIds.PersonalizedAnc]);
        Assert.True(vm.AutoAnswerOn);
        Assert.False(vm.PersonalizedAncOn);
    }

    [Fact]
    public async Task Switches_SameValueAsShown_WritesNothing()
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var vm = Vm(c);
        await vm.SetAutoAnswerAsync(false); // a switch echoing what it shows
        Assert.Equal(0, Writes(buds, SettingIds.AutoAnswer));
    }

    [Fact]
    public async Task Switch_Refused_NamesItInTheMessage_AndSnapsBack()
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        buds.Reject(SettingIds.AdaptiveSound, 0x01);
        var vm = Vm(c);
        await vm.SetAdaptiveSoundAsync(true);
        Assert.Equal("Adaptive sound didn't change", vm.ToastTitle);
        Assert.False(vm.AdaptiveSoundOn);
    }

    [Fact]
    public async Task EarDetectionTile_IsARealSwitchNow()
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var vm = Vm(c);
        var ear = vm.Tiles.Single(t => t.Kind == TileKind.EarDetection);
        await vm.ToggleTileAsync(ear);
        Assert.Equal(new byte[] { 0x01 }, buds.Switches[SettingIds.SwitchEarDetectionState]); // 01 = off
        Assert.False(ear.IsOn);
        Assert.Equal("Off", ear.Status);
    }

    [Fact]
    public async Task FindMyBuds_RingsTheChosenSide_ThenStops()
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var vm = Vm(c);
        await vm.FindAsync(BudSide.Right);
        Assert.Equal(new byte[] { 1, 2 }, buds.Configs[SettingIds.FindBuds]);
        Assert.Equal(BudSide.Right, vm.Ringing);
        await vm.StopFindingAsync();
        Assert.Equal(new byte[] { 0, 3 }, buds.Configs[SettingIds.FindBuds]);
        Assert.Null(vm.Ringing);
    }

    [Fact]
    public async Task FindMyBuds_StopsOnItsOwn_AfterTheTimeout()
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var vm = Vm(c, findTimeout: TimeSpan.FromMilliseconds(100));
        await vm.FindAsync(BudSide.Both);
        await FlyoutViewModelTests.Until(() => buds.Configs[SettingIds.FindBuds] is [0, 3], "auto stop");
        Assert.Null(vm.Ringing);
    }

    [Fact]
    public async Task FindMyBuds_StopIfRinging_DoesNothingWhenQuiet()
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var vm = Vm(c);
        await vm.StopFindingIfRingingAsync();
        Assert.Equal(0, Writes(buds, SettingIds.FindBuds));
    }

    [Fact]
    public async Task FitTest_ShowsTestingThenTheResult()
    {
        var buds = CapturedFeaturesTests.WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var vm = Vm(c);
        await vm.RunFitTestAsync();
        await FlyoutViewModelTests.Until(() => c.State.Fit?.Left == FitStatus.Good, "fit result");
        vm.Refresh();
        Assert.Equal("Good seal", vm.FitLeftText);
        Assert.Equal("Good seal", vm.FitRightText);
        Assert.False(vm.IsFitTesting);
    }

    [Fact]
    public void FitText_ForEachStatus()
    {
        Assert.Equal("Not tested", FlyoutViewModel.FitText(FitStatus.NotTested));
        Assert.Equal("Testing…", FlyoutViewModel.FitText(FitStatus.Testing));
        Assert.Equal("Good seal", FlyoutViewModel.FitText(FitStatus.Good));
        Assert.Equal("Check the fit", FlyoutViewModel.FitText(FitStatus.CheckFit));
    }
}
