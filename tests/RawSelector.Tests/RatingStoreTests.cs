using System.Text.Json;
using RawSelector.Models;
using RawSelector.Services;
using Xunit;

namespace RawSelector.Tests;

public class RatingStoreTests
{
    [Fact]
    public void RejectedRoundTrips_AndMissingJsonFieldStaysFalse()
    {
        var root = TempRoot();
        var folder = Path.Combine(root, "photos");
        var app = Path.Combine(root, "app");
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, RatingStore.SidecarFileName), """
                {
                  "version": 2,
                  "updatedUtc": "2024-01-01T00:00:00Z",
                  "items": {
                    "OLD.RW2": { "rating": 2, "selected": true }
                  }
                }
                """);

            var store = new RatingStore(app);
            store.Load(folder);
            var old = store.Get("OLD.RW2");
            Assert.False(old.Rejected);
            Assert.True(old.HasUsefulData);
            Assert.Equal(2, old.Rating);

            store.Set("BAD.RW2", 0, false, true);
            store.SetEdit("BAD.RW2", new ColorCorrectionSettings { Exposure = 0.25 });

            var again = new RatingStore(app);
            again.Load(folder);
            var rejected = again.Get("BAD.RW2");
            Assert.True(rejected.Rejected);
            Assert.Equal(0, rejected.Rating);
            Assert.False(rejected.Selected);
            Assert.NotNull(rejected.Edit);
            Assert.Equal(0.25, rejected.Edit!.Exposure, 3);
            Assert.False(again.Get("MISSING.RW2").Rejected);
            Assert.False(new PhotoRatingRecord().HasUsefulData);
            Assert.True(new PhotoRatingRecord { Rejected = true }.HasUsefulData);

            var saved = JsonSerializer.Deserialize<RatingStoreFile>(
                File.ReadAllText(Path.Combine(folder, RatingStore.SidecarFileName)),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            Assert.Equal(2, saved!.Version);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ClearingRejectedDropsAnEmptyRecord_AndEditKeepsIt()
    {
        var root = TempRoot();
        var folder = Path.Combine(root, "photos");
        Directory.CreateDirectory(folder);
        try
        {
            var store = new RatingStore(Path.Combine(root, "app"));
            store.Load(folder);
            store.Set("A.RW2", 0, false, true);
            store.Set("A.RW2", 0, false, false);
            Assert.False(store.Get("A.RW2").HasUsefulData);

            store.Set("B.RW2", 0, false, true);
            store.SetEdit("B.RW2", null);
            Assert.True(store.Get("B.RW2").Rejected);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string TempRoot() =>
        Path.Combine(Path.GetTempPath(), "raw-selector-ratings-" + Guid.NewGuid().ToString("N"));
}
