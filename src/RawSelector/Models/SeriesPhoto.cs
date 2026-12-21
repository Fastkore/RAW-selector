using RawSelector.Services;

namespace RawSelector.Models;

/// <summary>
/// Кадр для локальной группировки серий. Дата копирования файла сюда не подставляется:
/// без времени съёмки и без идентификатора серии камера остаётся отдельным кадром.
/// </summary>
public sealed class SeriesPhoto
{
    public required string FileName { get; init; }

    /// <summary>Время съёмки с долями секунды. null — в EXIF нет надёжного времени.</summary>
    public DateTime? DateTaken { get; init; }

    /// <summary>Надёжный идентификатор камеры. Пустое значение не смешивается с известными камерами.</summary>
    public string? CameraId { get; init; }

    /// <summary>Идентификатор серийной съёмки камеры, если он есть. Дополнительное свидетельство, не замена порогам времени.</summary>
    public string? BurstId { get; init; }

    public ImageHashFeatures? Features { get; init; }

    /// <summary>Достоверная резкость того же размера анализа. null — оценки ещё нет.</summary>
    public double? Sharpness { get; init; }

    public double HighlightClipPercent { get; init; }

    public bool Rejected { get; init; }
}
