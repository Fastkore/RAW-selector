using Avalonia;
using RawSelector.Services;

namespace RawSelector;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length >= 1 && args[0] is "--decode" or "--export-jpeg")
        {
            return RunDecodeCli(args);
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static int RunDecodeCli(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("Использование: RawSelector --decode <вход.RW2> <выход.jpg>");
            return 2;
        }

        try
        {
            RawDecoder.ExportJpeg(args[1], args[2]);
            Console.WriteLine($"OK {args[2]}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
