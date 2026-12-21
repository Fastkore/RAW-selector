namespace RawSelector.Models;

/// <summary>
/// Автоматическая или ручная серия. Группировка не меняет рейтинг, флаг и брак.
/// </summary>
public sealed class PhotoSeries
{
    public PhotoSeries(
        string id,
        IReadOnlyList<string> members,
        string? recommendedCover,
        string coverFileName,
        bool isManual)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Нужен идентификатор серии.", nameof(id));
        }

        if (members is null || members.Count < 2)
        {
            throw new ArgumentException("В серии минимум два кадра.", nameof(members));
        }

        if (string.IsNullOrWhiteSpace(coverFileName))
        {
            throw new ArgumentException("Нужна обложка.", nameof(coverFileName));
        }

        Id = id;
        Members = members.ToArray();
        RecommendedCover = recommendedCover;
        CoverFileName = coverFileName;
        IsManual = isManual;
    }

    /// <summary>Стабильный идентификатор набора участников. Не зависит от позиции в ленте.</summary>
    public string Id { get; }

    /// <summary>Имена файлов в порядке камеры, времени съёмки и естественного имени.</summary>
    public IReadOnlyList<string> Members { get; }

    /// <summary>
    /// Лучший кадр по резкости среди участников без брака.
    /// null — достоверной оценки нет, выбор остаётся ручным.
    /// </summary>
    public string? RecommendedCover { get; }

    /// <summary>Обложка: ручное назначение, иначе рекомендация, иначе первый участник.</summary>
    public string CoverFileName { get; }

    public bool IsManual { get; }
}
