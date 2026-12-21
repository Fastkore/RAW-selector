using System.Security.Cryptography;
using System.Text;
using RawSelector.Models;

namespace RawSelector.Services;

/// <summary>
/// Локальная группировка серий. Не зависит от сортировки и фильтров ленты.
/// Сравниваются только сосед по времени и первый кадр открытой группы.
/// </summary>
public static class SeriesDetector
{
    public const int AlgorithmVersion = SeriesThresholds.AlgorithmVersion;

    public static IReadOnlyList<PhotoSeries> Detect(
        IReadOnlyList<SeriesPhoto> photos,
        SeriesThresholds? thresholds = null,
        SeriesManualAdjustments? manual = null)
    {
        ArgumentNullException.ThrowIfNull(photos);
        thresholds ??= SeriesThresholds.Default;
        var minSize = Math.Max(2, thresholds.MinSeriesSize);

        var ordered = photos
            .Where(photo => photo is not null && !string.IsNullOrWhiteSpace(photo.FileName))
            .OrderBy(photo => CameraKey(photo.CameraId), StringComparer.Ordinal)
            .ThenBy(photo => photo.DateTaken.HasValue ? 0 : 1)
            .ThenBy(photo => photo.DateTaken ?? DateTime.MaxValue)
            .ThenBy(photo => photo.FileName, NaturalFilenameComparer.Instance)
            .ToList();

        var auto = new List<WorkingSeries>();
        WorkingSeries? current = null;
        string? currentCamera = null;

        foreach (var photo in ordered)
        {
            var camera = CameraKey(photo.CameraId);
            var sameCamera = current is not null && string.Equals(camera, currentCamera, StringComparison.Ordinal);
            if (!sameCamera || !CanAppend(current!, photo, thresholds))
            {
                Commit(auto, current, minSize);
                current = new WorkingSeries();
                current.Members.Add(photo);
                currentCamera = camera;
                continue;
            }

            current!.Members.Add(photo);
        }

        Commit(auto, current, minSize);

        var adjusted = manual is null
            ? auto
            : ApplyManual(auto, ordered, manual, minSize);

        return adjusted.Select(series => ToModel(series, manual)).ToList();
    }

    /// <summary>
    /// Участники без брака с достоверной резкостью: резкость по убыванию,
    /// затем меньший пересвет, более ранний кадр и естественное имя.
    /// </summary>
    public static IReadOnlyList<string> RecommendCandidates(IEnumerable<SeriesPhoto> photos)
    {
        ArgumentNullException.ThrowIfNull(photos);
        return photos
            .Where(photo => photo is not null && !string.IsNullOrWhiteSpace(photo.FileName))
            .Where(photo => !photo.Rejected && photo.Sharpness is not null)
            .OrderByDescending(photo => photo.Sharpness)
            .ThenBy(photo => photo.HighlightClipPercent)
            .ThenBy(photo => photo.DateTaken ?? DateTime.MaxValue)
            .ThenBy(photo => photo.FileName, NaturalFilenameComparer.Instance)
            .Select(photo => photo.FileName)
            .ToList();
    }

    private static void Commit(List<WorkingSeries> target, WorkingSeries? series, int minSize)
    {
        if (series is not null && series.Members.Count >= minSize)
        {
            target.Add(series);
        }
    }

    private static bool CanAppend(WorkingSeries group, SeriesPhoto next, SeriesThresholds thresholds)
    {
        var previous = group.Members[^1];
        var first = group.Members[0];
        if (!HasSequenceLink(first, previous, next, thresholds))
        {
            return false;
        }

        if (!VisuallyClose(previous, next, thresholds.NeighborMaxHamming, thresholds.NeighborMinHistogram, thresholds))
        {
            return false;
        }

        return VisuallyClose(first, next, thresholds.AnchorMaxHamming, thresholds.AnchorMinHistogram, thresholds);
    }

