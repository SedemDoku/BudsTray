using System.Drawing;
using BudsTray.Core;
using BudsTray.Core.Protocol;

namespace BudsTray.Tests;

public class TrayIconRendererTests
{
    private static Bitmap Pixels(TrayGlyph glyph, int size = 32)
    {
        using var icon = TrayIconRenderer.Render(glyph, darkTaskbar: true, size);
        return icon.ToBitmap();
    }

    private static IEnumerable<Color> All(Bitmap b)
    {
        for (var y = 0; y < b.Height; y++)
            for (var x = 0; x < b.Width; x++) yield return b.GetPixel(x, y);
    }

    private static bool Near(Color a, Color b) =>
        a.A > 200 && Math.Abs(a.R - b.R) < 12 && Math.Abs(a.G - b.G) < 12 && Math.Abs(a.B - b.B) < 12;

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(32)]
    public void Render_HasRequestedSize(int size)
    {
        using var b = Pixels(new TrayGlyph(80, false, true), size);
        Assert.Equal(size, b.Width);
        Assert.Equal(size, b.Height);
    }

    [Theory]
    [InlineData(90, true, "#6CCB5F")]
    [InlineData(30, true, "#FCE100")]
    [InlineData(10, true, "#FF99A4")]
    [InlineData(90, false, "#0F7B0F")]
    [InlineData(10, false, "#C42B1C")]
    public void FillColor_Thresholds(int percent, bool dark, string hex) =>
        Assert.Equal(ColorTranslator.FromHtml(hex).ToArgb(), TrayIconRenderer.FillColor(percent, dark).ToArgb());

    [Fact]
    public void Connected_DrawsFillColour()
    {
        using var b = Pixels(new TrayGlyph(90, false, true));
        Assert.Contains(All(b), c => Near(c, ColorTranslator.FromHtml("#6CCB5F")));
    }

    [Fact]
    public void NotConnected_HasNoFill()
    {
        using var b = Pixels(new TrayGlyph(90, false, false));
        var statusColours = new[] { "#6CCB5F", "#FCE100", "#FF99A4" }.Select(ColorTranslator.FromHtml).ToList();
        Assert.DoesNotContain(All(b), c => statusColours.Any(s => Near(c, s)));
        Assert.Contains(All(b), c => c.A > 0);
    }

    [Fact]
    public void Charging_DrawsBolt()
    {
        using var plain = Pixels(new TrayGlyph(90, false, true));
        using var charging = Pixels(new TrayGlyph(90, true, true));
        Assert.NotEqual(All(plain).Select(c => c.ToArgb()), All(charging).Select(c => c.ToArgb()));
    }

    [Fact]
    public void Glyph_UsesLowestBud_AndAnyCharging()
    {
        var battery = new BatteryLevels(new BatteryLevel(80, false), new BatteryLevel(55, true), new BatteryLevel(10, false));
        Assert.Equal(new TrayGlyph(55, true, true), TrayGlyph.From(ConnectionStatus.Connected, battery));
        Assert.Equal(new TrayGlyph(null, false, false), TrayGlyph.From(ConnectionStatus.NotConnected, battery));
    }
}
