using BudsTray.Core.Protocol;

namespace BudsTray.Tests;

public class ConfigRecordsTests
{
    private static byte[] RecordsOf(string goldenReply) =>
        new FrameParser().Feed(Hex.Parse(goldenReply))[0].Payload[2..];

    [Fact]
    public void Parse_Read2FReply()
    {
        var records = ConfigRecords.Parse(RecordsOf(Golden.Read2FReply));
        Assert.Equal(new byte[] { 0x00 }, Assert.Single(records, r => r.Key == 0x002F).Value);
        Assert.Single(records);
    }

    [Fact]
    public void Parse_EarDetectionTwoBytes() =>
        Assert.Equal(new byte[] { 0x00, 0x00 }, ConfigRecords.Parse(RecordsOf(Golden.Read06Reply))[0x0006]);

    [Fact]
    public void Parse_ExtendedLength0034() =>
        Assert.Equal(new byte[] { 0xAA, 0xBB }, ConfigRecords.Parse(Hex.Parse("FF 00 34 00 02 AA BB"))[0x0034]);

    [Theory]
    [InlineData("03 00 2F")]
    [InlineData("03 00 2F 01 03 00 2F 00")]
    [InlineData("01 00 2F")]
    [InlineData("FF 00 07 00 01 00")]
    public void Parse_ThrowsOnMalformed(string hex) =>
        Assert.Throws<FormatException>(() => ConfigRecords.Parse(Hex.Parse(hex)));

    [Fact]
    public void Write_EncodesLength() =>
        Assert.Equal(Hex.Parse("03 00 2F 01"), ConfigRecords.Write(0x002F, [0x01]));
}
