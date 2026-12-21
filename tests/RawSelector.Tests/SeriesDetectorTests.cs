using RawSelector.Models;
using RawSelector.Services;
using Xunit;

namespace RawSelector.Tests;

public class SeriesDetectorTests
{
    private static readonly DateTime T0 = new(2024, 6, 1, 12, 0, 0, DateTimeKind.Unspecified);

    [Fact]
    public void FifteenSimilarFramesStayTogether_AndANewSceneStaysOut()
    {
        var photos = new List<SeriesPhoto>();
        for (var i = 0; i < 15; i++)
        {
            photos.Add(Shot($"S{i:00}.RW2", T0.AddMilliseconds(500 * i)));
        }

        photos.Add(Shot("OTHER.RW2", T0.AddMilliseconds(500 * 15), hash: Bits(0, 40)));

        var series = SeriesDetector.Detect(photos);

        var group = Assert.Single(series);
        Assert.Equal(15, group.Members.Count);
        Assert.DoesNotContain("OTHER.RW2", group.Members);
        Assert.Equal("S00.RW2", group.Members[0]);
        Assert.Equal("S14.RW2", group.Members[^1]);
    }

    [Fact]
    public void GapOfThreeSecondsIsIncluded_AndThreePointOneSplits()
    {
        var photos = new[]
        {
            Shot("A.RW2", T0),
            Shot("B.RW2", T0.AddSeconds(3)),
            Shot("C.RW2", T0.AddSeconds(3).AddMilliseconds(3100))
        };

        var series = SeriesDetector.Detect(photos);

        var group = Assert.Single(series);
        Assert.Equal(new[] { "A.RW2", "B.RW2" }, group.Members);
    }

    [Fact]
    public void DurationOfThirtySecondsIsIncluded_AndTheNextShotStartsOver()
    {
        var photos = new List<SeriesPhoto>();
        for (var second = 0; second <= 30; second += 2)
        {
            photos.Add(Shot($"T{second:00}.RW2", T0.AddSeconds(second)));
        }

        photos.Add(Shot("LATE.RW2", T0.AddSeconds(32)));
        photos.Add(Shot("LATER.RW2", T0.AddSeconds(34)));

        var series = SeriesDetector.Detect(photos);

        Assert.Equal(2, series.Count);
        Assert.Equal(16, series[0].Members.Count);
        Assert.Equal("T00.RW2", series[0].Members[0]);
        Assert.Equal("T30.RW2", series[0].Members[^1]);
        Assert.Equal(new[] { "LATE.RW2", "LATER.RW2" }, series[1].Members);
    }

    [Fact]
    public void DurationJustOverThirtySecondsClosesTheGroup()
    {
        var photos = new List<SeriesPhoto>();
        for (var second = 0; second <= 28; second += 2)
        {
            photos.Add(Shot($"T{second:00}.RW2", T0.AddSeconds(second)));
        }

        photos.Add(Shot("EDGE.RW2", T0.AddSeconds(30).AddTicks(1)));

        var series = SeriesDetector.Detect(photos);

        var group = Assert.Single(series);
        Assert.Equal(15, group.Members.Count);
        Assert.DoesNotContain("EDGE.RW2", group.Members);
    }

    [Fact]
    public void DifferentCamerasDoNotMerge_AndUnknownCamerasStayApartFromNamedOnes()
    {
        var photos = new[]
        {
            Shot("B1.RW2", T0, camera: "Body-B"),
            Shot("A1.RW2", T0.AddMilliseconds(10), camera: "Body-A"),
            Shot("B2.RW2", T0.AddSeconds(1), camera: "body-b"),
            Shot("A2.RW2", T0.AddSeconds(1), camera: "BODY-A"),
            Shot("U1.RW2", T0, camera: null),
            Shot("U2.RW2", T0.AddSeconds(1), camera: "  "),
            Shot("N1.RW2", T0, camera: "GX8"),
            Shot("N2.RW2", T0.AddSeconds(1), camera: "GX8")
        };

        var series = SeriesDetector.Detect(photos);

        Assert.Equal(4, series.Count);
        Assert.Equal(new[] { "U1.RW2", "U2.RW2" }, series[0].Members);
        Assert.Equal(new[] { "A1.RW2", "A2.RW2" }, series[1].Members);
        Assert.Equal(new[] { "B1.RW2", "B2.RW2" }, series[2].Members);
        Assert.Equal(new[] { "N1.RW2", "N2.RW2" }, series[3].Members);
    }

