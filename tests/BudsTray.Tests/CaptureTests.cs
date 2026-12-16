using System.Buffers.Binary;
using System.IO.Compression;
using BudsTray.Cli.Capture;
using BudsTray.Core.Protocol;

namespace BudsTray.Tests;

/// <summary>Builds btsnoop (H4) streams the way Android writes them.</summary>
public static class SnoopBuilder
{
    public const long EpochOffset = 0x00E03AB44A676000;

    public static byte[] Build(params (bool Received, byte[] H4)[] records)
    {
        using var stream = new MemoryStream();
        stream.Write("btsnoop\0"u8);
        WriteU32(stream, 1);
        WriteU32(stream, 1002);
        var time = EpochOffset + (long)(new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc) - DateTime.UnixEpoch).TotalMicroseconds;
        foreach (var (received, h4) in records)
        {
            WriteU32(stream, (uint)h4.Length);
            WriteU32(stream, (uint)h4.Length);
            WriteU32(stream, received ? 1u : 0u);
            WriteU32(stream, 0);
            Span<byte> ts = stackalloc byte[8];
            BinaryPrimitives.WriteInt64BigEndian(ts, time);
            stream.Write(ts);
            stream.Write(h4);
            time += 1500;
        }
        return stream.ToArray();
    }

    /// <summary>One H4 ACL packet. pb: 0b10 start, 0b01 continuation.</summary>
    public static byte[] Acl(ushort handle, int pb, byte[] data) =>
        [0x02, (byte)handle, (byte)(((handle >> 8) & 0x0F) | (pb << 4)), (byte)data.Length, (byte)(data.Length >> 8), .. data];

    public static byte[] L2cap(ushort cid, byte[] payload) =>
        [(byte)payload.Length, (byte)(payload.Length >> 8), (byte)cid, (byte)(cid >> 8), .. payload];

    public static byte[] Rfcomm(byte address, byte control, byte[] payload, byte? credit = null)
    {
        byte[] length = payload.Length < 128 ? [(byte)(payload.Length << 1 | 1)] : [(byte)(payload.Length << 1), (byte)(payload.Length >> 7)];
        return [address, control, .. length, .. credit is { } c ? new[] { c } : [], .. payload, 0x9A];
    }

    /// <summary>A complete ACL packet carrying one RFCOMM UIH payload on DLCI 2.</summary>
    public static byte[] Uih(byte[] payload, ushort handle = 0x0041) =>
        Acl(handle, 0b10, L2cap(0x0040, Rfcomm(0x0B, 0xEF, payload)));

    private static void WriteU32(Stream s, uint v)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(b, v);
        s.Write(b);
    }
}

public class CaptureTests
{
    private static List<CapturedFrame> Extract(params (bool Received, byte[] H4)[] records) =>
        RfcommExtractor.Extract(BtSnoopReader.Read(new MemoryStream(SnoopBuilder.Build(records)))).ToList();

