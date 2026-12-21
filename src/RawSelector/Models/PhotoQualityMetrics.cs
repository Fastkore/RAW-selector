namespace RawSelector.Models;

public sealed class PhotoQualityMetrics
{
    public const int HistogramBins = 64;

    public double AbsoluteSharpness { get; init; }
    public int RelativeSharpness { get; set; }
    public SharpnessBadge Badge { get; set; } = SharpnessBadge.Unknown;
    public bool IsSoftReject { get; set; }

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

    public string SharpnessLine => Analyzed
        ? $"Резкость {RelativeSharpness}/100 · {BadgeLabel(Badge)}"
        : "Резкость: анализ…";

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
    /// Интегральная оценка 0…100: резкость ≥50%, остальное — клиппинг и шум/ISO.
    /// </summary>
    public double? QualityScore
    {
        get
        {
            if (!Analyzed)
            {
                return null;
            }

            // Резкость — основной вклад (~78%). Soft-reject дополнительно давит базу.
            double sharpness = Math.Clamp(RelativeSharpness, 0, 100);
            if (IsSoftReject)
            {
                sharpness *= 0.55;
            }
            else if (Badge == SharpnessBadge.Soft)
            {
                sharpness *= 0.75;
            }
            else if (Badge == SharpnessBadge.Sharp)
            {
                sharpness = Math.Min(100.0, sharpness + 5);
            }

            // Пересвет / провал теней: 0 = плохо, 100 = чисто.
            var highlightPenalty = HighlightClipPercent switch
            {
                >= 8 => 0,
                >= 4 => 25,
                >= 2 => 50,
                >= 0.5 => 75,
                _ => 100
            };
            var shadowPenalty = ShadowClipPercent switch
            {
                >= 12 => 40,
                >= 5 => 70,
                >= 1 => 85,
                _ => 100
            };
            var exposure = highlightPenalty * 0.7 + shadowPenalty * 0.3;

            // Шум по ISO (нет данных — нейтрально).
            var noise = Iso switch
            {
                null => 80,
                >= 6400 => 15,
                >= 3200 => 35,
                >= 1600 => 55,
                >= 800 => 75,
                >= 400 => 90,
                _ => 100
            };

            // Веса: резкость ~78%, экспозиция 14%, шум 8%.
            var score = sharpness * 0.78 + exposure * 0.14 + noise * 0.08;
            return Math.Clamp(score, 0, 100);
        }
    }

    /// <summary>
    /// Подсказка 1–5 по QualityScore. Не пишется в sidecar и не подменяет ручной рейтинг.
    /// </summary>
    public int? SuggestedRating
    {
        get
        {
            if (QualityScore is not { } score)
            {
                return null;
            }

            // Пороги смещены вверх: пятёрка только у реально сильных кадров.
            return score switch
            {
                >= 82 => 5,
                >= 68 => 4,
                >= 52 => 3,
                >= 35 => 2,
                _ => 1
            };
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