    [Fact]
    public void SameTimestampUsesNaturalFilenameOrder()
    {
        var photos = new[]
        {
            Shot("DSC_10.RW2", T0),
            Shot("DSC_2.RW2", T0),
            Shot("DSC_1.RW2", T0)
        };

        var series = SeriesDetector.Detect(photos);

        var group = Assert.Single(series);
        Assert.Equal(new[] { "DSC_1.RW2", "DSC_2.RW2", "DSC_10.RW2" }, group.Members);
    }

    [Fact]
    public void SubSecondTimeOrdersBeforeFilename()
    {
        var photos = new[]
        {
            Shot("A.RW2", T0.AddMilliseconds(200)),
            Shot("B.RW2", T0.AddMilliseconds(100))
        };

        var series = SeriesDetector.Detect(photos);

        var group = Assert.Single(series);
        Assert.Equal(new[] { "B.RW2", "A.RW2" }, group.Members);
    }

    [Fact]
    public void MissingCaptureTimeDoesNotMerge_UnlessBurstIdMatches()
    {
        var noEvidence = new[]
        {
            Shot("A.RW2"),
            Shot("B.RW2")
        };
        var differentBurst = new[]
        {
            Shot("A.RW2", burst: "1"),
            Shot("B.RW2", burst: "2")
        };
        var sameBurst = new[]
        {
            Shot("B.RW2", burst: "burst-7"),
            Shot("A.RW2", burst: "BURST-7")
        };

        Assert.Empty(SeriesDetector.Detect(noEvidence));
        Assert.Empty(SeriesDetector.Detect(differentBurst));
        var series = SeriesDetector.Detect(sameBurst);
        var group = Assert.Single(series);
        Assert.Equal(new[] { "A.RW2", "B.RW2" }, group.Members);
    }

    [Fact]
    public void BurstIdDoesNotBypassTheTimeGap()
    {
        var photos = new[]
        {
            Shot("A.RW2", T0, burst: "same"),
            Shot("B.RW2", T0.AddSeconds(10), burst: "same")
        };

        Assert.Empty(SeriesDetector.Detect(photos));
    }

    [Fact]
    public void NeighborAndAnchorThresholdsAreInclusive()
    {
        var passNeighbor = Pair(Bits(0, 12));
        var failNeighbor = Pair(Bits(0, 13));
        Assert.Single(SeriesDetector.Detect(passNeighbor));
        Assert.Empty(SeriesDetector.Detect(failNeighbor));

        var anchorPass = new[]
        {
            Shot("A.RW2", T0, hash: 0),
            Shot("B.RW2", T0.AddSeconds(1), hash: Bits(0, 10)),
            Shot("C.RW2", T0.AddSeconds(2), hash: Bits(0, 18))
        };
        var anchorFail = new[]
        {
            Shot("A.RW2", T0, hash: 0),
            Shot("B.RW2", T0.AddSeconds(1), hash: Bits(0, 10)),
            Shot("C.RW2", T0.AddSeconds(2), hash: Bits(0, 19))
        };

        Assert.Equal(3, Assert.Single(SeriesDetector.Detect(anchorPass)).Members.Count);
        Assert.Equal(new[] { "A.RW2", "B.RW2" }, Assert.Single(SeriesDetector.Detect(anchorFail)).Members);
    }

