using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RawSelector.Models;

namespace RawSelector.Services;

/// <summary>
/// Ручная структура серий в локальных данных приложения.
/// RAW-файлы и оценки не изменяются. Запись атомарная.
/// </summary>
public sealed class SeriesStore
{
    public const int FileVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly List<string> _excluded = new();
    private readonly List<string> _splitBefore = new();
    private readonly List<List<string>> _merges = new();
    private readonly List<List<string>> _ungroups = new();
    private readonly List<string> _covers = new();
    private string? _folder;

    public SeriesStore(string? appDataDirectory = null)
    {
        AppDataDirectory = string.IsNullOrWhiteSpace(appDataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RAW-selector")
            : appDataDirectory;
    }

    public string? Folder => _folder;

    public string AppDataDirectory { get; }

    /// <summary>false, если последняя запись JSON не удалась. UI показывает «Изменения не сохранены».</summary>
    public bool LastSaveSucceeded { get; private set; } = true;

    public void Load(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new ArgumentException("Нужна папка со снимками.", nameof(folder));
        }

        _folder = folder;
        Clear();

        var path = FilePath(folder);
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<SeriesManualAdjustments>(File.ReadAllText(path), JsonOptions);
            if (parsed is null)
            {
                return;
            }

            ReplaceLists(parsed);
        }
        catch
        {
            Clear();
        }
    }

    public SeriesManualAdjustments GetAdjustments()
    {
        return new SeriesManualAdjustments
        {
            Version = FileVersion,
            Excluded = _excluded.ToList(),
            SplitBefore = _splitBefore.ToList(),
            Merges = _merges.Select(merge => merge.ToList()).ToList(),
            Ungroups = _ungroups.Select(set => set.ToList()).ToList(),
            Covers = _covers.ToList()
        };
    }

    public void Replace(SeriesManualAdjustments adjustments)
    {
        EnsureLoaded();
        ArgumentNullException.ThrowIfNull(adjustments);
        Clear();
        ReplaceLists(adjustments);
        Save();
    }

    public void Exclude(string fileName)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        if (!Contains(_excluded, fileName))
        {
            _excluded.Add(fileName);
        }

        RemoveNameFromGroups(_merges, fileName);
        Save();
    }

    public void SplitBefore(string fileName)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(fileName) || Contains(_splitBefore, fileName))
        {
            return;
        }

        _splitBefore.Add(fileName);
        Save();
    }

    public void Merge(IReadOnlyList<string> fileNames)
    {
        EnsureLoaded();
        var names = Distinct(fileNames);
        if (names.Count < 2)
        {
            return;
        }

        _excluded.RemoveAll(name => names.Any(candidate => Same(name, candidate)));
        _splitBefore.RemoveAll(name => names.Any(candidate => Same(name, candidate)));
        SubtractFromGroups(_merges, names);
        SubtractFromGroups(_ungroups, names);
        _merges.Add(names);
        Save();
    }

    public void Ungroup(IReadOnlyList<string> fileNames)
    {
        EnsureLoaded();
        var names = Distinct(fileNames);
        if (names.Count < 2)
        {
            return;
        }

        SubtractFromGroups(_merges, names);
        _splitBefore.RemoveAll(name => names.Any(candidate => Same(name, candidate)));
        _ungroups.RemoveAll(set => SameSet(set, names));
        _ungroups.Add(names);
        Save();
    }

    public void SetCover(string fileName)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        _covers.RemoveAll(name => Same(name, fileName));
        _covers.Add(fileName);
        Save();
    }

    public void ResetAutomatic()
    {
        EnsureLoaded();
        Clear();
        Save();
    }

    public void Save()
    {
        if (string.IsNullOrWhiteSpace(_folder))
        {
            return;
        }

        var payload = GetAdjustments();
        payload.UpdatedUtc = DateTime.UtcNow;

        try
        {
            var path = FilePath(_folder);
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(payload, JsonOptions));
            File.Copy(tmp, path, overwrite: true);
            File.Delete(tmp);
            LastSaveSucceeded = true;
        }
        catch
        {
            LastSaveSucceeded = false;
        }
    }

    public string DescribeLocation()
    {
        if (string.IsNullOrWhiteSpace(_folder))
        {
            return Path.Combine(AppDataDirectory, "series");
        }

        return FilePath(_folder);
    }

    private void ReplaceLists(SeriesManualAdjustments adjustments)
    {
        AddDistinct(_excluded, adjustments.Excluded);
        AddDistinct(_splitBefore, adjustments.SplitBefore);
        if (adjustments.Merges is not null)
        {
            foreach (var merge in adjustments.Merges)
            {
                var names = Distinct(merge);
                if (names.Count >= 2)
                {
                    _merges.Add(names);
                }
            }
        }

        if (adjustments.Ungroups is not null)
        {
            foreach (var ungroup in adjustments.Ungroups)
            {
                var names = Distinct(ungroup);
                if (names.Count >= 2)
                {
                    _ungroups.Add(names);
                }
            }
        }

        AddDistinct(_covers, adjustments.Covers);
    }

    private void Clear()
    {
        _excluded.Clear();
        _splitBefore.Clear();
        _merges.Clear();
        _ungroups.Clear();
        _covers.Clear();
    }

    private string FilePath(string folder)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(folder))))
            .ToLowerInvariant();
        return Path.Combine(AppDataDirectory, "series", hash + ".json");
    }

    private void EnsureLoaded()
    {
        if (string.IsNullOrWhiteSpace(_folder))
        {
            throw new InvalidOperationException("Сначала вызовите Load для папки со снимками.");
        }
    }

    private static void AddDistinct(List<string> target, IEnumerable<string>? names)
    {
        if (names is null)
        {
            return;
        }

        foreach (var name in names)
        {
            if (!string.IsNullOrWhiteSpace(name) && !Contains(target, name))
            {
                target.Add(name);
            }
        }
    }

    private static void RemoveNameFromGroups(List<List<string>> groups, string fileName)
    {
        for (var i = groups.Count - 1; i >= 0; i--)
        {
            groups[i].RemoveAll(name => Same(name, fileName));
            if (groups[i].Count < 2)
            {
                groups.RemoveAt(i);
            }
        }
    }

    private static void SubtractFromGroups(List<List<string>> groups, IReadOnlyList<string> names)
    {
        for (var i = groups.Count - 1; i >= 0; i--)
        {
            groups[i].RemoveAll(name => names.Any(candidate => Same(name, candidate)));
            if (groups[i].Count < 2)
            {
                groups.RemoveAt(i);
            }
        }
    }

    private static List<string> Distinct(IReadOnlyList<string>? names)
    {
        var result = new List<string>();
        if (names is null)
        {
            return result;
        }

        foreach (var name in names)
        {
            if (!string.IsNullOrWhiteSpace(name) && !Contains(result, name))
            {
                result.Add(name);
            }
        }

        return result;
    }

    private static bool Contains(List<string> names, string name) => names.Any(candidate => Same(candidate, name));

    private static bool Same(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool SameSet(List<string> left, IReadOnlyList<string> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        return left.All(name => right.Any(candidate => Same(name, candidate)));
    }
}
