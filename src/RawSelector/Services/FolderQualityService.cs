using RawSelector.Models;

namespace RawSelector.Services;

/// <summary>
/// Предразбор всей папки: относительная резкость, мягкие браки, клиппинг, ISO.
/// </summary>
public sealed class FolderQualityService
{
    public void RankFolder(IReadOnlyList<PhotoQualityMetrics> metrics)
    {
        var analyzed = metrics.Where(m => m.Analyzed).ToList();
        if (analyzed.Count == 0)
        {
            return;
        }

        var ordered = analyzed
            .Select((m, index) => (Metric: m, Index: index, Score: m.AbsoluteSharpness))
            .OrderBy(x => x.Score)
            .ToList();

        for (var i = 0; i < ordered.Count; i++)
        {
            var relative = ordered.Count == 1
                ? 50
                : (int)Math.Round(100.0 * i / (ordered.Count - 1));
            ordered[i].Metric.RelativeSharpness = relative;
        }

        var median = Median(analyzed.Select(m => m.AbsoluteSharpness).ToList());
        var softCutoff = analyzed.Count <= 4
            ? Math.Min(20, Math.Max(5, analyzed.Count - 1))
            : 20;

        foreach (var metric in analyzed)
        {
            metric.Badge = metric.RelativeSharpness switch
            {
                < 33 => SharpnessBadge.Soft,
                > 66 => SharpnessBadge.Sharp,
                _ => SharpnessBadge.Normal
            };

            // Мягкий брак: нижние ~20% и заметно ниже медианы папки.
            metric.IsSoftReject = metric.RelativeSharpness <= softCutoff
                && (median <= 1e-9 || metric.AbsoluteSharpness < median * 0.55);
        }
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        values.Sort();
        var mid = values.Count / 2;
        return values.Count % 2 == 0
            ? (values[mid - 1] + values[mid]) / 2.0
            : values[mid];
    }
}
