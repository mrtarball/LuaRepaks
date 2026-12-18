using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using LuaToolsGui.Models;
using LuaToolsGui.Services.Downloads;
using MonoTorrent;

namespace LuaToolsGui.Services;

/// <summary>
/// FitGirl Repacks fetcher &amp; integration service.
/// Supports:
///   1. Direct FitGirl browsing/searching via WP REST API &amp; HTML scraping (via AppHttp + DoH).
///   2. Compatibility with https://github.com/blazturk/fitgirl-repacks-api (/magnet/&lt;url&gt; and /torrent/&lt;url&gt;).
///   3. Hybrid mode (queries external fitgirl-repacks-api first, seamlessly falls back to built-in native parser).
///   4. Launching magnets (default handler, custom torrent client executable, or copy-only) and downloading .torrent files through DownloadQueue.
/// </summary>
public class FitGirlService
{
    private readonly SettingsService _settings;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, (DateTime ExpiresAt, FitGirlPageResult Data)> _pageCache = new();
    private readonly ConcurrentDictionary<string, (DateTime ExpiresAt, FitGirlRepack Data)> _repackCache = new();

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private const string DefaultBrowserUa =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    /// <summary>Known FitGirl WordPress categories matching live fitgirl-repacks.site taxonomy.</summary>
    public static readonly IReadOnlyList<FitGirlCategoryOption> Categories =
    [
        new(5,    "Lossless Repacks",  "#10B981"),
        new(45,   "Pink Paw Award",    "#F43F5E"),
        new(43,   "Switch Emulated",   "#EF4444"),
        new(330,  "Switch 2 Emulated", "#F97316"),
        new(42,   "PS3 Emulated",      "#38BDF8"),
        new(319,  "Hypervisor Bypass", "#F59E0B"),
        new(46,   "Updates Digest",    "#A1A1AA"),
        new(null, "All Posts",         "#F4F4F5"),
    ];

    public FitGirlService(SettingsService settings)
    {
        _settings = settings;
        _http = AppHttp.Create(TimeSpan.FromSeconds(Math.Clamp(settings.HttpTimeoutSeconds, 10, 120)));
    }

    private string UserAgent =>
        string.IsNullOrWhiteSpace(_settings.CustomUserAgent) ? DefaultBrowserUa : _settings.CustomUserAgent!;

