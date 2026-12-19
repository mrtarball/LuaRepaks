using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace LuaToolsGui.Services;

/// <summary>
/// Caches Steam cover images on disk so each is downloaded once, then loaded locally/offline.
/// Dedups concurrent downloads and remembers appids with no cover (so they stop retrying).
/// </summary>
public class CoverCache
{
    private readonly string _coversDir;
    private readonly string _postersDir;
    private readonly string _heroesDir;
    private readonly string _logosDir;
    private static string CustomCoversDir => AppPaths.CustomCoversDir;

    public CoverCache() : this(null) { }

    internal CoverCache(string? customDataDir)
    {
        if (string.IsNullOrWhiteSpace(customDataDir))
        {
            _coversDir = AppPaths.CoversDir;
            _postersDir = AppPaths.PostersDir;
            _heroesDir = Path.Combine(AppPaths.DataDir, "heroes");
            _logosDir = Path.Combine(AppPaths.DataDir, "logos");
        }
        else
        {
            _coversDir = Path.Combine(customDataDir, "covers");
            _postersDir = Path.Combine(customDataDir, "posters");
            _heroesDir = Path.Combine(customDataDir, "heroes");
            _logosDir = Path.Combine(customDataDir, "logos");
        }
    }

    // Reject only truncated/empty bodies. We don't gate on a size threshold: some legit covers are
    // tiny (e.g. Undertale 391540's header.jpg is ~5 KB. Mostly black, highly compressible), and a
    // size gate wrongly rejected them. Validity is decided by JPEG magic bytes instead (see IsJpeg).
    private const int MinValidBytes = 512;

    // Steam's grey "Header Capsule" placeholder. The predictable CDN URL
    // (cdn.../steam/apps/<id>/header.jpg) serves this static image for apps that have no CDN header yet
    // (typically newer releases, e.g. Silent Hill f 2947440). It's a *valid* JPEG, so the magic-byte
    // check passes and it would otherwise be cached as the cover. We fingerprint it exactly (byte length
    // + SHA-256) and reject it so the caller falls back to the appdetails header_image (the real art).
    private const int PlaceholderLength = 9816;
    private const string PlaceholderSha256 =
        "732ec27f2af650fe079f1c83b0bb0c712a322dc175f383504176724675ad2700";

    /// <summary>True if these bytes are Steam's "Header Capsule" placeholder (not a real cover).</summary>
    private static bool IsHeaderCapsulePlaceholder(byte[] b)
    {
        if (b.Length != PlaceholderLength) return false;
        var hash = Convert.ToHexString(SHA256.HashData(b));
        return hash.Equals(PlaceholderSha256, StringComparison.OrdinalIgnoreCase);
    }

    private readonly HttpClient _http = AppHttp.Create(TimeSpan.FromSeconds(20));
    private readonly SemaphoreSlim _ioGate = new(1, 1);
    private readonly ConcurrentDictionary<long, Task<string?>> _inFlight = new();
    private readonly ConcurrentDictionary<long, Task<string?>> _posterInFlight = new();
    private readonly ConcurrentDictionary<long, Task<string?>> _heroInFlight = new();
    private readonly ConcurrentDictionary<long, Task<string?>> _logoInFlight = new();
    private readonly ConcurrentDictionary<long, byte> _noCover = new(); // appids with no usable cover (this session)
    private readonly ConcurrentDictionary<long, byte> _noPoster = new(); // appids with no vertical 600x900 poster
    private readonly ConcurrentDictionary<long, byte> _noHero = new();
    private readonly ConcurrentDictionary<long, byte> _noLogo = new();

    private string PathFor(long appid) => Path.Combine(_coversDir, $"{appid}.jpg");
    private string PosterPathFor(long appid) => Path.Combine(_postersDir, $"{appid}.jpg");
    private string HeroPathFor(long appid) => Path.Combine(_heroesDir, $"{appid}.jpg");
    private string LogoPathFor(long appid) => Path.Combine(_logosDir, $"{appid}.png");