    private static bool HasSequenceLink(
        SeriesPhoto first,
        SeriesPhoto previous,
        SeriesPhoto next,
        SeriesThresholds thresholds)
    {
        if (previous.DateTaken is { } previousTime &&
            next.DateTaken is { } nextTime &&
            first.DateTaken is { } firstTime)
        {
            var gap = nextTime - previousTime;
            var duration = nextTime - firstTime;
            return gap >= TimeSpan.Zero &&
                   gap <= thresholds.MaxNeighborGap &&
                   duration >= TimeSpan.Zero &&
                   duration <= thresholds.MaxGroupDuration;
        }

        if (first.DateTaken is not null || previous.DateTaken is not null || next.DateTaken is not null)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(previous.BurstId) || string.IsNullOrWhiteSpace(next.BurstId))
        {
            return false;
        }

        return string.Equals(previous.BurstId.Trim(), next.BurstId.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool VisuallyClose(
        SeriesPhoto left,
        SeriesPhoto right,
        int maxHamming,
        double minHistogram,
        SeriesThresholds thresholds)
    {
        if (left.Features is null || right.Features is null)
        {
            return false;
        }

        if (left.Features.IsFlat(thresholds) || right.Features.IsFlat(thresholds))
        {
            return false;
        }

        if (ImageHashFeatures.Hamming(left.Features.DHash, right.Features.DHash) > maxHamming)
        {
            return false;
        }

        return ImageHashFeatures.HistogramIntersection(left.Features.Histogram, right.Features.Histogram) >= minHistogram;
    }

    private static List<WorkingSeries> ApplyManual(
        List<WorkingSeries> series,
        IReadOnlyList<SeriesPhoto> ordered,
        SeriesManualAdjustments manual,
        int minSize)
    {
        var excluded = NameSet(manual.Excluded);
        series = series
            .Select(item => item.Without(excluded))
            .Where(item => item.Members.Count >= minSize)
            .ToList();

        var merges = BuildMerges(manual.Merges, ordered, excluded);
        var mergedNames = NameSet(merges.SelectMany(item => item.Members.Select(photo => photo.FileName)));
        series = series
            .Select(item => item.Without(mergedNames))
            .Where(item => item.Members.Count >= minSize)
            .ToList();
        series.AddRange(merges);

        var splitBefore = NameSet(manual.SplitBefore);
        series = series
            .SelectMany(item => Split(item, splitBefore))
            .Where(item => item.Members.Count >= minSize)
            .ToList();

        var ungroups = manual.Ungroups ?? new List<List<string>>();
        return series.Where(item => !IsUngrouped(item, ungroups)).ToList();
    }

    private static List<WorkingSeries> BuildMerges(
        List<List<string>>? merges,
        IReadOnlyList<SeriesPhoto> ordered,
        HashSet<string> excluded)
    {
        var result = new List<WorkingSeries>();
        if (merges is null)
        {
            return result;
        }

        var known = new Dictionary<string, SeriesPhoto>(StringComparer.OrdinalIgnoreCase);
        foreach (var photo in ordered)
        {
            known[photo.FileName] = photo;
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var merge in merges)
        {
            if (merge is null)
            {
                continue;
            }

            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in merge)
            {
                if (string.IsNullOrWhiteSpace(name) || excluded.Contains(name) || used.Contains(name))
                {
                    continue;
                }

                if (known.ContainsKey(name))
                {
                    claimed.Add(name);
                }
            }

            if (claimed.Count < 2)
            {
                continue;
            }

            var series = new WorkingSeries { IsManual = true };
            foreach (var photo in ordered)
            {
                if (claimed.Contains(photo.FileName))
                {
                    series.Members.Add(photo);
                    used.Add(photo.FileName);
                }
            }

            if (series.Members.Count >= 2)
            {
                result.Add(series);
            }
        }

        return result;
    }

    private static IEnumerable<WorkingSeries> Split(WorkingSeries series, HashSet<string> splitBefore)
    {
        var chunk = new WorkingSeries { IsManual = series.IsManual };
        foreach (var photo in series.Members)
        {
            if (chunk.Members.Count > 0 && splitBefore.Contains(photo.FileName))
            {
                yield return chunk;
                chunk = new WorkingSeries { IsManual = series.IsManual };
            }

            chunk.Members.Add(photo);
        }

        if (chunk.Members.Count > 0)
        {
            yield return chunk;
        }
    }

