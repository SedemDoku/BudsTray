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
    public void Illustration_DrawsAllShapes_WithThemeBrushes()
    {
        WpfHost.Run(() =>
        {
            BudsTray.Themes.ThemeManager.Apply(Application.Current, dark: true);
            var art = new BudsIllustration();
            art.Measure(new Size(240, 120));
            art.Arrange(new Rect(0, 0, 240, 120));
            var paths = Descendants(art).OfType<System.Windows.Shapes.Path>().ToList();
            Assert.Equal(25, paths.Count); // every shape in the Figma export
            Assert.All(paths, p => Assert.Contains(((SolidColorBrush)p.Fill).Color.ToString(), new[] { "#FF2E3440", "#FF1C2028", "#FF5A6272" }));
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
