namespace RawSelector.Services;

/// <summary>
/// Достаёт самый крупный встроенный JPEG из Panasonic RW2 (TIFF-контейнер).
/// Для просмотра этого достаточно и заметно быстрее полного декодирования RAW.
/// </summary>
public static class RawPreviewExtractor
{
    public static byte[]? TryExtractLargestJpeg(string path)
    {
        using var stream = File.OpenRead(path);
        return TryExtractLargestJpeg(stream);
    }

    public static byte[]? TryExtractLargestJpeg(Stream stream)
    {
        if (!stream.CanSeek)
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            copy.Position = 0;
            return ScanJpegs(copy.ToArray());
        }

        var length = (int)Math.Min(stream.Length, int.MaxValue);
        var data = new byte[length];
        var read = 0;
        while (read < length)
        {
            var n = stream.Read(data, read, length - read);
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        if (read != length)
        {
            Array.Resize(ref data, read);
        }

        return ScanJpegs(data);
    }

    private static byte[]? ScanJpegs(byte[] data)
    {
        byte[]? best = null;
        var i = 0;
        while (i < data.Length - 3)
        {
            if (data[i] == 0xFF && data[i + 1] == 0xD8 && data[i + 2] == 0xFF)
            {
                var end = FindJpegEnd(data, i);
                if (end > i)
                {
                    var len = end - i + 1;
                    if (len >= 2048 && (best is null || len > best.Length))
                    {
                        best = new byte[len];
                        Buffer.BlockCopy(data, i, best, 0, len);
                    }

                    i = end + 1;
                    continue;
                }
            }

            i++;
        }

        return best;
    }

    private static int FindJpegEnd(byte[] data, int start)
    {
        var i = start + 2;
        while (i < data.Length - 1)
        {
            if (data[i] != 0xFF)
            {
                i++;
                continue;
            }

            var marker = data[i + 1];
            if (marker == 0xD9)
            {
                return i + 1;
            }

            if (marker == 0x00 || marker == 0xFF)
            {
                i++;
                continue;
            }

            // Маркеры без длины: RST, SOI, TEM
            if (marker is >= 0xD0 and <= 0xD8 or 0x01)
            {
                i += 2;
                continue;
            }

            if (i + 3 >= data.Length)
            {
                return -1;
            }

            var segmentLength = (data[i + 2] << 8) | data[i + 3];
            if (segmentLength < 2)
            {
                return -1;
            }

            // SOS: дальше энтропийные данные до следующего маркера
            if (marker == 0xDA)
            {
                i += 2 + segmentLength;
                while (i < data.Length - 1)
                {
                    if (data[i] == 0xFF && data[i + 1] != 0x00 && data[i + 1] != 0xFF)
                    {
                        if (data[i + 1] == 0xD9)
                        {
                            return i + 1;
                        }

                        break;
                    }

                    i++;
                }

                continue;
            }

            i += 2 + segmentLength;
        }

        return -1;
    }
}
