using BudsTray.Core.Protocol;

namespace BudsTray.Tests;

public class FrameTests
{
    [Fact]
    public void Command_BuildsGoldenRead() =>
        Assert.Equal(Hex.Parse(Golden.Read2F), Frame.Command(0xF3, 0x35, [0x00, 0x2F]));

    [Fact]
    public void Command_BuildsGoldenWrite() =>
        Assert.Equal(Hex.Parse(Golden.Write2FOn), Frame.Command(0xF2, 0x36, [0x03, 0x00, 0x2F, 0x01]));

    [Fact]
    public void ToBytes_RoundTripsParsedFrame()
    {
        var frame = Assert.Single(new FrameParser().Feed(Hex.Parse(Golden.NoticeF4)));
        Assert.Equal(Hex.Parse(Golden.NoticeF4), frame.ToBytes());
    }

    [Fact]
    public void Parser_ParsesIdentityReply()
    {
        var frame = Assert.Single(new FrameParser().Feed(Hex.Parse(Golden.IdentityReply)));
        Assert.Equal(0x04, frame.Flags);
        Assert.Equal(0x02, frame.Opcode);
        Assert.Equal(0x3E, frame.Payload.Length);
        Assert.Equal(new byte[] { 0x00, 0x31 }, frame.Payload[..2]);
        Assert.False(frame.FromBuds);
    }

    [Fact]
    public void Parser_ReassemblesFrameSplitAcrossFeeds()
    {
        var bytes = Hex.Parse(Golden.Read2FReply);
        var parser = new FrameParser();
        Assert.Empty(parser.Feed(bytes.AsSpan(0, 1)));
        Assert.Empty(parser.Feed(bytes.AsSpan(1, 5)));
        var frame = Assert.Single(parser.Feed(bytes.AsSpan(6)));
        Assert.Equal(0xF3, frame.Opcode);
    }

    [Fact]
    public void Parser_ReturnsTwoFramesFromOneFeed()
    {
        var data = Hex.Parse(Golden.NoticeF4).Concat(Hex.Parse(Golden.ReadBack2FReply)).ToArray();
        var frames = new FrameParser().Feed(data);
        Assert.Equal(2, frames.Count);
        Assert.Equal(0xF4, frames[0].Opcode);
        Assert.True(frames[0].FromBuds);
        Assert.Equal(0xF3, frames[1].Opcode);
    }

    [Fact]
    public void Parser_SkipsGarbageAndBadTerminator()
    {
        var bad = Hex.Parse(Golden.Read2FReply);
        bad[^1] = 0x00;
        var data = new byte[] { 0x00, 0x11 }.Concat(bad).Concat(Hex.Parse(Golden.Read2FReply)).ToArray();
        var frame = Assert.Single(new FrameParser().Feed(data));
        Assert.Equal(0xF3, frame.Opcode);
    }

    [Fact]
    public void Parser_DropsAbsurdLength()
    {
        var data = Hex.Parse("FE DC BA 04 F3 FF FF").Concat(Hex.Parse(Golden.Read2FReply)).ToArray();
        var frame = Assert.Single(new FrameParser().Feed(data));
        Assert.Equal(0xF3, frame.Opcode);
    }

    [Fact]
    public void TakeBuffer_ReturnsIncompleteTail()
    {
        var bytes = Hex.Parse(Golden.Read2FReply);
        var parser = new FrameParser();
        parser.Feed(bytes.AsSpan(0, 8));
        Assert.Equal(bytes[..8], parser.TakeBuffer());
        Assert.Empty(parser.TakeBuffer());
    }
}
