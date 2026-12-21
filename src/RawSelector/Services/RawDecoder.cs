using ImageMagick;
using RawSelector.Models;

namespace RawSelector.Services;

public static class RawDecoder
{
    public const int DefaultJpegQuality = 92;

    /// <summary>
    /// Базовое превью без коррекции — кэшируется, чтобы слайдеры не перечитывали RAW.
    /// </summary>
    public static byte[] LoadBasePreviewJpeg(string rawPath, int maxEdge)
    {
        var embedded = RawPreviewExtractor.TryExtractLargestJpeg(rawPath);
        if (embedded is { Length: > 0 })
        {
            return NormalizeJpeg(embedded, maxEdge);
        }

        return DecodeRawToJpeg(rawPath, maxEdge, DefaultJpegQuality, edit: null);
    }

    public static byte[] LoadPreviewJpeg(string rawPath, int maxEdge, ColorCorrectionSettings? edit = null)
    {
        var jpeg = LoadBasePreviewJpeg(rawPath, maxEdge);
        return ColorCorrectionService.ApplyToJpeg(jpeg, edit, quality: 85);
    }

    public static void ExportJpeg(
        string rawPath,
        string jpegPath,
        int quality = DefaultJpegQuality,
        ColorCorrectionSettings? edit = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(jpegPath))!);
        var bytes = DecodeRawToJpeg(rawPath, maxEdge: 0, quality, edit);
        File.WriteAllBytes(jpegPath, bytes);
    }

    public static byte[] DecodeRawToJpeg(
        string rawPath,
        int maxEdge,
        int quality,
        ColorCorrectionSettings? edit = null)
    {
        using var image = new MagickImage(rawPath);
        image.AutoOrient();
        if (maxEdge > 0)
        {
            var geometry = new MagickGeometry((uint)maxEdge, (uint)maxEdge)
            {
                IgnoreAspectRatio = false,
                Greater = false
            };
            image.Resize(geometry);
        }

        ColorCorrectionService.Apply(image, edit);
        image.Format = MagickFormat.Jpeg;
        image.Quality = (uint)Math.Clamp(quality, 60, 100);
        return image.ToByteArray();
    }

    private static byte[] NormalizeJpeg(byte[] jpeg, int maxEdge)
    {
        using var image = new MagickImage(jpeg);
        image.AutoOrient();
        if (maxEdge > 0 && (image.Width > maxEdge || image.Height > maxEdge))
        {
            image.Resize(new MagickGeometry((uint)maxEdge, (uint)maxEdge));
        }

        image.Format = MagickFormat.Jpeg;
        image.Quality = 85;
        return image.ToByteArray();
    }
}
