using BudsTray.Core;
using BudsTray.Core.Features;
using BudsTray.Core.Protocol;

namespace BudsTray.Tests;

/// <summary>The six features decoded from the owner's phone capture (2026-12-16). Byte values are from that capture.</summary>
public class CapturedFeaturesTests
{
    // Opcode 09 reply data from the capture: [len, type, value...] records. Type 6 = ear detection (00 = on).
    private const string SwitchesReply = "07 00 54 84 50 08 C9 F7 07 01 54 84 50 08 C9 F7 03 02 04 00 02 03 01 02 04 00 02 06 00 02 09 01 02 0A 00 02 0B 00";

    [Fact]
    public void ParseSwitches_ReadsTheCapturedReply()
    {
        var switches = Codecs.ParseSwitches(Hex.Parse(SwitchesReply));
        Assert.Equal(new byte[] { 0x00 }, switches[SettingIds.SwitchEarDetection]);
        Assert.Equal(new byte[] { 0x04, 0x00 }, switches[0x02]);
        Assert.Equal(6, switches[0x00].Length);
    }

    [Fact]
    public void ParseSwitches_RejectsATruncatedRecord() =>
        Assert.Throws<FormatException>(() => Codecs.ParseSwitches(Hex.Parse("02 06 00 05 09 01")));

    [Fact]
    public void EarDetectionCommand_MatchesThePhone()
    {
        var off = Codecs.EarDetectionCommand(on: false);
        var on = Codecs.EarDetectionCommand(on: true);
        Assert.Equal(0x08, off.Opcode);
        Assert.Equal(new byte[] { 2, 6, 1 }, off.Payload);
        Assert.Equal(new byte[] { 2, 6, 0 }, on.Payload);
    }

    [Fact]
    public void FindBudsValue_MatchesThePhone()
    {
        Assert.Equal(new byte[] { 1, 2 }, Codecs.FindBuds(BudSide.Right, on: true));
        Assert.Equal(new byte[] { 1, 1 }, Codecs.FindBuds(BudSide.Left, on: true));
        Assert.Equal(new byte[] { 0, 3 }, Codecs.FindBuds(BudSide.Both, on: false));
    }

    [Fact]
    public void State_TakesTheNewSettings()
    {
        var s = BudsState.Empty.Apply(new Dictionary<ushort, byte[]>
        {
            [SettingIds.AutoAnswer] = [0x01],
            [SettingIds.AdaptiveSound] = [0x00],
            [SettingIds.PersonalizedAnc] = [0x01],
            [SettingIds.FitResult] = [0x03, 0x01],
            [SettingIds.FindBuds] = [0x01, 0x02],
        });
        Assert.True(s.AutoAnswer);
        Assert.False(s.AdaptiveSound);
        Assert.True(s.PersonalizedAnc);
        Assert.Equal(new FitResult(FitStatus.Testing, FitStatus.Good), s.Fit);
        Assert.Equal(new FindState(true, BudSide.Right), s.Finding);
    }

    [Fact]
    public void FitResult_UntestedAndUnknownValues()
    {
        Assert.Equal(new FitResult(FitStatus.NotTested, FitStatus.NotTested), FitResult.Parse([0x00, 0x00]));
        Assert.Equal(new FitResult(FitStatus.CheckFit, FitStatus.Good), FitResult.Parse([0x02, 0x01]));
        Assert.Throws<FormatException>(() => FitResult.Parse([0x01]));
    }

    [Fact]
    public async Task Connect_ReadsEarDetectionAndTheNewSwitches()
    {
        var buds = WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        Assert.True(c.State.EarDetection);
        Assert.False(c.State.AutoAnswer);
        Assert.False(c.State.AdaptiveSound);
        Assert.True(c.State.PersonalizedAnc);
    }

    [Fact]
    public async Task Connect_BudsWithoutTheseSettings_LeaveThemUnknown()
    {
        var buds = FlyoutViewModelTests.AllSettings();
        buds.SwitchesUnsupported = true;
        await using var c = await FlyoutViewModelTests.Connected(buds);
        Assert.Null(c.State.EarDetection);
        Assert.Null(c.State.AutoAnswer);
        Assert.Null(c.State.AdaptiveSound);
    }

