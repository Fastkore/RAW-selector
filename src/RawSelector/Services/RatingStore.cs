using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RawSelector.Models;

namespace RawSelector.Services;

/// <summary>
/// Рейтинги хранятся рядом с папкой снимков (sidecar JSON)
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

    public string? Folder => _folder;

    public string AppDataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RAW-selector");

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
            return record;
        }

        return new PhotoRatingRecord();
    }

    public void Set(string fileName, int rating, bool selected)
    {
        rating = Math.Clamp(rating, 0, 5);
        if (rating == 0 && !selected)
        {
            _items.Remove(fileName);
        }
        else
        {
            _items[fileName] = new PhotoRatingRecord { Rating = rating, Selected = selected };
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
            Version = 1,
            UpdatedUtc = DateTime.UtcNow,
            Items = new Dictionary<string, PhotoRatingRecord>(_items, StringComparer.OrdinalIgnoreCase)
        };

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
            _items[pair.Key] = pair.Value;
        }
    }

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
