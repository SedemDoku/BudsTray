namespace BudsTray.Core.Transport;

/// <summary>
/// Passes every byte through unchanged and writes it, with its direction and time, to a log.
/// Only used when BUDSTRAY_TRACE names a file, to see what the real buds answer.
/// </summary>
public sealed class TracingTransport(IBudsTransport inner, TextWriter log) : IBudsTransport
{
    public async Task ConnectAsync(CancellationToken ct)
    {
        Write("connect");
        await inner.ConnectAsync(ct);
        Write("connected");
    }

    public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        Write($" -> {Convert.ToHexString(data.Span)}");
        return inner.SendAsync(data, ct);
    }

    public async ValueTask<int> ReceiveAsync(Memory<byte> buffer, CancellationToken ct)
    {
        var n = await inner.ReceiveAsync(buffer, ct);
        Write(n == 0 ? "closed" : $" <- {Convert.ToHexString(buffer.Span[..n])}");
        return n;
    }

    public ValueTask DisposeAsync()
    {
        Write("dispose");
        return inner.DisposeAsync();
    }

    private void Write(string line)
    {
        lock (log)
        {
            log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {line}");
            log.Flush();
        }
    }

    /// <summary>Wraps transports in a trace when BUDSTRAY_TRACE names a file; otherwise returns the factory unchanged.</summary>
    public static Func<ulong, IBudsTransport> FromEnvironment(Func<ulong, IBudsTransport> factory)
    {
        var path = Environment.GetEnvironmentVariable("BUDSTRAY_TRACE");
        if (string.IsNullOrWhiteSpace(path)) return factory;
        var log = new StreamWriter(path, append: true) { AutoFlush = true };
        return address => new TracingTransport(factory(address), log);
    }
}
