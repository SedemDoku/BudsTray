using BudsTray.Core.Protocol;

namespace BudsTray.Tests;

public class TargetInfoTests
{
    [Theory]
    [InlineData(0x5A, 90, false)]
    [InlineData(0xD0, 80, true)]
    [InlineData(0x00, 0, false)]
    public void Battery_Decode(byte raw, int percent, bool charging) =>
        Assert.Equal(new BatteryLevel(percent, charging), BatteryLevel.Decode(raw));

    [Theory]
    [InlineData(0xFF)]
    [InlineData(0x65)]
    [InlineData(0xE5)]
    public void Battery_DecodeUnknown(byte raw) => Assert.Null(BatteryLevel.Decode(raw));

    [Fact]
    public void ParseReply_GoldenIdentity()
    {
        var info = TargetInfo.ParseReply(new FrameParser().Feed(Hex.Parse(Golden.IdentityReply))[0]);
        Assert.Equal("REDMI Buds 6 Pro", info.Name);
        Assert.Equal((ushort)0x2717, info.Vid);
        Assert.Equal((ushort)0x509D, info.Pid);
        Assert.Equal("1.1.9.9", info.Firmware);
        Assert.NotNull(info.Battery);
        Assert.Equal(new BatteryLevel(90, false), info.Battery!.Left);
        Assert.Equal(new BatteryLevel(90, false), info.Battery.Right);
        Assert.Null(info.Battery.Case);
    }

    [Fact]
    public void ParseReply_RejectsNonZeroStatus()
    {
        var frame = new Frame(0x04, 0x02, [0x01, 0x31]);
        Assert.Throws<FormatException>(() => TargetInfo.ParseReply(frame));
    }

    [Fact]
    public void ParseBatteryNotice_ReadsKindZero()
    {
        var battery = TargetInfo.ParseBatteryNotice(new FrameParser().Feed(Hex.Parse("FE DC BA C4 0E 00 06 07 04 00 50 52 FF EF"))[0]);
        Assert.NotNull(battery);
        Assert.Equal(80, battery!.Left!.Value.Percent);
        Assert.Equal(82, battery.Right!.Value.Percent);
        Assert.Null(battery.Case);
    }

    [Fact]
    public void ParseBatteryNotice_IgnoresOtherFrames() =>
        Assert.Null(TargetInfo.ParseBatteryNotice(new FrameParser().Feed(Hex.Parse(Golden.NoticeF4))[0]));
}
