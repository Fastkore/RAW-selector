namespace RawSelector.Models;

public sealed class PhotoRatingRecord
{
    public int Rating { get; set; }
    public bool Selected { get; set; }
}

public sealed class RatingStoreFile
{
    public int Version { get; set; } = 1;
    public DateTime UpdatedUtc { get; set; }
    public Dictionary<string, PhotoRatingRecord> Items { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