    private HttpRequestMessage CreateGet(string url)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        req.Headers.TryAddWithoutValidation("Accept", "application/json, text/html;q=0.9, */*;q=0.8");
        return req;
    }

    public void ClearCache()
    {
        _pageCache.Clear();
        _repackCache.Clear();
    }

    /// <summary>Browse or search FitGirl Repacks via the site's WordPress REST API.</summary>
    public async Task<FitGirlPageResult> GetRepacksAsync(
        string? search = null,
        int? categoryId = 5,
        int page = 1,
        int perPage = 20,
        bool bypassCache = false,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        perPage = Math.Clamp(perPage, 1, 50);

        string baseUrl = _settings.FitGirlSiteBaseUrl;
        string cacheKey = $"{baseUrl}|cat={categoryId}|q={search?.Trim().ToLowerInvariant()}|p={page}|n={perPage}";

        int cacheMin = _settings.FitGirlCacheMinutes;
        if (!bypassCache && cacheMin > 0 && _pageCache.TryGetValue(cacheKey, out var cached) && cached.ExpiresAt > DateTime.UtcNow)
            return cached.Data;

        try
        {
            var qs = new List<string>
            {
                $"per_page={perPage}",
                $"page={page}",
                "_fields=id,date,slug,link,title,content,categories",
            };
            if (categoryId.HasValue) qs.Add($"categories={categoryId.Value}");
            if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");

            string url = $"{baseUrl}/wp-json/wp/v2/posts?{string.Join('&', qs)}";
            using var req = CreateGet(url);
            using var res = await _http.SendAsync(req, ct);

            if (!res.IsSuccessStatusCode)
            {
                return new FitGirlPageResult([], 0, 0, page, $"FitGirl returned HTTP {(int)res.StatusCode}");
            }

            int total = res.Headers.TryGetValues("X-WP-Total", out var tv) && int.TryParse(tv.FirstOrDefault(), out int t) ? t : 0;
            int totalPages = res.Headers.TryGetValues("X-WP-TotalPages", out var pv) && int.TryParse(pv.FirstOrDefault(), out int tp) ? tp : 1;

            string json = await res.Content.ReadAsStringAsync(ct);
            var posts = JsonSerializer.Deserialize<List<WpPostDto>>(json, JsonOpts) ?? [];

            var items = new List<FitGirlRepack>();
            foreach (var post in posts)
            {
                string title = post.Title?.Rendered ?? "";
                // Skip housekeeping posts like "Upcoming Repacks" unless user explicitly browses All Posts
                if (categoryId.HasValue && title.Contains("Upcoming Repacks", StringComparison.OrdinalIgnoreCase))
                    continue;

                var repack = FitGirlHtmlParser.ParsePost(
                    post.Id,
                    title,
                    post.Link ?? "",
                    post.Slug ?? "",
                    DateTime.TryParse(post.Date, out var dt) ? dt : DateTime.MinValue,
                    post.Content?.Rendered ?? "",
                    post.Categories);

                if (_settings.FitGirlHideNsfw && IsAdultRepack(repack))
                    continue;

                items.Add(repack);
            }

            var result = new FitGirlPageResult(items, total > 0 ? total : items.Count, Math.Max(1, totalPages), page);
            if (cacheMin > 0)
                _pageCache[cacheKey] = (DateTime.UtcNow.AddMinutes(cacheMin), result);
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new FitGirlPageResult([], 0, 0, page, ex.Message);
        }
    }

    /// <summary>
    /// Fetch magnet and .torrent links for any FitGirl repack page URL.
    /// Honors SettingsService.FitGirlProviderMode:
    ///   - "ApiServer": calls blazturk/fitgirl-repacks-api (/magnet/&lt;path&gt; and /torrent/&lt;path&gt;).
    ///   - "Hybrid": tries blazturk/fitgirl-repacks-api first, falls back to direct native HTML scraping.
    ///   - "Native": scrapes the FitGirl page directly via AppHttp (DoH-enabled).
    /// </summary>
    public async Task<FitGirlApiLinksResult> FetchLinksByPageUrlAsync(string fitgirlPageUrl, CancellationToken ct = default)
    {
        string normalizedUrl = NormalizePageUrl(fitgirlPageUrl);
        string strippedPath = StripScheme(normalizedUrl);
        string mode = _settings.FitGirlProviderMode;

        if (mode is "ApiServer" or "Hybrid")
        {
            var apiResult = await TryFetchFromBlazturkApiAsync(strippedPath, ct);
            if (!string.IsNullOrWhiteSpace(apiResult.MagnetUrl) || !string.IsNullOrWhiteSpace(apiResult.TorrentUrl))
                return apiResult;

            if (mode == "ApiServer")
                return apiResult; // user explicitly locked to external API server
        }

        // Native built-in fetch (or Hybrid fallback)
        try
        {
            using var req = CreateGet(normalizedUrl);
            using var res = await _http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
                return new FitGirlApiLinksResult(null, null, false, $"FitGirl page returned HTTP {(int)res.StatusCode}");

            string html = await res.Content.ReadAsStringAsync(ct);
            var (magnet, torrent) = FitGirlHtmlParser.ExtractPrimaryLinks(html);
            if (magnet is null && torrent is null)
                return new FitGirlApiLinksResult(null, null, false, "No magnet or .torrent links found on that page.");

            return new FitGirlApiLinksResult(magnet, torrent, UsedExternalApi: false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new FitGirlApiLinksResult(null, null, false, ex.Message);
        }
    }

    /// <summary>Fetch complete repack metadata + mirrors directly from a FitGirl page URL.</summary>
    public async Task<(FitGirlRepack? Repack, string? Error)> FetchRepackByPageUrlAsync(string fitgirlPageUrl, CancellationToken ct = default)
    {
        string normalizedUrl = NormalizePageUrl(fitgirlPageUrl);
        int cacheMin = _settings.FitGirlCacheMinutes;
        if (cacheMin > 0 && _repackCache.TryGetValue(normalizedUrl, out var cached) && cached.ExpiresAt > DateTime.UtcNow)
            return (cached.Data, null);

        try
        {
            using var req = CreateGet(normalizedUrl);
            using var res = await _http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
                return (null, $"FitGirl returned HTTP {(int)res.StatusCode}");

            string html = await res.Content.ReadAsStringAsync(ct);
            var repack = FitGirlHtmlParser.ParseFullPageHtml(normalizedUrl, html);

            // If user configured Hybrid or ApiServer, also enrich via blazturk/fitgirl-repacks-api when links missing
            if (_settings.FitGirlProviderMode is "ApiServer" or "Hybrid" && (!repack.HasMagnet || !repack.HasTorrent))
            {
                var apiLinks = await TryFetchFromBlazturkApiAsync(StripScheme(normalizedUrl), ct);
                if (!repack.HasMagnet && !string.IsNullOrWhiteSpace(apiLinks.MagnetUrl))
                    repack.Magnets.Add(new RepackLink("FitGirl API Magnet", apiLinks.MagnetUrl!, RepackLinkKind.Magnet, "API"));
                if (!repack.HasTorrent && !string.IsNullOrWhiteSpace(apiLinks.TorrentUrl))
                    repack.TorrentLinks.Add(new RepackLink("FitGirl API (.torrent)", apiLinks.TorrentUrl!, RepackLinkKind.Torrent, "API"));
            }

            if (cacheMin > 0)
                _repackCache[normalizedUrl] = (DateTime.UtcNow.AddMinutes(cacheMin), repack);

            return (repack, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    /// <summary>
    /// Calls the https://github.com/blazturk/fitgirl-repacks-api Flask endpoints:
    ///   GET {baseUrl}/magnet/{strippedUrl}  -> { "magnet": "magnet:?..." }
    ///   GET {baseUrl}/torrent/{strippedUrl} -> { "torrent": "https://..." }
    /// </summary>
    private async Task<FitGirlApiLinksResult> TryFetchFromBlazturkApiAsync(string strippedPath, CancellationToken ct)
    {
        string apiBase = _settings.FitGirlApiBaseUrl;
        string? magnet = null;
        string? torrent = null;
        string? error = null;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));

        try
        {
            using var mRes = await _http.GetAsync($"{apiBase}/magnet/{strippedPath}", cts.Token);
            if (mRes.IsSuccessStatusCode)
            {
                var mJson = await mRes.Content.ReadAsStringAsync(cts.Token);
                using var doc = JsonDocument.Parse(mJson);
                if (doc.RootElement.TryGetProperty("magnet", out var prop) && prop.ValueKind == JsonValueKind.String)
                    magnet = prop.GetString();
            }
        }
        catch (Exception ex)
        {
            error = $"API magnet error: {ex.Message}";
        }

        try
        {
            using var tRes = await _http.GetAsync($"{apiBase}/torrent/{strippedPath}", cts.Token);
            if (tRes.IsSuccessStatusCode)
            {
                var tJson = await tRes.Content.ReadAsStringAsync(cts.Token);
                using var doc = JsonDocument.Parse(tJson);
                if (doc.RootElement.TryGetProperty("torrent", out var prop) && prop.ValueKind == JsonValueKind.String)
                    torrent = prop.GetString();
            }
        }
        catch (Exception ex)
        {
            error ??= $"API torrent error: {ex.Message}";
        }

        return new FitGirlApiLinksResult(magnet, torrent, UsedExternalApi: true, error);
    }

    /// <summary>Probe connectivity to a running blazturk/fitgirl-repacks-api server.</summary>
    public async Task<(bool Reachable, string Message)> TestApiServerAsync(string? apiBaseUrl = null, CancellationToken ct = default)
    {
        string target = string.IsNullOrWhiteSpace(apiBaseUrl) ? _settings.FitGirlApiBaseUrl : apiBaseUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(target, UriKind.Absolute, out _))
            return (false, "Invalid URL format (expected e.g. http://localhost:5000).");

        var sw = Stopwatch.StartNew();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(6));
            // Probe /magnet/health-check; Flask returns 404/500/200 as long as server is alive
            using var res = await _http.GetAsync($"{target}/", cts.Token);
            sw.Stop();
            return (true, $"API server reachable at {target} (HTTP {(int)res.StatusCode}, {sw.ElapsedMilliseconds}ms)");
        }
        catch (Exception ex)
        {
            return (false, $"Unreachable ({target}): {ex.Message}");
        }
    }

    /// <summary>Pick the best magnet link respecting SettingsService.FitGirlPreferredTracker.</summary>
    public string? PickPreferredMagnet(FitGirlRepack repack)
    {
        if (repack.Magnets.Count == 0) return null;
        string pref = _settings.FitGirlPreferredTracker;
        if (pref != "Any")
        {
            var match = repack.Magnets.FirstOrDefault(m =>
                m.Host.Contains(pref, StringComparison.OrdinalIgnoreCase) ||
                m.Label.Contains(pref, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match.Url;
        }
        return repack.Magnets[0].Url;
    }

    /// <summary>Pick the best direct filehost link respecting SettingsService.FitGirlPreferredHoster.</summary>
    public RepackLink? PickPreferredDirectMirror(FitGirlRepack repack)
    {
        if (repack.DirectMirrors.Count == 0) return null;
        string pref = _settings.FitGirlPreferredHoster;
        if (pref != "Any")
        {
            var match = repack.DirectMirrors.FirstOrDefault(m =>
                m.Host.Contains(pref, StringComparison.OrdinalIgnoreCase) ||
                m.Label.Contains(pref, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
        }
        return repack.DirectMirrors[0];
    }

    /// <summary>
    /// Handle opening a magnet link according to user Settings:
    ///   - SystemDefault: ShellExecute magnet:?... (opens default handler)
    ///   - CustomExecutable: launches user's chosen client exe with CustomTorrentClientArgs
    ///   - CopyOnly: copies magnet to clipboard without launching
    /// </summary>
    public (bool Ok, string Message) LaunchMagnet(string magnetUrl)
    {
        if (string.IsNullOrWhiteSpace(magnetUrl))
            return (false, "No magnet link available.");

        if (_settings.AutoCopyMagnetOnOpen || _settings.TorrentClientMode == "CopyOnly")
            SteamService.CopyToClipboard(magnetUrl);

        if (_settings.TorrentClientMode == "CopyOnly")
            return (true, "Magnet URI copied to clipboard.");

        try
        {
            if (_settings.TorrentClientMode == "CustomExecutable" &&
                !string.IsNullOrWhiteSpace(_settings.CustomTorrentClientPath) &&
                File.Exists(_settings.CustomTorrentClientPath))
            {
                string args = _settings.CustomTorrentClientArgs.Replace("{uri}", magnetUrl);
                Process.Start(new ProcessStartInfo(_settings.CustomTorrentClientPath, args)
                {
                    UseShellExecute = false,
                });
                return (true, $"Sent magnet to {Path.GetFileName(_settings.CustomTorrentClientPath)}.");
            }

            Process.Start(new ProcessStartInfo(magnetUrl) { UseShellExecute = true });
            return (true, "Opened magnet in your default torrent client.");
        }
        catch (Exception ex)
        {
            SteamService.CopyToClipboard(magnetUrl);
            return (false, $"Could not launch torrent client ({ex.Message}). Magnet copied to clipboard instead.");
        }
    }

    /// <summary>
    /// Fetch a .torrent file directly into memory for the built-in BitTorrent client.
    /// Returns IsHtmlPastePage=true if the URL resolves to a web paste page like paste.fitgirl-repacks.site.
    /// </summary>
    public async Task<(byte[]? Bytes, string? FileName, bool IsHtmlPastePage, string? Error)> DownloadTorrentBytesAsync(
        string torrentUrl,
        CancellationToken ct = default)
    {
        try
        {
            using var req = CreateGet(torrentUrl);
            using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
            if (!res.IsSuccessStatusCode)
                return (null, null, false, $"Server returned HTTP {(int)res.StatusCode}");

            string? contentType = res.Content.Headers.ContentType?.MediaType;
            if (contentType is not null && contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase))
                return (null, null, true, null);

            byte[] bytes = await res.Content.ReadAsByteArrayAsync(ct);
            if (!Torrent.TryLoad(bytes.AsSpan(), out _))
                return (null, null, false, "Downloaded response is not a valid .torrent file.");

            string? name = res.Content.Headers.ContentDisposition?.FileName?.Trim('"');
            return (bytes, name, false, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return (null, null, false, ex.Message);
        }
    }

    /// <summary>
    /// Build a DownloadQueue job to download a FitGirl .torrent file directly into EffectiveTorrentsDirectory.
    /// If the URL is a web paste page (like paste.fitgirl-repacks.site), opens it in the browser instead.
    /// </summary>
    public DownloadJob CreateTorrentDownloadJob(FitGirlRepack repack, string torrentUrl, Action<DownloadItem, JobResult?>? onFinished = null)
    {
        string outDir = _settings.EffectiveTorrentsDirectory;
        string safeSlug = string.IsNullOrWhiteSpace(repack.Slug)
            ? "fitgirl-repack"
            : string.Concat(repack.Slug.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_'));
        string fallbackFile = $"{safeSlug}.torrent";

        return new DownloadJob(
            DownloadKind.Repack,
            $"repack:torrent:{torrentUrl.GetHashCode():X8}",
            0,
            repack.CleanTitle.Length > 0 ? repack.CleanTitle : repack.Title,
            $"{repack.SourceName} · .torrent",
            repack.CoverUrl,
            async (_, progress, ct) =>
            {
                using var req = CreateGet(torrentUrl);
                using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                res.EnsureSuccessStatusCode();

                string? contentType = res.Content.Headers.ContentType?.MediaType;
                if (contentType is not null && contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase))
                {
                    // FitGirl .torrent links often point to paste.fitgirl-repacks.site (client-side encrypted paste)
                    // or a hoster webpage; open it in the browser cleanly rather than saving an HTML page as .torrent.
                    Process.Start(new ProcessStartInfo(torrentUrl) { UseShellExecute = true });
                    throw new DownloadAbortedException("Opened .torrent paste page in your browser.", isCancellation: true);
                }

                return await HttpFileDownloader.SaveResponseAsync(res, fallbackFile, progress, ct, destinationFolder: outDir);
            },
            (file, _, _) => Task.FromResult(new JobResult(true, $"Saved {file.FileName} to {outDir}", file.FilePath)),
            ConfirmAsync: null,
            OnFinished: onFinished,
            OutputPath: outDir);
    }

    public static bool IsFitGirlUrl(string? text) =>
        !string.IsNullOrWhiteSpace(text) &&
        text.Contains("fitgirl-repacks.", StringComparison.OrdinalIgnoreCase);

    public static string NormalizePageUrl(string raw)
    {
        string s = raw.Trim();
        if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            s = "https://" + s.TrimStart('/');
        return s;
    }

    public static string StripScheme(string url)
    {
        if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return url["https://".Length..];
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return url["http://".Length..];
        return url;
    }

    private static bool IsAdultRepack(FitGirlRepack repack) =>
        repack.Genres.Any(g =>
            g.Contains("Adult", StringComparison.OrdinalIgnoreCase) ||
            g.Contains("Hentai", StringComparison.OrdinalIgnoreCase) ||
            g.Contains("NSFW", StringComparison.OrdinalIgnoreCase) ||
            g.Contains("Erotic", StringComparison.OrdinalIgnoreCase));

    // WordPress REST API DTOs
    private sealed class WpPostDto
    {
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("date")] public string? Date { get; set; }
        [JsonPropertyName("slug")] public string? Slug { get; set; }
        [JsonPropertyName("link")] public string? Link { get; set; }
        [JsonPropertyName("title")] public WpRenderedDto? Title { get; set; }
        [JsonPropertyName("content")] public WpRenderedDto? Content { get; set; }
        [JsonPropertyName("categories")] public List<int>? Categories { get; set; }
    }

    private sealed class WpRenderedDto
    {
        [JsonPropertyName("rendered")] public string? Rendered { get; set; }
    }
}
