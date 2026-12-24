using System.Globalization;
using ImageMagick;
using RawSelector.Models;

namespace RawSelector.Services;

/// <summary>
/// Быстрый разбор качества по встроенному JPEG: гистограмма, клиппинг, резкость, EXIF.
/// </summary>
public static class QualityAnalyzer
{
    private const int AnalysisMaxEdge = 1280;
    private const double HighlightThreshold = 250.0 / 255.0;
    private const double ShadowThreshold = 8.0 / 255.0;

    public static PhotoQualityMetrics Analyze(string rawPath)
    {
        var jpeg = EmbeddedJpegStore.GetOrExtract(rawPath);
        if (jpeg is null || jpeg.Length == 0)
        {
            using var image = new MagickImage(rawPath);
            return AnalyzeImage(image);
        }

        return AnalyzeJpegBytes(jpeg);
    }

    public static PhotoQualityMetrics AnalyzeJpegBytes(byte[] jpeg)
    {
        using var image = new MagickImage(jpeg);
        return AnalyzeImage(image);
    }

    private static PhotoQualityMetrics AnalyzeImage(MagickImage image)
    {
        image.AutoOrient();
        var exif = ReadExif(image);
        ResizeForAnalysis(image);
        var (red, green, blue) = SampleRgb(image);
        var luma = ReadLuma(image);
        var width = (int)image.Width;
        var height = (int)image.Height;

        var histogram = new double[PhotoQualityMetrics.HistogramBins];
        long highlight = 0;
        long shadow = 0;
        long total = luma.Length;
        var sorted = new float[luma.Length];
        for (var i = 0; i < luma.Length; i++)
        {
            var lum = luma[i];
            sorted[i] = lum;
            var bin = Math.Clamp((int)(lum * PhotoQualityMetrics.HistogramBins), 0, PhotoQualityMetrics.HistogramBins - 1);
            histogram[bin]++;
            if (lum >= HighlightThreshold)
            {
                highlight++;
            }

            if (lum <= ShadowThreshold)
            {
                shadow++;
            }
        }

        if (total > 0)
        {
            for (var i = 0; i < histogram.Length; i++)
            {
                histogram[i] /= total;
            }
        }

        Array.Sort(sorted);
        var median = total == 0 ? 0.5 : sorted[(int)(total / 2)];
        var highlightPercent = total == 0 ? 0 : 100.0 * highlight / total;
        var shadowPercent = total == 0 ? 0 : 100.0 * shadow / total;
        var sharpness = SharpnessEstimator.Estimate(luma, width, height);
        var noiseSigma = SharpnessEstimator.EstimateNoiseSigma(luma, width, height);
        var sharpnessScore = SharpnessEstimator.ToScore(sharpness);
        var noiseScore = ScoreNoise(noiseSigma, sharpness.Reliable, exif.Iso);
        var exposureScore = ScoreExposure(highlightPercent, shadowPercent, median, histogram);

        var metrics = new PhotoQualityMetrics
        {
            AbsoluteSharpness = SharpnessEstimator.RankValue(sharpness),
            PeakSharpness = sharpness.Peak,
            SharpnessScore = sharpnessScore,
            SharpnessReliable = sharpness.Reliable,
            TextureCoverage = sharpness.Coverage,
            NoiseSigma = noiseSigma,
            NoiseScore = noiseScore,
            ExposureScore = exposureScore,
            LuminanceHistogram = histogram,
            HighlightClipPercent = highlightPercent,
            ShadowClipPercent = shadowPercent,
            Iso = exif.Iso,
            ExposureSeconds = exif.Exposure,
            Aperture = exif.Aperture,
            FocalLengthMm = exif.Focal,
            CameraMake = exif.Make,
            CameraModel = exif.Model,
            CameraId = exif.CameraId,
            DateTaken = exif.DateTaken,
            RedHistogram = red,
            GreenHistogram = green,
            BlueHistogram = blue,
            Analyzed = true
        };
        FaceDetector.Apply(metrics, image);
        return metrics;
    }

    public static RgbHistogram HistogramFromJpeg(byte[] jpeg)
    {
        using var image = new MagickImage(jpeg);
        image.AutoOrient();
        if (image.Width > 256 || image.Height > 256)
        {
            image.Resize(new MagickGeometry(256, 256) { Greater = true });
        }

        var (red, green, blue) = SampleRgb(image);
        return new RgbHistogram(red, green, blue);
    }

