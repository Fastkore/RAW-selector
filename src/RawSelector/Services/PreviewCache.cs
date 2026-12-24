using System.Security.Cryptography;
using System.Text;

namespace RawSelector.Services;

/// <summary>
/// Дисковый кеш превью/миниатюр рядом с папкой снимков (.raw-selector-cache),
/// с запасным каталогом в AppData, если карта только для чтения.
/// </summary>
public sealed class PreviewCache
{
    public const string FolderName = ".raw-selector-cache";
    public const int CacheVersion = 1;

    private string? _primaryDir;
    private string? _fallbackDir;

    public string? ActiveDirectory =>
        Directory.Exists(_primaryDir) ? _primaryDir :
        Directory.Exists(_fallbackDir) ? _fallbackDir :
        null;

    public void BindFolder(string photoFolder)
    {
        var full = Path.GetFullPath(photoFolder);
        _primaryDir = Path.Combine(full, FolderName);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full))).ToLowerInvariant()[..16];
        _fallbackDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RAW-selector",
            "preview-cache",
            hash);

        TryEnsureWritable(_primaryDir);
        Directory.CreateDirectory(_fallbackDir);
        if (IsSlowOrRemovable(full))
        {
            (_primaryDir, _fallbackDir) = (_fallbackDir, _primaryDir);
        }
    }

    public byte[] GetOrCreate(string rawPath, string kind, int maxEdge, Func<byte[]> build)
    {
        var key = BuildKey(rawPath, kind, maxEdge);
        if (TryRead(key, out var cached) && cached.Length > 0)
        {
            return cached;
        }

        var bytes = build();
        TryWrite(key, bytes);
        return bytes;
    }

    public bool TryGet(string rawPath, string kind, int maxEdge, out byte[] bytes)
    {
        var key = BuildKey(rawPath, kind, maxEdge);
        return TryRead(key, out bytes);
    }

    private static string BuildKey(string rawPath, string kind, int maxEdge)
    {
        var info = new FileInfo(rawPath);
        var stamp = info.Exists
            ? $"{info.Length}-{info.LastWriteTimeUtc.Ticks}"
            : "missing";
        var name = Path.GetFileNameWithoutExtension(rawPath);
        var safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        if (safe.Length > 40)
        {
            safe = safe[..40];
        }

        var payload = $"v{CacheVersion}|{kind}|{maxEdge}|{stamp}|{rawPath}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant()[..20];
        return $"{safe}-{kind}-{maxEdge}-{hash}.jpg";
    }

    private bool TryRead(string fileName, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();
        foreach (var dir in EnumerateDirs())
        {
            var path = Path.Combine(dir, fileName);
            try
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                bytes = File.ReadAllBytes(path);
                return bytes.Length > 0;
            }
            catch
            {
                // пробуем следующий каталог
            }
        }

        return false;
    }

    private void TryWrite(string fileName, byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return;
        }

        foreach (var dir in EnumerateDirs())
        {
            try
            {
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, fileName);
                var tmp = path + ".tmp";
                File.WriteAllBytes(tmp, bytes);
                File.Copy(tmp, path, overwrite: true);
                File.Delete(tmp);
                return;
            }
            catch
            {
                // карта только для чтения → fallback
            }
        }
    }

    private IEnumerable<string> EnumerateDirs()
    {
        if (!string.IsNullOrWhiteSpace(_primaryDir))
        {
            yield return _primaryDir;
        }

        if (!string.IsNullOrWhiteSpace(_fallbackDir))
        {
            yield return _fallbackDir;
        }
    }

    private static bool IsSlowOrRemovable(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(folder);
            if (string.IsNullOrWhiteSpace(root))
            {
                return false;
            }

            var drive = new DriveInfo(root);
            return drive.DriveType is DriveType.Removable or DriveType.Network or DriveType.CDRom;
        }
        catch
        {
            return false;
        }
    }

    private static void TryEnsureWritable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, ".write-test");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }
        catch
        {
            // оставим AppData
        }
    }
}
