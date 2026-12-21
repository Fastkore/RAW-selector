namespace RawSelector.Services;

public enum ExportSet
{
    Current,
    Flagged,
    Rating,
    Either,
    Visible
}

/// <summary>
/// Список экспорта считается до старта. Пакетные режимы по умолчанию исключают брак и дубли.
/// </summary>
public static class ExportPlanner
{
    public static List<T> Choose<T>(
        IReadOnlyList<T> all,
        IReadOnlyList<T> visible,
        T? current,
        ExportSet mode,
        int minRating,
        bool excludeRejected,
        Func<T, int> rating,
        Func<T, bool> flagged,
        Func<T, bool> rejected,
        Func<T, string> key)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(visible);
        minRating = Math.Clamp(minRating, 1, 5);

        IEnumerable<T> query = mode switch
        {
            ExportSet.Current => current is null ? Array.Empty<T>() : new[] { current },
            ExportSet.Flagged => all.Where(flagged),
            ExportSet.Rating => all.Where(item => rating(item) >= minRating),
            ExportSet.Visible => visible,
            _ => all.Where(item => flagged(item) || rating(item) >= minRating)
        };

        if (excludeRejected && mode != ExportSet.Current)
        {
            query = query.Where(item => !rejected(item));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<T>();
        foreach (var item in query)
        {
            if (seen.Add(key(item)))
            {
                result.Add(item);
            }
        }

        return result;
    }
}