    private static void ResizeForAnalysis(MagickImage image)
    {
        if (image.Width <= AnalysisMaxEdge && image.Height <= AnalysisMaxEdge)
        {
            return;
        }

        image.FilterType = FilterType.Lanczos;
        image.Resize(new MagickGeometry((uint)AnalysisMaxEdge, (uint)AnalysisMaxEdge)
        {
            Greater = true,
            Less = false
        });
    }

    private static float[] ReadLuma(MagickImage image)
    {
        var width = (int)image.Width;
        var height = (int)image.Height;
        var luma = new float[width * height];
        var channels = (int)image.ChannelCount;
        using var pixels = image.GetPixels();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = pixels.GetPixel(x, y);
                var r = pixel.GetChannel(0) / 255f;
                var g = channels > 1 ? pixel.GetChannel(1) / 255f : r;
                var b = channels > 2 ? pixel.GetChannel(2) / 255f : r;
                luma[(y * width) + x] = (0.2126f * r) + (0.7152f * g) + (0.0722f * b);
            }
        }

        return luma;
    }

    internal static double ScoreNoise(double sigma, bool textureReliable, int? iso)
    {
        double imageScore;
        if (sigma <= 1e-6)
        {
            imageScore = 90;
        }
        else
        {
            imageScore = sigma < 0.006
                ? 92
                : 100.0 * Math.Exp(-(sigma - 0.006) / 0.010);
        }

        var isoScore = iso switch
        {
            null => 100,
            >= 6400 => 25,
            >= 3200 => 45,
            >= 1600 => 65,
            >= 800 => 82,
            >= 400 => 92,
            _ => 100
        };

        return Math.Clamp(Math.Min(imageScore, isoScore), 0, 100);
    }

    internal static double ScoreExposure(double highlightPercent, double shadowPercent, double median, double[] histogram)
    {
        var highlight = highlightPercent switch
        {
            >= 12 => 15,
            >= 8 => 35,
            >= 4 => 55,
            >= 2 => 72,
            >= 0.5 => 86,
            _ => 100
        };
        var shadow = shadowPercent switch
        {
            >= 20 => 30,
            >= 12 => 50,
            >= 5 => 72,
            >= 1 => 88,
            _ => 100
        };

        var balance = 100.0;
        if (median < 0.12)
        {
            balance = 35;
        }
        else if (median < 0.20)
        {
            balance = 60;
        }
        else if (median > 0.90)
        {
            balance = 35;
        }
        else if (median > 0.82)
        {
            balance = 62;
        }

        var ends = 0.0;
        if (histogram.Length >= 8)
        {
            for (var i = 0; i < 4; i++)
            {
                ends += histogram[i];
            }

            for (var i = histogram.Length - 4; i < histogram.Length; i++)
            {
                ends += histogram[i];
            }
        }

        var spread = ends >= 0.72 ? 55 : ends >= 0.50 ? 78 : 100;
        return Math.Clamp((highlight * 0.40) + (shadow * 0.20) + (balance * 0.25) + (spread * 0.15), 0, 100);
    }

    private readonly record struct ExifInfo(
        int? Iso,
        double? Exposure,
        double? Aperture,
        double? Focal,
        string? Make,
        string? Model,
        string? CameraId,
        DateTime? DateTaken);

    private static ExifInfo ReadExif(IMagickImage image)
    {
        try
        {
            var profile = image.GetExifProfile();
            if (profile is null)
            {
                return default;
            }

            int? iso = ReadIso(profile);
            double? exposure = ReadRational(profile, ExifTag.ExposureTime);
            double? aperture = ReadRational(profile, ExifTag.FNumber);
            if (aperture is null)
            {
                var apex = ReadRational(profile, ExifTag.ApertureValue);
                if (apex is { } a)
                {
                    aperture = ApertureFromApex(a);
                }
            }

            double? focal = ReadRational(profile, ExifTag.FocalLength);
            var make = ReadText(profile, ExifTag.Make);
            var model = ReadText(profile, ExifTag.Model);
            return new ExifInfo(iso, exposure, aperture, focal, make, model, ReadCameraId(profile, make, model), ReadDate(profile));
        }
        catch
        {
            return default;
        }
    }

    private static (double[] Red, double[] Green, double[] Blue) SampleRgb(MagickImage image)
    {
        var bins = PhotoQualityMetrics.HistogramBins;
        var red = new double[bins];
        var green = new double[bins];
        var blue = new double[bins];
        long total = 0;
        var channels = (int)image.ChannelCount;
        var greenChannel = channels > 1 ? 1 : 0;
        var blueChannel = channels > 2 ? 2 : 0;

        using var pixels = image.GetPixels();
        var width = (int)image.Width;
        var height = (int)image.Height;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = pixels.GetPixel(x, y);
                AddBin(red, pixel.GetChannel(0u) / 255.0);
                AddBin(green, pixel.GetChannel((uint)greenChannel) / 255.0);
                AddBin(blue, pixel.GetChannel((uint)blueChannel) / 255.0);
                total++;
            }
        }

        if (total > 0)
        {
            Normalize(red, total);
            Normalize(green, total);
            Normalize(blue, total);
        }

        return (red, green, blue);
    }

    private static void AddBin(double[] histogram, double value)
    {
        var lum = Math.Clamp(value, 0, 0.999999);
        histogram[(int)(lum * histogram.Length)]++;
    }

    private static void Normalize(double[] histogram, long total)
    {
        for (var i = 0; i < histogram.Length; i++)
        {
            histogram[i] /= total;
        }
    }

    private static string? ReadText(IExifProfile profile, ExifTag<string> tag)
    {
        try
        {
            var text = profile.GetValue(tag)?.Value?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
        catch
        {
            return null;
        }
    }

    private static string? ReadCameraId(IExifProfile profile, string? make, string? model)
    {
        try
        {
            foreach (var value in profile.Values)
            {
                var name = value.Tag.ToString();
                if (!name.Contains("Serial", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var text = value.GetValue()?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(text) && text != "0")
                {
                    return text;
                }
            }
        }
        catch
        {
            // Серийный номер необязателен.
        }

        if (string.IsNullOrWhiteSpace(make) && string.IsNullOrWhiteSpace(model))
        {
            return null;
        }

        return $"{make}|{model}".Trim('|');
    }

    private static DateTime? ReadDate(IExifProfile profile)
    {
        var text = ReadText(profile, ExifTag.DateTimeOriginal) ?? ReadText(profile, ExifTag.DateTime);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!DateTime.TryParseExact(text, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            return null;
        }

        var sub = FindText(profile, "SubsecTimeOriginal");
        if (int.TryParse(sub, NumberStyles.Integer, CultureInfo.InvariantCulture, out var fraction))
        {
            while (fraction > 999)
            {
                fraction /= 10;
            }

            dt = dt.AddMilliseconds(fraction);
        }

        return dt;
    }

    private static string? FindText(IExifProfile profile, string tagName)
    {
        try
        {
            foreach (var value in profile.Values)
            {
                if (!value.Tag.ToString().Equals(tagName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var text = value.GetValue()?.ToString()?.Trim();
                return string.IsNullOrEmpty(text) ? null : text;
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static int? ReadIso(IExifProfile profile)
    {
        var ratings = profile.GetValue(ExifTag.ISOSpeedRatings);
        if (ratings?.Value is { Length: > 0 } arr)
        {
            return arr[0];
        }

        var isoSpeed = profile.GetValue(ExifTag.ISOSpeed);
        if (isoSpeed is not null && isoSpeed.Value > 0)
        {
            return (int)isoSpeed.Value;
        }

        var sos = profile.GetValue(ExifTag.StandardOutputSensitivity);
        if (sos is not null && sos.Value > 0)
        {
            return (int)sos.Value;
        }

        return null;
    }

    private static double? ReadRational(IExifProfile profile, ExifTag<Rational> tag)
    {
        var value = profile.GetValue(tag);
        if (value is null)
        {
            return null;
        }

        var rational = value.Value;
        if (rational.Denominator == 0)
        {
            return null;
        }

        return rational.ToDouble();
    }

    private static double ApertureFromApex(double apex) => Math.Pow(2.0, apex / 2.0);
}