    [Fact]
    public void HistogramThresholdsSplitNeighborsAndAnchors()
    {
        var neighborPass = new[]
        {
            Shot("A.RW2", T0, histogram: Uniform()),
            Shot("B.RW2", T0.AddSeconds(1), histogram: UniformWithZeros(8))
        };
        var neighborFail = new[]
        {
            Shot("A.RW2", T0, histogram: Uniform()),
            Shot("B.RW2", T0.AddSeconds(1), histogram: UniformWithZeros(9))
        };

        Assert.Single(SeriesDetector.Detect(neighborPass));
        Assert.Empty(SeriesDetector.Detect(neighborFail));

        var anchor = new[]
        {
            Shot("A.RW2", T0, histogram: Block(0, 16)),
            Shot("B.RW2", T0.AddSeconds(1), histogram: AnchorMiddle()),
            Shot("C.RW2", T0.AddSeconds(2), histogram: AnchorFar())
        };

        Assert.Equal(new[] { "A.RW2", "B.RW2" }, Assert.Single(SeriesDetector.Detect(anchor)).Members);
    }

    [Fact]
    public void FlatPreviewsAreNotMergedOnHashAlone()
    {
        var flagged = new[]
        {
            Shot("A.RW2", T0, low: true),
            Shot("B.RW2", T0.AddMilliseconds(500), low: true)
        };
        var peaked = new double[32];
        peaked[0] = 1;
        var oneBin = new[]
        {
            Shot("A.RW2", T0, histogram: peaked),
            Shot("B.RW2", T0.AddMilliseconds(500), histogram: peaked)
        };

        Assert.Empty(SeriesDetector.Detect(flagged));
        Assert.Empty(SeriesDetector.Detect(oneBin));
    }

    [Fact]
    public void FlatFrameBetweenBurstsDoesNotStopTheLaterGroup()
    {
        var peaked = new double[32];
        peaked[4] = 1;
        var photos = new[]
        {
            Shot("A.RW2", T0),
            Shot("B.RW2", T0.AddMilliseconds(500)),
            Shot("C.RW2", T0.AddSeconds(1), histogram: peaked, low: true),
            Shot("D.RW2", T0.AddMilliseconds(1500)),
            Shot("E.RW2", T0.AddSeconds(2))
        };

        var series = SeriesDetector.Detect(photos);

        Assert.Equal(2, series.Count);
        Assert.Equal(new[] { "A.RW2", "B.RW2" }, series[0].Members);
        Assert.Equal(new[] { "D.RW2", "E.RW2" }, series[1].Members);
    }

    [Fact]
    public void MissingPreviewDoesNotStopLaterFrames()
    {
        var photos = new[]
        {
            Shot("A.RW2", T0),
            Shot("B.RW2", T0.AddMilliseconds(500)),
            Shot("C.RW2", T0.AddSeconds(1), noFeatures: true),
            Shot("D.RW2", T0.AddMilliseconds(1500)),
            Shot("E.RW2", T0.AddSeconds(2))
        };

        var series = SeriesDetector.Detect(photos);

        Assert.Equal(new[] { "A.RW2", "B.RW2" }, series[0].Members);
        Assert.Equal(new[] { "D.RW2", "E.RW2" }, series[1].Members);
    }

    [Fact]
    public void ThresholdsComeFromOneObject()
    {
        var photos = new[]
        {
            Shot("A.RW2", T0),
            Shot("B.RW2", T0.AddSeconds(2))
        };

        Assert.Single(SeriesDetector.Detect(photos));
        Assert.Empty(SeriesDetector.Detect(photos, new SeriesThresholds
        {
            MaxNeighborGap = TimeSpan.FromSeconds(1)
        }));
    }

    [Fact]
    public void RecommendedCoverUsesSharpnessClipTimeAndName_AndSkipsRejects()
    {
        var photos = new[]
        {
            Shot("IMG_10.RW2", T0, sharpness: 10, clip: 1),
            Shot("IMG_2.RW2", T0, sharpness: 10, clip: 1),
            Shot("SOFT.RW2", T0.AddMilliseconds(100), sharpness: 1, clip: 0),
            Shot("BAD.RW2", T0.AddMilliseconds(200), sharpness: 99, clip: 0, rejected: true)
        };

        var series = Assert.Single(SeriesDetector.Detect(photos));

        Assert.Equal("IMG_2.RW2", series.RecommendedCover);
        Assert.Equal("IMG_2.RW2", series.CoverFileName);
        Assert.Equal(
            new[] { "IMG_2.RW2", "IMG_10.RW2", "SOFT.RW2" },
            SeriesDetector.RecommendCandidates(photos));
    }

