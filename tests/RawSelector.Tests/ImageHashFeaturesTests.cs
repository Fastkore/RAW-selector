using ImageMagick;
using RawSelector.Services;
using Xunit;

namespace RawSelector.Tests;

public class ImageHashFeaturesTests
{
    [Fact]
    public void DHashSetsABitWhenTheLeftPixelIsBrighter()
    {
        var pixels = new byte[ImageHashFeatures.HashWidth * ImageHashFeatures.HashHeight];
        ulong expected = 0;
        for (var y = 0; y < ImageHashFeatures.HashHeight; y++)
        {
            for (var x = 0; x < ImageHashFeatures.HashWidth; x++)
            {
                pixels[(y * ImageHashFeatures.HashWidth) + x] = x < 4 ? (byte)255 : (byte)0;
            }

            expected |= 1UL << ((y * 8) + 3);
        }

        Assert.Equal(expected, ImageHashFeatures.ComputeDHash(pixels));
        Assert.Equal(8, ImageHashFeatures.Hamming(expected, 0));
    }

    [Fact]
    public void HistogramOfAFlatFieldIsLowInformation_AndASpreadFieldIsNot()
    {
        var flat = new byte[64];
        Array.Fill(flat, (byte)128);
        var (flatHist, flatLow) = ImageHashFeatures.ComputeHistogram(flat);
        Assert.True(flatLow);
        Assert.Equal(1, flatHist.Sum(), 3);
        Assert.True(flatHist.Max() >= SeriesThresholds.Default.LowInformationPeak);

        var spread = new byte[256];
        for (var i = 0; i < spread.Length; i++)
        {
            spread[i] = (byte)i;
        }

        var (spreadHist, spreadLow) = ImageHashFeatures.ComputeHistogram(spread);
        Assert.False(spreadLow);
        Assert.Equal(1, spreadHist.Sum(), 3);
        Assert.Equal(ImageHashFeatures.HistogramBins, spreadHist.Length);
    }

    [Fact]
    public void MagickImageMatchesTheByteHash_AndIsNotMutated()
    {
        using var image = new MagickImage(MagickColors.Black, ImageHashFeatures.HashWidth, ImageHashFeatures.HashHeight);
        image.ColorSpace = ColorSpace.Gray;
        image.ColorType = ColorType.Grayscale;
        var pixels = new byte[ImageHashFeatures.HashWidth * ImageHashFeatures.HashHeight];
        using (var view = image.GetPixels())
        {
            for (var y = 0; y < ImageHashFeatures.HashHeight; y++)
            {
                for (var x = 0; x < ImageHashFeatures.HashWidth; x++)
                {
                    var value = x < 4 ? (byte)255 : (byte)0;
                    pixels[(y * ImageHashFeatures.HashWidth) + x] = value;
                    view.SetPixel(x, y, new byte[] { value });
                }
            }
        }

        var before = image.Width;
        var features = ImageHashFeatures.FromImage(image);

        Assert.Equal(before, image.Width);
        Assert.Equal((uint)ImageHashFeatures.HashHeight, image.Height);
        Assert.Equal(ImageHashFeatures.ComputeDHash(pixels), features.DHash);
        Assert.False(features.IsLowInformation);
        Assert.Equal(1, features.Histogram.Sum(), 3);
    }

    [Fact]
    public void FlatJpegIsLowInformation_AndGarbageBytesDoNotThrow()
    {
        using var image = new MagickImage(MagickColors.Gray, ImageHashFeatures.HashWidth, ImageHashFeatures.HashHeight);
        image.ColorSpace = ColorSpace.Gray;
        image.ColorType = ColorType.Grayscale;
        image.Quality = 100;
        var jpeg = image.ToByteArray(MagickFormat.Jpeg);

        var features = ImageHashFeatures.FromJpeg(jpeg);

        Assert.NotNull(features);
        Assert.True(features.IsLowInformation);
        Assert.Equal(0UL, features.DHash);
        Assert.Null(ImageHashFeatures.TryFromJpeg(new byte[] { 1, 2, 3, 4 }));
        Assert.Null(ImageHashFeatures.TryFromJpeg(null));
        Assert.Null(ImageHashFeatures.TryFromImage(null));
    }

    [Fact]
    public void HistogramIntersectionIsTheSumOfBinMinimums()
    {
        var left = new double[ImageHashFeatures.HistogramBins];
        var right = new double[ImageHashFeatures.HistogramBins];
        left[0] = 0.25;
        left[1] = 0.75;
        right[0] = 0.4;
        right[1] = 0.6;

        Assert.Equal(0.85, ImageHashFeatures.HistogramIntersection(left, right), 5);
    }
}
