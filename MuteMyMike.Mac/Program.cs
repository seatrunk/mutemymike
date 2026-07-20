using System.Runtime.InteropServices;
using Avalonia;

namespace MuteMyMike.Mac;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            Console.Error.WriteLine("MuteMyMike.Mac runs on macOS only (Apple Silicon / osx-arm64).");
            Environment.Exit(1);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
