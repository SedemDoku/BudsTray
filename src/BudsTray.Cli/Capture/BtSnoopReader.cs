using System.Buffers.Binary;
using System.IO.Compression;

namespace BudsTray.Cli.Capture;

/// <summary>One HCI packet from the log. Received = controller to host (buds to phone). Data starts with the H4 type byte.</summary>
public readonly record struct HciRecord(DateTime Time, bool Received, byte[] Data);

/// <summary>Reads Android's btsnoop_hci.log (btsnoop v1, H4 datalink 1002).</summary>
public static class BtSnoopReader
{
    private const long EpochOffset = 0x00E03AB44A676000; // µs from 0000-01-01 to 1970-01-01

    /// <summary>A .zip (bugreport) means: every entry whose name ends with btsnoop_hci.log, in order.</summary>
    public static IEnumerable<HciRecord> ReadFile(string path)
    {
        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var file = File.OpenRead(path);
            foreach (var r in Read(file)) yield return r;
            yield break;
        }

        using var archive = ZipFile.OpenRead(path);
        foreach (var entry in archive.Entries.Where(e => e.FullName.EndsWith("btsnoop_hci.log", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = entry.Open();
            using var buffered = new MemoryStream();
            stream.CopyTo(buffered);
            buffered.Position = 0;
            foreach (var r in Read(buffered)) yield return r;
        }
    }

    public static IEnumerable<HciRecord> Read(Stream s)
    {
        var header = new byte[16];
        if (!TryFill(s, header) || !header.AsSpan(0, 8).SequenceEqual("btsnoop\0"u8))
            throw new FormatException("Not a btsnoop file");
        var datalink = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(12));
        if (datalink != 1002) throw new FormatException($"Unsupported btsnoop datalink {datalink} (expected 1002, H4)");

        var head = new byte[24];
        while (TryFill(s, head))
        {
            var included = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(4));
            var flags = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(8));
            var micros = BinaryPrimitives.ReadInt64BigEndian(head.AsSpan(16));
            if (included > 1 << 20) throw new FormatException("Corrupt btsnoop record length");
            var data = new byte[included];
            if (!TryFill(s, data)) yield break; // truncated tail: logs are often cut mid-record
            yield return new HciRecord(DateTime.UnixEpoch.AddTicks((micros - EpochOffset) * 10), (flags & 1) != 0, data);
        }
    }

    private static bool TryFill(Stream s, byte[] buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = s.Read(buffer, read, buffer.Length - read);
            if (n == 0) return false;
            read += n;
        }
        return true;
    }
}
