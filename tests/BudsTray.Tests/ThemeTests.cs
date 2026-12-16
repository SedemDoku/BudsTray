using System.Windows;
using System.Windows.Media;
using BudsTray.Themes;

namespace BudsTray.Tests;

public class ThemeTests
{
    private static string Hex(object brush) => ((SolidColorBrush)brush).Color.ToString();

    [Fact]
    public void ThemeManager_SwapsTokens()
    {
        WpfHost.Run(() =>
        {
            var app = Application.Current;
            ThemeManager.Apply(app, dark: true);
            Assert.Equal("#FF202020", Hex(app.Resources["BgFlyout"]));
            Assert.Equal("#FF2E3440", Hex(app.Resources["BudBody"]));
            ThemeManager.Apply(app, dark: false);
            Assert.Equal("#FFF3F3F3", Hex(app.Resources["BgFlyout"]));
            Assert.Equal("#FFD9DCE3", Hex(app.Resources["BudBody"]));
            Assert.Single(app.Resources.MergedDictionaries, d => d.Contains("BgFlyout"));
        });
    }
}

public class RenderingTests
{
    [Fact]
    public void App_DrawsInSoftware_SoGpuDriversDontSetUpPerProcessState()
    {
        // GPU drawing makes WPF initialise both laptop GPUs' drivers: ~150 MB for a 368 px panel.
        App.ConfigureRendering();
        Assert.Equal(System.Windows.Interop.RenderMode.SoftwareOnly, System.Windows.Media.RenderOptions.ProcessRenderMode);
    }
}
