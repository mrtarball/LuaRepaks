namespace LuaToolsGui.Models;

public enum RepackLinkKind
{
    Magnet,
    Torrent,
    Direct,
}

public record RepackLink(string Label, string Url, RepackLinkKind Kind, string Host = "");

public record FitGirlCategoryOption(int? Id, string Name, string DotColor);

public class FitGirlRepack
{
    public long PostId { get; set; }
    public string Title { get; set; } = "";
    public string CleanTitle { get; set; } = "";
    public string? RepackNumber { get; set; }
    public string? Version { get; set; }
    public string Slug { get; set; } = "";
    public string PageUrl { get; set; } = "";
    public DateTime PublishedAt { get; set; }
    public string? CoverUrl { get; set; }
    public List<string> Genres { get; set; } = [];
    public string? Companies { get; set; }
    public string? Languages { get; set; }
    public string? OriginalSize { get; set; }
    public string? RepackSize { get; set; }
    public double? OriginalSizeGb { get; set; }
    public double? RepackSizeGb { get; set; }
    public List<int> CategoryIds { get; set; } = [];
    public List<RepackLink> Magnets { get; set; } = [];
    public List<RepackLink> TorrentLinks { get; set; } = [];
    public List<RepackLink> DirectMirrors { get; set; } = [];
    public List<string> Screenshots { get; set; } = [];
    public List<string> Features { get; set; } = [];
    public string? Description { get; set; }
    public string SourceName { get; set; } = "FitGirl Repacks";
    public bool IsCustomSource { get; set; }

    public string? PrimaryMagnet => Magnets.FirstOrDefault()?.Url;
    public string? PrimaryTorrent => TorrentLinks.FirstOrDefault()?.Url;
    public bool HasMagnet => Magnets.Count > 0;
    public bool HasTorrent => TorrentLinks.Count > 0;
    public bool HasDirectMirrors => DirectMirrors.Count > 0;
    public bool HasScreenshots => Screenshots.Count > 0;
    public bool HasFeatures => Features.Count > 0;

    public string GenresDisplay => Genres.Count > 0 ? string.Join(", ", Genres.Take(5)) : SourceName;

    public string SizeSummary
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(RepackSize) && !string.IsNullOrWhiteSpace(OriginalSize))
                return $"{RepackSize} (from {OriginalSize})";
            if (!string.IsNullOrWhiteSpace(RepackSize))
                return RepackSize!;
            if (!string.IsNullOrWhiteSpace(OriginalSize))
                return OriginalSize!;
            return "";
        }
    }

    public string CompactSizeBadge => !string.IsNullOrWhiteSpace(RepackSize) ? RepackSize! : (OriginalSize ?? "");

    public string PublishedLabel => PublishedAt == default ? "" : PublishedAt.ToString("MMM d, yyyy");

    public string CategoryBadge
    {
        get
        {
            if (IsCustomSource) return SourceName;
            if (CategoryIds.Contains(45)) return "Pink Paw";
            if (CategoryIds.Contains(330)) return "Switch 2";
            if (CategoryIds.Contains(43)) return "Switch";
            if (CategoryIds.Contains(42)) return "PS3";
            if (CategoryIds.Contains(319)) return "Hypervisor";
            if (CategoryIds.Contains(46)) return "Updates";
            return "FitGirl Repack";
        }
    }

    public string DownloadAvailabilitySummary
    {
        get
        {
            var parts = new List<string>();
            if (Magnets.Count > 0) parts.Add($"{Magnets.Count} magnet");
            if (TorrentLinks.Count > 0) parts.Add(".torrent");
            if (DirectMirrors.Count > 0) parts.Add($"{DirectMirrors.Count} direct");
            return parts.Count > 0 ? string.Join(" · ", parts) : "View page for mirrors";
        }
    }
}

public sealed record FitGirlPageResult(
    List<FitGirlRepack> Items,
    int TotalCount,
    int TotalPages,
    int Page,
    string? Error = null);

public sealed record FitGirlApiLinksResult(
    string? MagnetUrl,
    string? TorrentUrl,
    bool UsedExternalApi,
    string? Error = null);
