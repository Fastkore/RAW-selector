using RawSelector.Models;

namespace RawSelector.Services;

/// <summary>
/// Предразбор всей папки: относительная резкость для сортировки и мягкие браки.
/// Техническая оценка кадра считается абсолютно, а не от min/max папки.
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

        var reliable = analyzed.Where(m => m.SharpnessReliable).ToList();
        var min = reliable.Count == 0 ? 0 : reliable.Min(m => m.AbsoluteSharpness);
        var max = reliable.Count == 0 ? 0 : reliable.Max(m => m.AbsoluteSharpness);
        var span = max - min;
        var allTied = reliable.Count <= 1 || span <= 1e-12;

        foreach (var metric in analyzed)
        {
            ApplyAbsolute(metric);
            metric.RelativeSharpness = !metric.SharpnessReliable
                ? 0
                : allTied
                    ? 50
                    : (int)Math.Round(100.0 * (metric.AbsoluteSharpness - min) / span);
        }
    }

    public void ApplyAbsolute(PhotoQualityMetrics metric)
    {
        if (!metric.Analyzed)
        {
            return;
        }

        if (!metric.SharpnessReliable)
        {
            metric.Badge = SharpnessBadge.Unknown;
            metric.IsSoftReject = false;
            return;
        }

        metric.Badge = metric.SharpnessScore switch
        {
            >= 65 => SharpnessBadge.Sharp,
            >= 36 => SharpnessBadge.Normal,
            _ => SharpnessBadge.Soft
        };
        metric.IsSoftReject = metric.SharpnessScore < 28;
    }
}
