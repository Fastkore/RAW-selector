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

        if (args.Length >= 1 && args[0] is "--correct")
        {
            return RunCorrectCli(args);
        }

        if (args.Length >= 1 && args[0] is "--analyze")
        {
            return RunAnalyzeCli(args);
        }

        if (args.Length >= 1 && args[0] is "--self-test")
        {
            return RunSelfTest();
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

    /// <summary>
    /// Проверка коррекции без GUI: --correct in.jpg|RW2 out.jpg [exposure=0.3 contrast=10 …]
    /// </summary>
    private static int RunCorrectCli(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine(
                "Использование: RawSelector --correct <вход> <выход.jpg> [exposure=0.3] [contrast=10] [highlights=-20] [shadows=15] [temperature=10] [tint=-5] [saturation=8] [vibrance=12] [sharpen=25] [denoise=10]");
            return 2;
        }

        try
        {
            var edit = new Models.ColorCorrectionSettings();
            for (var i = 3; i < args.Length; i++)
            {
                var parts = args[i].Split('=', 2, StringSplitOptions.TrimEntries);
                if (parts.Length != 2 || !double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var value))
                {
                    Console.Error.WriteLine($"Пропуск параметра: {args[i]}");
                    continue;
                }

                switch (parts[0].ToLowerInvariant())
                {
                    case "exposure": edit.Exposure = value; break;
                    case "contrast": edit.Contrast = value; break;
                    case "highlights": edit.Highlights = value; break;
                    case "shadows": edit.Shadows = value; break;
                    case "temperature": edit.Temperature = value; break;
                    case "tint": edit.Tint = value; break;
                    case "saturation": edit.Saturation = value; break;
                    case "vibrance": edit.Vibrance = value; break;
                    case "sharpen": edit.Sharpen = value; break;
                    case "denoise": edit.Denoise = value; break;
                    default:
                        Console.Error.WriteLine($"Неизвестный параметр: {parts[0]}");
                        break;
                }
            }

            edit.Clamp();
            var input = args[1];
            var output = args[2];
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);

            var ext = Path.GetExtension(input);
            if (ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".png", StringComparison.OrdinalIgnoreCase))
            {
                var bytes = File.ReadAllBytes(input);
                var corrected = ColorCorrectionService.ApplyToJpeg(bytes, edit, quality: 92);
                File.WriteAllBytes(output, corrected);
            }
            else
            {
                RawDecoder.ExportJpeg(input, output, RawDecoder.DefaultJpegQuality, edit);
            }

            Console.WriteLine($"OK {output} edit={(edit.IsDefault ? "default" : "custom")}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static int RunSelfTest()
    {
        try
        {
            var folder = Path.Combine(Path.GetTempPath(), "raw-selector-self-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var store = new RatingStore();
                store.Load(folder);
                store.Set("A.RW2", 4, true, false);
                store.Set("B.RW2", 0, false, true);
                store.SetEdit("A.RW2", new Models.ColorCorrectionSettings
                {
                    Exposure = 0.5,
                    Contrast = 12,
                    Shadows = 20,
                    Temperature = -8,
                    Vibrance = 15,
                    Sharpen = 25
                });

                var again = new RatingStore();
                again.Load(folder);
                var record = again.Get("A.RW2");
                if (record.Rating != 4 || !record.Selected || record.Rejected || record.Edit is null)
                {
                    Console.Error.WriteLine("FAIL: rating/selected/edit missing after reload");
                    return 1;
                }

                var rejected = again.Get("B.RW2");
                if (!rejected.Rejected || rejected.Rating != 0 || rejected.Selected || again.Get("C.RW2").Rejected)
                {
                    Console.Error.WriteLine("FAIL: rejected flag mismatch");
                    return 1;
                }

                if (Math.Abs(record.Edit.Exposure - 0.5) > 0.001 ||
                    Math.Abs(record.Edit.Sharpen - 25) > 0.001)
                {
                    Console.Error.WriteLine("FAIL: edit values mismatch");
                    return 1;
                }

                var corrected = ColorCorrectionService.ApplyToJpeg(
                    File.ReadAllBytes(CreateSelfTestJpeg()),
                    record.Edit,
                    quality: 90);
                if (corrected.Length < 100)
                {
                    Console.Error.WriteLine("FAIL: corrected jpeg too small");
                    return 1;
                }

                Console.WriteLine("OK self-test");
                return 0;
            }
            finally
            {
                try { Directory.Delete(folder, recursive: true); } catch { /* ignore */ }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static string CreateSelfTestJpeg()
    {
        var path = Path.Combine(Path.GetTempPath(), "raw-selector-self-test.jpg");
        using var image = new ImageMagick.MagickImage(new ImageMagick.MagickColor("#6688aa"), 64, 64);
        image.Format = ImageMagick.MagickFormat.Jpeg;
        image.Quality = 85;
        image.Write(path);
        return path;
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
                    Console.WriteLine($"{Path.GetFileName(file)}\tsharp={metrics.SharpnessScore:0.#}\tnoise={metrics.NoiseScore:0.#}\texposure={metrics.ExposureScore:0.#}\tscore={metrics.QualityScore:0.#}\thi={metrics.HighlightClipPercent:0.##}%\t{metrics.ExifLine}");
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
            Console.WriteLine($"sharp={one.SharpnessScore:0.#} noise={one.NoiseScore:0.#} exposure={one.ExposureScore:0.#} score={one.QualityScore:0.#}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
