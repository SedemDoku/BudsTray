using System.Windows;
using System.Windows.Media;
using BudsTray.Views;

namespace BudsTray.Tests;

public class AssetTests
{
    public static readonly string[] IconKeys =
    [
        "Icon.NoiseOff", "Icon.Transparency", "Icon.Anc", "Icon.Game", "Icon.Spatial", "Icon.HeadTracking",
        "Icon.TwoDevices", "Icon.Eq", "Icon.Scene", "Icon.Touch", "Icon.Ear", "Icon.ChevronRight",
        "Icon.ChevronDown", "Icon.Back", "Icon.More", "Icon.Refresh", "Icon.Bolt", "Icon.Warning", "Icon.Bluetooth",
    ];

    [Fact]
    public void Icons_AllParse()
    {
        WpfHost.Run(() =>
        {
            var icons = new ResourceDictionary { Source = new Uri("pack://application:,,,/BudsTray;component/Themes/Icons.xaml") };
            foreach (var key in IconKeys)
            {
                var geometry = Assert.IsAssignableFrom<Geometry>(icons[key]);
                Assert.False(geometry.Bounds.IsEmpty, key);
                Assert.InRange(geometry.Bounds.Right, 1, 24.01);
                Assert.InRange(geometry.Bounds.Bottom, 1, 24.01);
            }
        });
    }

    [Fact]
    public void BudsPhoto_LoadsWithSeeThroughBackground()
    {
        WpfHost.Run(() =>
        {
            var image = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/BudsTray;component/Assets/buds.png"));
            var bgra = new System.Windows.Media.Imaging.FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            var px = new byte[w * h * 4];
            bgra.CopyPixels(px, w * 4, 0);
            Assert.Equal(0, px[3]); // top-left corner is see-through
            Assert.Equal(255, px[((h * 3 / 4) * w + w / 2) * 4 + 3]); // the case front is solid
            Assert.InRange(h, 300, 400); // sharp at 2x, not the 1600 px original
        });
    }

    [Fact]
    public void Flyout_ShowsTheBudsPhoto()
    {
        WpfHost.Run(() =>
        {
            BudsTray.Themes.ThemeManager.Apply(Application.Current, dark: true);
            var view = new FlyoutView();
            var art = (FrameworkElement)view.FindName("Art");
            var image = Assert.IsType<System.Windows.Controls.Image>(art);
            Assert.EndsWith("Assets/buds.png", image.Source.ToString());
        });
    }

    internal static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }
}
