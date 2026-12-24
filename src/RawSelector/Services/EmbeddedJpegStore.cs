namespace RawSelector.Services;

/// <summary>
/// Короткий RAM-кеш уже извлечённых JPEG, чтобы миниатюра, кадр и анализ
/// не читали один и тот же RAW несколько раз.
/// </summary>
public static class EmbeddedJpegStore
{
    private const int MaxEntries = 24;
    private static readonly object Gate = new();
    private static readonly Dictionary<string, LinkedListNode<Entry>> Map = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<Entry> Lru = new();

    public static byte[]? GetOrExtract(string rawPath)
    {
        lock (Gate)
        {
            if (Map.TryGetValue(rawPath, out var node))
            {
                Lru.Remove(node);
                Lru.AddFirst(node);
                return node.Value.Bytes;
            }
        }

        var bytes = RawPreviewExtractor.TryExtractLargestJpeg(rawPath);
        if (bytes is null || bytes.Length == 0)
        {
            return bytes;
        }

        lock (Gate)
        {
            if (Map.TryGetValue(rawPath, out var existing))
            {
                Lru.Remove(existing);
                Lru.AddFirst(existing);
                return existing.Value.Bytes;
            }

            var node = new LinkedListNode<Entry>(new Entry(rawPath, bytes));
            Map[rawPath] = node;
            Lru.AddFirst(node);
            while (Map.Count > MaxEntries && Lru.Last is not null)
            {
                var last = Lru.Last;
                Lru.RemoveLast();
                Map.Remove(last.Value.Path);
            }
        }

        return bytes;
    }

    public static void Clear()
    {
        lock (Gate)
        {
            Map.Clear();
            Lru.Clear();
        }
    }

    private sealed record Entry(string Path, byte[] Bytes);
}
