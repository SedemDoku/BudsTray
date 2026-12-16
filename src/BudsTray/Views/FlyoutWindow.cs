using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using BudsTray.ViewModels;
using Forms = System.Windows.Forms;

namespace BudsTray.Views;

/// <summary>The borderless flyout above the tray: rounded Windows 11 corners and shadow, hides when it loses focus.</summary>
public sealed class FlyoutWindow : Window
{
    private const int Gap = 12;
    private readonly FlyoutViewModel _vm;
    private Anchor? _anchor;

    /// <summary>Where the flyout is pinned, in DIPs: the work area, the cursor, and the taskbar's edge.</summary>
    private sealed record Anchor(Rect Area, Point Cursor, bool Top, bool Left, bool Right);

    public FlyoutWindow(FlyoutViewModel vm, IFlyoutHost host)
    {
        _vm = vm;
        Title = "BudsTray";
        Width = 368;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.SingleBorderWindow;
        ShowInTaskbar = false;
        Topmost = true;
        SetResourceReference(BackgroundProperty, "BgFlyout");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new Thickness(0),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            UseAeroCaptionButtons = false,
        });
        Content = new FlyoutView { DataContext = vm, Host = host };
        Deactivated += (_, _) => HideNow();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) HideNow(); };
        SourceInitialized += (_, _) => RoundCorners();
        SizeChanged += (_, _) => Place(); // content grows when the buds connect or a toast appears: stay pinned to the taskbar
    }

    /// <summary>When the flyout last hid itself; lets the tray ignore the click that caused it.</summary>
    public long HiddenAt { get; private set; }

    public void ShowNearTray()
    {
        _vm.Refresh();
        var cursor = Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(cursor);
        var area = screen.WorkingArea;
        var bounds = screen.Bounds;

        _anchor = null;
        Opacity = 0;
        Show(); // needs a window handle before we know this monitor's DPI
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        _anchor = new Anchor(
            new Rect(area.Left / dpi.DpiScaleX, area.Top / dpi.DpiScaleY, area.Width / dpi.DpiScaleX, area.Height / dpi.DpiScaleY),
            new Point(cursor.X / dpi.DpiScaleX, cursor.Y / dpi.DpiScaleY),
            Top: area.Top > bounds.Top, Left: area.Left > bounds.Left, Right: area.Right < bounds.Right);
        MaxHeight = _anchor.Area.Height - 2 * Gap;
        UpdateLayout();
        Place();
        Opacity = 1;
        Activate();
        Focus();
    }

    private void Place()
    {
        if (_anchor is not { } a || !IsVisible) return;
        var (w, h) = (ActualWidth, ActualHeight);
        double ClampX(double x) => Math.Clamp(x, a.Area.Left + Gap, Math.Max(a.Area.Left + Gap, a.Area.Right - w - Gap));
        double ClampY(double y) => Math.Clamp(y, a.Area.Top + Gap, Math.Max(a.Area.Top + Gap, a.Area.Bottom - h - Gap));

        if (a.Left || a.Right)
        {
            Left = a.Left ? a.Area.Left + Gap : a.Area.Right - w - Gap;
            Top = ClampY(a.Cursor.Y - h / 2);
        }
        else
        {
            Left = ClampX(a.Cursor.X - w / 2);
            Top = a.Top ? a.Area.Top + Gap : a.Area.Bottom - h - Gap; // bottom taskbar, or auto-hidden
        }
    }

    public void HideNow()
    {
        if (!IsVisible) return;
        HiddenAt = Environment.TickCount64;
        _anchor = null;
        Hide();
    }

    private void RoundCorners()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var round = 2; // DWMWCP_ROUND
        _ = DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE (Windows 11; ignored elsewhere)
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
