using BudsTray.Core.Protocol;

namespace BudsTray.Cli.Capture;

public enum Direction { PhoneToBuds, BudsToPhone }

public readonly record struct CapturedFrame(DateTime Time, Direction Dir, Frame Frame);

/// <summary>HCI ACL → L2CAP → RFCOMM UIH → FE DC BA frames.</summary>
public static class RfcommExtractor
{
    private const byte H4Acl = 0x02;
    private const ushort FirstDynamicCid = 0x0040;

    public static IEnumerable<CapturedFrame> Extract(IEnumerable<HciRecord> records)
    {
        var l2cap = new Dictionary<(ushort Handle, bool Received), List<byte>>();
        var parsers = new Dictionary<(ushort Handle, int Dlci, bool Received), FrameParser>();

        foreach (var record in records)
        {
            var d = record.Data;
            if (d.Length < 5 || d[0] != H4Acl) continue;
            var handle = (ushort)(d[1] | ((d[2] & 0x0F) << 8));
            var pb = (d[2] >> 4) & 0x03;
            var length = d[3] | (d[4] << 8);
            if (d.Length < 5 + length) continue;
            var chunk = d.AsSpan(5, length);
            var key = (handle, record.Received);

            if (pb == 0b01)
            {
                if (!l2cap.TryGetValue(key, out var pending)) continue; // continuation without a start
                pending.AddRange(chunk.ToArray());
            }
            else
            {
                l2cap[key] = new List<byte>(chunk.ToArray());
            }

            var buffer = l2cap[key];
            if (buffer.Count < 4) continue;
            var pduLength = buffer[0] | (buffer[1] << 8);
            if (buffer.Count < 4 + pduLength) continue;

            var cid = (ushort)(buffer[2] | (buffer[3] << 8));
            var pdu = buffer.GetRange(4, pduLength).ToArray();
            l2cap.Remove(key);
            if (cid < FirstDynamicCid) continue;

            if (Uih(pdu) is not { } uih || uih.Dlci == 0) continue;
            var parserKey = (handle, uih.Dlci, record.Received);
            if (!parsers.TryGetValue(parserKey, out var parser)) parsers[parserKey] = parser = new FrameParser();
            foreach (var frame in parser.Feed(uih.Payload))
                yield return new CapturedFrame(record.Time, record.Received ? Direction.BudsToPhone : Direction.PhoneToBuds, frame);
        }
    }

    /// <summary>Parses one RFCOMM frame; returns its UIH payload, or null for any other frame type.</summary>
    private static (int Dlci, byte[] Payload)? Uih(byte[] f)
    {
        if (f.Length < 4) return null;
        var dlci = f[0] >> 2;
        var control = f[1];
        if ((control & 0xEF) != 0xEF) return null; // UIH, with or without P/F
        int length, offset;
        if ((f[2] & 0x01) != 0)
        {
            length = f[2] >> 1;
            offset = 3;
        }
        else
        {
            if (f.Length < 5) return null;
            length = (f[2] >> 1) | (f[3] << 7);
            offset = 4;
        }
        if (control == 0xFF && dlci != 0) offset++; // credit-based flow control: one credit byte
        if (f.Length < offset + length) return null;
        return (dlci, f.AsSpan(offset, length).ToArray());
    }
}
