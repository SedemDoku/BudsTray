using System.Drawing;
using BudsTray.Views;

namespace BudsTray.Tests;

public class FlyoutPlacementTests
{
    [Fact]
    public void BottomTaskbar_PinsAboveIt_NearCursor()
    {
        // 1920×1080 at 125 %, taskbar 48 px at the bottom; flyout 460×1000 px.
        var p = FlyoutPlacement.Compute(new Rectangle(0, 0, 1920, 1032), new Rectangle(0, 0, 1920, 1080), new Point(1800, 1060), new Size(460, 1000), scale: 1.25);
        Assert.Equal(new Point(1920 - 460 - 15, 1032 - 1000 - 15), p);
    }

    [Fact]
    public void SecondMonitor_UsesItsOwnPixels()
    {
        // Left monitor at 100 % from x = -1920; cursor there; flyout 368×700 px at that monitor's scale.
        var p = FlyoutPlacement.Compute(new Rectangle(-1920, 0, 1920, 1040), new Rectangle(-1920, 0, 1920, 1080), new Point(-100, 1060), new Size(368, 700), scale: 1.0);
        Assert.Equal(new Point(-368 - 12, 1040 - 700 - 12), p);
    }

    [Fact]
    public void TopAndSideTaskbars()
    {
        var top = FlyoutPlacement.Compute(new Rectangle(0, 48, 1920, 1032), new Rectangle(0, 0, 1920, 1080), new Point(960, 10), new Size(368, 600), 1.0);
        Assert.Equal(new Point(960 - 184, 48 + 12), top);
        var left = FlyoutPlacement.Compute(new Rectangle(60, 0, 1860, 1080), new Rectangle(0, 0, 1920, 1080), new Point(20, 900), new Size(368, 600), 1.0);
        Assert.Equal(new Point(60 + 12, 1080 - 600 - 12), left);
    }

    [Fact]
    public void AutoHiddenTaskbar_TreatedAsBottom()
    {
        var p = FlyoutPlacement.Compute(new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1080), new Point(400, 1079), new Size(460, 1050), 1.25);
        Assert.Equal(new Point(400 - 230, 1080 - 1050 - 15), p);
    }
}
