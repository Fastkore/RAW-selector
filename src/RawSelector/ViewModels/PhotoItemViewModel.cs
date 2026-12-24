using Avalonia.Media;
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
    [NotifyPropertyChangedFor(nameof(HasStar1))]
    [NotifyPropertyChangedFor(nameof(HasStar2))]
    [NotifyPropertyChangedFor(nameof(HasStar3))]
    [NotifyPropertyChangedFor(nameof(HasStar4))]
    [NotifyPropertyChangedFor(nameof(HasStar5))]
    private int _rating;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isRejected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSeriesBadge))]
    private string? _seriesId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSeriesBadge))]
    private int _seriesCount;

    [ObservableProperty]
    private int _seriesIndex;

    [ObservableProperty]
    private bool _isSeriesCover;

    [ObservableProperty]
    private bool _isRecommended;

    [ObservableProperty]
    private DateTime? _dateTaken;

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
    [NotifyPropertyChangedFor(nameof(AutoRating))]
    [NotifyPropertyChangedFor(nameof(HasAutoRating))]
    [NotifyPropertyChangedFor(nameof(HasPositiveAutoRating))]
    [NotifyPropertyChangedFor(nameof(AutoRatingText))]
    [NotifyPropertyChangedFor(nameof(FacesAnalyzed))]
    [NotifyPropertyChangedFor(nameof(HasFaces))]
    [NotifyPropertyChangedFor(nameof(FaceIconBrush))]
    [NotifyPropertyChangedFor(nameof(FaceToolTip))]
    private PhotoQualityMetrics? _quality;

    public bool HasRating => Rating > 0;

    public bool HasStar1 => Rating >= 1;
    public bool HasStar2 => Rating >= 2;
    public bool HasStar3 => Rating >= 3;
    public bool HasStar4 => Rating >= 4;
    public bool HasStar5 => Rating >= 5;

    public bool ShowSeriesBadge => !string.IsNullOrEmpty(SeriesId) && SeriesCount > 1;

    public string RatingText => Rating > 0 ? new string('★', Rating) : "—";

    public string Stars => RatingText;

    public int AutoRating => Quality?.SuggestedRating ?? 0;

    public bool HasAutoRating => Quality is { Analyzed: true, SuggestedRating: not null };

    public bool HasPositiveAutoRating => AutoRating > 0;

    public string AutoRatingText => IsSoftReject
        ? "Брак"
        : HasPositiveAutoRating
            ? new string('★', AutoRating)
            : "···";

    public bool IsAnalyzed => Quality?.Analyzed == true;

    public bool IsSoftReject => Quality?.IsSoftReject == true;

    public bool FacesAnalyzed => Quality?.FacesAnalyzed == true;

    public bool HasFaces => Quality?.HasFaces == true;

    public IBrush FaceIconBrush => HasFaces ? FaceOnBrush : FaceOffBrush;

    public string FaceToolTip => !FacesAnalyzed
        ? "Лица ещё не проверены"
        : HasFaces
            ? FaceCount == 1 ? "Найдено лицо" : $"Найдено лиц: {FaceCount}"
            : "Лиц нет";

    public int FaceCount => Quality?.FaceCount ?? 0;

    private static readonly IBrush FaceOnBrush = Brush.Parse("#A0F5C3");
    private static readonly IBrush FaceOffBrush = Brush.Parse("#C5C9CC");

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