    [Fact]
    public async Task SetEarDetection_SendsThePhonesCommand_AndReadsItBack()
    {
        var buds = WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        Assert.Equal(CommandResult.Ok, await c.SetEarDetectionAsync(false));
        Assert.Equal(new byte[] { 2, 6, 1 }, buds.SentWith(0x08).Last().Payload[1..]);
        Assert.False(c.State.EarDetection);
        Assert.Equal(CommandResult.Ok, await c.SetEarDetectionAsync(true));
        Assert.True(c.State.EarDetection);
    }

    [Fact]
    public async Task EarDetection_IsReadFromItem0A_NotItem6()
    {
        // Real buds, 16 Dec: after "off" (08 [02 06 01]) item 6 stayed 00 and item 0A went 00 -> 01.
        var buds = WithCapturedSettings();
        buds.Switches[0x06] = [0x00];
        buds.Switches[0x0A] = [0x01];
        await using var c = await FlyoutViewModelTests.Connected(buds);
        Assert.False(c.State.EarDetection);
    }

    [Fact]
    public async Task SetEarDetection_IgnoredByTheBuds_IsUnconfirmed()
    {
        var buds = WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        buds.IgnoreSwitch(SettingIds.SwitchEarDetection); // the set command (type 6) changes nothing
        Assert.Equal(CommandResult.Unconfirmed, await c.SetEarDetectionAsync(false));
        Assert.True(c.State.EarDetection);
    }

    [Theory]
    [InlineData(SettingIds.AutoAnswer)]
    [InlineData(SettingIds.AdaptiveSound)]
    [InlineData(SettingIds.PersonalizedAnc)]
    public async Task SimpleSwitches_WriteAndReadBack(ushort id)
    {
        var buds = WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var before = buds.Configs[id][0] == 1;
        var result = id switch
        {
            SettingIds.AutoAnswer => await c.SetAutoAnswerAsync(!before),
            SettingIds.AdaptiveSound => await c.SetAdaptiveSoundAsync(!before),
            _ => await c.SetPersonalizedAncAsync(!before),
        };
        Assert.Equal(CommandResult.Ok, result);
        Assert.Equal(new byte[] { (byte)(before ? 0 : 1) }, buds.Configs[id]);
    }

    [Fact]
    public async Task FindBuds_WritesSideAndOnOff_AndTracksTheEcho()
    {
        var buds = WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        Assert.Equal(CommandResult.Ok, await c.FindBudsAsync(BudSide.Left, on: true));
        Assert.Equal(new byte[] { 1, 1 }, buds.Configs[SettingIds.FindBuds]);
        await FlyoutViewModelTests.Until(() => c.State.Finding == new FindState(true, BudSide.Left), "find echo");
        Assert.Equal(CommandResult.Ok, await c.FindBudsAsync(BudSide.Both, on: false));
        await FlyoutViewModelTests.Until(() => c.State.Finding?.On == false, "stop echo");
    }

    [Fact]
    public async Task FitTest_StartsAndCollectsTheResultFromNotices()
    {
        var buds = WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        Assert.Equal(CommandResult.Ok, await c.StartFitTestAsync());
        Assert.Equal(new byte[] { 1 }, buds.Configs[SettingIds.FitStart]);
        await FlyoutViewModelTests.Until(() => c.State.Fit == new FitResult(FitStatus.Good, FitStatus.Good), "fit result");
    }

    [Fact]
    public async Task FitTest_Rejected_IsReported()
    {
        var buds = WithCapturedSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        buds.Reject(SettingIds.FitStart, 0x01);
        Assert.Equal(CommandResult.Rejected, await c.StartFitTestAsync());
    }

    /// <summary>The fake buds with the values the owner's buds reported in the capture.</summary>
    internal static FakeBuds WithCapturedSettings()
    {
        var buds = FlyoutViewModelTests.AllSettings();
        buds.Configs[SettingIds.AutoAnswer] = [0x00];
        buds.Configs[SettingIds.AdaptiveSound] = [0x00];
        buds.Configs[SettingIds.PersonalizedAnc] = [0x01];
        return buds;
    }
}
