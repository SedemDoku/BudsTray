using BudsTray.Core.Auth;
using BudsTray.Core.Protocol;

namespace BudsTray.Tests;

public class AuthHandshakeTests
{
    private static readonly byte[] OurChallenge = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
    private static readonly byte[] PeerChallenge = Hex.Parse("9762e8a1836d32cc4b7b8605c553545f");

    private static AuthHandshake NewHandshake() => new(n => OurChallenge[..n]);

    private static Frame Peer(byte flags, byte opcode, params byte[][] parts) =>
        new(flags, opcode, parts.SelectMany(p => p).ToArray());

    private static byte[] B(params byte[] bytes) => bytes;

    [Fact]
    public void Start_SendsChallenge()
    {
        var expected = Frame.Encode(0xC4, 0x50, B(0x00, 0x01).Concat(OurChallenge).ToArray());
        Assert.Equal(expected, NewHandshake().Start());
    }

    [Fact]
    public void FullHandshake_Succeeds()
    {
        var auth = NewHandshake();
        auth.Start();
        var answer = SaferPlus.ChallengeResponse(OurChallenge);

        var sent = auth.Feed(Peer(0x04, 0x50, B(0x00, 0x00, 0x01), answer));
        Assert.Equal(Frame.Encode(0xC4, 0x51, B(0x01, 0x01, 0x00)), Assert.Single(sent));

        Assert.Empty(auth.Feed(Peer(0x04, 0x51, B(0x00, 0x01, 0x01))));
        Assert.False(auth.Done);

        sent = auth.Feed(Peer(0xC4, 0x50, B(0x07, 0x01), PeerChallenge));
        var expectedReply = Frame.Encode(0x04, 0x50, B(0x00, 0x07, 0x01).Concat(SaferPlus.ChallengeResponse(PeerChallenge)).ToArray());
        Assert.Equal(expectedReply, Assert.Single(sent));

        sent = auth.Feed(Peer(0xC4, 0x51, B(0x08, 0x01, 0x00)));
        Assert.Equal(Frame.Encode(0x04, 0x51, B(0x00, 0x08, 0x01)), Assert.Single(sent));
        Assert.True(auth.Done);
    }

    [Fact]
    public void WrongAnswer_Throws()
    {
        var auth = NewHandshake();
        auth.Start();
        Assert.Throws<AuthException>(() => auth.Feed(Peer(0x04, 0x50, B(0x00, 0x00, 0x01), new byte[16])));
        Assert.False(auth.Done);
    }

    [Fact]
    public void PeerRejects_RepliesThenThrows()
    {
        var auth = NewHandshake();
        var sent = new List<byte[]> { auth.Start() };
        sent.AddRange(auth.Feed(Peer(0x04, 0x50, B(0x00, 0x00, 0x01), SaferPlus.ChallengeResponse(OurChallenge))));
        auth.Feed(Peer(0x04, 0x51, B(0x00, 0x01, 0x01)));
        auth.Feed(Peer(0xC4, 0x50, B(0x07, 0x01), PeerChallenge));

        var ex = Assert.Throws<AuthException>(() => auth.Feed(Peer(0xC4, 0x51, B(0x08, 0x01, 0x01))));
        Assert.Equal(Frame.Encode(0x04, 0x51, B(0x00, 0x08, 0x01)), ex.FinalReply);
        Assert.False(auth.Done);
    }

    [Fact]
    public void OutOfOrderChallenge_Throws()
    {
        var auth = NewHandshake();
        auth.Start();
        Assert.Throws<AuthException>(() => auth.Feed(Peer(0xC4, 0x50, B(0x07, 0x01), PeerChallenge)));
    }

    [Fact]
    public void OtherOpcodes_AreIgnored()
    {
        var auth = NewHandshake();
        auth.Start();
        Assert.Empty(auth.Feed(new Frame(0x87, 0xF4, [0x02, 0x03, 0x00, 0x0C, 0x00])));
    }
}
