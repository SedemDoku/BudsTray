namespace BudsTray;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var single = new Mutex(initiallyOwned: true, @"Local\BudsTray.SingleInstance", out var first);
        if (!first) return;

        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
        new App { ShowAtStart = args.Contains("--show") }.Run();
    }
}
