namespace RawSelector.Models;

public sealed class PhotoQualityMetrics
{
    public const int HistogramBins = 64;

    public double AbsoluteSharpness { get; init; }
    public double PeakSharpness { get; init; }
    public double SharpnessScore { get; init; }
    public bool SharpnessReliable { get; init; }
    public double TextureCoverage { get; init; }
    public double NoiseSigma { get; init; }
    public double NoiseScore { get; init; }
    public double ExposureScore { get; init; }
    public int RelativeSharpness { get; set; }
    public SharpnessBadge Badge { get; set; } = SharpnessBadge.Unknown;
    public bool IsSoftReject { get; set; }
    public bool FacesAnalyzed { get; set; }
    public int FaceCount { get; set; }
    public bool HasFaces => FacesAnalyzed && FaceCount > 0;

    public double[] LuminanceHistogram { get; init; } = new double[HistogramBins];
    public double HighlightClipPercent { get; init; }
    public double ShadowClipPercent { get; init; }
    public bool HasClippedHighlights => HighlightClipPercent >= 0.5;
    public bool HasClippedShadows => ShadowClipPercent >= 1.0;

    public int? Iso { get; init; }
    public double? ExposureSeconds { get; init; }
    public double? Aperture { get; init; }
    public double? FocalLengthMm { get; init; }
    public string? CameraMake { get; init; }
    public string? CameraModel { get; init; }
    public string? CameraId { get; init; }
    public DateTime? DateTaken { get; init; }
    public double[] RedHistogram { get; init; } = new double[HistogramBins];
    public double[] GreenHistogram { get; init; } = new double[HistogramBins];
    public double[] BlueHistogram { get; init; } = new double[HistogramBins];

    public string CameraLine
    {
        get
        {
            var make = CameraMake?.Trim();
            var model = CameraModel?.Trim();
            if (string.IsNullOrEmpty(make) && string.IsNullOrEmpty(model))
            {
                return "";
            }

            if (string.IsNullOrEmpty(make))
            {
                return model!;
            }

            if (string.IsNullOrEmpty(model))
            {
                return make;
            }

            return model.StartsWith(make, StringComparison.OrdinalIgnoreCase)
                ? model
                : $"{make} {model}";
        }
    }

    public bool IsHighIso => Iso is >= 1600;
    public bool Analyzed { get; init; }

    public string ExifLine
    {
        get
        {
            if (!Analyzed)
            {
                return "EXIF: анализ…";
            }

            var parts = new List<string>(4);
            if (ExposureSeconds is { } shutter)
            {
                parts.Add(FormatShutter(shutter));
            }

            if (Aperture is { } aperture)
            {
                parts.Add($"f/{aperture:0.#}");
            }

            if (Iso is { } iso)
            {
                parts.Add($"ISO {iso}");
            }

            if (FocalLengthMm is { } focal)
            {
                parts.Add($"{focal:0.#} мм");
            }

            return parts.Count == 0 ? "EXIF: нет данных" : string.Join(" · ", parts);
        }
    }

    public string SharpnessLine => !Analyzed
        ? "Резкость: анализ…"
        : !SharpnessReliable
            ? "Резкость: мало текстуры"
            : $"Резкость {SharpnessScore:0}/100 · {BadgeLabel(Badge)}";

    public string ClipLine
    {
        get
        {
            if (!Analyzed)
            {
                return "";
            }

            var highlights = HasClippedHighlights
                ? $"пересвет {HighlightClipPercent:0.#}%"
                : "пересвет нет";
            var shadows = HasClippedShadows
                ? $"тени {ShadowClipPercent:0.#}%"
                : "тени ок";
            return $"{highlights} · {shadows}";
        }
    }

    public static string BadgeLabel(SharpnessBadge badge) => badge switch
    {
        SharpnessBadge.Soft => "мягкий",
        SharpnessBadge.Normal => "норма",
        SharpnessBadge.Sharp => "резкий",
        _ => "—"
    };

    /// <summary>
    /// Интегральная оценка 0…100: резкость 50%, шум 30%, баланс света 20%.
    /// Резкость весит больше, потому что её почти нельзя выправить.
    /// </summary>
    public double? QualityScore
    {
        get
        {
            if (!Analyzed)
            {
                return null;
            }

            var noise = Math.Clamp(NoiseScore, 0, 100);
            var exposure = Math.Clamp(ExposureScore, 0, 100);
            double score;
            if (!SharpnessReliable)
            {
                score = (noise * 0.60) + (exposure * 0.40);
            }
            else
            {
                var sharpness = Math.Clamp(SharpnessScore, 0, 100);
                if (IsSoftReject)
                {
                    sharpness *= 0.55;
                }

                score = (sharpness * 0.50) + (noise * 0.30) + (exposure * 0.20);
            }

            return Math.Clamp(score, 0, 100);
        }
    }

    /// <summary>
    /// Подсказка 0–5 по QualityScore. 0 — автоматический брак по резкости.
    /// Не пишется в sidecar и не подменяет ручной рейтинг.
    /// </summary>
    public int? SuggestedRating
    {
        get
        {
            if (QualityScore is not { } score)
            {
                return null;
            }

            if (IsSoftReject)
            {
                return 0;
            }

            var stars = score switch
            {
                >= 82 => 5,
                >= 68 => 4,
                >= 52 => 3,
                >= 35 => 2,
                _ => 1
            };

            return SharpnessReliable ? stars : Math.Min(stars, 3);
        }
    }

    private static string FormatShutter(double seconds)
    {
        if (seconds <= 0)
        {
            return "—";
        }

        if (seconds >= 1)
        {
            return $"{seconds:0.##} с";
        }

        var denom = (int)Math.Round(1.0 / seconds);
        if (denom < 1)
        {
            denom = 1;
        }

        return $"1/{denom}";
    }
}

public enum SharpnessBadge
{
    Unknown,
    Soft,
    Normal,
    Sharp
}
