using Avalonia;

namespace ClaudeManager;

internal static class Program
{
    private static Mutex? _singleInstanceMutex;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && !args[0].Equals("ui", StringComparison.OrdinalIgnoreCase) && !args[0].Equals("--gui", StringComparison.OrdinalIgnoreCase))
        {
            return CliRunner.RunAsync(args).GetAwaiter().GetResult();
        }

        _singleInstanceMutex = new Mutex(initiallyOwned: true, "Local\\ClaudeManager.Gui.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            SingleInstanceIpc.SignalExistingInstance();
            return 0;
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
        }
        finally
        {
            _singleInstanceMutex.ReleaseMutex();
            _singleInstanceMutex.Dispose();
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
