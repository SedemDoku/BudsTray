using BudsTray.Core.Features;
using BudsTray.Core.Protocol;

namespace BudsTray.Cli.Capture;

/// <summary>Turns captured frames into one readable line each.</summary>
public static class CaptureFormatter
{
    public const string NoFrames = "No FE DC BA frames found over RFCOMM. The phone app may be using BLE; share the log.";

    public static IEnumerable<string> Format(IEnumerable<CapturedFrame> frames, bool diffOnly)
    {
        var any = false;
        foreach (var f in frames)
        {
            any = true;
            if (diffOnly && !IsChange(f)) continue;
            var (counter, text) = Describe(f.Frame);
            var arrow = f.Dir == Direction.PhoneToBuds ? "->" : "<-";
            yield return $"{f.Time:HH:mm:ss.fff}  {arrow} {f.Frame.Opcode:X2} #{counter:X2}  {text}";
        }
        if (!any) yield return NoFrames;
    }

    private static bool IsChange(CapturedFrame f) =>
        f.Dir == Direction.PhoneToBuds ? f.Frame.Opcode is 0xF2 or 0x08 : f.Frame.Opcode == 0xF4;

    private static (byte Counter, string Text) Describe(Frame frame)
    {
        var p = frame.Payload;
        var request = frame.Flags == Frame.RequestFlags || frame.FromBuds;
        try
        {
            switch (frame.Opcode)
            {
                case 0xF3 when request && p.Length >= 1:
                    return (p[0], "read " + string.Join(", ", Ids(p.AsSpan(1)).Select(Label)));
                case 0xF3 when p.Length >= 2:
                    return (p[1], $"reply status {p[0]:X2}" + Records(p.AsSpan(2)));
                case 0xF2 when request && p.Length >= 1:
                    return (p[0], "write " + Records(p.AsSpan(1)).TrimStart());
                case 0xF2 when p.Length >= 2:
                    return (p[1], $"ack status {p[0]:X2}");
                case 0xF4 when frame.FromBuds && p.Length >= 1:
                    return (p[0], "notice" + Records(p.AsSpan(1)));
                case 0x08 when request && p.Length >= 1:
                    return (p[0], $"noise mode {Hex(p.AsSpan(1))}");
            }
        }
        catch (FormatException)
        {
            // Fall through to raw hex.
        }

        var counter = request ? (p.Length > 0 ? p[0] : (byte)0) : (p.Length > 1 ? p[1] : (byte)0);
        return (counter, $"flags {frame.Flags:X2} raw {Hex(p)}");
    }

    private static IEnumerable<ushort> Ids(ReadOnlySpan<byte> s)
    {
        var ids = new List<ushort>();
        for (var i = 0; i + 1 < s.Length; i += 2) ids.Add((ushort)(s[i] << 8 | s[i + 1]));
        return ids;
    }

    private static string Records(ReadOnlySpan<byte> s)
    {
        var records = ConfigRecords.Parse(s);
        return string.Concat(records.Select(r => $"  {Label(r.Key)} = {Hex(r.Value)}"));
    }

    private static string Label(ushort id) =>
        SettingIds.Name(id) is { Length: > 0 } name ? $"0x{id:X4} {name}" : $"0x{id:X4}";

    private static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes) is { Length: > 0 } h
        ? string.Join(' ', h.Chunk(2).Select(c => new string(c)))
        : "(empty)";
}
