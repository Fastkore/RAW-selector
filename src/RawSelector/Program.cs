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

        if (args.Length >= 1 && args[0] is "--analyze")
        {
            return RunAnalyzeCli(args);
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

    private static int RunAnalyzeCli(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Использование: RawSelector --analyze <файл.RW2|папка>");
            return 2;
        }

        try
        {
            var path = args[1];
            if (Directory.Exists(path))
            {
                var files = PhotoScanner.FindRawFiles(path);
                var list = new List<Models.PhotoQualityMetrics>(files.Count);
                foreach (var file in files)
                {
                    var metrics = QualityAnalyzer.Analyze(file);
                    list.Add(metrics);
                    Console.WriteLine($"{Path.GetFileName(file)}\tsharp={metrics.AbsoluteSharpness:0.###}\thi={metrics.HighlightClipPercent:0.##}%\t{metrics.ExifLine}");
                }

                new FolderQualityService().RankFolder(list);
                var soft = list.Count(m => m.IsSoftReject);
                Console.WriteLine($"--- soft={soft}/{list.Count}");
                return 0;
            }

            var one = QualityAnalyzer.Analyze(path);
            Console.WriteLine(one.ExifLine);
            Console.WriteLine(one.SharpnessLine);
            Console.WriteLine(one.ClipLine);
            Console.WriteLine($"absolute={one.AbsoluteSharpness:0.###}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
