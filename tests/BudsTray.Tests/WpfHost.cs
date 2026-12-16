using System.Windows;
using System.Windows.Threading;

namespace BudsTray.Tests;

/// <summary>One STA thread with one WPF Application for all UI tests (WPF allows a single Application per process).</summary>
public static class WpfHost
{
    private static readonly Lazy<Dispatcher> Ui = new(Start);

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.Result;
    }

    public static void Run(Action action) => Ui.Value.Invoke(action);

    public static T Run<T>(Func<T> func) => Ui.Value.Invoke(func);

    /// <summary>Runs async UI code on the WPF thread and waits for it.</summary>
    public static void RunAsync(Func<Task> func) => Ui.Value.InvokeAsync(func).Task.Unwrap().GetAwaiter().GetResult();

    /// <summary>Lets queued dispatcher work (bindings, posted refreshes) run.</summary>
    public static void Pump() => Ui.Value.Invoke(() => { }, DispatcherPriority.ContextIdle);
}
