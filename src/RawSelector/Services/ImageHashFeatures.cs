using ImageMagick;

namespace RawSelector.Services;

/// <summary>
/// 64-битный dHash по сетке 9×8 и нормированная гистограмма яркости из 32 диапазонов.
/// Гистограмма считается без полей, добавленных при вписывании в сетку хеша.
/// Бит i (младший — бит 0) равен 1, если пиксель слева ярче пикселя справа в паре (y = i / 8, x = i % 8).
/// </summary>
public sealed class ImageHashFeatures
{
    public const int HashWidth = 9;
    public const int HashHeight = 8;
    public const int HistogramBins = 32;

    public ImageHashFeatures(ulong dHash, IReadOnlyList<double> histogram, bool isLowInformation)
    {
        ArgumentNullException.ThrowIfNull(histogram);
        if (histogram.Count != HistogramBins)
        {
            throw new ArgumentException($"Гистограмма должна содержать {HistogramBins} долей.", nameof(histogram));
        }

        var copy = new double[HistogramBins];
        double sum = 0;
        for (var i = 0; i < HistogramBins; i++)
        {
            var value = histogram[i];
            if (double.IsNaN(value) || value < 0)
            {
                value = 0;
            }

            copy[i] = value;
            sum += value;
        }

        if (sum > 0)
        {
            for (var i = 0; i < HistogramBins; i++)
            {
                copy[i] /= sum;
            }
        }

        DHash = dHash;
        Histogram = copy;
        IsLowInformation = isLowInformation;
    }

    public ulong DHash { get; }

    public double[] Histogram { get; }

    /// <summary>Однотонное превью. Совпадение хеша само по себе недостаточно для серии.</summary>
    public bool IsLowInformation { get; }

    public double HistogramPeak
    {
        get
        {
            var peak = 0.0;
            foreach (var value in Histogram)
            {
                if (value > peak)
                {
                    peak = value;
                }
            }

            return peak;
        }
    }

    public bool IsFlat(SeriesThresholds? thresholds = null)
    {
        thresholds ??= SeriesThresholds.Default;
        return IsLowInformation || HistogramPeak >= thresholds.LowInformationPeak;
    }

    public static ImageHashFeatures FromImage(MagickImage image, SeriesThresholds? thresholds = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        using var clone = image.Clone();
        return Extract(clone, thresholds ?? SeriesThresholds.Default);
    }

    public static ImageHashFeatures FromJpeg(byte[] jpeg, SeriesThresholds? thresholds = null)
    {
        ArgumentNullException.ThrowIfNull(jpeg);
        using var image = new MagickImage(jpeg);
        return FromImage(image, thresholds);
    }

    public static ImageHashFeatures? TryFromImage(MagickImage? image, SeriesThresholds? thresholds = null)
    {
        try
        {
            return image is null ? null : FromImage(image, thresholds);
        }
        catch
        {
            return null;
        }
    }

    public static ImageHashFeatures? TryFromJpeg(byte[]? jpeg, SeriesThresholds? thresholds = null)
    {
        try
        {
            if (jpeg is null || jpeg.Length == 0)
            {
                return null;
            }

            return FromJpeg(jpeg, thresholds);
        }
        catch
        {
            return null;
        }
    }

    public static int Hamming(ulong left, ulong right)
    {
        var bits = left ^ right;
        var count = 0;
        while (bits != 0)
        {
            bits &= bits - 1;
            count++;
        }

        return count;
    }

    public static double HistogramIntersection(ReadOnlySpan<double> left, ReadOnlySpan<double> right)
    {
        var count = Math.Min(left.Length, right.Length);
        double sum = 0;
        for (var i = 0; i < count; i++)
        {
            sum += Math.Min(left[i], right[i]);
        }

        return sum;
    }

