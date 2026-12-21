using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RawSelector.Models;

namespace RawSelector.Services;

/// <summary>
/// Рейтинги и правка кадра хранятся рядом с папкой снимков (sidecar JSON)
/// и дублируются в локальные данные приложения. RAW-файлы не изменяются.
/// </summary>
public sealed class RatingStore
{
    public const string SidecarFileName = ".raw-selector-ratings.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly Dictionary<string, PhotoRatingRecord> _items = new(StringComparer.OrdinalIgnoreCase);
    private string? _folder;

    public RatingStore(string? appDataDirectory = null)
    {
        AppDataDirectory = string.IsNullOrWhiteSpace(appDataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RAW-selector")
            : appDataDirectory;
    }

    public string? Folder => _folder;

    public string AppDataDirectory { get; }

    public void Load(string folder)
    {
        _folder = folder;
        _items.Clear();

        var appData = AppDataPath(folder);
        if (TryRead(appData, out var fromAppData))
        {
            Merge(fromAppData);
        }

        var sidecar = SidecarPath(folder);
        if (TryRead(sidecar, out var fromSidecar))
        {
            Merge(fromSidecar);
        }
    }

    public PhotoRatingRecord Get(string fileName)
    {
        if (_items.TryGetValue(fileName, out var record))
        {
            return CloneRecord(record);
        }

        return new PhotoRatingRecord();
    }

    public void Set(string fileName, int rating, bool selected, bool rejected)
    {
        rating = Math.Clamp(rating, 0, 5);
        var existing = _items.TryGetValue(fileName, out var current) ? current : null;
        var edit = existing?.Edit;

        if (rating == 0 && !selected && !rejected && (edit is null || edit.IsDefault))
        {
            _items.Remove(fileName);
        }
        else
        {
            _items[fileName] = new PhotoRatingRecord
            {
                Rating = rating,
                Selected = selected,
                Rejected = rejected,
                Edit = edit is null || edit.IsDefault ? null : edit.Clone()
            };
        }

        Save();
    }

    public void SetEdit(string fileName, ColorCorrectionSettings? edit)
    {
        var existing = _items.TryGetValue(fileName, out var current)
            ? current
            : new PhotoRatingRecord();

        var normalized = edit is null || edit.IsDefault ? null : edit.Clone();
        if (normalized is not null)
        {
            normalized.Clamp();
        }

        if (existing.Rating == 0 && !existing.Selected && !existing.Rejected && normalized is null)
        {
            _items.Remove(fileName);
        }
        else
        {
            _items[fileName] = new PhotoRatingRecord
            {
                Rating = existing.Rating,
                Selected = existing.Selected,
                Rejected = existing.Rejected,
                Edit = normalized
            };
        }

        Save();
    }

    public void Save()
    {
        if (string.IsNullOrWhiteSpace(_folder))
        {
            return;
        }

        var payload = new RatingStoreFile
        {
            Version = 2,
            UpdatedUtc = DateTime.UtcNow,
            Items = new Dictionary<string, PhotoRatingRecord>(_items.Count, StringComparer.OrdinalIgnoreCase)
        };

        foreach (var pair in _items)
        {
            payload.Items[pair.Key] = CloneRecord(pair.Value);
        }

        TryWrite(SidecarPath(_folder), payload);
        Directory.CreateDirectory(AppDataDirectory);
        TryWrite(AppDataPath(_folder), payload);
    }

    public string DescribeLocation()
    {
        if (string.IsNullOrWhiteSpace(_folder))
        {
            return AppDataDirectory;
        }

        var sidecar = SidecarPath(_folder);
        return File.Exists(sidecar) ? sidecar : AppDataPath(_folder);
    }

    private void Merge(RatingStoreFile file)
    {
        foreach (var pair in file.Items)
        {
            _items[pair.Key] = CloneRecord(pair.Value);
        }
    }

    private static PhotoRatingRecord CloneRecord(PhotoRatingRecord source) => new()
    {
        Rating = source.Rating,
        Selected = source.Selected,
        Rejected = source.Rejected,
        Edit = source.Edit is null || source.Edit.IsDefault ? null : source.Edit.Clone()
    };

    private static string SidecarPath(string folder) => Path.Combine(folder, SidecarFileName);

    private string AppDataPath(string folder)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(folder))))
            .ToLowerInvariant();
        return Path.Combine(AppDataDirectory, hash + ".json");
    }

    private static bool TryRead(string path, out RatingStoreFile file)
    {
        file = new RatingStoreFile();
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            var json = File.ReadAllText(path);
            var parsed = JsonSerializer.Deserialize<RatingStoreFile>(json, JsonOptions);
            if (parsed?.Items is null)
            {
                return false;
            }

            file = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void TryWrite(string path, RatingStoreFile payload)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(payload, JsonOptions));
            File.Copy(tmp, path, overwrite: true);
            File.Delete(tmp);
        }
        catch
        {
            // Папка может быть только для чтения (карта памяти) — тогда остаётся копия в AppData.
        }
    }
}