    [Fact]
    public void Reader_ParsesHeaderAndRecords()
    {
        var records = BtSnoopReader.Read(new MemoryStream(SnoopBuilder.Build((false, [0x01, 0x03, 0x0C, 0x00]), (true, [0x04, 0x0E, 0x00])))).ToList();
        Assert.Equal(2, records.Count);
        Assert.False(records[0].Received);
        Assert.True(records[1].Received);
        Assert.Equal(new byte[] { 0x04, 0x0E, 0x00 }, records[1].Data);
        Assert.Equal(new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc), records[0].Time);
    }

    [Fact]
    public void Reader_RejectsNonBtsnoop() =>
        Assert.Throws<FormatException>(() => BtSnoopReader.Read(new MemoryStream("not a snoop file"u8.ToArray())).ToList());

    [Fact]
    public void Extract_SingleUihFrame()
    {
        var frames = Extract((false, SnoopBuilder.Uih(Hex.Parse(Golden.Write2FOn))));
        var frame = Assert.Single(frames);
        Assert.Equal(Direction.PhoneToBuds, frame.Dir);
        Assert.Equal(0xF2, frame.Frame.Opcode);
    }

    [Fact]
    public void Extract_ReassemblesL2capContinuation()
    {
        var l2cap = SnoopBuilder.L2cap(0x0040, SnoopBuilder.Rfcomm(0x0B, 0xEF, Hex.Parse(Golden.Write2FOn)));
        var frames = Extract(
            (false, SnoopBuilder.Acl(0x0041, 0b10, l2cap[..7])),
            (false, SnoopBuilder.Acl(0x0041, 0b01, l2cap[7..])));
        Assert.Equal(0xF2, Assert.Single(frames).Frame.Opcode);
    }

    [Fact]
    public void Extract_CreditByteSkipped()
    {
        var packet = SnoopBuilder.Acl(0x0041, 0b10, SnoopBuilder.L2cap(0x0040, SnoopBuilder.Rfcomm(0x0B, 0xFF, Hex.Parse(Golden.Write2FOn), credit: 0x05)));
        Assert.Equal(0xF2, Assert.Single(Extract((false, packet))).Frame.Opcode);
    }

    [Fact]
    public void Extract_IgnoresControlChannelAndSignalling()
    {
        var dlci0 = SnoopBuilder.Acl(0x0041, 0b10, SnoopBuilder.L2cap(0x0040, SnoopBuilder.Rfcomm(0x03, 0xEF, Hex.Parse(Golden.Write2FOn))));
        var signalling = SnoopBuilder.Acl(0x0041, 0b10, SnoopBuilder.L2cap(0x0001, Hex.Parse(Golden.Write2FOn)));
        Assert.Empty(Extract((false, dlci0), (false, signalling)));
    }

    [Fact]
    public void Extract_FrameSplitAcrossUihPackets_KeptPerDirection()
    {
        var bytes = Hex.Parse(Golden.Read2FReply);
        var frames = Extract(
            (true, SnoopBuilder.Uih(bytes[..5])),
            (false, SnoopBuilder.Uih(Hex.Parse(Golden.Read2F))),
            (true, SnoopBuilder.Uih(bytes[5..])));
        Assert.Equal(new[] { (Direction.PhoneToBuds, (byte)0xF3), (Direction.BudsToPhone, (byte)0xF3) }, frames.Select(f => (f.Dir, f.Frame.Opcode)));
    }

    [Fact]
    public void Format_DiffShowsWriteOnly()
    {
        var frames = Extract(
            (false, SnoopBuilder.Uih(Hex.Parse(Golden.Read2F))),
            (true, SnoopBuilder.Uih(Hex.Parse(Golden.Read2FReply))),
            (false, SnoopBuilder.Uih(Hex.Parse(Golden.Write2FOn))),
            (true, SnoopBuilder.Uih(Hex.Parse(Golden.Write2FAck))));
        var line = Assert.Single(CaptureFormatter.Format(frames, diffOnly: true));
        Assert.Contains("write 0x002F LowLatency = 01", line);
        Assert.Equal("10:00:00.003  -> F2 #36  write 0x002F LowLatency = 01", line);
    }

    [Fact]
    public void Format_All_DecodesReadsRepliesAndNotices()
    {
        var frames = Extract(
            (false, SnoopBuilder.Uih(Hex.Parse(Golden.Read2F))),
            (true, SnoopBuilder.Uih(Hex.Parse(Golden.Read2FReply))),
            (true, SnoopBuilder.Uih(Hex.Parse(Golden.NoticeF4))));
        var lines = CaptureFormatter.Format(frames, diffOnly: false).ToList();
        Assert.Contains("read 0x002F LowLatency", lines[0]);
        Assert.Contains("<- F3 #35  reply status 00  0x002F LowLatency = 00", lines[1]);
        Assert.Contains("notice", lines[2]);
    }

    [Fact]
    public void Format_NoFrames_ExplainsBle() =>
        Assert.Equal(["No FE DC BA frames found over RFCOMM. The phone app may be using BLE; share the log."], CaptureFormatter.Format([], false));

    [Fact]
    public void Open_ZipUsesBtsnoopEntries()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var e = archive.CreateEntry("FS/data/log/bt/btsnoop_hci.log").Open()) e.Write(SnoopBuilder.Build((false, SnoopBuilder.Uih(Hex.Parse(Golden.Write2FOn)))));
            using (var e = archive.CreateEntry("bugreport.txt").Open()) e.Write("hello"u8);
        }
        var path = Path.Combine(Path.GetTempPath(), $"budstray-{Guid.NewGuid():N}.zip");
        File.WriteAllBytes(path, zip.ToArray());
        try
        {
            Assert.Equal(0xF2, Assert.Single(RfcommExtractor.Extract(BtSnoopReader.ReadFile(path))).Frame.Opcode);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
