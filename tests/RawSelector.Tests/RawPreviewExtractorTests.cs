using RawSelector.Services;
using Xunit;

namespace RawSelector.Tests;

public class RawPreviewExtractorTests
{
    [Fact]
    public void Rw2JpgFromRawTagExtractsTheEmbeddedJpegWithoutAFullScanFallback()
    {
        var jpeg = MinimalJpeg(2400);
        var rw2 = BuildRw2(jpeg);
        var extracted = RawPreviewExtractor.TryExtractLargestJpeg(new MemoryStream(rw2));

        Assert.NotNull(extracted);
        Assert.Equal(jpeg, extracted);
    }

    [Fact]
    public void StandardTiffJpegInterchangeTagsStillWork()
    {
        var jpeg = MinimalJpeg(2200);
        var tiff = BuildClassicTiff(jpeg);
        var extracted = RawPreviewExtractor.TryExtractLargestJpeg(new MemoryStream(tiff));

        Assert.NotNull(extracted);
        Assert.Equal(jpeg, extracted);
    }

    private static byte[] MinimalJpeg(int size)
    {
        var jpeg = new byte[size];
        jpeg[0] = 0xFF;
        jpeg[1] = 0xD8;
        jpeg[2] = 0xFF;
        jpeg[3] = 0xE0;
        for (var i = 4; i < size - 2; i++)
        {
            jpeg[i] = (byte)(i * 17);
        }

        jpeg[^2] = 0xFF;
        jpeg[^1] = 0xD9;
        return jpeg;
    }

    private static byte[] BuildRw2(byte[] jpeg)
    {
        const int ifdOffset = 8;
        const int entryCount = 1;
        var jpegOffset = ifdOffset + 2 + (entryCount * 12) + 4;
        var file = new byte[jpegOffset + jpeg.Length];
        file[0] = (byte)'I';
        file[1] = (byte)'I';
        file[2] = 0x55;
        file[3] = 0x00;
        WriteUInt32(file, 4, ifdOffset);
        WriteUInt16(file, ifdOffset, entryCount);
        WriteUInt16(file, ifdOffset + 2, 0x002E);
        WriteUInt16(file, ifdOffset + 4, 7);
        WriteUInt32(file, ifdOffset + 6, (uint)jpeg.Length);
        WriteUInt32(file, ifdOffset + 10, (uint)jpegOffset);
        Buffer.BlockCopy(jpeg, 0, file, jpegOffset, jpeg.Length);
        return file;
    }

    private static byte[] BuildClassicTiff(byte[] jpeg)
    {
        const int ifdOffset = 8;
        const int entryCount = 2;
        var jpegOffset = ifdOffset + 2 + (entryCount * 12) + 4;
        var file = new byte[jpegOffset + jpeg.Length];
        file[0] = (byte)'I';
        file[1] = (byte)'I';
        file[2] = 42;
        file[3] = 0x00;
        WriteUInt32(file, 4, ifdOffset);
        WriteUInt16(file, ifdOffset, entryCount);
        WriteUInt16(file, ifdOffset + 2, 0x0201);
        WriteUInt16(file, ifdOffset + 4, 4);
        WriteUInt32(file, ifdOffset + 6, 1);
        WriteUInt32(file, ifdOffset + 10, (uint)jpegOffset);
        WriteUInt16(file, ifdOffset + 14, 0x0202);
        WriteUInt16(file, ifdOffset + 16, 4);
        WriteUInt32(file, ifdOffset + 18, 1);
        WriteUInt32(file, ifdOffset + 22, (uint)jpeg.Length);
        Buffer.BlockCopy(jpeg, 0, file, jpegOffset, jpeg.Length);
        return file;
    }

    private static void WriteUInt16(byte[] data, int offset, ushort value)
    {
        data[offset] = (byte)value;
        data[offset + 1] = (byte)(value >> 8);
    }

    private static void WriteUInt32(byte[] data, int offset, uint value)
    {
        data[offset] = (byte)value;
        data[offset + 1] = (byte)(value >> 8);
        data[offset + 2] = (byte)(value >> 16);
        data[offset + 3] = (byte)(value >> 24);
    }
}
