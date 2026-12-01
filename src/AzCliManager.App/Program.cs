using Avalonia;

namespace AzCliManager.App;

internal static class Program
{
    public static bool StartMinimized { get; private set; }
    public static string? DataDirOverride { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        StartMinimized = args.Any(a =>
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "-m", StringComparison.OrdinalIgnoreCase));

        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--data-dir", StringComparison.OrdinalIgnoreCase))
            {
                DataDirOverride = args[i + 1];
                break;
            }
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