    [Fact]
    public void LowerHighlightClipWinsASharpnessTie_AndEarlierTimeAfterThat()
    {
        var photos = new[]
        {
            Shot("LATE.RW2", T0.AddSeconds(1), sharpness: 8, clip: 1),
            Shot("CLIP.RW2", T0, sharpness: 8, clip: 4),
            Shot("CLEAN.RW2", T0.AddMilliseconds(500), sharpness: 8, clip: 0.2)
        };

        Assert.Equal("CLEAN.RW2", Assert.Single(SeriesDetector.Detect(photos)).RecommendedCover);

        var sameClip = new[]
        {
            Shot("LATER.RW2", T0.AddSeconds(1), sharpness: 5, clip: 1),
            Shot("EARLY.RW2", T0, sharpness: 5, clip: 1)
        };
        Assert.Equal("EARLY.RW2", Assert.Single(SeriesDetector.Detect(sameClip)).RecommendedCover);
    }

    [Fact]
    public void WithoutSharpnessTheCoverFallsBackToTheFirstFrame()
    {
        var series = Assert.Single(SeriesDetector.Detect(new[]
        {
            Shot("B.RW2", T0.AddMilliseconds(100)),
            Shot("A.RW2", T0)
        }));

        Assert.Null(series.RecommendedCover);
        Assert.Equal("A.RW2", series.CoverFileName);
    }

    [Fact]
    public void ManualExcludeSplitMergeCoverAndUngroupSurviveDetection()
    {
        var photos = new[]
        {
            Shot("A.RW2", T0, sharpness: 1),
            Shot("B.RW2", T0.AddSeconds(1), sharpness: 9),
            Shot("C.RW2", T0.AddSeconds(2), sharpness: 3),
            Shot("D.RW2", T0.AddSeconds(3), sharpness: 4),
            Shot("FAR.RW2", T0.AddMinutes(2), sharpness: 8)
        };

        var excluded = SeriesDetector.Detect(photos, manual: new SeriesManualAdjustments
        {
            Excluded = { "B.RW2" }
        });
        Assert.Equal(new[] { "A.RW2", "C.RW2", "D.RW2" }, Assert.Single(excluded).Members);

        var dissolved = SeriesDetector.Detect(photos, manual: new SeriesManualAdjustments
        {
            Excluded = { "B.RW2", "C.RW2", "D.RW2" }
        });
        Assert.Empty(dissolved);

        var split = SeriesDetector.Detect(photos, manual: new SeriesManualAdjustments
        {
            SplitBefore = { "C.RW2" }
        });
        Assert.Equal(new[] { "A.RW2", "B.RW2" }, split[0].Members);
        Assert.Equal(new[] { "C.RW2", "D.RW2" }, split[1].Members);
        Assert.False(split[0].IsManual);

        var merged = SeriesDetector.Detect(photos, manual: new SeriesManualAdjustments
        {
            Merges = { new List<string> { "A.RW2", "FAR.RW2" } },
            Covers = { "FAR.RW2" }
        });
        var manual = Assert.Single(merged, item => item.IsManual);
        Assert.Equal(new[] { "A.RW2", "FAR.RW2" }, manual.Members);
        Assert.Equal("FAR.RW2", manual.CoverFileName);
        Assert.Equal("FAR.RW2", manual.RecommendedCover);
        Assert.Equal(new[] { "B.RW2", "C.RW2", "D.RW2" }, Assert.Single(merged, item => !item.IsManual).Members);

        var ungrouped = SeriesDetector.Detect(new[]
        {
            Shot("A.RW2", T0),
            Shot("B.RW2", T0.AddSeconds(1)),
            Shot("C.RW2", T0.AddSeconds(2))
        }, manual: new SeriesManualAdjustments
        {
            Ungroups = { new List<string> { "C.RW2", "A.RW2", "B.RW2" } }
        });
        Assert.Empty(ungrouped);
    }

