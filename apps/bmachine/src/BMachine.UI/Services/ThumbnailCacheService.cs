using System;
using System.Collections.Concurrent;
using System.IO;
using System.Collections.Generic;
using Avalonia;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;

namespace BMachine.UI.Services;

/// <summary>
/// Lightweight JPG thumbnail provider for the Master browser.
/// Thumbnails are decoded downscaled on a background thread and cached to disk
/// so they are not decoded again on subsequent loads.
/// </summary>
public static class ThumbnailCacheService
{
    private const int DefaultMaxEdge = 96;

    private const long MaxCacheBytes = 16 * 1024 * 1024;
    private const int MaxFailedKeys = 2000;
    private static readonly object CacheLock = new();
    private static readonly Dictionary<string, (Bitmap Image, LinkedListNode<string> Node, long Bytes)> Cache = new();
    private static readonly LinkedList<string> Recency = new();
    private static long _cacheBytes;
    private static readonly ConcurrentDictionary<string, byte> _failedKeys = new();
    private static readonly System.Threading.SemaphoreSlim _decodeGate = new(4, 4);

    private static readonly string _cacheDir = BuildCacheDir();

    private static string BuildCacheDir()
    {
        try
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(baseDir))
                baseDir = Path.GetTempPath();
            var dir = Path.Combine(baseDir, "BMachine", "ThumbCache");
            Directory.CreateDirectory(dir);
            return dir;
        }
        catch
        {
            return Path.GetTempPath();
        }
    }

    private static readonly string[] _jpgExtensions = { ".jpg", ".jpeg" };

    /// <summary>
    /// Finds a JPG/JPEG sitting next to the given file with the same base name.
    /// Returns null when there is no matching preview.
    /// </summary>
    public static string? ResolvePairJpg(string filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return null;

        try
        {
            var dir = Path.GetDirectoryName(filePath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            var baseName = Path.GetFileNameWithoutExtension(filePath);
            if (string.IsNullOrEmpty(baseName)) return null;

            foreach (var ext in _jpgExtensions)
            {
                var candidate = Path.Combine(dir, baseName + ext);
                if (File.Exists(candidate)) return candidate;
            }

            // Case-insensitive fallback: scan the directory for a name match.
            var baseLower = baseName.ToLowerInvariant();
            foreach (var f in Directory.EnumerateFiles(dir))
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                if (Array.IndexOf(_jpgExtensions, ext) < 0) continue;
                if (Path.GetFileNameWithoutExtension(f).ToLowerInvariant() == baseLower)
                    return f;
            }
        }
        catch
        {
            // Ignore access errors and treat as "no preview".
        }

        return null;
    }

    /// <summary>
    /// Returns a small thumbnail bitmap for the given JPG path, or null on failure.
    /// Safe to call from any thread; decoding happens on a background thread.
    /// </summary>
    public static async Task<Bitmap?> GetThumbnailAsync(string jpgPath, int maxEdge = DefaultMaxEdge)
    {
        if (string.IsNullOrEmpty(jpgPath) || !File.Exists(jpgPath)) return null;

        if (maxEdge <= 0) return null;
        string key = BuildKey(jpgPath) + "|" + maxEdge;
        if (_failedKeys.ContainsKey(key)) return null;

        var cached = Lookup(key);
        if (cached != null)
            return cached;

        // Limit how many JPGs are decoded at once so a folder with many files
        // does not saturate the thread pool or stall the UI.
        await _decodeGate.WaitAsync();
        try
        {
            return Lookup(key) ?? await Task.Run(() => LoadOrCreate(jpgPath, key, maxEdge));
        }
        finally
        {
            _decodeGate.Release();
        }
    }

    private static string BuildKey(string jpgPath)
    {
        long ticks = 0;
        try { ticks = File.GetLastWriteTimeUtc(jpgPath).Ticks; }
        catch { }
        return $"{jpgPath}|{ticks}";
    }

    private static Bitmap? LoadOrCreate(string jpgPath, string key, int maxEdge)
    {
        try
        {
            var cacheFile = Path.Combine(_cacheDir, HashKey(key) + ".png");

            // Disk cache hit and still newer than the source -> load it.
            if (File.Exists(cacheFile))
            {
                try
                {
                    var srcTime = File.GetLastWriteTimeUtc(jpgPath);
                    var cacheTime = File.GetLastWriteTimeUtc(cacheFile);
                    if (cacheTime >= srcTime)
                    {
                        using var fs = File.OpenRead(cacheFile);
                        var bmp = new Bitmap(fs);
                        Store(key, bmp);
                        return bmp;
                    }
                }
                catch
                {
                    // Corrupt cache entry; fall through and rebuild.
                }
            }

            // Decode downscaled directly from the source (avoids full-size decode).
            Bitmap? thumb = null;
            try
            {
                using var stream = File.OpenRead(jpgPath);
                thumb = Bitmap.DecodeToWidth(stream, maxEdge, BitmapInterpolationMode.MediumQuality);
            }
            catch
            {
                // Fallback: decode full size then only keep a small copy.
                try
                {
                    using var stream = File.OpenRead(jpgPath);
                    thumb = Fit(new Bitmap(stream), maxEdge);
                }
                catch
                {
                    thumb = null;
                }
            }

            if (thumb == null)
            {
                MarkFailed(key);
                return null;
            }

            thumb = Fit(thumb, maxEdge);

            // Persist to the disk cache for the next run.
            try
            {
                using var outStream = File.Create(cacheFile);
                thumb.Save(outStream);
            }
            catch
            {
                // Disk cache is best-effort only.
            }

            Store(key, thumb);
            return thumb;
        }
        catch
        {
            MarkFailed(key);
            return null;
        }
    }

    private static Bitmap Fit(Bitmap image, int edge)
    {
        var size = image.PixelSize;
        var ratio = (double)edge / Math.Max(size.Width, size.Height);
        if (ratio >= 1) return image;
        using (image)
            return image.CreateScaledBitmap(new PixelSize(Math.Max(1, (int)(size.Width * ratio)),
                Math.Max(1, (int)(size.Height * ratio))), BitmapInterpolationMode.MediumQuality);
    }

    private static Bitmap? Lookup(string key)
    {
        lock (CacheLock)
        {
            if (!Cache.TryGetValue(key, out var entry)) return null;
            Recency.Remove(entry.Node);
            Recency.AddLast(entry.Node);
            return entry.Image;
        }
    }

    private static void Store(string key, Bitmap bitmap)
    {
        long bytes = 4L * bitmap.PixelSize.Width * bitmap.PixelSize.Height;
        lock (CacheLock)
        {
            if (Cache.ContainsKey(key) || bytes > MaxCacheBytes) return;
            while ((_cacheBytes + bytes > MaxCacheBytes || Cache.Count >= 400) && Recency.First is { } oldest)
            {
                _cacheBytes -= Cache[oldest.Value].Bytes;
                Cache.Remove(oldest.Value);
                Recency.RemoveFirst();
            }
            Cache.Add(key, (bitmap, Recency.AddLast(key), bytes));
            _cacheBytes += bytes;
        }
    }

    private static void MarkFailed(string key)
    {
        if (_failedKeys.Count >= MaxFailedKeys) _failedKeys.Clear();
        _failedKeys[key] = 1;
    }

    private static string HashKey(string key)
    {
        using var sha = SHA1.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
        var sb = new StringBuilder(bytes.Length * 2);
        foreach (var b in bytes) sb.Append(b.ToString("x2"));
        return sb.ToString();
    }
}
