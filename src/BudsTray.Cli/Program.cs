using System.Security.Cryptography;
using BudsTray.Core.Protocol;
using BudsTray.Core.Session;
using BudsTray.Core.Transport;

namespace BudsTray.Cli;

public static class Program
{
    private static readonly ushort[] ProbeIds =
        [0x0002, 0x0003, 0x0004, 0x0005, 0x0006, 0x0007, 0x0009, 0x000B, 0x001E, 0x0025, 0x0029, 0x002F, 0x0036, 0x003B, 0x003E, 0x005D];

    public static async Task<int> Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "probe") return await ProbeAsync(args[1..]);
        if (args.Length > 1 && args[0] == "decode") return Decode(args[1], args.Contains("--diff"));
        Console.Error.WriteLine("usage: BudsTray.Cli probe [--address XX:XX:XX:XX:XX:XX] [-v]");
        Console.Error.WriteLine("       BudsTray.Cli decode <btsnoop_hci.log | bugreport.zip> [--diff]");
        return 1;
    }

    private static int Decode(string path, bool diffOnly)
    {
        try
        {
            var frames = Capture.RfcommExtractor.Extract(Capture.BtSnoopReader.ReadFile(path));
            foreach (var line in Capture.CaptureFormatter.Format(frames, diffOnly)) Console.WriteLine(line);
            return 0;
        }
        catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException or InvalidDataException)
        {
            Console.Error.WriteLine($"Can't read {path}: {e.Message}");
            return 2;
        }
    }

    private static async Task<int> ProbeAsync(string[] args)
    {
        var verbose = args.Contains("-v");
        ulong address;
        var at = Array.IndexOf(args, "--address");
        if (at >= 0 && at + 1 < args.Length)
        {
            address = BluetoothEndPoint.ParseAddress(args[at + 1]);
        }
        else
        {
            var found = PairedDevices.Find();
            foreach (var b in found)
                Console.WriteLine($"Paired: {b.Name} {BluetoothEndPoint.FormatAddress(b.Address)} {(b.Connected ? "connected" : "not connected")}");
            var buds = found.FirstOrDefault(b => b.Connected);
            if (buds is null)
            {
                Console.Error.WriteLine("No connected REDMI Buds 6 Pro found. Connect them in Windows, or pass --address.");
                return 2;
            }
            address = buds.Address;
        }

        Console.WriteLine($"Connecting to {BluetoothEndPoint.FormatAddress(address)} (close MiBudsClient first)...");
        BudsSession session;
        try
        {
            session = await BudsSession.OpenAsync(new BluetoothSocketTransport(address), RandomNumberGenerator.GetBytes,
                TimeSpan.FromSeconds(10), CancellationToken.None);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Connection or handshake failed: {e.GetType().Name}: {e.Message}");
            return 3;
        }

        await using (session)
        {
            if (verbose) session.Notice += f => Console.WriteLine($"  notice <- {Convert.ToHexString(f.ToBytes())}");
            var timeout = TimeSpan.FromSeconds(3);
            try
            {
                var reply = await session.RequestAsync(TargetInfo.Opcode, TargetInfo.RequestAll, timeout, CancellationToken.None);
                if (verbose) Console.WriteLine($"  identity <- status {reply.Status:X2} {Convert.ToHexString(reply.Data)}");
                var info = TargetInfo.ParseFields(reply.Data);
                Console.WriteLine($"Model: {info.Name}  VID {info.Vid:X4}  PID {info.Pid:X4}  firmware {info.Firmware}");
                Console.WriteLine($"Battery: L {Level(info.Battery?.Left)}  R {Level(info.Battery?.Right)}  Case {Level(info.Battery?.Case)}");
            }
            catch (Exception e) when (e is TimeoutException or FormatException)
            {
                Console.WriteLine($"Identity: {e.Message}");
            }

            foreach (var id in ProbeIds)
            {
                var r = await session.ReadConfigAsync(id, timeout, CancellationToken.None);
                var detail = r.Outcome switch
                {
                    ReadOutcome.Ok => $"ok {Convert.ToHexString(r.Value!)}",
                    ReadOutcome.Rejected => $"rejected 0x{r.Status:X2}",
                    ReadOutcome.Missing => "missing",
                    _ => "timeout",
                };
                Console.WriteLine($"0x{id:X4}  {detail}");
            }

            try
            {
                var sw = await session.RequestAsync(0x09, new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, timeout, CancellationToken.None);
                Console.WriteLine($"switches (09): status {sw.Status:X2} {Convert.ToHexString(sw.Data)}");
            }
            catch (TimeoutException)
            {
                Console.WriteLine("switches (09): timeout");
            }
        }
        return 0;
    }

    private static string Level(BatteryLevel? level) =>
        level is { } l ? $"{l.Percent}%{(l.Charging ? " charging" : "")}" : "--";
}