    private static string SanitizeKey(string key) =>
        string.Concat(key.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));

    /// <summary>Return the user's custom cover file path for a game key (e.g. "steam:1091500" or entry ID), if any.</summary>
    public static string? GetCustomCoverPath(string gameKey)
    {
        if (string.IsNullOrWhiteSpace(gameKey)) return null;
        string dir = CustomCoversDir;
        if (!Directory.Exists(dir)) return null;
        string prefix = SanitizeKey(gameKey);
        foreach (string ext in new[] { ".jpg", ".jpeg", ".png", ".webp", ".bmp" })
        {
            string path = Path.Combine(dir, prefix + ext);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    /// <summary>Copy a user-selected image into AppPaths.CustomCoversDir and return its stored path.</summary>
    public static string? SaveCustomCover(string gameKey, string sourceImagePath)
    {
        if (string.IsNullOrWhiteSpace(gameKey) || !File.Exists(sourceImagePath)) return null;
        try
        {
            ClearCustomCover(gameKey);
            Directory.CreateDirectory(CustomCoversDir);
            string ext = Path.GetExtension(sourceImagePath).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp")) ext = ".jpg";
            string dest = Path.Combine(CustomCoversDir, SanitizeKey(gameKey) + ext);
            File.Copy(sourceImagePath, dest, overwrite: true);
            return dest;
        }
        catch { return null; }
    }

    /// <summary>Remove any custom cover art stored for this game key.</summary>
    public static void ClearCustomCover(string gameKey)
    {
        if (string.IsNullOrWhiteSpace(gameKey) || !Directory.Exists(CustomCoversDir)) return;
        string prefix = SanitizeKey(gameKey);
        foreach (string ext in new[] { ".jpg", ".jpeg", ".png", ".webp", ".bmp" })
        {
            string path = Path.Combine(CustomCoversDir, prefix + ext);
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }

    /// <summary>Look up Steam's local 600x900 vertical library poster in &lt;SteamPath&gt;\appcache\librarycache.</summary>
    public static string? TryFindSteamPoster(string? steamPath, long appid)
    {
        if (string.IsNullOrWhiteSpace(steamPath)) return null;
        string root = Path.Combine(steamPath, "appcache", "librarycache");
        if (!Directory.Exists(root)) return null;

        try
        {
            string appDir = Path.Combine(root, appid.ToString());
            if (Directory.Exists(appDir))
            {
                string? p = Directory.EnumerateFiles(appDir, "*.jpg")
                    .Concat(Directory.EnumerateFiles(appDir, "*.png"))
                    .FirstOrDefault(f => Path.GetFileName(f).Contains("library_600x900", StringComparison.OrdinalIgnoreCase)
                                      || Path.GetFileName(f).Contains("library_capsule", StringComparison.OrdinalIgnoreCase));
                if (p is not null) return p;
            }

            foreach (string name in new[] { $"{appid}_library_600x900.jpg", $"{appid}_library_600x900_2x.jpg" })
            {
                string full = Path.Combine(root, name);
                if (File.Exists(full)) return full;
            }
        }
        catch { /* best effort */ }

        return null;
    }

    /// <summary>
    /// Resolve a crisp 600x900 vertical Steam poster for Poster Grid / Game Detail / Big Picture.
    /// Order: Custom Cover -> Steam local library_600x900 -> cached PostersDir -> Steam CDN 600x900.
    /// Returns null if no vertical poster exists (caller falls back to landscape header).
    /// </summary>
    public Task<string?> EnsurePosterAsync(long appid, string? steamPath, CancellationToken ct = default)
    {
        string? custom = GetCustomCoverPath($"steam:{appid}");
        if (custom is not null) return Task.FromResult<string?>(custom);

        string? steamLocal = TryFindSteamPoster(steamPath, appid);
        if (steamLocal is not null) return Task.FromResult<string?>(steamLocal);

        string cached = PosterPathFor(appid);
        if (File.Exists(cached)) return Task.FromResult<string?>(cached);
        if (_noPoster.ContainsKey(appid)) return Task.FromResult<string?>(null);

        return _posterInFlight.GetOrAdd(appid, _ => DownloadPosterAsync(appid, cached, ct));
    }

    private async Task<string?> DownloadPosterAsync(long appid, string path, CancellationToken ct)
    {
        string[] urls =
        [
            $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appid}/library_600x900_2x.jpg",
            $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appid}/library_600x900.jpg",
            $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appid}/library_600x900.jpg",
            $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{appid}/library_600x900.jpg",
        ];

        try
        {
            foreach (string url in urls)
            {
                try
                {
                    byte[] bytes = await _http.GetByteArrayAsync(url, ct);
                    if (bytes.Length < MinValidBytes || !IsSupportedImage(bytes)) continue;
                    if (IsHeaderCapsulePlaceholder(bytes)) continue;

                    await _ioGate.WaitAsync(ct);
                    try
                    {
                        Directory.CreateDirectory(_postersDir);
                        await File.WriteAllBytesAsync(path, bytes, ct);
                    }
                    finally { _ioGate.Release(); }
                    return path;
                }
                catch (OperationCanceledException) { throw; }
                catch { /* try next CDN candidate */ }
            }

            _noPoster[appid] = 0;
            return null;
        }
        finally
        {
            _posterInFlight.TryRemove(appid, out _);
        }
    }

    /// <summary>Look up Steam's local widescreen hero banner (library_hero.jpg) or transparent game logo (logo.png).</summary>
    public static string? TryFindSteamLibraryAsset(string? steamPath, long appid, string token, bool excludeBlur = true)
    {
        if (string.IsNullOrWhiteSpace(steamPath)) return null;
        string root = Path.Combine(steamPath, "appcache", "librarycache");
        if (!Directory.Exists(root)) return null;

        try
        {
            string appDir = Path.Combine(root, appid.ToString());
            if (Directory.Exists(appDir))
            {
                string? found = Directory.EnumerateFiles(appDir, "*.*")
                    .Where(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    .FirstOrDefault(f =>
                    {
                        string name = Path.GetFileName(f);
                        if (excludeBlur && name.Contains("blur", StringComparison.OrdinalIgnoreCase)) return false;
                        return name.Contains(token, StringComparison.OrdinalIgnoreCase);
                    });
                if (found is not null) return found;
            }

            foreach (string ext in new[] { ".jpg", ".png" })
            {
                string flat = Path.Combine(root, $"{appid}_{token}{ext}");
                if (File.Exists(flat)) return flat;
            }
        }
        catch { }

        return null;
    }

    /// <summary>Resolve high-res Steam widescreen hero artwork (library_hero.jpg) for Big Picture &amp; Game Detail.</summary>
    public Task<string?> EnsureHeroAsync(long appid, string? steamPath, CancellationToken ct = default)
    {
        string? steamLocal = TryFindSteamLibraryAsset(steamPath, appid, "library_hero");
        if (steamLocal is not null) return Task.FromResult<string?>(steamLocal);

        string cached = HeroPathFor(appid);
        if (File.Exists(cached)) return Task.FromResult<string?>(cached);
        if (_noHero.ContainsKey(appid)) return Task.FromResult<string?>(null);

        return _heroInFlight.GetOrAdd(appid, _ => DownloadAssetAsync(
            appid, cached, _heroesDir, _noHero, _heroInFlight,
            [
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appid}/library_hero.jpg",
                $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appid}/library_hero.jpg",
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appid}/page_bg_generated_v6b.jpg",
            ], ct));
    }

    /// <summary>Resolve transparent Steam game title logo (logo.png) for Steam Deck Big Picture spotlight.</summary>
    public Task<string?> EnsureLogoAsync(long appid, string? steamPath, CancellationToken ct = default)
    {
        string? steamLocal = TryFindSteamLibraryAsset(steamPath, appid, "logo");
        if (steamLocal is not null) return Task.FromResult<string?>(steamLocal);

        string cached = LogoPathFor(appid);
        if (File.Exists(cached)) return Task.FromResult<string?>(cached);
        if (_noLogo.ContainsKey(appid)) return Task.FromResult<string?>(null);

        return _logoInFlight.GetOrAdd(appid, _ => DownloadAssetAsync(
            appid, cached, _logosDir, _noLogo, _logoInFlight,
            [
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appid}/logo.png",
                $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appid}/logo.png",
            ], ct));
    }

    private async Task<string?> DownloadAssetAsync(
        long appid,
        string destPath,
        string dir,
        ConcurrentDictionary<long, byte> missMap,
        ConcurrentDictionary<long, Task<string?>> inFlight,
        string[] urls,
        CancellationToken ct)
    {
        try
        {
            foreach (string url in urls)
            {
                try
                {
                    byte[] bytes = await _http.GetByteArrayAsync(url, ct);
                    if (bytes.Length < MinValidBytes || !IsSupportedImage(bytes)) continue;
                    if (IsHeaderCapsulePlaceholder(bytes)) continue;

                    await _ioGate.WaitAsync(ct);
                    try
                    {
                        Directory.CreateDirectory(dir);
                        await File.WriteAllBytesAsync(destPath, bytes, ct);
                    }
                    finally { _ioGate.Release(); }
                    return destPath;
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }

            missMap[appid] = 0;
            return null;
        }
        finally
        {
            inFlight.TryRemove(appid, out _);
        }
    }

    /// <summary>True if the bytes start with a JPEG (FF D8 FF) or PNG (89 50 4E 47) header.</summary>
    private static bool IsSupportedImage(byte[] b) =>
        (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) ||
        (b.Length >= 4 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47);

    /// <summary>
    /// Look up Steam's own local icon or header in &lt;SteamPath&gt;\appcache\librarycache for an appid.
    /// When <paramref name="preferSquareIcon"/> is true (for compact sidebar rows), prefers Steam's
    /// square icon hash file before falling back to header/capsule art.
    /// </summary>
    public static string? TryFindSteamLibraryCacheArt(string? steamPath, long appid, bool preferSquareIcon = false)
    {
        if (string.IsNullOrWhiteSpace(steamPath)) return null;
        string root = Path.Combine(steamPath, "appcache", "librarycache");
        if (!Directory.Exists(root)) return null;

        try
        {
            string appDir = Path.Combine(root, appid.ToString());
            if (Directory.Exists(appDir))
            {
                var files = Directory.EnumerateFiles(appDir, "*.jpg")
                    .Concat(Directory.EnumerateFiles(appDir, "*.png"))
                    .ToList();

                if (preferSquareIcon)
                {
                    // Steam stores the square game icon as a 40-char SHA1 hex filename (<hash>.jpg)
                    var icon = files.FirstOrDefault(f =>
                    {
                        string n = Path.GetFileNameWithoutExtension(f);
                        return n.Length == 40 && n.All(Uri.IsHexDigit);
                    }) ?? files.FirstOrDefault(f => Path.GetFileName(f).Contains("icon", StringComparison.OrdinalIgnoreCase));
                    if (icon is not null) return icon;
                }

                string? header = files.FirstOrDefault(f => Path.GetFileName(f).Equals("header.jpg", StringComparison.OrdinalIgnoreCase))
                              ?? files.FirstOrDefault(f => Path.GetFileName(f).Equals("library_header.jpg", StringComparison.OrdinalIgnoreCase))
                              ?? files.FirstOrDefault(f => Path.GetFileName(f).Contains("library_600x900", StringComparison.OrdinalIgnoreCase))
                              ?? files.FirstOrDefault(f =>
                              {
                                  string name = Path.GetFileName(f);
                                  string stem = Path.GetFileNameWithoutExtension(f);
                                  // Never return Steam's tiny 32x32 SHA1 square icon when caller wants a full-size poster/header!
                                  bool isTinyHashIcon = stem.Length == 40 && stem.All(Uri.IsHexDigit);
                                  return !isTinyHashIcon
                                      && !name.Contains("icon", StringComparison.OrdinalIgnoreCase)
                                      && !name.Contains("blur", StringComparison.OrdinalIgnoreCase)
                                      && !name.Contains("logo", StringComparison.OrdinalIgnoreCase);
                              });
                if (header is not null) return header;
            }

            // Legacy flat naming in appcache\librarycache\<appid>_*.jpg
            string[] flatCandidates = preferSquareIcon
                ? [$"{appid}_icon.jpg", $"{appid}_header.jpg", $"{appid}_library_600x900.jpg"]
                : [$"{appid}_header.jpg", $"{appid}_library_600x900.jpg"];
            foreach (string name in flatCandidates)
            {
                string full = Path.Combine(root, name);
                if (File.Exists(full)) return full;
            }
        }
        catch { /* best effort */ }

        return null;
    }

    /// <summary>Local cover path if already cached, else null. A cover cached as the grey "Header
    /// Capsule" placeholder by an older build is purged here so it re-resolves to the real art (cheap:
    /// only files whose length exactly matches the placeholder get hashed).</summary>
    public string? GetLocalPath(long appid)
    {
        string p = PathFor(appid);
        if (!File.Exists(p)) return null;

        try
        {
            if (new FileInfo(p).Length == PlaceholderLength &&
                IsHeaderCapsulePlaceholder(File.ReadAllBytes(p)))
            {
                File.Delete(p);
                return null; // stale placeholder removed → caller re-resolves via header_image
            }
        }
        catch { /* if we can't check/delete, just use what's there */ }

        return p;
    }

    /// <summary>True if we already determined this appid has no usable cover (don't keep retrying).</summary>
    public bool IsKnownMissing(long appid) => _noCover.ContainsKey(appid);

    /// <summary>Remember that an appid has no cover from any source, so we stop attempting it.</summary>
    public void MarkMissing(long appid) => _noCover[appid] = 0;

    /// <summary>
    /// Return the cached cover path, downloading from <paramref name="remoteUrl"/> first if needed.
    /// Rejects too-small responses (placeholder / error pages). Concurrent calls share one download.
    /// </summary>
    public Task<string?> EnsureAsync(long appid, string remoteUrl, CancellationToken ct = default)
    {
        string path = PathFor(appid);
        if (File.Exists(path)) return Task.FromResult<string?>(path);
        if (string.IsNullOrWhiteSpace(remoteUrl)) return Task.FromResult<string?>(null);

        // One download per appid even if asked concurrently (prefetch + page view).
        return _inFlight.GetOrAdd(appid, _ => DownloadAsync(appid, path, remoteUrl, ct));
    }

    private async Task<string?> DownloadAsync(long appid, string path, string remoteUrl, CancellationToken ct)
    {
        try
        {
            byte[] bytes = await _http.GetByteArrayAsync(remoteUrl, ct);
            // A 404 throws (caught below); a real cover is a JPEG. Reject error/HTML bodies that
            // slip through with a 200 by checking the magic bytes, not the size.
            if (bytes.Length < MinValidBytes || !IsSupportedImage(bytes)) return null;
            // The predictable CDN URL can serve Steam's grey placeholder (a valid JPEG). Reject it so
            // the caller falls back to the real appdetails header_image.
            if (IsHeaderCapsulePlaceholder(bytes)) return null;

            await _ioGate.WaitAsync(ct);
            try
            {
                Directory.CreateDirectory(_coversDir);
                await File.WriteAllBytesAsync(path, bytes, ct);
            }
            finally
            {
                _ioGate.Release();
            }
            return path;
        }
        catch
        {
            return null; // 404 / offline / write error: caller decides on fallback
        }
        finally
        {
            _inFlight.TryRemove(appid, out _);
        }
    }
}
