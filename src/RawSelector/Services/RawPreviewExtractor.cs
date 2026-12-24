using System.Buffers.Binary;

namespace RawSelector.Services;

/// <summary>
/// Достаёт самый крупный встроенный JPEG из RAW.
/// Для RW2 читает TIFF/Panasonic-теги и сам JPEG, без загрузки всего файла.
/// </summary>
public static class RawPreviewExtractor
{
    private const ushort TagJpgFromRaw = 0x002E;
    private const ushort TagJpgFromRaw2 = 0x0127;
    private const ushort TagCompression = 0x0103;
    private const ushort TagStripOffsets = 0x0111;
    private const ushort TagStripByteCounts = 0x0117;
    private const ushort TagJpegOffset = 0x0201;
    private const ushort TagJpegLength = 0x0202;
    private const ushort TagSubIfd = 0x014A;
    private const ushort TagExifIfd = 0x8769;

    public static byte[]? TryExtractLargestJpeg(string path)
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            64 * 1024,
            FileOptions.RandomAccess);
        return TryExtractLargestJpeg(stream);
    }

    public static byte[]? TryExtractLargestJpeg(Stream stream)
    {
        if (!stream.CanSeek)
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            copy.Position = 0;
            return TryExtractLargestJpeg(copy);
        }

        var fromTiff = TryExtractFromTiff(stream);
        if (fromTiff is { Length: > 0 })
        {
            return fromTiff;
        }

        return ScanJpegsStreaming(stream);
    }

    private static byte[]? TryExtractFromTiff(Stream stream)
    {
        if (stream.Length < 8)
        {
            return null;
        }

        Span<byte> header = stackalloc byte[8];
        stream.Position = 0;
        if (stream.Read(header) != 8)
        {
            return null;
        }

        var littleEndian = header[0] == (byte)'I' && header[1] == (byte)'I';
        var bigEndian = header[0] == (byte)'M' && header[1] == (byte)'M';
        if (!littleEndian && !bigEndian)
        {
            return null;
        }

        var magic = ReadUInt16(header[2..], littleEndian);
        if (magic is not (42 or 43 or 85))
        {
            return null;
        }

        if (magic == 43)
        {
            return null;
        }

        var ifdOffset = ReadUInt32(header[4..], littleEndian);
        var candidates = new List<(long Offset, int Length)>();
        var visited = new HashSet<uint>();
        CollectIfd(stream, ifdOffset, littleEndian, candidates, visited, depth: 0);

        byte[]? best = null;
        foreach (var (offset, length) in candidates.OrderByDescending(c => c.Length))
        {
            var jpeg = ReadJpeg(stream, offset, length);
            if (jpeg is null)
            {
                continue;
            }

            if (best is null || jpeg.Length > best.Length)
            {
                best = jpeg;
            }
        }

        return best;
    }

    private static void CollectIfd(
        Stream stream,
        uint ifdOffset,
        bool littleEndian,
        List<(long Offset, int Length)> candidates,
        HashSet<uint> visited,
        int depth)
    {
        if (depth > 8 || ifdOffset == 0 || !visited.Add(ifdOffset) || ifdOffset + 2 > stream.Length)
        {
            return;
        }

        stream.Position = ifdOffset;
        Span<byte> countBytes = stackalloc byte[2];
        if (stream.Read(countBytes) != 2)
        {
            return;
        }

        var count = ReadUInt16(countBytes, littleEndian);
        if (count == 0 || count > 512)
        {
            return;
        }

        var tableBytes = count * 12;
        var table = new byte[tableBytes + 4];
        if (stream.Read(table) < tableBytes)
        {
            return;
        }

        uint jpegOffset = 0;
        uint jpegLength = 0;
        uint compression = 0;
        var stripOffsets = Array.Empty<uint>();
        var stripCounts = Array.Empty<uint>();
        var nested = new List<uint>();

        for (var i = 0; i < count; i++)
        {
            var entry = table.AsSpan(i * 12, 12);
            var tag = ReadUInt16(entry, littleEndian);
            var type = ReadUInt16(entry[2..], littleEndian);
            var valueCount = ReadUInt32(entry[4..], littleEndian);
            var valueOrOffset = ReadUInt32(entry[8..], littleEndian);

            switch (tag)
            {
                case TagJpgFromRaw:
                case TagJpgFromRaw2:
                    if (valueCount >= 2048 && valueOrOffset > 0)
                    {
                        candidates.Add((valueOrOffset, (int)Math.Min(valueCount, int.MaxValue)));
                    }

                    break;
                case TagJpegOffset:
                    jpegOffset = valueOrOffset;
                    break;
                case TagJpegLength:
                    jpegLength = valueOrOffset;
                    break;
                case TagCompression:
                    compression = ReadInlineUInt(entry[8..], type, littleEndian);
                    break;
                case TagStripOffsets:
                    stripOffsets = ReadUIntArray(stream, type, valueCount, valueOrOffset, littleEndian);
                    break;
                case TagStripByteCounts:
                    stripCounts = ReadUIntArray(stream, type, valueCount, valueOrOffset, littleEndian);
                    break;
                case TagSubIfd:
                case TagExifIfd:
                    nested.AddRange(ReadUIntArray(stream, type, valueCount, valueOrOffset, littleEndian));
                    break;
            }
        }

        if (jpegOffset > 0 && jpegLength >= 2048)
        {
            candidates.Add((jpegOffset, (int)Math.Min(jpegLength, int.MaxValue)));
        }

        if (compression is 6 or 7 && stripOffsets.Length > 0 && stripCounts.Length > 0)
        {
            var length = (int)Math.Min(stripCounts[0], int.MaxValue);
            if (length >= 2048)
            {
                candidates.Add((stripOffsets[0], length));
            }
        }

        foreach (var child in nested)
        {
            CollectIfd(stream, child, littleEndian, candidates, visited, depth + 1);
        }

        if (table.Length >= tableBytes + 4)
        {
            var next = ReadUInt32(table.AsSpan(tableBytes), littleEndian);
            CollectIfd(stream, next, littleEndian, candidates, visited, depth + 1);
        }
    }

    private static byte[]? ReadJpeg(Stream stream, long offset, int length)
    {
        if (offset < 0 || length < 2048 || offset + length > stream.Length)
        {
            return null;
        }

        var data = new byte[length];
        stream.Position = offset;
        var read = 0;
        while (read < length)
        {
            var n = stream.Read(data, read, length - read);
            if (n == 0)
            {
                return null;
            }

            read += n;
        }

        if (data[0] != 0xFF || data[1] != 0xD8)
        {
            return null;
        }

        return data;
    }

    private static uint[] ReadUIntArray(
        Stream stream,
        ushort type,
        uint count,
        uint valueOrOffset,
        bool littleEndian)
    {
        if (count == 0 || count > 64)
        {
            return [];
        }

        var size = type == 3 ? 2 : 4;
        var bytesNeeded = (int)count * size;
        var buffer = new byte[Math.Max(4, bytesNeeded)];
        if (bytesNeeded <= 4)
        {
            if (littleEndian)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(buffer, valueOrOffset);
            }
            else
            {
                BinaryPrimitives.WriteUInt32BigEndian(buffer, valueOrOffset);
            }
        }
        else
        {
            if (valueOrOffset + bytesNeeded > stream.Length)
            {
                return [];
            }

            stream.Position = valueOrOffset;
            if (stream.Read(buffer) != bytesNeeded)
            {
                return [];
            }
        }

        var values = new uint[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = size == 2
                ? ReadUInt16(buffer.AsSpan(i * 2), littleEndian)
                : ReadUInt32(buffer.AsSpan(i * 4), littleEndian);
        }

        return values;
    }

    private static uint ReadInlineUInt(ReadOnlySpan<byte> valueBytes, ushort type, bool littleEndian) =>
        type == 3 ? ReadUInt16(valueBytes, littleEndian) : ReadUInt32(valueBytes, littleEndian);

    private static ushort ReadUInt16(ReadOnlySpan<byte> bytes, bool littleEndian) =>
        littleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(bytes)
            : BinaryPrimitives.ReadUInt16BigEndian(bytes);

    private static uint ReadUInt32(ReadOnlySpan<byte> bytes, bool littleEndian) =>
        littleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(bytes)
            : BinaryPrimitives.ReadUInt32BigEndian(bytes);

    private static byte[]? ScanJpegsStreaming(Stream stream)
    {
        stream.Position = 0;
        const int chunkSize = 1024 * 1024;
        var buffer = new byte[chunkSize + 3];
        var carry = 0;
        long position = 0;
        byte[]? best = null;
        var bestLength = 0;

        while (true)
        {
            var read = stream.Read(buffer, carry, chunkSize);
            if (read == 0)
            {
                break;
            }

            var window = carry + read;
            var i = 0;
            while (i < window - 3)
            {
                if (buffer[i] == 0xFF && buffer[i + 1] == 0xD8 && buffer[i + 2] == 0xFF)
                {
                    var start = position - carry + i;
                    var jpeg = ReadJpegUntilEnd(stream, start);
                    if (jpeg is { Length: >= 2048 } && jpeg.Length > bestLength)
                    {
                        best = jpeg;
                        bestLength = jpeg.Length;
                    }

                    stream.Position = position + read;
                    i += 3;
                    continue;
                }

                i++;
            }

            carry = Math.Min(3, window);
            Buffer.BlockCopy(buffer, window - carry, buffer, 0, carry);
            position += read;
        }

        return best;
    }

    private static byte[]? ReadJpegUntilEnd(Stream stream, long start)
    {
        stream.Position = start;
        using var output = new MemoryStream();
        var buffer = new byte[64 * 1024];
        var prev = -1;
        var total = 0;
        while (total < 32 * 1024 * 1024)
        {
            var read = stream.Read(buffer, 0, buffer.Length);
            if (read == 0)
            {
                break;
            }

            for (var i = 0; i < read; i++)
            {
                output.WriteByte(buffer[i]);
                total++;
                if (prev == 0xFF && buffer[i] == 0xD9)
                {
                    return output.ToArray();
                }

                prev = buffer[i];
            }
        }

        return null;
    }
}
