using System.Threading.Channels;
using BudsTray.Core.Auth;
using BudsTray.Core.Protocol;
using BudsTray.Core.Transport;

namespace BudsTray.Tests;

/// <summary>Simulated buds: plays the buds' side of the handshake and answers setting reads and writes.</summary>
public sealed class FakeBuds : IBudsTransport
{
    private static readonly byte[] PeerChallenge = Hex.Parse("60c881a805416aeeaa3a1e079d879568");

    private readonly Channel<byte[]> _toClient = Channel.CreateUnbounded<byte[]>();
    private readonly FrameParser _parser = new();
    private readonly object _lock = new();
    private readonly Dictionary<ushort, byte> _rejected = new();
    private readonly HashSet<ushort> _silenced = new();
    private readonly HashSet<ushort> _ignoredWrites = new();
    private readonly Queue<byte[]> _noticesBeforeReply = new();
    private Exception? _refuseConnect;
    private bool _dropped;
    private int _authStep;
    private readonly bool _silentAuth;
    private volatile bool _silenceAll;

    public FakeBuds(bool silentAuth = false) => _silentAuth = silentAuth;

    public Dictionary<ushort, byte[]> Configs { get; } = new();

    /// <summary>Every frame the client sent after the handshake.</summary>
    public List<Frame> Sent { get; } = new();

    public bool Authenticated => _authStep == 3;

    public int ConnectCount { get; private set; }

    public void Reject(ushort id, byte status) { lock (_lock) _rejected[id] = status; }

    public void Silence(ushort id) { lock (_lock) _silenced.Add(id); }

    /// <summary>Link stays up but nothing is answered (a silently dead link).</summary>
    public void SilenceAll() => _silenceAll = true;

    public int DisposeCount { get; private set; }

    /// <summary>Switches answered by opcode 09 and set by opcode 08 (type 4 is noise mode, kept in Configs[0x000B]).</summary>
    public Dictionary<byte, byte[]> Switches { get; } = new() { [0x06] = [0x00], [0x09] = [0x01], [0x0A] = [0x00] };

    /// <summary>Buds that refuse the switch list (opcode 09), like a model without these switches.</summary>
    public bool SwitchesUnsupported { get; set; }

    /// <summary>Report spatial audio without its preference bits, in case the real buds do.</summary>
    public bool SpatialReadDropsPreference { get; set; }

    private readonly HashSet<byte> _ignoredSwitches = new();

    public void IgnoreSwitch(byte type) { lock (_lock) _ignoredSwitches.Add(type); }

    public void IgnoreWrite(ushort id) { lock (_lock) _ignoredWrites.Add(id); }

    public void NoticeBeforeNextReply(byte[] frame) { lock (_lock) _noticesBeforeReply.Enqueue(frame); }

    public void RefuseConnect(Exception e) => _refuseConnect = e;

    /// <summary>Push a buds-initiated frame now.</summary>
    public void Push(byte[] frame) => _toClient.Writer.TryWrite(frame);

    public void Drop()
    {
        _dropped = true;
        _toClient.Writer.TryComplete();
    }

    public List<Frame> SentWith(byte opcode) { lock (_lock) return Sent.Where(f => f.Opcode == opcode).ToList(); }

    public Task ConnectAsync(CancellationToken ct)
    {
        ConnectCount++;
        if (_refuseConnect is not null) throw _refuseConnect;
        return Task.CompletedTask;
    }

    public async ValueTask<int> ReceiveAsync(Memory<byte> buffer, CancellationToken ct)
    {
        try
        {
            var chunk = await _toClient.Reader.ReadAsync(ct);
            chunk.CopyTo(buffer);
            return chunk.Length;
        }
        catch (ChannelClosedException)
        {
            return 0;
        }
    }

