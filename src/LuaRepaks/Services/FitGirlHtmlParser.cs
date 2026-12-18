using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using LuaToolsGui.Models;

namespace LuaToolsGui.Services;

/// <summary>
/// Stateless HTML parser for FitGirl Repacks WordPress posts and full pages.
/// Extracts cover art, sizes, genres, companies, languages, magnet URIs, .torrent links,
/// direct filehost mirrors, screenshots, and repack features cleanly without external dependencies.
/// </summary>
public static partial class FitGirlHtmlParser
{
    public static FitGirlRepack ParsePost(
        long id,
        string rawTitle,
        string pageUrl,
        string slug,
        DateTime publishedAt,
        string htmlContent,
        IEnumerable<int>? categoryIds = null)
    {
        string decodedTitle = CleanText(rawTitle);
        var repack = new FitGirlRepack
        {
            PostId = id,
            Title = decodedTitle,
            CleanTitle = StripTitleSuffixes(decodedTitle),
            Slug = slug,
            PageUrl = pageUrl,
            PublishedAt = publishedAt,
            CategoryIds = categoryIds?.ToList() ?? [],
            SourceName = "FitGirl Repacks",
        };

        if (string.IsNullOrWhiteSpace(htmlContent))
            return repack;

        // Repack number (#7016) & version span inside first <h3>
        var h3Match = RepackHeaderRegex().Match(htmlContent);
        if (h3Match.Success)
        {
            repack.RepackNumber = h3Match.Groups["num"].Value.Trim();
            string ver = CleanText(h3Match.Groups["ver"].Value);
            if (!string.IsNullOrWhiteSpace(ver)) repack.Version = ver;
        }
        if (string.IsNullOrWhiteSpace(repack.Version))
        {
            var titleVer = VersionInTitleRegex().Match(decodedTitle);
            if (titleVer.Success) repack.Version = titleVer.Value.Trim();
        }

        // Cover image: prefer alignleft image inside post body, fallback to first non-stats image
        var alignImg = AlignLeftImgRegex().Match(htmlContent);
        if (alignImg.Success)
            repack.CoverUrl = NormalizeUrl(WebUtility.HtmlDecode(alignImg.Groups["src"].Value));
        else
        {
            foreach (Match m in AnyImgRegex().Matches(htmlContent))
            {
                string src = NormalizeUrl(WebUtility.HtmlDecode(m.Groups["src"].Value));
                if (!src.Contains("torrent-stats", StringComparison.OrdinalIgnoreCase) &&
                    !src.Contains("gravatar", StringComparison.OrdinalIgnoreCase) &&
                    !src.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                {
                    repack.CoverUrl = src;
                    break;
                }
            }
        }

        // Genres / Tags
        var genreLine = GenresLineRegex().Match(htmlContent);
        if (genreLine.Success)
        {
            string lineHtml = genreLine.Groups["val"].Value;
            var tagMatches = AnchorTextRegex().Matches(lineHtml);
            if (tagMatches.Count > 0)
            {
                foreach (Match tm in tagMatches)
                {
                    string g = CleanText(tm.Groups["text"].Value);
                    if (!string.IsNullOrWhiteSpace(g) && !repack.Genres.Contains(g, StringComparer.OrdinalIgnoreCase))
                        repack.Genres.Add(g);
                }
            }
            else
            {
                foreach (string part in CleanText(lineHtml).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (!string.IsNullOrWhiteSpace(part))
                        repack.Genres.Add(part);
                }
            }
        }

        // Companies, Languages, Original Size, Repack Size
        repack.Companies = ExtractMetadataField(htmlContent, "Companies|Company");
        repack.Languages = ExtractMetadataField(htmlContent, "Languages?");
        repack.OriginalSize = ExtractMetadataField(htmlContent, "Original Size");
        repack.RepackSize = ExtractMetadataField(htmlContent, "Repack Size");
        repack.OriginalSizeGb = ParseSizeGb(repack.OriginalSize);
        repack.RepackSizeGb = ParseSizeGb(repack.RepackSize);

        // Extract links (Magnets, .torrent file only, Direct mirrors)
        ExtractAllLinks(htmlContent, repack);

        // Extract screenshots (riotpixels / imageban thumbnails outside cover)
        foreach (Match m in ScreenshotImgRegex().Matches(htmlContent))
        {
            string src = NormalizeUrl(WebUtility.HtmlDecode(m.Groups["src"].Value));
            if (!string.IsNullOrWhiteSpace(src) && src != repack.CoverUrl && !repack.Screenshots.Contains(src))
                repack.Screenshots.Add(src);
            if (repack.Screenshots.Count >= 6) break;
        }

        // Extract Repack Features bullet list
        var featuresMatch = FeaturesBlockRegex().Match(htmlContent);
        if (featuresMatch.Success)
        {
            foreach (Match li in ListItemRegex().Matches(featuresMatch.Groups["list"].Value))
            {
                string feat = CleanText(li.Groups["item"].Value);
                if (!string.IsNullOrWhiteSpace(feat))
                    repack.Features.Add(feat);
            }
        }

        // Extract Game Description spoiler block if present
        var descMatch = DescriptionBlockRegex().Match(htmlContent);
        if (descMatch.Success)
        {
            string desc = CleanText(descMatch.Groups["desc"].Value);
            if (!string.IsNullOrWhiteSpace(desc))
                repack.Description = desc.Length > 900 ? desc[..900] + "…" : desc;
        }

        return repack;
    }

    /// <summary>Parse a full FitGirl webpage HTML document (used when a user pastes a direct FitGirl URL).</summary>
    public static FitGirlRepack ParseFullPageHtml(string pageUrl, string fullHtml)
    {
        string title = "";
        var ogTitle = OgTitleRegex().Match(fullHtml);
        if (ogTitle.Success)
            title = CleanText(ogTitle.Groups["val"].Value);
        if (string.IsNullOrWhiteSpace(title))
        {
            var h1 = EntryTitleRegex().Match(fullHtml);
            if (h1.Success) title = CleanText(h1.Groups["val"].Value);
        }
        if (string.IsNullOrWhiteSpace(title))
        {
            var titleTag = TitleTagRegex().Match(fullHtml);
            if (titleTag.Success)
                title = CleanText(titleTag.Groups["val"].Value)
                    .Replace(" - FitGirl Repacks", "", StringComparison.OrdinalIgnoreCase)
                    .Replace(" – FitGirl Repacks", "", StringComparison.OrdinalIgnoreCase);
        }

        // Narrow to entry-content if available so sidebar links don't pollute mirrors
        string body = fullHtml;
        int entryStart = fullHtml.IndexOf("class=\"entry-content\"", StringComparison.OrdinalIgnoreCase);
        if (entryStart >= 0)
        {
            int endIdx = fullHtml.IndexOf("<footer", entryStart, StringComparison.OrdinalIgnoreCase);
            if (endIdx < 0) endIdx = fullHtml.IndexOf("id=\"comments\"", entryStart, StringComparison.OrdinalIgnoreCase);
            body = endIdx > entryStart ? fullHtml[entryStart..endIdx] : fullHtml[entryStart..];
        }

        string slug = Uri.TryCreate(pageUrl, UriKind.Absolute, out var u)
            ? u.AbsolutePath.Trim('/') : pageUrl;

        var repack = ParsePost(0, string.IsNullOrWhiteSpace(title) ? slug : title, pageUrl, slug, DateTime.UtcNow, body);

        if (string.IsNullOrWhiteSpace(repack.CoverUrl))
        {
            var ogImg = OgImageRegex().Match(fullHtml);
            if (ogImg.Success)
                repack.CoverUrl = NormalizeUrl(WebUtility.HtmlDecode(ogImg.Groups["val"].Value));
        }

        return repack;
    }

    /// <summary>Extract just the primary magnet and .torrent link (mirrors blazturk/fitgirl-repacks-api).</summary>
    public static (string? Magnet, string? Torrent) ExtractPrimaryLinks(string html)
    {
        var temp = new FitGirlRepack();
        ExtractAllLinks(html, temp);
        return (temp.PrimaryMagnet, temp.PrimaryTorrent);
    }

    private static void ExtractAllLinks(string html, FitGirlRepack repack)
    {
        var seenMagnets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenTorrents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenDirect = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string lastTrackerContext = "";

        foreach (Match m in AnchorFullRegex().Matches(html))
        {
            string href = WebUtility.HtmlDecode(m.Groups["href"].Value).Trim();
            string text = CleanText(m.Groups["text"].Value);
            if (string.IsNullOrWhiteSpace(href)) continue;

            // Track context like 1337x / RuTor / Tapochek right before [magnet] [.torrent file only]
            if (href.Contains("1337x", StringComparison.OrdinalIgnoreCase) || text.Equals("1337x", StringComparison.OrdinalIgnoreCase))
                lastTrackerContext = "1337x";
            else if (href.Contains("rutor", StringComparison.OrdinalIgnoreCase) || text.Equals("RuTor", StringComparison.OrdinalIgnoreCase))
                lastTrackerContext = "RuTor";
            else if (href.Contains("tapochek", StringComparison.OrdinalIgnoreCase) || text.Contains("Tapochek", StringComparison.OrdinalIgnoreCase))
                lastTrackerContext = "Tapochek";

            // 1. Magnet links (blazturk/fitgirl-repacks-api looks for <a> with text 'magnet' or magnet: scheme)
            if (href.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase))
            {
                if (seenMagnets.Add(href))
                {
                    string tracker = !string.IsNullOrEmpty(lastTrackerContext)
                        ? lastTrackerContext
                        : (href.Contains("rutor", StringComparison.OrdinalIgnoreCase) ? "RuTor" : "Magnet");
                    repack.Magnets.Add(new RepackLink($"{tracker} Magnet", href, RepackLinkKind.Magnet, tracker));
                }
                continue;
            }

            // 2. .torrent file only links (blazturk/fitgirl-repacks-api looks for '.torrent file only')
            if (text.Contains(".torrent", StringComparison.OrdinalIgnoreCase) ||
                href.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) ||
                href.Contains("sendfile.su", StringComparison.OrdinalIgnoreCase) ||
                href.Contains("paste.fitgirl-repacks.site", StringComparison.OrdinalIgnoreCase))
            {
                if (seenTorrents.Add(href))
                {
                    string host = !string.IsNullOrEmpty(lastTrackerContext) ? lastTrackerContext : ExtractHost(href);
                    string label = text.Contains("torrent", StringComparison.OrdinalIgnoreCase)
                        ? $"{host} (.torrent)" : $"{host} Torrent";
                    repack.TorrentLinks.Add(new RepackLink(label, href, RepackLinkKind.Torrent, host));
                }
                continue;
            }

            // 3. Direct Filehost mirrors
            if (text.StartsWith("Filehoster:", StringComparison.OrdinalIgnoreCase) ||
                IsKnownDirectHoster(href))
            {
                if (seenDirect.Add(href))
                {
                    string host = ExtractDirectHosterName(text, href);
                    repack.DirectMirrors.Add(new RepackLink(host, href, RepackLinkKind.Direct, host));
                }
            }
        }
    }

    private static bool IsKnownDirectHoster(string href) =>
        href.Contains("fuckingfast.co", StringComparison.OrdinalIgnoreCase) ||
        href.Contains("datanodes.to", StringComparison.OrdinalIgnoreCase) ||
        href.Contains("multiup.", StringComparison.OrdinalIgnoreCase) ||
        href.Contains("qiwi.gg", StringComparison.OrdinalIgnoreCase) ||
        href.Contains("1fichier.com", StringComparison.OrdinalIgnoreCase) ||
        href.Contains("gofile.io", StringComparison.OrdinalIgnoreCase) ||
        href.Contains("pixeldrain.com", StringComparison.OrdinalIgnoreCase);

    private static string ExtractDirectHosterName(string text, string href)
    {
        if (text.StartsWith("Filehoster:", StringComparison.OrdinalIgnoreCase))
            return text["Filehoster:".Length..].Trim();
        if (href.Contains("fuckingfast", StringComparison.OrdinalIgnoreCase)) return "FuckingFast";
        if (href.Contains("datanodes", StringComparison.OrdinalIgnoreCase)) return "DataNodes";
        if (href.Contains("multiup", StringComparison.OrdinalIgnoreCase)) return "MultiUpload";
        if (href.Contains("gofile", StringComparison.OrdinalIgnoreCase)) return "GoFile";
        if (href.Contains("pixeldrain", StringComparison.OrdinalIgnoreCase)) return "PixelDrain";
        if (href.Contains("1fichier", StringComparison.OrdinalIgnoreCase)) return "1Fichier";
        return string.IsNullOrWhiteSpace(text) ? ExtractHost(href) : text;
    }

    private static string ExtractHost(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "Mirror";

    private static string? ExtractMetadataField(string html, string labelPattern)
    {
        var m = Regex.Match(
            html,
            $@"(?:{labelPattern})\s*:\s*(?:<strong[^>]*>)?(?<val>[^<\r\n]+)",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!m.Success) return null;
        string v = CleanText(m.Groups["val"].Value);
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }

    /// <summary>Parse size expressions like "45.2 GB", "from 22.8 GB", "1.4/2.1 GB", "850 MB" into GB.</summary>
    public static double? ParseSizeGb(string? sizeText)
    {
        if (string.IsNullOrWhiteSpace(sizeText)) return null;
        var m = SizeNumberRegex().Match(sizeText);
        if (!m.Success) return null;
        if (!double.TryParse(m.Groups["num"].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            return null;
        string unit = m.Groups["unit"].Value.ToUpperInvariant();
        return unit switch
        {
            "TB" => val * 1024.0,
            "GB" => val,
            "MB" => val / 1024.0,
            "KB" => val / (1024.0 * 1024.0),
            _ => null,
        };
    }

    public static string StripTitleSuffixes(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "";
        // Split off " – v1.0...", " + 12 DLCs", " - Build ..."
        string cleaned = TitleSuffixRegex().Replace(title, "").Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? title : cleaned;
    }

    public static string CleanText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string noTags = HtmlTagRegex().Replace(raw, " ");
        string decoded = WebUtility.HtmlDecode(noTags);
        return WhitespaceRegex().Replace(decoded, " ").Trim();
    }

    private static string NormalizeUrl(string url)
    {
        if (url.StartsWith("//")) return "https:" + url;
        return url;
    }

    [GeneratedRegex(@"<h3[^>]*>.*?#(?<num>\d+)\s*(?:</span>)?\s*<strong[^>]*>.*?(?:<span[^>]*>(?<ver>[^<]+)</span>)?.*?</strong>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex RepackHeaderRegex();

    [GeneratedRegex(@"\bv\d+(?:\.\d+)+(?:\s*[^\s+–-]+)?|\bBuild\s+\d+", RegexOptions.IgnoreCase)]
    private static partial Regex VersionInTitleRegex();

    [GeneratedRegex(@"<img[^>]*class=[""'][^""']*alignleft[^""']*[""'][^>]*src=[""'](?<src>[^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex AlignLeftImgRegex();

    [GeneratedRegex(@"<img[^>]*src=[""'](?<src>https?:[^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex AnyImgRegex();

    [GeneratedRegex(@"Genres/Tags\s*:\s*(?<val>.+?)(?:<br\s*/?>|</p>|\n)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex GenresLineRegex();

    [GeneratedRegex(@"<a[^>]*>(?<text>[^<]+)</a>", RegexOptions.IgnoreCase)]
    private static partial Regex AnchorTextRegex();

    [GeneratedRegex(@"<a\b[^>]*href\s*=\s*[""'](?<href>[^""']+)[""'][^>]*>(?<text>.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex AnchorFullRegex();

    [GeneratedRegex(@"<img[^>]*src=[""'](?<src>(?:https?:)?//[^""']*riotpixels[^""']+\.jpg[^""']*)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex ScreenshotImgRegex();

    [GeneratedRegex(@"Repack Features.*?<ul[^>]*>(?<list>.*?)</ul>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex FeaturesBlockRegex();

    [GeneratedRegex(@"<li[^>]*>(?<item>.*?)</li>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ListItemRegex();

    [GeneratedRegex(@"Game Description.*?<div[^>]*class=[""'][^""']*su-spoiler-content[^""']*[""'][^>]*>(?<desc>.*?)</div>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex DescriptionBlockRegex();

    [GeneratedRegex(@"<meta[^>]*property=[""']og:title[""'][^>]*content=[""'](?<val>[^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex OgTitleRegex();

    [GeneratedRegex(@"<meta[^>]*property=[""']og:image[""'][^>]*content=[""'](?<val>[^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex OgImageRegex();

    [GeneratedRegex(@"<h1[^>]*class=[""'][^""']*entry-title[^""']*[""'][^>]*>(?<val>.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex EntryTitleRegex();

    [GeneratedRegex(@"<title>(?<val>.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TitleTagRegex();

    [GeneratedRegex(@"(?<num>\d+(?:[.,]\d+)?)\s*(?<unit>TB|GB|MB|KB)", RegexOptions.IgnoreCase)]
    private static partial Regex SizeNumberRegex();

    [GeneratedRegex(@"\s*(?:[–—-]\s*(?:v\d|Build\s|Update|Deluxe|Ultimate|Complete|GOTY|Definitive|Repack)|[\+]\s*(?:\d+|All|Bonus|DLC|Soundtrack|OST|Multiplayer)).*$", RegexOptions.IgnoreCase)]
    private static partial Regex TitleSuffixRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
