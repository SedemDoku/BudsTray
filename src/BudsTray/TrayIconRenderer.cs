using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace BudsTray;

/// <summary>Draws the tray icon: the lowest bud level as a number, or a dash when unknown.</summary>
public static class TrayIconRenderer
{
    public static Icon Render(int? number, bool connected, bool darkTaskbar, int sizePx)
    {
        var text = connected && number is { } n ? n.ToString() : "–";
        var baseColor = darkTaskbar ? Color.White : Color.Black;
        var color = connected ? baseColor : Color.FromArgb(140, baseColor);

        using var bitmap = new Bitmap(sizePx, sizePx);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var emSize = sizePx * (text.Length >= 3 ? 0.50f : 0.72f);
            using var font = new Font("Segoe UI", emSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(color);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(text, font, brush, new RectangleF(-sizePx * 0.1f, 0, sizePx * 1.2f, sizePx), format);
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

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
