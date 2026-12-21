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

        var min = analyzed.Min(m => m.AbsoluteSharpness);
        var max = analyzed.Max(m => m.AbsoluteSharpness);
        var span = max - min;
        var allTied = analyzed.Count == 1 || span <= 1e-12;

        foreach (var metric in analyzed)
        {
            metric.RelativeSharpness = allTied
                ? 50
                : (int)Math.Round(100.0 * (metric.AbsoluteSharpness - min) / span);
        }

        var median = Median(analyzed.Select(m => m.AbsoluteSharpness).ToList());
        var softCutoff = analyzed.Count <= 4
            ? Math.Min(20, Math.Max(5, analyzed.Count - 1))
            : 20;

        foreach (var metric in analyzed)
        {
            metric.Badge = allTied
                ? SharpnessBadge.Normal
                : metric.RelativeSharpness switch
                {
                    < 33 => SharpnessBadge.Soft,
                    > 66 => SharpnessBadge.Sharp,
                    _ => SharpnessBadge.Normal
                };

            // Мягкий брак: нижние ~20% и заметно ниже медианы папки.
            // При одинаковой резкости у всех кадров брака нет.
            metric.IsSoftReject = !allTied
                && metric.RelativeSharpness <= softCutoff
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
