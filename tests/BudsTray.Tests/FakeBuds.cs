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

    private void Reply(byte opcode, byte counter, byte status, byte[] data)
    {
        while (_noticesBeforeReply.Count > 0) Emit(_noticesBeforeReply.Dequeue());
        Emit(Frame.Encode(0x04, opcode, [status, counter, .. data]));
    }

    private void Emit(byte[] frame) => _toClient.Writer.TryWrite(frame);
}
