namespace BudsTray;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(initiallyOwned: true, @"Local\BudsTray.SingleInstance", out var first);
        if (!first) return;

        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.Run(new TrayApp());
    }
}
