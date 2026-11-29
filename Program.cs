using Avalonia;

namespace DocRegistry;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args is ["--verify-portable-paths", var destination])
        {
            PortableProbe.Write(destination);
            return;
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
}
