using ImageMagick;
using RawSelector.Models;

namespace RawSelector.Services;

/// <summary>
/// Быстрый разбор качества по встроенному JPEG: гистограмма, клиппинг, резкость, EXIF.
/// </summary>
public static class QualityAnalyzer
{
    private const int AnalysisMaxEdge = 640;
    private const double HighlightThreshold = 250.0 / 255.0;
    private const double ShadowThreshold = 8.0 / 255.0;

    public static PhotoQualityMetrics Analyze(string rawPath)
    {
        var jpeg = RawPreviewExtractor.TryExtractLargestJpeg(rawPath);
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
        var (iso, exposure, aperture, focal) = ReadExif(image);
        ResizeForAnalysis(image);

        using var gray = image.Clone();
        gray.ColorSpace = ColorSpace.Gray;
        gray.ColorType = ColorType.Grayscale;

        var histogram = new double[PhotoQualityMetrics.HistogramBins];
        long highlight = 0;
        long shadow = 0;
        long total = 0;
        double sharpness = 0;

        using (var pixels = gray.GetPixels())
        {
            var width = (int)gray.Width;
            var height = (int)gray.Height;
            var values = new float[width * height];

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var pixel = pixels.GetPixel(x, y);
                    var lum = pixel.GetChannel(0) / 255f;
                    values[y * width + x] = lum;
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

                    total++;
                }
            }

            if (total > 0)
            {
                for (var i = 0; i < histogram.Length; i++)
                {
                    histogram[i] /= total;
                }
            }

            sharpness = LaplacianVariance(values, width, height);
        }

        return new PhotoQualityMetrics
        {
            AbsoluteSharpness = sharpness,
            LuminanceHistogram = histogram,
            HighlightClipPercent = total == 0 ? 0 : 100.0 * highlight / total,
            ShadowClipPercent = total == 0 ? 0 : 100.0 * shadow / total,
            Iso = iso,
            ExposureSeconds = exposure,
            Aperture = aperture,
            FocalLengthMm = focal,
            Analyzed = true
        };
    }

    private static void ResizeForAnalysis(MagickImage image)
    {
        if (image.Width <= AnalysisMaxEdge && image.Height <= AnalysisMaxEdge)
        {
            return;
        }

        image.Resize(new MagickGeometry((uint)AnalysisMaxEdge, (uint)AnalysisMaxEdge)
        {
            Greater = true,
            Less = false
        });
    }

    private static double LaplacianVariance(float[] values, int width, int height)
    {
        if (width < 3 || height < 3)
        {
            return 0;
        }

        double sum = 0;
        double sumSq = 0;
        long count = 0;

        for (var y = 1; y < height - 1; y++)
        {
            var row = y * width;
            for (var x = 1; x < width - 1; x++)
            {
                var i = row + x;
                var lap =
                    values[i - width] +
                    values[i + width] +
                    values[i - 1] +
                    values[i + 1] -
                    4f * values[i];
                sum += lap;
                sumSq += lap * lap;
                count++;
            }
        }

        if (count == 0)
        {
            return 0;
        }

        var mean = sum / count;
        return Math.Max(0, (sumSq / count) - (mean * mean)) * 1_000_000.0;
    }

    private static (int? Iso, double? Exposure, double? Aperture, double? Focal) ReadExif(IMagickImage image)
    {
        try
        {
            var profile = image.GetExifProfile();
            if (profile is null)
            {
                return (null, null, null, null);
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
            return (iso, exposure, aperture, focal);
        }
        catch
        {
            return (null, null, null, null);
        }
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
