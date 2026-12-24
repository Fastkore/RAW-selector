using RawSelector.Services;
using Xunit;

namespace RawSelector.Tests;

public class FaceDetectorTests
{
    [Fact]
    public void ConferencePeopleFrameHasFacesAndEmptyHallDoesNot()
    {
        const string peoplePath = @"F:\Conference_foto\107_PANA\P1070305.RW2";
        const string emptyPath = @"F:\Conference_foto\107_PANA\P1070269.RW2";
        if (!File.Exists(peoplePath) || !File.Exists(emptyPath))
        {
            return;
        }

        var people = QualityAnalyzer.Analyze(peoplePath);
        var empty = QualityAnalyzer.Analyze(emptyPath);

        Assert.True(people.FacesAnalyzed);
        Assert.True(people.HasFaces);
        Assert.True(people.FaceCount >= 1);
        Assert.True(empty.FacesAnalyzed);
        Assert.False(empty.HasFaces);
    }
}
