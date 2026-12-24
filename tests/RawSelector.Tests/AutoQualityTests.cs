using ImageMagick;
using RawSelector.Models;
using RawSelector.Services;
using Xunit;

namespace RawSelector.Tests;

public class AutoQualityTests
{
    [Fact]
    public void SharpFrameScoresHigherThanMildBlurAndSmear()
    {
        var sharp = Analyze(Checker(480, 320, 6, 0, 0));
        var mild = Analyze(Checker(480, 320, 6, 0.8, 0));
        var smear = Analyze(Checker(480, 320, 6, 3.5, 0));
        var motion = Analyze(Motion(480, 320));

        Assert.True(sharp.SharpnessReliable);
        Assert.True(sharp.SharpnessScore > mild.SharpnessScore + 15);
        Assert.True(mild.AbsoluteSharpness > smear.AbsoluteSharpness);
        Assert.True(smear.SharpnessScore < 28);
        Assert.True(motion.SharpnessScore < 28);
        Assert.True(sharp.QualityScore > mild.QualityScore);
        Assert.True(sharp.SuggestedRating >= 4);
    }

    [Fact]
    public void FolderRankingDoesNotTurnAMildFrameIntoOneStarJustBecauseAnotherIsSharper()
    {
        var metrics = new[]
        {
            Analyze(Checker(480, 320, 6, 0, 0)),
            Analyze(Checker(480, 320, 6, 0.8, 0)),
            Analyze(Checker(480, 320, 6, 3.5, 0))
        };
        new FolderQualityService().RankFolder(metrics);

        Assert.False(metrics[0].IsSoftReject);
        Assert.True(metrics[2].IsSoftReject);
        Assert.True(metrics[0].SuggestedRating >= 4);
        Assert.True(metrics[1].SuggestedRating >= 2);
        Assert.Equal(0, metrics[2].SuggestedRating);
    }

    [Fact]
    public void FlatSkyAndOverexposedFramesAreUncertainRatherThanSmear()
    {
        var flat = Analyze(Solid(320, 240, 128, 0));
        var sky = Analyze(Gradient(320, 240));
        var white = Analyze(Solid(320, 240, 255, 0));
        new FolderQualityService().RankFolder([flat, sky, white]);

        Assert.False(flat.SharpnessReliable);
        Assert.False(sky.SharpnessReliable);
        Assert.False(white.SharpnessReliable);
        Assert.False(flat.IsSoftReject);
        Assert.False(sky.IsSoftReject);
        Assert.Equal(SharpnessBadge.Unknown, flat.Badge);
        Assert.True(white.HasClippedHighlights);
        Assert.True(white.ExposureScore < 50);
        Assert.True(white.SuggestedRating <= 3);
    }

    [Fact]
    public void SharpEdgeIsNotRejectedAndBeatsSoftEdge()
    {
        var sharp = Analyze(Edge(480, 320, 0));
        var soft = Analyze(Edge(480, 320, 2.5));
        new FolderQualityService().RankFolder([sharp, soft, Analyze(Checker(480, 320, 6, 0, 0))]);

        Assert.True(sharp.SharpnessReliable);
        Assert.False(sharp.IsSoftReject);
        Assert.True(sharp.SharpnessScore > soft.SharpnessScore);
    }

    [Fact]
    public void BokehPortraitWithSharpSubjectIsNotTreatedAsSmear()
    {
        var focused = Analyze(Portrait(480, 320, 0, 5));
        var missed = Analyze(Portrait(480, 320, 3.5, 0));
        new FolderQualityService().RankFolder([focused, missed]);

        Assert.True(focused.SharpnessReliable);
        Assert.False(focused.IsSoftReject);
        Assert.True(focused.SharpnessScore >= 65);
        Assert.True(focused.AbsoluteSharpness > missed.AbsoluteSharpness);
    }

    [Fact]
    public void ClipDetectionMatchesKnownHighlightAndShadowFractions()
    {
        var clean = Analyze(PartialClip(400, 300, 0, 0));
        var hi = Analyze(PartialClip(400, 300, 8, 0));
        var sh = Analyze(PartialClip(400, 300, 0, 8));

        Assert.False(clean.HasClippedHighlights);
        Assert.InRange(hi.HighlightClipPercent, 7.2, 8.8);
        Assert.True(hi.HasClippedHighlights);
        Assert.True(hi.ExposureScore < clean.ExposureScore);
        Assert.InRange(sh.ShadowClipPercent, 7.2, 8.8);
        Assert.True(sh.HasClippedShadows);
    }

    [Fact]
    public void NoiseLowersTheNoiseComponentAndTheIntegralScore()
    {
        var clean = Analyze(Checker(480, 320, 20, 0, 0));
        var noisyFlat = Analyze(Solid(480, 320, 120, 22));
        var sharpNoisy = Analyze(Checker(480, 320, 20, 0, 18));

        Assert.True(clean.NoiseScore > noisyFlat.NoiseScore);
        Assert.True(sharpNoisy.SharpnessScore > 60);
        Assert.True(clean.NoiseScore > sharpNoisy.NoiseScore);
        Assert.True(clean.QualityScore >= sharpNoisy.QualityScore - 1);
    }

