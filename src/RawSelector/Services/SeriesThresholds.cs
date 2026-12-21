namespace RawSelector.Services;

/// <summary>
/// Пороги автоматических серий в одном месте. Это стартовые гипотезы для настройки на реальных сериях.
/// <see cref="AlgorithmVersion"/> — версия кеша признаков и группировки.
/// </summary>
public sealed class SeriesThresholds
{
    public const int AlgorithmVersion = 1;

    public static SeriesThresholds Default { get; } = new();

    public TimeSpan MaxNeighborGap { get; init; } = TimeSpan.FromSeconds(3);

    public TimeSpan MaxGroupDuration { get; init; } = TimeSpan.FromSeconds(30);

    public int MinSeriesSize { get; init; } = 2;

    public int NeighborMaxHamming { get; init; } = 12;

    public double NeighborMinHistogram { get; init; } = 0.75;

    public int AnchorMaxHamming { get; init; } = 18;

    public double AnchorMinHistogram { get; init; } = 0.65;

    /// <summary>Доля самого заполненного диапазона, начиная с которой превью считается однотонным.</summary>
    public double LowInformationPeak { get; init; } = 0.90;

    /// <summary>СКО яркости 0..1, при котором превью считается однотонным.</summary>
    public double LowInformationMaxStdDev { get; init; } = 0.04;
}
