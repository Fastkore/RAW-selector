using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using RawSelector.Models;

namespace RawSelector.ViewModels;

public partial class PhotoItemViewModel : ViewModelBase
{
    public PhotoItemViewModel(string path)
    {
        Path = path;
        FileName = System.IO.Path.GetFileName(path);
        Edit = new ColorCorrectionSettings();
    }

    public string Path { get; }
    public string FileName { get; }

    /// <summary>Параметры коррекции этого кадра (живут в памяти; пишутся в sidecar).</summary>
    public ColorCorrectionSettings Edit { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RatingText))]
    [NotifyPropertyChangedFor(nameof(HasRating))]
    [NotifyPropertyChangedFor(nameof(Stars))]
    private int _rating;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private Bitmap? _thumbnail;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SharpnessText))]
    [NotifyPropertyChangedFor(nameof(SharpnessBadgeText))]
    [NotifyPropertyChangedFor(nameof(ExifLine))]
    [NotifyPropertyChangedFor(nameof(ClipLine))]
    [NotifyPropertyChangedFor(nameof(IsSoftReject))]
    [NotifyPropertyChangedFor(nameof(HasClippedHighlights))]
    [NotifyPropertyChangedFor(nameof(IsHighIso))]
    [NotifyPropertyChangedFor(nameof(RelativeSharpness))]
    [NotifyPropertyChangedFor(nameof(AbsoluteSharpness))]
    [NotifyPropertyChangedFor(nameof(IsoValue))]
    [NotifyPropertyChangedFor(nameof(HighlightClipPercent))]
    [NotifyPropertyChangedFor(nameof(IsAnalyzed))]
    [NotifyPropertyChangedFor(nameof(HistogramBars))]
    private PhotoQualityMetrics? _quality;

    public bool HasRating => Rating > 0;

    public string RatingText => Rating > 0 ? new string('★', Rating) : "—";

    public string Stars => RatingText;

    public bool IsAnalyzed => Quality?.Analyzed == true;

    public bool IsSoftReject => Quality?.IsSoftReject == true;

    public bool HasClippedHighlights => Quality?.HasClippedHighlights == true;

    public bool IsHighIso => Quality?.IsHighIso == true;

    public int RelativeSharpness => Quality?.RelativeSharpness ?? 0;

    public double AbsoluteSharpness => Quality?.AbsoluteSharpness ?? 0;

    public int IsoValue => Quality?.Iso ?? 0;

    public double HighlightClipPercent => Quality?.HighlightClipPercent ?? 0;

    public string SharpnessText => Quality?.SharpnessLine ?? "Резкость: —";

    public string SharpnessBadgeText => Quality is null
        ? "—"
        : PhotoQualityMetrics.BadgeLabel(Quality.Badge);

    public string ExifLine => Quality?.ExifLine ?? "EXIF: —";

    public string ClipLine => Quality?.ClipLine ?? "";

    public IReadOnlyList<HistogramBar> HistogramBars
    {
        get
        {
            if (Quality?.LuminanceHistogram is not { Length: > 0 } hist)
            {
                return Array.Empty<HistogramBar>();
            }

            var max = hist.Max();
            if (max <= 0)
            {
                max = 1;
            }

            return hist.Select((v, i) => new HistogramBar(i, Math.Max(1, 48.0 * v / max))).ToList();
        }
    }
}

public sealed record HistogramBar(int Index, double Height);
