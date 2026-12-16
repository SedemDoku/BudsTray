using BudsTray.Core;
using BudsTray.Core.Features;
using BudsTray.Core.Transport;

namespace BudsTray.Tests;

public class PanelFormTests
{
    private static FakeBuds AllSettings()
    {
        var buds = new FakeBuds();
        buds.Configs[SettingIds.LowLatency] = [0x01];
        buds.Configs[SettingIds.DualConnection] = [0x00];
        buds.Configs[SettingIds.EarDetection] = [0x00, 0x00];
        buds.Configs[SettingIds.EqPreset] = [0x05];
        buds.Configs[SettingIds.Noise] = [0x01, 0x07];
        buds.Configs[SettingIds.AdaptiveAnc] = [0x00];
        buds.Configs[SettingIds.SpatialRead] = [0x09];
        buds.Configs[SettingIds.Scene] = [0x01, 0x02];
        buds.Configs[SettingIds.Touch] = [0x04, 0x01, 0x01, 0x01, 0x03, 0x03, 0x03, 0x06, 0x06];
        return buds;
    }

    /// <summary>Runs WinForms code on its own STA thread, as the app does.</summary>
    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }

    private static async Task<BudsController> Connected(FakeBuds buds)
    {
        var controller = new BudsController(_ => buds, () => [new PairedBuds(1, "REDMI Buds 6 Pro", true)], TimeProvider.System, null);
        _ = controller.RunAsync(CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (controller.Status != ConnectionStatus.Connected)
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("controller never connected");
            await Task.Delay(10);
        }
        return controller;
    }

    private static List<Control> All(Control root) =>
        root.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(All(c))).ToList();

    [Fact]
    public async Task Panel_ShowsEveryAnsweredSetting_WithReadValues()
    {
        await using var controller = await Connected(AllSettings());
        OnSta(() =>
        {
            using var panel = new PanelForm(controller);
            panel.Bind();
            var controls = All(panel);
            var texts = controls.Select(c => c.Text).ToList();

            Assert.Contains("Game Mode (low latency)", texts);
            Assert.True(controls.OfType<CheckBox>().Single(c => c.Text == "Game Mode (low latency)").Checked);
            Assert.False(controls.OfType<CheckBox>().Single(c => c.Text == "Connect to two devices").Checked);
            Assert.True(controls.OfType<RadioButton>().Single(c => c.Text == "Noise cancelling").Checked);
            Assert.Contains("Level: 8", texts);
            Assert.Contains("Adaptive noise cancelling", texts);
            Assert.Contains("Bass boost", controls.OfType<ComboBox>().Select(c => c.Text));
            Assert.Contains("Music", controls.OfType<ComboBox>().Select(c => c.Text));
            Assert.True(controls.OfType<CheckBox>().Single(c => c.Text == "Head tracking").Checked);
            Assert.Contains("raw: 00 00 (unconfirmed)", texts);
            Assert.Contains("L 90% · R 90% · Case --%", texts);
            Assert.DoesNotContain("Touch controls (unconfirmed)", texts);

            var more = All(panel).OfType<LinkLabel>().Single();
            typeof(LinkLabel).GetMethod("OnLinkClicked", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(more, [new LinkLabelLinkClickedEventArgs(more.Links[0])]);
            var expanded = All(panel);
            Assert.Contains("Touch controls (unconfirmed)", expanded.Select(c => c.Text));
            Assert.Equal(6, expanded.OfType<ComboBox>().Count(c => c.Width == 120));

            if (Environment.GetEnvironmentVariable("BUDSTRAY_PANEL_PNG") is { Length: > 0 } path)
            {
                panel.Show();
                panel.PerformLayout();
                using var bitmap = new Bitmap(panel.Width, panel.Height);
                panel.DrawToBitmap(bitmap, new Rectangle(Point.Empty, panel.Size));
                bitmap.Save(path);
            }
        });
    }

    [Fact]
    public void Panel_NotConnected_ShowsStatusOnly()
    {
        var controller = new BudsController(_ => new FakeBuds(), () => [], TimeProvider.System, null);
        OnSta(() =>
        {
            using var panel = new PanelForm(controller);
            panel.Bind();
            var controls = All(panel);
            Assert.Contains("Not connected", controls.Select(c => c.Text));
            Assert.Empty(controls.OfType<CheckBox>());
        });
    }
}