    public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (_dropped) throw new IOException("Fake buds dropped the connection");
        lock (_lock)
        {
            foreach (var frame in _parser.Feed(data.Span))
            {
                if (_authStep < 3) HandleAuth(frame);
                else HandleCommand(frame);
            }
        }
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        DisposeCount++;
        _toClient.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }

    private void HandleAuth(Frame frame)
    {
        if (_silentAuth) return;
        var p = frame.Payload;
        switch (_authStep)
        {
            case 0 when frame.Opcode == 0x50 && frame.FromBuds:
                // Client challenge: C4 50 [seq, 01, challenge16]
                Emit(Frame.Encode(0x04, 0x50, [0x00, p[0], 0x01, .. SaferPlus.ChallengeResponse(p.AsSpan(2, 16))]));
                _authStep = 1;
                break;
            case 1 when frame.Opcode == 0x51 && frame.FromBuds:
                // Client ack [seq, 01, 00]: ack it, then challenge the client.
                Emit(Frame.Encode(0x04, 0x51, [0x00, p[0], 0x01]));
                Emit(Frame.Encode(0xC4, 0x50, [0x07, 0x01, .. PeerChallenge]));
                _authStep = 2;
                break;
            case 2 when frame.Opcode == 0x50 && !frame.FromBuds:
                var ok = p.AsSpan(3).SequenceEqual(SaferPlus.ChallengeResponse(PeerChallenge));
                Emit(Frame.Encode(0xC4, 0x51, [0x08, 0x01, ok ? (byte)0 : (byte)1]));
                break;
            case 2 when frame.Opcode == 0x51 && !frame.FromBuds:
                _authStep = 3;
                break;
        }
    }

    private void HandleCommand(Frame frame)
    {
        Sent.Add(frame);
        if (_silenceAll || !frame.FromBuds) return; // silent link, or our ACK of a buds notice
        var p = frame.Payload;
        var counter = p[0];
        switch (frame.Opcode)
        {
            case TargetInfo.Opcode:
                Reply(0x02, counter, 0, Hex.Parse(Golden.IdentityReply)[9..^1]);
                break;
            case 0xF3:
            {
                var id = (ushort)((p[1] << 8) | p[2]);
                if (_silenced.Contains(id)) return;
                if (_rejected.TryGetValue(id, out var status)) { Reply(0xF3, counter, status, []); return; }
                Reply(0xF3, counter, 0, Configs.TryGetValue(id, out var v) ? ConfigRecords.Write(id, v) : []);
                break;
            }
            case 0xF2:
            {
                var id = (ushort)((p[2] << 8) | p[3]);
                if (_silenced.Contains(id)) return;
                if (_rejected.TryGetValue(id, out var status)) { Reply(0xF2, counter, status, []); return; }
                if (!_ignoredWrites.Contains(id)) Configs[id] = p[4..];
                Reply(0xF2, counter, 0, []);
                AfterWrite(id, p[4..]);
                break;
            }
            case 0x08 when p.Length >= 4 && p[2] != 0x04:
            {
                // Switch command [counter, 02, type, value]. Like the real buds, ear detection is set as
                // type 6 but reported as type 0x0A (type 6 itself never changes).
                if (!_ignoredSwitches.Contains(p[2])) Switches[p[2] == 0x06 ? (byte)0x0A : p[2]] = [p[3]];
                Reply(0x08, counter, 0, []);
                break;
            }
            case 0x09:
            {
                if (SwitchesUnsupported) { Reply(0x09, counter, 0x01, []); return; }
                var data = Switches.SelectMany(s => new[] { (byte)(s.Value.Length + 1), s.Key }.Concat(s.Value)).ToArray();
                Reply(0x09, counter, 0, data);
                break;
            }
            case 0x08:
            {
                // Noise mode command [counter, 02, 04, mode]
                if (_silenced.Contains(0x000B)) return;
                if (_rejected.TryGetValue(0x000B, out var status)) { Reply(0x08, counter, status, []); return; }
                if (!_ignoredWrites.Contains(0x000B))
                {
                    var level = Configs.TryGetValue(0x000B, out var old) && old.Length > 1 ? old[1] : (byte)0;
                    Configs[0x000B] = [p[3], level];
                }
                Reply(0x08, counter, 0, []);
                break;
            }
        }
    }

    /// <summary>What the real buds did after these writes in the capture: echo Find my buds; run the fit test.</summary>
    private void AfterWrite(ushort id, byte[] value)
    {
        // Spatial audio is written as 0x001D and reported as 0x001E, like the real buds.
        if (id == 0x001D) Configs[0x001E] = SpatialReadDropsPreference ? [(byte)(value[0] & ~0x06)] : value;
        if (id == 0x0009) Notice(0x0009, value);
        if (id == 0x0005 && value is [0x01])
        {
            Notice(0x0006, [0x03, 0x03]);
            Notice(0x0006, [0x01, 0x01]);
        }
    }

    private byte _noticeCounter;

    private void Notice(ushort id, byte[] value) =>
        Emit(Frame.Encode(0x87, 0xF4, [_noticeCounter++, .. ConfigRecords.Write(id, value)]));

    private void Reply(byte opcode, byte counter, byte status, byte[] data)
    {
        while (_noticesBeforeReply.Count > 0) Emit(_noticesBeforeReply.Dequeue());
        Emit(Frame.Encode(0x04, opcode, [status, counter, .. data]));
    }

    private void Emit(byte[] frame) => _toClient.Writer.TryWrite(frame);
}
