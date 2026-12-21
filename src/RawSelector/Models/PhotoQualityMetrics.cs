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