    private static bool IsUngrouped(WorkingSeries series, List<List<string>> ungroups)
    {
        foreach (var ungroup in ungroups)
        {
            if (ungroup is null)
            {
                continue;
            }

            var names = ungroup.Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
            if (names.Count != series.Members.Count)
            {
                continue;
            }

            var same = names.All(name => series.Members.Any(photo => SameName(photo.FileName, name)));
            if (same)
            {
                return true;
            }
        }

        return false;
    }

    private static PhotoSeries ToModel(WorkingSeries series, SeriesManualAdjustments? manual)
    {
        var recommended = RecommendCandidates(series.Members).FirstOrDefault();
        var cover = ResolveCover(series, manual?.Covers, recommended);
        return new PhotoSeries(MakeId(series.Members), series.Members.Select(photo => photo.FileName).ToArray(), recommended, cover, series.IsManual);
    }

    private static string ResolveCover(WorkingSeries series, List<string>? covers, string? recommended)
    {
        string? manual = null;
        if (covers is not null)
        {
            foreach (var cover in covers)
            {
                var match = series.Members.FirstOrDefault(photo => SameName(photo.FileName, cover));
                if (match is not null)
                {
                    manual = match.FileName;
                }
            }
        }

        return manual ?? recommended ?? series.Members[0].FileName;
    }

    private static string MakeId(IReadOnlyList<SeriesPhoto> members)
    {
        var key = string.Join("\n", members.Select(photo => photo.FileName.ToUpperInvariant()));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return "s-" + Convert.ToHexString(hash).ToLowerInvariant()[..16];
    }

    private static string CameraKey(string? cameraId)
    {
        if (string.IsNullOrWhiteSpace(cameraId))
        {
            return "";
        }

        return cameraId.Trim().ToUpperInvariant();
    }

    private static HashSet<string> NameSet(IEnumerable<string>? names)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (names is null)
        {
            return set;
        }

        foreach (var name in names)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                set.Add(name);
            }
        }

        return set;
    }

    private static bool SameName(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private sealed class WorkingSeries
    {
        public List<SeriesPhoto> Members { get; } = new();

        public bool IsManual { get; init; }

        public WorkingSeries Without(HashSet<string> names)
        {
            var copy = new WorkingSeries { IsManual = IsManual };
            foreach (var photo in Members)
            {
                if (!names.Contains(photo.FileName))
                {
                    copy.Members.Add(photo);
                }
            }

            return copy;
        }
    }

    private sealed class NaturalFilenameComparer : IComparer<string>
    {
        public static readonly NaturalFilenameComparer Instance = new();

        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y))
            {
                return 0;
            }

            if (x is null)
            {
                return 1;
            }

            if (y is null)
            {
                return -1;
            }

            var i = 0;
            var j = 0;
            while (i < x.Length && j < y.Length)
            {
                var xDigit = char.IsDigit(x[i]);
                var yDigit = char.IsDigit(y[j]);
                if (xDigit && yDigit)
                {
                    var numeric = CompareNumeric(x, ref i, y, ref j);
                    if (numeric != 0)
                    {
                        return numeric;
                    }
                }
                else
                {
                    var text = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
                    if (text != 0)
                    {
                        return text;
                    }

                    i++;
                    j++;
                }
            }

            return (x.Length - i).CompareTo(y.Length - j);
        }

        private static int CompareNumeric(string left, ref int i, string right, ref int j)
        {
            var leftStart = i;
            var rightStart = j;
            while (i < left.Length && left[i] == '0')
            {
                i++;
            }

            while (j < right.Length && right[j] == '0')
            {
                j++;
            }

            var leftDigits = i;
            var rightDigits = j;
            while (i < left.Length && char.IsDigit(left[i]))
            {
                i++;
            }

            while (j < right.Length && char.IsDigit(right[j]))
            {
                j++;
            }

            var leftLength = i - leftDigits;
            var rightLength = j - rightDigits;
            if (leftLength != rightLength)
            {
                return leftLength.CompareTo(rightLength);
            }

            var value = string.Compare(left, leftDigits, right, rightDigits, leftLength, StringComparison.Ordinal);
            if (value != 0)
            {
                return value;
            }

            return (i - leftStart).CompareTo(j - rightStart);
        }
    }
}
