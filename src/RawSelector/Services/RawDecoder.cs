using ImageMagick;

namespace RawSelector.Services;

public static class RawDecoder
{
    public const int DefaultJpegQuality = 92;

    public static byte[] LoadPreviewJpeg(string rawPath, int maxEdge)
    {
        var embedded = RawPreviewExtractor.TryExtractLargestJpeg(rawPath);
        if (embedded is { Length: > 0 })
        {
            return NormalizeJpeg(embedded, maxEdge);
        }

        return DecodeRawToJpeg(rawPath, maxEdge, DefaultJpegQuality);
    }

    public static void ExportJpeg(string rawPath, string jpegPath, int quality = DefaultJpegQuality)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(jpegPath))!);
        var bytes = DecodeRawToJpeg(rawPath, maxEdge: 0, quality);
        File.WriteAllBytes(jpegPath, bytes);
    }

    public static byte[] DecodeRawToJpeg(string rawPath, int maxEdge, int quality)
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