    [Fact]
    public void ExclusionBeatsAManualMerge_AndASinglePhotoIsNotASeries()
    {
        var photos = new[]
        {
            Shot("A.RW2", T0),
            Shot("B.RW2", T0.AddMinutes(5))
        };

        var series = SeriesDetector.Detect(photos, manual: new SeriesManualAdjustments
        {
            Excluded = { "A.RW2" },
            Merges = { new List<string> { "A.RW2", "B.RW2" } }
        });

        Assert.Empty(series);
        Assert.Empty(SeriesDetector.Detect(new[] { Shot("ONLY.RW2", T0) }));
    }

    [Fact]
    public void SeriesIdIsStableForTheSameMembers()
    {
        var photos = new[]
        {
            Shot("A.RW2", T0),
            Shot("B.RW2", T0.AddSeconds(1))
        };

        var first = SeriesDetector.Detect(photos);
        var second = SeriesDetector.Detect(photos);

        Assert.Equal(first[0].Id, second[0].Id);
        Assert.StartsWith("s-", first[0].Id);
    }

    private static SeriesPhoto[] Pair(ulong hash) =>
    [
        Shot("A.RW2", T0),
        Shot("B.RW2", T0.AddSeconds(1), hash: hash)
    ];

    private static SeriesPhoto Shot(
        string name,
        DateTime? time = null,
        ulong hash = 0,
        string? camera = null,
        string? burst = null,
        double[]? histogram = null,
        bool low = false,
        bool noFeatures = false,
        double? sharpness = null,
        double clip = 0,
        bool rejected = false)
    {
        return new SeriesPhoto
        {
            FileName = name,
            DateTaken = time,
            CameraId = camera,
            BurstId = burst,
            Features = noFeatures ? null : new ImageHashFeatures(hash, histogram ?? Uniform(), low),
            Sharpness = sharpness,
            HighlightClipPercent = clip,
            Rejected = rejected
        };
    }

    private static double[] Uniform()
    {
        var histogram = new double[ImageHashFeatures.HistogramBins];
        for (var i = 0; i < histogram.Length; i++)
        {
            histogram[i] = 1.0 / histogram.Length;
        }

        return histogram;
    }

    private static double[] UniformWithZeros(int zeroCount)
    {
        var histogram = Uniform();
        double moved = 0;
        for (var i = 0; i < zeroCount; i++)
        {
            moved += histogram[i];
            histogram[i] = 0;
        }

        histogram[^1] += moved;
        return histogram;
    }

    private static double[] Block(int start, int count)
    {
        var histogram = new double[ImageHashFeatures.HistogramBins];
        var weight = 1.0 / count;
        for (var i = 0; i < count; i++)
        {
            histogram[start + i] = weight;
        }

        return histogram;
    }

    private static double[] AnchorMiddle()
    {
        var histogram = new double[ImageHashFeatures.HistogramBins];
        for (var i = 0; i <= 11; i++)
        {
            histogram[i] = 2.0 / 32.0;
        }

        for (var i = 16; i <= 19; i++)
        {
            histogram[i] = 2.0 / 32.0;
        }

        return histogram;
    }

    private static double[] AnchorFar()
    {
        var histogram = new double[ImageHashFeatures.HistogramBins];
        for (var i = 0; i <= 7; i++)
        {
            histogram[i] = 2.0 / 32.0;
        }

        for (var i = 16; i <= 23; i++)
        {
            histogram[i] = 2.0 / 32.0;
        }

        return histogram;
    }

    private static ulong Bits(int from, int count)
    {
        ulong value = 0;
        for (var i = 0; i < count; i++)
        {
            value |= 1UL << (from + i);
        }

        return value;
    }
}