    [Fact]
    public void RealUnsharpConferenceFrameIsSoftRejectAndSharpSlideIsNot()
    {
        const string softPath = @"F:\Conference_foto\107_PANA\P1070288.RW2";
        const string sharpPath = @"F:\Conference_foto\107_PANA\P1070500.RW2";
        if (!File.Exists(softPath) || !File.Exists(sharpPath))
        {
            return;
        }

        var soft = QualityAnalyzer.Analyze(softPath);
        var sharp = QualityAnalyzer.Analyze(sharpPath);
        new FolderQualityService().RankFolder([soft, sharp]);

        Assert.True(soft.SharpnessReliable);
        Assert.True(soft.SharpnessScore < 28);
        new FolderQualityService().ApplyAbsolute(soft);
        Assert.True(soft.IsSoftReject);
        Assert.Equal(0, soft.SuggestedRating);
        Assert.True(sharp.SharpnessScore >= 50);
        Assert.False(sharp.IsSoftReject);
        Assert.True(sharp.SharpnessScore > soft.SharpnessScore + 20);
    }

    [Fact]
    public void IntegralScoreUsesFiftyThirtyTwentyWeights()
    {
        var metrics = new PhotoQualityMetrics
        {
            Analyzed = true,
            SharpnessReliable = true,
            SharpnessScore = 40,
            NoiseScore = 100,
            ExposureScore = 100
        };

        Assert.Equal(70, metrics.QualityScore);
        Assert.Equal(4, metrics.SuggestedRating);
    }

    private static PhotoQualityMetrics Analyze(byte[] jpeg) => QualityAnalyzer.AnalyzeJpegBytes(jpeg);

    private static byte[] Checker(int w, int h, int cell, double blur, double noise)
    {
        using var image = new MagickImage(MagickColors.Black, (uint)w, (uint)h);
        PaintChecker(image, cell, 220, 30);
        return Finish(image, blur, noise);
    }

    private static byte[] Motion(int w, int h)
    {
        using var image = new MagickImage(MagickColors.Black, (uint)w, (uint)h);
        PaintChecker(image, 6, 220, 30);
        image.MotionBlur(0, 12, 0);
        return Finish(image, 0, 0);
    }

    private static byte[] Solid(int w, int h, byte value, double noise)
    {
        using var image = new MagickImage(new MagickColor(value, value, value), (uint)w, (uint)h);
        return Finish(image, 0, noise);
    }

    private static byte[] Gradient(int w, int h)
    {
        using var image = new MagickImage(MagickColors.Black, (uint)w, (uint)h);
        using var pixels = image.GetPixels();
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var v = (byte)(40 + (180 * x / Math.Max(1, w - 1)));
                pixels.SetPixel(x, y, [v, v, v]);
            }
        }

        return Finish(image, 0, 0);
    }

    private static byte[] Edge(int w, int h, double blur)
    {
        using var image = new MagickImage(new MagickColor(40, 40, 40), (uint)w, (uint)h);
        using (var pixels = image.GetPixels())
        {
            for (var y = 0; y < h; y++)
            {
                for (var x = w / 2; x < w; x++)
                {
                    pixels.SetPixel(x, y, [210, 210, 210]);
                }
            }
        }

        return Finish(image, blur, 0);
    }

    private static byte[] PartialClip(int w, int h, double highlightPercent, double shadowPercent)
    {
        using var image = new MagickImage(new MagickColor(110, 110, 110), (uint)w, (uint)h);
        PaintChecker(image, 8, 150, 80);
        var total = w * h;
        var hiCount = (int)Math.Round(total * highlightPercent / 100.0);
        var shCount = (int)Math.Round(total * shadowPercent / 100.0);
        using (var pixels = image.GetPixels())
        {
            for (var i = 0; i < hiCount; i++)
            {
                pixels.SetPixel(i % w, i / w, [255, 255, 255]);
            }

            for (var i = 0; i < shCount; i++)
            {
                var p = total - 1 - i;
                pixels.SetPixel(p % w, p / w, [0, 0, 0]);
            }
        }

        return Finish(image, 0, 0);
    }

    private static byte[] Portrait(int w, int h, double subjectBlur, double bgBlur)
    {
        using var background = new MagickImage(MagickColors.Black, (uint)w, (uint)h);
        PaintChecker(background, 6, 200, 50);
        if (bgBlur > 0)
        {
            background.GaussianBlur(bgBlur, bgBlur);
        }

        using var subject = new MagickImage(MagickColors.Black, (uint)w, (uint)h);
        PaintChecker(subject, 3, 230, 20);
        if (subjectBlur > 0)
        {
            subject.GaussianBlur(subjectBlur, subjectBlur);
        }

        using (var bg = background.GetPixels())
        using (var sub = subject.GetPixels())
        {
            var cx = w / 2.0;
            var cy = h / 2.0;
            var rx = w / 6.0;
            var ry = h / 4.0;
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var dx = (x - cx) / rx;
                    var dy = (y - cy) / ry;
                    if ((dx * dx) + (dy * dy) <= 1)
                    {
                        var p = sub.GetPixel(x, y);
                        bg.SetPixel(x, y, [p.GetChannel(0), p.GetChannel(1), p.GetChannel(2)]);
                    }
                }
            }
        }

        return Finish(background, 0, 0);
    }

    private static void PaintChecker(MagickImage image, int cell, byte hi, byte lo)
    {
        using var pixels = image.GetPixels();
        var w = (int)image.Width;
        var h = (int)image.Height;
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var v = ((x / cell) + (y / cell)) % 2 == 0 ? hi : lo;
                pixels.SetPixel(x, y, [v, v, v]);
            }
        }
    }

    private static byte[] Finish(MagickImage image, double blur, double noise)
    {
        if (blur > 0)
        {
            image.GaussianBlur(blur, blur);
        }

        if (noise > 0)
        {
            image.AddNoise(NoiseType.Gaussian, noise / 100.0);
        }

        image.Format = MagickFormat.Jpeg;
        image.Quality = 90;
        return image.ToByteArray();
    }
}
