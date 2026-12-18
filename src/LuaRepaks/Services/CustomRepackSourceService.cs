using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using LuaToolsGui.Models;

namespace LuaToolsGui.Services;

/// <summary>
/// Supports Hydra-compatible JSON download source feeds so users can add external repack
/// index JSON URLs alongside FitGirl Repacks and Steam manifests.
/// </summary>
public class CustomRepackSourceService
{
    private readonly SettingsService _settings;
    private readonly HttpClient _http = AppHttp.Create(TimeSpan.FromSeconds(25));
    private readonly ConcurrentDictionary<string, List<FitGirlRepack>> _cache = new();

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public CustomRepackSourceService(SettingsService settings) => _settings = settings;

    public void ClearCache() => _cache.Clear();

    /// <summary>Fetch and validate a Hydra-compatible JSON source URL.</summary>
    public async Task<(bool Ok, string Name, int Count, string? Error)> SyncSourceAsync(CustomRepackSource source, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, source.Url);
            req.Headers.TryAddWithoutValidation("User-Agent", "LuaRepaks/2.0");
            using var res = await _http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
                return (false, source.Name, 0, $"HTTP {(int)res.StatusCode}");

            string json = await res.Content.ReadAsStringAsync(ct);
            var parsed = ParseHydraSourceJson(json, source.Name, source.Url);
            if (parsed is null)
                return (false, source.Name, 0, "Invalid JSON source schema (expected { name, downloads: [...] }).");

            string effectiveName = string.IsNullOrWhiteSpace(source.Name) ? parsed.Value.SourceName : source.Name;
            _cache[source.Id] = parsed.Value.Items;
            source.Name = effectiveName;
            source.ItemCount = parsed.Value.Items.Count;
            source.LastSynced = DateTime.Now.ToString("g");
            source.LastError = null;
            return (true, effectiveName, parsed.Value.Items.Count, null);
        }
        catch (Exception ex)
        {
            source.LastError = ex.Message;
            return (false, source.Name, 0, ex.Message);
        }
    }

    public static (string SourceName, List<FitGirlRepack> Items)? ParseHydraSourceJson(string json, string fallbackName, string sourceUrl)
    {
        try
        {
            var feed = JsonSerializer.Deserialize<HydraSourceFeed>(json, JsonOpts);
            if (feed?.Downloads is null) return null;

            string name = !string.IsNullOrWhiteSpace(feed.Name) ? feed.Name! :
                          !string.IsNullOrWhiteSpace(fallbackName) ? fallbackName : "Custom Source";

            var items = new List<FitGirlRepack>(feed.Downloads.Count);
            foreach (var d in feed.Downloads)
            {
                if (string.IsNullOrWhiteSpace(d.Title) || d.Uris is null || d.Uris.Count == 0)
                    continue;

                var repack = new FitGirlRepack
                {
                    Title = d.Title.Trim(),
                    CleanTitle = FitGirlHtmlParser.StripTitleSuffixes(d.Title.Trim()),
                    RepackSize = d.FileSize,
                    RepackSizeGb = FitGirlHtmlParser.ParseSizeGb(d.FileSize),
                    PublishedAt = DateTime.TryParse(d.UploadDate, out var dt) ? dt : DateTime.MinValue,
                    PageUrl = sourceUrl,
                    SourceName = name,
                    IsCustomSource = true,
                };

                foreach (string uri in d.Uris)
                {
                    if (string.IsNullOrWhiteSpace(uri)) continue;
                    if (uri.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase))
                        repack.Magnets.Add(new RepackLink($"{name} Magnet", uri, RepackLinkKind.Magnet, name));
                    else if (uri.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase))
                        repack.TorrentLinks.Add(new RepackLink($"{name} (.torrent)", uri, RepackLinkKind.Torrent, name));
                    else
                        repack.DirectMirrors.Add(new RepackLink(name, uri, RepackLinkKind.Direct, name));
                }

                items.Add(repack);
            }

            return (name, items);
        }
        catch { return null; }
    }

    /// <summary>Search across all enabled custom Hydra-style JSON sources.</summary>
    public async Task<List<FitGirlRepack>> SearchAllEnabledAsync(string? query, CancellationToken ct = default)
    {
        var sources = _settings.GetCustomSources().Where(s => s.Enabled).ToList();
        var results = new List<FitGirlRepack>();

        foreach (var src in sources)
        {
            if (!_cache.TryGetValue(src.Id, out var items))
            {
                var sync = await SyncSourceAsync(src, ct);
                if (!sync.Ok) continue;
                items = _cache.GetValueOrDefault(src.Id) ?? [];
            }

            IEnumerable<FitGirlRepack> filtered = items;
            if (!string.IsNullOrWhiteSpace(query))
            {
                string q = query.Trim();
                filtered = items.Where(i =>
                    i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    i.CleanTitle.Contains(q, StringComparison.OrdinalIgnoreCase));
            }
            results.AddRange(filtered.Take(80));
        }

        return results;
    }

    private sealed class HydraSourceFeed
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("downloads")] public List<HydraDownloadEntry>? Downloads { get; set; }
    }

    private sealed class HydraDownloadEntry
    {
        [JsonPropertyName("title")] public string? Title { get; set; }
        [JsonPropertyName("uris")] public List<string>? Uris { get; set; }
        [JsonPropertyName("uploadDate")] public string? UploadDate { get; set; }
        [JsonPropertyName("fileSize")] public string? FileSize { get; set; }
    }
}
