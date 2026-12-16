using BudsTray.Core.Transport;

namespace BudsTray.Tests;

public class BluetoothEndPointTests
{
    private static readonly Guid Fd2d = Guid.Parse("0000fd2d-0000-1000-8000-00805f9b34fb");

    [Fact]
    public void Serialize_Layout()
    {
        var address = new BluetoothEndPoint(0x54845008C9F7UL, Fd2d).Serialize();
        Assert.Equal(30, address.Size);
        var bytes = Enumerable.Range(0, address.Size).Select(i => address[i]).ToArray();
        Assert.Equal(Hex.Parse("20 00 F7 C9 08 50 84 54 00 00"), bytes[..10]);
        Assert.Equal(Fd2d.ToByteArray(), bytes[10..26]);
        Assert.Equal(new byte[4], bytes[26..30]);
    }

    [Fact]
    public void ParseAddress_RoundTrips()
    {
        Assert.Equal(0x54845008C9F7UL, BluetoothEndPoint.ParseAddress("54:84:50:08:C9:F7"));
        Assert.Equal("54:84:50:08:C9:F7", BluetoothEndPoint.FormatAddress(0x54845008C9F7UL));
    }

    [Theory]
    [InlineData("")]
    [InlineData("54:84:50:08:C9")]
    [InlineData("zz:84:50:08:C9:F7")]
    public void ParseAddress_RejectsBadInput(string text) =>
        Assert.Throws<FormatException>(() => BluetoothEndPoint.ParseAddress(text));
}
