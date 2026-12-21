namespace RawSelector.Models;

public sealed class PhotoRatingRecord
{
    public int Rating { get; set; }
    public bool Selected { get; set; }

    /// <summary>Ручной брак. В старом JSON поля нет — читается как false.</summary>
    public bool Rejected { get; set; }

    /// <summary>Параметры коррекции кадра; null или IsDefault — без правок.</summary>
    public ColorCorrectionSettings? Edit { get; set; }

    public bool HasUsefulData =>
        Rating > 0 ||
        Selected ||
        Rejected ||
        (Edit is not null && !Edit.IsDefault);
}

public sealed class RatingStoreFile
{
    public int Version { get; set; } = 2;
    public DateTime UpdatedUtc { get; set; }
    public Dictionary<string, PhotoRatingRecord> Items { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
