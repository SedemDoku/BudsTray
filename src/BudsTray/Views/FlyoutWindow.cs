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
    private readonly FlyoutViewModel _vm;
    private Anchor? _anchor;

    /// <summary>Where the flyout is pinned, in the target monitor's pixels, with that monitor's scale.</summary>
    private sealed record Anchor(System.Drawing.Rectangle Area, System.Drawing.Rectangle Bounds, System.Drawing.Point Cursor, double Scale);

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
        SizeChanged += (_, _) => Place(); // content grows when the buds connect or a message appears: stay pinned to the taskbar
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
    }

    /// <summary>When the flyout last hid itself; lets the tray ignore the click that caused it.</summary>
    public long HiddenAt { get; private set; }

    public void ShowNearTray()
    {
        _vm.Refresh();
        var cursor = Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(cursor);
        var scale = MonitorScale(cursor);
        _anchor = new Anchor(screen.WorkingArea, screen.Bounds, cursor, scale);
        MaxHeight = screen.WorkingArea.Height / scale - 2 * FlyoutPlacement.GapDip;

        Opacity = 0;
        Show();
        // Put the window on the target monitor first so it takes that monitor's DPI, then place it exactly.
        Move(screen.WorkingArea.Left, screen.WorkingArea.Top);
        UpdateLayout();
        Place();
        Opacity = 1;
        Activate();
        Focus();
    }

    private void Place()
    {
        if (_anchor is not { } a || !IsVisible) return;
        var size = new System.Drawing.Size((int)Math.Ceiling(ActualWidth * a.Scale), (int)Math.Ceiling(ActualHeight * a.Scale));
        var at = FlyoutPlacement.Compute(a.Area, a.Bounds, a.Cursor, size, a.Scale);
        Move(at.X, at.Y);
        ReattachOpenDropdowns();
    }

    /// <summary>An open dropdown is its own window; after the flyout moves, make it recompute its spot under its box.</summary>
    private void ReattachOpenDropdowns()
    {
        foreach (var box in Descendants(this).OfType<System.Windows.Controls.ComboBox>().Where(b => b.IsDropDownOpen))
        {
            if (box.Template?.FindName("PART_Popup", box) is not System.Windows.Controls.Primitives.Popup popup) continue;
            var offset = popup.HorizontalOffset;
            popup.HorizontalOffset = offset + 1;
            popup.HorizontalOffset = offset;
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    private void Move(int x, int y)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    public void HideNow()
    {
        if (!IsVisible) return;
        HiddenAt = Environment.TickCount64;
        _ = _vm.StopFindingIfRingingAsync(); // never leave the buds beeping behind a closed flyout
        _anchor = null;
        Hide();
    }

    private static double MonitorScale(System.Drawing.Point point)
    {
        var monitor = MonitorFromPoint(new POINT { X = point.X, Y = point.Y }, 2 /* MONITOR_DEFAULTTONEAREST */);
        return GetDpiForMonitor(monitor, 0 /* MDT_EFFECTIVE_DPI */, out var dpiX, out _) == 0 && dpiX > 0 ? dpiX / 96.0 : 1.0;
    }

    private void RoundCorners()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var round = 2; // DWMWCP_ROUND
        _ = DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE (Windows 11; ignored elsewhere)
    }

    private const uint SWP_NOSIZE = 0x0001, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
