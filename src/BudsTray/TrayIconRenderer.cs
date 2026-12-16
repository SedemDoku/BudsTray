using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using BudsTray.Core;
using BudsTray.Core.Protocol;

namespace BudsTray;

/// <summary>What the tray icon shows: the lowest bud level, whether a bud is charging, and whether we're connected.</summary>
public sealed record TrayGlyph(int? Percent, bool Charging, bool Connected)
{
    public static TrayGlyph From(ConnectionStatus status, BatteryLevels? battery)
    {
        if (status != ConnectionStatus.Connected) return new TrayGlyph(null, false, false);
        var buds = new[] { battery?.Left, battery?.Right }.Where(l => l is not null).Select(l => l!.Value).ToList();
        return new TrayGlyph(buds.Count == 0 ? null : buds.Min(l => l.Percent), buds.Any(l => l.Charging), true);
    }
}

/// <summary>Draws the tray icon: a battery outline filled to the lowest bud level, coloured by level.</summary>
public static class TrayIconRenderer
{
    public static Color FillColor(int percent, bool darkTaskbar) => (percent, darkTaskbar) switch
    {
        ( >= 40, true) => ColorTranslator.FromHtml("#6CCB5F"),
        ( >= 20, true) => ColorTranslator.FromHtml("#FCE100"),
        (_, true) => ColorTranslator.FromHtml("#FF99A4"),
        ( >= 40, false) => ColorTranslator.FromHtml("#0F7B0F"),
        ( >= 20, false) => ColorTranslator.FromHtml("#9D5D00"),
        _ => ColorTranslator.FromHtml("#C42B1C"),
    };

    public static Icon Render(TrayGlyph glyph, bool darkTaskbar, int sizePx)
    {
        var s = sizePx / 32f;
        var ink = darkTaskbar ? Color.White : Color.Black;
        var outline = glyph.Connected ? ink : Color.FromArgb(165, ink);

        using var bitmap = new Bitmap(sizePx, sizePx);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var stroke = Math.Max(1.25f, 2.2f * s);
            var body = new RectangleF(2 * s, 8.5f * s, 25 * s, 15 * s);
            using (var pen = new Pen(outline, stroke))
            using (var path = Rounded(body, 3.5f * s))
                g.DrawPath(pen, path);
            using (var nub = new SolidBrush(outline))
            using (var path = Rounded(new RectangleF(28 * s, 12.5f * s, 2.5f * s, 7 * s), 1 * s))
                g.FillPath(nub, path);

            if (glyph.Connected && glyph.Percent is { } percent)
            {
                var inset = stroke / 2 + 1.6f * s;
                var inner = RectangleF.Inflate(body, -inset, -inset);
                var width = Math.Max(inner.Width * Math.Clamp(percent, 0, 100) / 100f, 1.5f * s);
                using var fill = new SolidBrush(FillColor(percent, darkTaskbar));
                using var path = Rounded(new RectangleF(inner.X, inner.Y, width, inner.Height), 1.5f * s);
                g.FillPath(fill, path);
            }

            if (glyph.Connected && glyph.Charging)
            {
                PointF P(float x, float y) => new(x * s, y * s);
                var bolt = new[] { P(16.5f, 6f), P(9.5f, 17f), P(14.5f, 17f), P(12.5f, 26f), P(20f, 14.5f), P(15f, 14.5f) };
                using var halo = new Pen(darkTaskbar ? Color.Black : Color.White, Math.Max(1f, 1.6f * s)) { LineJoin = LineJoin.Round };
                using var fill = new SolidBrush(ink);
                g.DrawPolygon(halo, bolt);
                g.FillPolygon(fill, bolt);
            }
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
