using RawSelector.Models;
using RawSelector.Services;
using Xunit;

namespace RawSelector.Tests;

public class SeriesStoreTests
{
    [Fact]
    public void ManualEditsRoundTripThroughAppData()
    {
        var root = TempRoot();
        var folder = Path.Combine(root, "photos");
        Directory.CreateDirectory(folder);
        try
        {
            var store = new SeriesStore(Path.Combine(root, "app"));
            store.Load(folder);
            store.Exclude("skip.rw2");
            store.SplitBefore("C.RW2");
            store.Merge(new[] { "A.RW2", "B.RW2", "A.RW2" });
            store.SetCover("B.RW2");
            store.Ungroup(new[] { "D.RW2", "E.RW2" });

            var again = new SeriesStore(Path.Combine(root, "app"));
            again.Load(folder);
            var adjustments = again.GetAdjustments();

            Assert.Equal(SeriesStore.FileVersion, adjustments.Version);
            Assert.Equal(new[] { "skip.rw2" }, adjustments.Excluded);
            Assert.Equal(new[] { "C.RW2" }, adjustments.SplitBefore);
            Assert.Equal(new[] { "A.RW2", "B.RW2" }, Assert.Single(adjustments.Merges));
            Assert.Equal(new[] { "B.RW2" }, adjustments.Covers);
            Assert.Equal(new[] { "D.RW2", "E.RW2" }, Assert.Single(adjustments.Ungroups));
            Assert.Contains("series", again.DescribeLocation(), StringComparison.OrdinalIgnoreCase);

            again.ResetAutomatic();
            var cleared = new SeriesStore(Path.Combine(root, "app"));
            cleared.Load(folder);
            Assert.Empty(cleared.GetAdjustments().Excluded);
            Assert.Empty(cleared.GetAdjustments().Merges);
            Assert.Empty(cleared.GetAdjustments().Ungroups);
            Assert.Empty(cleared.GetAdjustments().Covers);
            Assert.Empty(cleared.GetAdjustments().SplitBefore);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CorruptFileDoesNotThrow_AndMergeRequiresTwoNames()
    {
        var root = TempRoot();
        var folder = Path.Combine(root, "photos");
        Directory.CreateDirectory(folder);
        try
        {
            var store = new SeriesStore(Path.Combine(root, "app"));
            store.Load(folder);
            var path = store.DescribeLocation();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{ this is not json");

            var again = new SeriesStore(Path.Combine(root, "app"));
            again.Load(folder);
            again.Merge(new[] { "ONLY.RW2" });

            Assert.Empty(again.GetAdjustments().Merges);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void StoredMergeIsAppliedOnTheNextDetection()
    {
        var root = TempRoot();
        var folder = Path.Combine(root, "photos");
        Directory.CreateDirectory(folder);
        try
        {
            var store = new SeriesStore(Path.Combine(root, "app"));
            store.Load(folder);
            store.Merge(new[] { "A.RW2", "FAR.RW2" });
            store.SetCover("FAR.RW2");

            var t0 = new DateTime(2024, 6, 1, 12, 0, 0, DateTimeKind.Unspecified);
            var photos = new[]
            {
                Photo("A.RW2", t0),
                Photo("B.RW2", t0.AddSeconds(1)),
                Photo("FAR.RW2", t0.AddMinutes(2))
            };

            var series = SeriesDetector.Detect(photos, manual: store.GetAdjustments());

            var group = Assert.Single(series);
            Assert.Equal(new[] { "A.RW2", "FAR.RW2" }, group.Members);
            Assert.Equal("FAR.RW2", group.CoverFileName);
            Assert.True(group.IsManual);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static SeriesPhoto Photo(string name, DateTime time)
    {
        var histogram = new double[ImageHashFeatures.HistogramBins];
        for (var i = 0; i < histogram.Length; i++)
        {
            histogram[i] = 1.0 / histogram.Length;
        }

        return new SeriesPhoto
        {
            FileName = name,
            DateTaken = time,
            Features = new ImageHashFeatures(0, histogram, false)
        };
    }

    private static string TempRoot() =>
        Path.Combine(Path.GetTempPath(), "raw-selector-series-" + Guid.NewGuid().ToString("N"));
}
