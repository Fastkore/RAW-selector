namespace RawSelector.Models;

/// <summary>
/// Ручные исключения, объединения, разрезы и обложки.
/// Хранятся отдельно от автоматической группировки и переживают переанализ.
/// </summary>
public sealed class SeriesManualAdjustments
{
    public int Version { get; set; } = 1;

    public DateTime UpdatedUtc { get; set; }

    public List<string> Excluded { get; set; } = new();

    /// <summary>Кадр, перед которым серия разрезается.</summary>
    public List<string> SplitBefore { get; set; } = new();

    public List<List<string>> Merges { get; set; } = new();

    /// <summary>Наборы, которые нельзя снова собрать автоматически.</summary>
    public List<List<string>> Ungroups { get; set; } = new();

    /// <summary>Назначения обложки в порядке времени. Последнее подходящее побеждает.</summary>
    public List<string> Covers { get; set; } = new();
}
