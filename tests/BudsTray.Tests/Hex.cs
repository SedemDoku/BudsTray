namespace BudsTray.Tests;

public static class Hex
{
    public static byte[] Parse(string spacedHex) =>
        Convert.FromHexString(spacedHex.Replace(" ", "").Replace("\n", "").Replace("\r", ""));

    public static string Format(ReadOnlySpan<byte> data) => Convert.ToHexString(data);
}