    /// <summary>dHash по уже подготовленной яркостной сетке 9×8, значения 0..255, построчно.</summary>
    public static ulong ComputeDHash(ReadOnlySpan<byte> luminance, int width = HashWidth, int height = HashHeight)
    {
        if (width != HashWidth || height != HashHeight)
        {
            throw new ArgumentException("dHash считается по сетке 9×8.", nameof(width));
        }

        if (luminance.Length < width * height)
        {
            throw new ArgumentException("Недостаточно пикселей для dHash.", nameof(luminance));
        }

        ulong hash = 0;
        var bit = 0;
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width - 1; x++)
            {
                if (luminance[row + x] > luminance[row + x + 1])
                {
                    hash |= 1UL << bit;
                }

                bit++;
            }
        }

        return hash;
    }

    public static (double[] Histogram, bool IsLowInformation) ComputeHistogram(
        ReadOnlySpan<byte> luminance,
        SeriesThresholds? thresholds = null)
    {
        thresholds ??= SeriesThresholds.Default;
        var histogram = new double[HistogramBins];
        if (luminance.Length == 0)
        {
            return (histogram, true);
        }

        double sum = 0;
        double sumSq = 0;
        foreach (var sample in luminance)
        {
            var lum = sample / 255.0;
            sum += lum;
            sumSq += lum * lum;
            var bin = (int)(lum * HistogramBins);
            if (bin >= HistogramBins)
            {
                bin = HistogramBins - 1;
            }

            histogram[bin]++;
        }

        var total = luminance.Length;
        for (var i = 0; i < histogram.Length; i++)
        {
            histogram[i] /= total;
        }

        var mean = sum / total;
        var variance = (sumSq / total) - (mean * mean);
        if (variance < 0)
        {
            variance = 0;
        }

        var stdDev = Math.Sqrt(variance);
        var peak = 0.0;
        foreach (var value in histogram)
        {
            if (value > peak)
            {
                peak = value;
            }
        }

        var low = peak >= thresholds.LowInformationPeak || stdDev <= thresholds.LowInformationMaxStdDev;
        return (histogram, low);
    }

    private static ImageHashFeatures Extract(IMagickImage<byte> image, SeriesThresholds thresholds)
    {
        image.AutoOrient();
        var hashPixels = SampleHashGrid(image);
        var histogramPixels = SampleHistogram(image);
        var dHash = ComputeDHash(hashPixels);
        var (histogram, low) = ComputeHistogram(histogramPixels, thresholds);
        return new ImageHashFeatures(dHash, histogram, low);
    }

    private static byte[] SampleHashGrid(IMagickImage<byte> source)
    {
        using var image = source.Clone();
        image.ColorSpace = ColorSpace.Gray;
        image.ColorType = ColorType.Grayscale;
        image.BackgroundColor = MagickColors.Black;
        image.FilterType = FilterType.Lanczos;

        if (image.Width != HashWidth || image.Height != HashHeight)
        {
            image.Resize(new MagickGeometry(HashWidth, HashHeight)
            {
                IgnoreAspectRatio = false
            });
        }

        if (image.Width != HashWidth || image.Height != HashHeight)
        {
            image.Extent(HashWidth, HashHeight, Gravity.Center);
        }

        return ReadLuminance(image, HashWidth, HashHeight);
    }

    private static byte[] SampleHistogram(IMagickImage<byte> source)
    {
        using var image = source.Clone();
        image.ColorSpace = ColorSpace.Gray;
        image.ColorType = ColorType.Grayscale;

        const uint maxEdge = 256;
        if (image.Width > maxEdge || image.Height > maxEdge)
        {
            image.Resize(new MagickGeometry(maxEdge, maxEdge)
            {
                IgnoreAspectRatio = false,
                Greater = true
            });
        }

        return ReadLuminance(image, (int)image.Width, (int)image.Height);
    }

    private static byte[] ReadLuminance(IMagickImage<byte> image, int width, int height)
    {
        var pixels = new byte[width * height];
        using var view = image.GetPixels();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = view.GetPixel(x, y);
                pixels[(y * width) + x] = ToByte(pixel.GetChannel(0));
            }
        }

        return pixels;
    }

    private static byte ToByte(double channel)
    {
        if (channel <= 255)
        {
            return (byte)Math.Clamp((int)Math.Round(channel), 0, 255);
        }

        return (byte)Math.Clamp((int)Math.Round(channel * 255.0 / 65535.0), 0, 255);
    }
}
