namespace LuaToolsGui.Models;

/// <summary>Semantic classification of a file inside a FitGirl or game repack torrent.</summary>
public enum TorrentFileCategory
{
    Required,
    OptionalVoicePack,
    Optional4kVideos,
    OptionalBonusOst,
    OptionalOther,
}

/// <summary>One-click selective download presets for FitGirl &amp; multi-file repacks.</summary>
public enum TorrentFileSelectionPreset
{
    All,
    CoreAndEnglish,
    CoreOnly,
    SkipVoicePacks,
    Skip4kVideos,
    SkipBonusOst,
    SkipAllOptional,
}

/// <summary>Lifecycle state of a managed BitTorrent download.</summary>
public enum TorrentDownloadState
{
    ResolvingMetadata,
    AwaitingSelection,
    CheckingFiles,
    Downloading,
    Paused,
    Seeding,
    Completed,
    Stopped,
    Error,
}

/// <summary>Serializable snapshot saved to torrents.json so torrents, selections, and caps survive restarts.</summary>
public sealed class TorrentPersistedEntry
{
    public string Id { get; set; } = "";
    public string InfoHash { get; set; } = "";
    public string Title { get; set; } = "";
    public string SourceName { get; set; } = "FitGirl Repacks";
    public string? CoverUrl { get; set; }
    public string? PageUrl { get; set; }
    public string? MagnetUri { get; set; }
    public string? TorrentFilePath { get; set; }
    public string SaveDirectory { get; set; } = "";
    public int DownloadSpeedLimitKBps { get; set; }
    public int UploadSpeedLimitKBps { get; set; }
    public List<string> DeselectedFiles { get; set; } = [];
    public string State { get; set; } = nameof(TorrentDownloadState.Downloading);
    public long TotalBytes { get; set; }
    public long SelectedBytes { get; set; }
    public long DownloadedBytes { get; set; }
    public long UploadedBytes { get; set; }
    public bool ManualSeeding { get; set; }
    public DateTime AddedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
}
