using System.Drawing;

namespace BudsTray.Views;

/// <summary>Where the flyout goes, in the target monitor's physical pixels, so mixed-DPI setups can't skew it.</summary>
public static class FlyoutPlacement
{
    public const int GapDip = 12;

    /// <param name="area">The monitor's work area, in pixels.</param>
    /// <param name="bounds">The monitor's full bounds, in pixels (the taskbar is on the side where they differ).</param>
    /// <param name="cursor">Where the tray was clicked, in pixels.</param>
    /// <param name="size">The flyout's size at this monitor's scale, in pixels.</param>
    /// <param name="scale">The monitor's scale (1.25 for 125 %).</param>
    public static Point Compute(Rectangle area, Rectangle bounds, Point cursor, Size size, double scale)
    {
        var gap = (int)Math.Round(GapDip * scale);
        int ClampX(int x) => Math.Clamp(x, area.Left + gap, Math.Max(area.Left + gap, area.Right - size.Width - gap));
        int ClampY(int y) => Math.Clamp(y, area.Top + gap, Math.Max(area.Top + gap, area.Bottom - size.Height - gap));

        var left = area.Left > bounds.Left;
        var right = area.Right < bounds.Right;
        var top = area.Top > bounds.Top;
        if (left || right)
            return new Point(left ? area.Left + gap : area.Right - size.Width - gap, ClampY(cursor.Y - size.Height / 2));
        return new Point(ClampX(cursor.X - size.Width / 2), top ? area.Top + gap : area.Bottom - size.Height - gap);
    }
}
