using RawSelector.Services;
using Xunit;

namespace RawSelector.Tests;

public class ExportPlannerTests
{
    private sealed record Item(string Name, int Rating, bool Flagged, bool Rejected);

    [Fact]
    public void EitherMode_ExcludesRejectsAndDuplicates()
    {
        var all = new[]
        {
            new Item("A", 5, true, false),
            new Item("B", 0, true, false),
            new Item("C", 4, false, false),
            new Item("D", 5, false, true),
            new Item("A", 5, true, false)
        };

        var chosen = ExportPlanner.Choose(
            all,
            all,
            current: null,
            ExportSet.Either,
            minRating: 4,
            excludeRejected: true,
            rating: item => item.Rating,
            flagged: item => item.Flagged,
            rejected: item => item.Rejected,
            key: item => item.Name);

        Assert.Equal(new[] { "A", "B", "C" }, chosen.Select(item => item.Name));
    }

    [Fact]
    public void CurrentFrame_KeepsRejectedFile()
    {
        var rejected = new Item("D", 5, false, true);
        var chosen = ExportPlanner.Choose(
            new[] { rejected },
            new[] { rejected },
            rejected,
            ExportSet.Current,
            minRating: 4,
            excludeRejected: true,
            rating: item => item.Rating,
            flagged: item => item.Flagged,
            rejected: item => item.Rejected,
            key: item => item.Name);

        Assert.Equal("D", Assert.Single(chosen).Name);
    }
}
