using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BudsTray.Core;
using BudsTray.Core.Features;
using BudsTray.Themes;
using BudsTray.ViewModels;
using BudsTray.Views;

namespace BudsTray.Tests;

public class FlyoutViewTests
{
    private static readonly string Shots = Path.Combine(FindRepo(), ".superpowers", "sdd", "2026-12-16-budstray-ui");

    private static string FindRepo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, ".git"))) dir = dir.Parent;
        return dir?.FullName ?? Path.GetTempPath();
    }

    private static (FlyoutView View, FlyoutViewModel Vm) Build(BudsController c, bool dark = true)
    {
        return WpfHost.Run(() =>
        {
            ThemeManager.Apply(Application.Current, dark);
            var vm = new FlyoutViewModel(c, a => Application.Current.Dispatcher.BeginInvoke(a));
            vm.Refresh();
            var view = new FlyoutView { DataContext = vm };
            Layout(view);
            return (view, vm);
        });
    }

    private static void Layout(FrameworkElement view)
    {
        view.Measure(new Size(368, double.PositiveInfinity));
        view.Arrange(new Rect(0, 0, 368, view.DesiredSize.Height));
        view.UpdateLayout();
    }

    private static bool Shown(DependencyObject d)
    {
        for (var e = d; e is not null; e = VisualTreeHelper.GetParent(e))
            if (e is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    private static List<string> VisibleTexts(DependencyObject root) =>
        AssetTests.Descendants(root).OfType<TextBlock>().Where(Shown).Select(t => t.Text).ToList();

    private static void Save(FrameworkElement view, string name)
    {
        Directory.CreateDirectory(Shots);
        var dpi = 2.0;
        var bitmap = new RenderTargetBitmap((int)(view.ActualWidth * dpi), (int)(view.ActualHeight * dpi), 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(Shots, name));
        png.Save(file);
    }

    [Fact]
    public async Task Flyout_RendersMain()
    {
        await using var c = await FlyoutViewModelTests.Connected(FlyoutViewModelTests.AllSettings());
        var (view, _) = Build(c);
        WpfHost.Run(() =>
        {
            var texts = VisibleTexts(view);
            foreach (var expected in new[] { "Connected", "Noise control", "Off", "Transparency", "Noise cancelling", "Strength", "Level 8",
                         "Adaptive noise cancelling", "Game mode", "Low latency", "Spatial audio", "On · head tracking", "Two devices",
                         "Ear detection", "Equalizer", "Bass boost", "Sound scene", "Music", "Touch controls",
                         "Left", "Case", "Right", "90", "--", "Reconnect" })
                Assert.Contains(expected, texts);
            Assert.Contains(texts, t => t.StartsWith("Firmware "));
            Assert.DoesNotContain("Take your buds out of the case", texts);
            Assert.DoesNotContain("Left bud", texts);
            Save(view, "flyout-main-dark.png");
        });
        var (light, _) = Build(c, dark: false);
        WpfHost.Run(() => Save(light, "flyout-main-light.png"));
        WpfHost.Run(() => ThemeManager.Apply(Application.Current, true));
    }

    [Fact]
    public async Task Flyout_RendersNotConnected()
    {
        await using var c = new BudsController(_ => new FakeBuds(), () => [], TimeProvider.System, null);
        var (view, _) = Build(c);
        WpfHost.Run(() =>
        {
            var texts = VisibleTexts(view);
            Assert.Contains("Take your buds out of the case", texts);
            Assert.Contains("Try now", texts);
            Assert.DoesNotContain("Noise control", texts);
            Assert.DoesNotContain("Game mode", texts);
            Save(view, "flyout-offline-dark.png");
        });
    }

    [Fact]
    public async Task Flyout_TouchPage()
    {
        await using var c = await FlyoutViewModelTests.Connected(FlyoutViewModelTests.AllSettings());
        var (view, vm) = Build(c);
        WpfHost.Run(() =>
        {
            vm.Page = FlyoutPage.Touch;
            Layout(view);
            var texts = VisibleTexts(view);
            foreach (var expected in new[] { "Touch controls", "Left bud", "Right bud", "Single tap", "Double tap", "Long press", "Play / pause", "Noise control" })
                Assert.Contains(expected, texts);
            Assert.DoesNotContain("Equalizer", texts);
            Save(view, "flyout-touch-dark.png");
        });
    }

    [Fact]
    public async Task Flyout_MoreSettingsPage()
    {
        await using var c = await FlyoutViewModelTests.Connected(CapturedFeaturesTests.WithCapturedSettings());
        var (view, vm) = Build(c);
        WpfHost.Run(() =>
        {
            var main = VisibleTexts(view);
            Assert.Contains("Touch controls", main);
            Assert.Contains("More settings", main);
            vm.Page = FlyoutPage.More;
            Layout(view);
            var texts = VisibleTexts(view);
            foreach (var expected in new[] { "More settings", "Auto-answer calls", "Adaptive sound", "Personalized noise cancelling",
                         "Find my buds", "Left", "Right", "Both", "Fit test", "Not tested", "Run test" })
                Assert.Contains(expected, texts);
            Assert.DoesNotContain("Equalizer", texts);
            Assert.DoesNotContain("Stop", texts);
            Save(view, "flyout-more-dark.png");
        });
    }

    [Fact]
    public async Task Flyout_ShowsToast()
    {
        var buds = FlyoutViewModelTests.AllSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        buds.Reject(SettingIds.LowLatency, 0x03);
        var (view, vm) = Build(c);
        WpfHost.RunAsync(async () =>
        {
            await vm.ToggleTileAsync(vm.Tiles[0]);
            Layout(view);
            var texts = VisibleTexts(view);
            Assert.Contains("Game mode didn't change", texts);
            Assert.Contains(FlyoutViewModel.RefusedDetail, texts);
            Save(view, "flyout-toast-dark.png");
        });
    }
}
