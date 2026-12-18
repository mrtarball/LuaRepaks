using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using LuaToolsGui.Models;
using LuaToolsGui.Services.Downloads;
using MonoTorrent.Client;

namespace LuaToolsGui.Services.Torrents;

/// <summary>
/// Observable live state of a managed BitTorrent download displayed inside the Downloads tab.
/// </summary>
public partial class TorrentDownloadItem : ObservableObject
{
    public TorrentDownloadItem(
        string id,
        string infoHash,
        string title,
        string sourceName,
        string saveDirectory,
        string? magnetUri = null,
        string? torrentFilePath = null,
        string? coverUrl = null,
        string? pageUrl = null)
    {
        Id = id;
        InfoHash = infoHash;
        _title = title;
        SourceName = sourceName;
        _saveDirectory = saveDirectory;
        MagnetUri = magnetUri;
        TorrentFilePath = torrentFilePath;
        CoverUrl = coverUrl;
        PageUrl = pageUrl;
        AddedAtUtc = DateTime.UtcNow;
        RefreshDiskSpace();
    }

    public string Id { get; }
    public string InfoHash { get; internal set; }
    public string ShortInfoHash => InfoHash.Length > 12 ? InfoHash[..12].ToUpperInvariant() : InfoHash.ToUpperInvariant();
    public string SourceName { get; }
    public string? CoverUrl { get; set; }
    public string? PageUrl { get; set; }
    public string? MagnetUri { get; internal set; }
    public string? TorrentFilePath { get; internal set; }
    public DateTime AddedAtUtc { get; internal set; }
    public DateTime? CompletedAtUtc { get; internal set; }

    internal TorrentManager? Manager { get; set; }
    internal bool UserPaused { get; set; }
    internal bool ManualSeeding { get; set; }
    internal long BaseUploadedBytes { get; set; }
    internal bool PromptSelectionOnMetadata { get; set; }
    internal bool MetadataLoopActive { get; set; }
    internal bool IsRemoved { get; set; }
    internal HashSet<string> PendingDeselectedFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

    public ObservableCollection<TorrentFileItem> Files { get; } = [];

    [ObservableProperty]
    private string _title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EffectiveOutputFolder), nameof(RevealTargetPath), nameof(DiskSpaceSummaryLabel), nameof(HasLowDiskSpace))]
    private string _saveDirectory;

    partial void OnSaveDirectoryChanged(string value)
    {
        RefreshDiskSpace();
        RefreshDetectedRepackTools();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel), nameof(IsActive), nameof(IsPaused), nameof(IsAwaitingSelection),
        nameof(IsCompleted), nameof(IsIndeterminate), nameof(ShowProgress), nameof(CanPause), nameof(CanResume),
        nameof(CanStartSelection), nameof(CanCancel), nameof(CanRemove), nameof(CanForceRecheck),
        nameof(CanStopSeeding), nameof(CanStartSeeding), nameof(CanChangeFolder), nameof(RateSummaryLabel), nameof(EtaLabel),
        nameof(PeersSummaryLabel), nameof(SizeLabel), nameof(HasLowDiskSpace), nameof(DiskSpaceSummaryLabel),
        nameof(HasSetupExe), nameof(HasVerifyBat), nameof(ShowRatioPill))]
    private TorrentDownloadState _state = TorrentDownloadState.ResolvingMetadata;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    [ObservableProperty]
    private double _progressPercent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeLabel), nameof(SkippedBytes), nameof(SkippedSummaryLabel), nameof(HasSkippedFiles))]
    private long _totalBytes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeLabel), nameof(SkippedBytes), nameof(SkippedSummaryLabel), nameof(HasSkippedFiles),
        nameof(SelectedFilesSummary), nameof(RemainingDownloadBytes), nameof(HasLowDiskSpace), nameof(DiskSpaceSummaryLabel))]
    private long _selectedBytes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeLabel), nameof(RemainingDownloadBytes), nameof(HasLowDiskSpace), nameof(DiskSpaceSummaryLabel),
        nameof(ShareRatio), nameof(ShareRatioLabel), nameof(ShowRatioPill))]
    private long _downloadedBytes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UploadedSizeLabel), nameof(ShareRatio), nameof(ShareRatioLabel), nameof(ShowRatioPill))]
    private long _uploadedBytes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadRateLabel), nameof(RateSummaryLabel))]
    private long _downloadRateBytesPerSec;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UploadRateLabel), nameof(RateSummaryLabel))]
    private long _uploadRateBytesPerSec;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EtaLabel))]
    private TimeSpan? _eta;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PeersSummaryLabel), nameof(DetailedPeersLabel))]
    private int _connectedSeeds;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PeersSummaryLabel), nameof(DetailedPeersLabel))]
    private int _connectedLeechs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PeersSummaryLabel), nameof(DetailedPeersLabel))]
    private int _connectedPeers;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PeersSummaryLabel), nameof(DetailedPeersLabel))]
    private int _availablePeers;

    [ObservableProperty]
    private int _activeTrackersCount;

    [ObservableProperty]
    private int _workingTrackersCount;

    [ObservableProperty]
    private string _trackerStatusSummary = "DHT / PEX";

    [ObservableProperty]
    private string _pieceSizeLabel = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLowDiskSpace), nameof(DiskSpaceSummaryLabel))]
    private long? _availableFreeDiskBytes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSetupExe))]
    private string? _setupExePath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVerifyBat))]
    private string? _verifyBatPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpeedCapSummaryLabel), nameof(HasSpeedCap))]
    private int _downloadSpeedLimitKBps;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpeedCapSummaryLabel), nameof(HasSpeedCap))]
    private int _uploadSpeedLimitKBps;

    [ObservableProperty]
    private string _downloadSpeedCapInput = "0";

    [ObservableProperty]
    private string _uploadSpeedCapInput = "0";

    [ObservableProperty]
    private bool _isSpeedCapOpen;

    [ObservableProperty]
    private bool _isFilesExpanded;

    [ObservableProperty]
    private bool _isDetailsExpanded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFileSearchFilter), nameof(HasFilteredFilesEmpty))]
    private string _fileSearchFilter = "";

    partial void OnFileSearchFilterChanged(string value) => ApplyFileFilter();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilteredFilesEmpty))]
    private int _visibleFilesCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFiles), nameof(FilesSummaryLabel), nameof(CanSelectFiles), nameof(HasFilteredFilesEmpty))]
    private int _totalFilesCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilesSummaryLabel), nameof(SelectedFilesSummary), nameof(HasSkippedFiles))]
    private int _selectedFilesCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOptionalFiles))]
    private int _optionalFilesCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSkippableVoicePacks), nameof(SkipVoicePacksLabel))]
    private int _skippableVoicePackCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SkipVoicePacksLabel))]
    private long _skippableVoicePackBytes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Has4kVideos), nameof(Skip4kVideosLabel))]
    private int _optional4kVideosCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Skip4kVideosLabel))]
    private long _optional4kVideosBytes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBonusOst), nameof(SkipBonusOstLabel))]
    private int _optionalBonusOstCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SkipBonusOstLabel))]
    private long _optionalBonusOstBytes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CoreAndEnglishPresetLabel))]
    private long _coreAndEnglishSavingsBytes;

    public bool HasFiles => TotalFilesCount > 0;
    public bool HasOptionalFiles => OptionalFilesCount > 0;
    public bool HasSkippableVoicePacks => SkippableVoicePackCount > 0;
    public bool Has4kVideos => Optional4kVideosCount > 0;
    public bool HasBonusOst => OptionalBonusOstCount > 0;
    public bool HasFileSearchFilter => !string.IsNullOrWhiteSpace(FileSearchFilter);
    public bool HasFilteredFilesEmpty => HasFiles && HasFileSearchFilter && VisibleFilesCount == 0;
    public long SkippedBytes => Math.Max(0, TotalBytes - SelectedBytes);
    public long RemainingDownloadBytes => Math.Max(0, SelectedBytes - DownloadedBytes);
    public bool HasSkippedFiles => TotalFilesCount > 0 && SelectedFilesCount < TotalFilesCount;
    public bool HasSpeedCap => DownloadSpeedLimitKBps > 0 || UploadSpeedLimitKBps > 0;

    public bool HasSetupExe =>
        (State is TorrentDownloadState.Completed or TorrentDownloadState.Seeding) &&
        !string.IsNullOrWhiteSpace(SetupExePath);

    public bool HasVerifyBat =>
        (State is TorrentDownloadState.Completed or TorrentDownloadState.Seeding) &&
        !string.IsNullOrWhiteSpace(VerifyBatPath);

    public bool HasLowDiskSpace =>
        State is not (TorrentDownloadState.Completed or TorrentDownloadState.Seeding) &&
        AvailableFreeDiskBytes is { } free &&
        RemainingDownloadBytes > 0 &&
        RemainingDownloadBytes > free;

    public string DiskSpaceSummaryLabel
    {
        get
        {
            if (AvailableFreeDiskBytes is not { } free) return "";
            string drive = GetDriveRootLabel(SaveDirectory);
            if (HasLowDiskSpace)
                return $"Low space on {drive}: need {ByteFormat.Size(RemainingDownloadBytes)}, only {ByteFormat.Size(free)} free";
            return $"Free on {drive}: {ByteFormat.Size(free)}";
        }
    }

    public double ShareRatio => DownloadedBytes > 0
        ? Math.Round(UploadedBytes / (double)DownloadedBytes, 2)
        : 0.0;

    public string UploadedSizeLabel => ByteFormat.Size(UploadedBytes);
    public string ShareRatioLabel => $"Ratio {ShareRatio:0.00}";
    public bool ShowRatioPill => UploadedBytes > 0 && (State is TorrentDownloadState.Seeding or TorrentDownloadState.Completed or TorrentDownloadState.Downloading);

    public string DetailedPeersLabel =>
        $"{ConnectedSeeds} seed(s), {ConnectedLeechs} leecher(s) ({ConnectedPeers} connected · {AvailablePeers} known)";

    public string CoreAndEnglishPresetLabel => CoreAndEnglishSavingsBytes > 0
        ? $"Core + English (-{ByteFormat.Size(CoreAndEnglishSavingsBytes)})"
        : "Core + English";

    public string SkipVoicePacksLabel => SkippableVoicePackBytes > 0
        ? $"Skip Voice Packs (-{ByteFormat.Size(SkippableVoicePackBytes)})"
        : "Skip Voice Packs";

    public string Skip4kVideosLabel => Optional4kVideosBytes > 0
        ? $"Skip 4K Videos (-{ByteFormat.Size(Optional4kVideosBytes)})"
        : "Skip 4K Videos";

    public string SkipBonusOstLabel => OptionalBonusOstBytes > 0
        ? $"Skip Bonus / OST (-{ByteFormat.Size(OptionalBonusOstBytes)})"
        : "Skip Bonus / OST";

    public string AddedAtLabel => AddedAtUtc.ToLocalTime().ToString("g");
    public string CompletedAtLabel => CompletedAtUtc?.ToLocalTime().ToString("g") ?? "—";

    public string EffectiveOutputFolder =>
        Manager?.HasMetadata == true && !string.IsNullOrWhiteSpace(Manager.ContainingDirectory)
            ? Manager.ContainingDirectory
            : SaveDirectory;

    public string RevealTargetPath
    {
        get
        {
            if (Manager?.HasMetadata == true && Manager.Files.Count == 1 && File.Exists(Manager.Files[0].FullPath))
                return Manager.Files[0].FullPath;
            if (Directory.Exists(EffectiveOutputFolder))
                return EffectiveOutputFolder;
            return SaveDirectory;
        }
    }

    public bool IsActive => State is TorrentDownloadState.ResolvingMetadata
        or TorrentDownloadState.AwaitingSelection
        or TorrentDownloadState.CheckingFiles
        or TorrentDownloadState.Downloading
        or TorrentDownloadState.Paused
        or TorrentDownloadState.Seeding;

    public bool IsPaused => State is TorrentDownloadState.Paused or TorrentDownloadState.Stopped;
    public bool IsAwaitingSelection => State == TorrentDownloadState.AwaitingSelection;
    public bool IsCompleted => State == TorrentDownloadState.Completed;
    public bool IsIndeterminate => State is TorrentDownloadState.ResolvingMetadata or TorrentDownloadState.CheckingFiles;
    public bool ShowProgress => State is not TorrentDownloadState.Stopped;

    public bool CanPause => State is TorrentDownloadState.Downloading
        or TorrentDownloadState.CheckingFiles
        or TorrentDownloadState.ResolvingMetadata;

    public bool CanResume => State is TorrentDownloadState.Paused
        or TorrentDownloadState.Stopped
        or TorrentDownloadState.Error;

    public bool CanStartSelection => State == TorrentDownloadState.AwaitingSelection && SelectedFilesCount > 0;
    public bool CanSelectFiles => HasFiles;
    public bool CanCancel => IsActive;
    public bool CanRemove => true;
    public bool CanForceRecheck => HasFiles && State is not TorrentDownloadState.CheckingFiles and not TorrentDownloadState.ResolvingMetadata;
    public bool CanCopyMagnet => !string.IsNullOrWhiteSpace(MagnetUri);
    public bool CanStopSeeding => State == TorrentDownloadState.Seeding;
    public bool CanStartSeeding => State == TorrentDownloadState.Completed && Manager?.HasMetadata == true;
    public bool CanChangeFolder => State is not (TorrentDownloadState.CheckingFiles or TorrentDownloadState.Completed or TorrentDownloadState.Seeding);

    public string StatusLabel => State switch
    {
        TorrentDownloadState.ResolvingMetadata => "Fetching metadata…",
        TorrentDownloadState.AwaitingSelection => "Select files to download",
        TorrentDownloadState.CheckingFiles => "Checking files…",
        TorrentDownloadState.Downloading => "Downloading",
        TorrentDownloadState.Paused => "Paused",
        TorrentDownloadState.Seeding => "Seeding",
        TorrentDownloadState.Completed => "Completed",
        TorrentDownloadState.Stopped => "Stopped",
        TorrentDownloadState.Error => "Error",
        _ => State.ToString(),
    };

    public string SizeLabel
    {
        get
        {
            if (TotalBytes <= 0 && SelectedBytes <= 0) return "";
            long target = SelectedBytes > 0 ? SelectedBytes : TotalBytes;
            if (State == TorrentDownloadState.AwaitingSelection)
                return $"{ByteFormat.Size(target)} selected (of {ByteFormat.Size(TotalBytes)})";
            return $"{ByteFormat.Size(DownloadedBytes)} of {ByteFormat.Size(target)}";
        }
    }

    public string SkippedSummaryLabel => HasSkippedFiles
        ? $"Skipping {TotalFilesCount - SelectedFilesCount} file(s) ({ByteFormat.Size(SkippedBytes)})"
        : "";

    public string SelectedFilesSummary =>
        $"{SelectedFilesCount} of {TotalFilesCount} files ({ByteFormat.Size(SelectedBytes)})";

    public string FilesSummaryLabel => !HasFiles
        ? "Waiting for file list…"
        : HasSkippedFiles
            ? $"Files {SelectedFilesCount}/{TotalFilesCount} · -{ByteFormat.Size(SkippedBytes)}"
            : $"Files {SelectedFilesCount}/{TotalFilesCount}";

    public string DownloadRateLabel => DownloadRateBytesPerSec > 0 ? $"↓ {ByteFormat.Rate(DownloadRateBytesPerSec)}" : "";
    public string UploadRateLabel => UploadRateBytesPerSec > 0 ? $"↑ {ByteFormat.Rate(UploadRateBytesPerSec)}" : "";

    public string RateSummaryLabel
    {
        get
        {
            if (State is not (TorrentDownloadState.Downloading or TorrentDownloadState.Seeding)) return "";
            var parts = new List<string>(2);
            parts.Add(DownloadRateBytesPerSec > 0 ? $"↓ {ByteFormat.Rate(DownloadRateBytesPerSec)}" : "↓ 0 B/s");
            if (UploadRateBytesPerSec > 0 || State == TorrentDownloadState.Seeding)
                parts.Add(UploadRateBytesPerSec > 0 ? $"↑ {ByteFormat.Rate(UploadRateBytesPerSec)}" : "↑ 0 B/s");
            return string.Join(" · ", parts);
        }
    }

    public string EtaLabel
    {
        get
        {
            if (State != TorrentDownloadState.Downloading || Eta is not { } eta) return "";
            string d = ByteFormat.Duration(eta);
            return d.Length == 0 ? "" : $"{d} left";
        }
    }

    public string PeersSummaryLabel
    {
        get
        {
            if (State is TorrentDownloadState.Completed or TorrentDownloadState.Paused or TorrentDownloadState.Stopped or TorrentDownloadState.AwaitingSelection)
                return "";
            string swarm = AvailablePeers > 0 ? $" ({AvailablePeers} known)" : "";
            return $"Seeds: {ConnectedSeeds} · Peers: {ConnectedPeers}{swarm}";
        }
    }

    public string SpeedCapSummaryLabel
    {
        get
        {
            if (DownloadSpeedLimitKBps <= 0 && UploadSpeedLimitKBps <= 0)
                return "No cap";
            if (DownloadSpeedLimitKBps > 0 && UploadSpeedLimitKBps > 0)
                return $"↓ {FormatCap(DownloadSpeedLimitKBps)} · ↑ {FormatCap(UploadSpeedLimitKBps)}";
            if (DownloadSpeedLimitKBps > 0)
                return $"↓ {FormatCap(DownloadSpeedLimitKBps)}";
            return $"↑ {FormatCap(UploadSpeedLimitKBps)}";
        }
    }

    private static string FormatCap(int kbps) =>
        kbps >= 1024 ? $"{kbps / 1024.0:0.#} MB/s" : $"{kbps} KB/s";

    internal void RefreshFileCounts()
    {
        TotalFilesCount = Files.Count;
        SelectedFilesCount = Files.Count(f => f.IsSelected);
        OptionalFilesCount = Files.Count(f => f.IsOptional);
        SelectedBytes = Files.Where(f => f.IsSelected).Sum(f => f.SizeBytes);
        TotalBytes = Files.Sum(f => f.SizeBytes);

        int voiceCount = 0;
        long voiceBytes = 0;
        int vidCount = 0;
        long vidBytes = 0;
        int bonusCount = 0;
        long bonusBytes = 0;
        long coreAndEnglishSavings = 0;

        foreach (var f in Files)
        {
            if (f.Category == TorrentFileCategory.OptionalVoicePack && !f.IsEnglish)
            {
                voiceCount++;
                voiceBytes += f.SizeBytes;
                coreAndEnglishSavings += f.SizeBytes;
            }
            else if (f.Category == TorrentFileCategory.Optional4kVideos)
            {
                vidCount++;
                vidBytes += f.SizeBytes;
                coreAndEnglishSavings += f.SizeBytes;
            }
            else if (f.Category == TorrentFileCategory.OptionalBonusOst)
            {
                bonusCount++;
                bonusBytes += f.SizeBytes;
                coreAndEnglishSavings += f.SizeBytes;
            }
            else if (f.Category == TorrentFileCategory.OptionalOther)
            {
                coreAndEnglishSavings += f.SizeBytes;
            }
        }

        SkippableVoicePackCount = voiceCount;
        SkippableVoicePackBytes = voiceBytes;
        Optional4kVideosCount = vidCount;
        Optional4kVideosBytes = vidBytes;
        OptionalBonusOstCount = bonusCount;
        OptionalBonusOstBytes = bonusBytes;
        CoreAndEnglishSavingsBytes = coreAndEnglishSavings;

        ApplyFileFilter();
        RefreshDiskSpace();

        OnPropertyChanged(nameof(CanStartSelection));
        OnPropertyChanged(nameof(FilesSummaryLabel));
        OnPropertyChanged(nameof(SkippedSummaryLabel));
        OnPropertyChanged(nameof(HasSkippedFiles));
    }

    internal void RefreshDiskSpace()
    {
        AvailableFreeDiskBytes = TorrentClientService.GetAvailableFreeSpaceBytes(SaveDirectory);
    }

    internal void RefreshDetectedRepackTools()
    {
        string? setup = null;
        string? verify = null;

        try
        {
            // Check selected torrent files first for exact paths, then fall back to folder scan.
            foreach (var f in Files)
            {
                if (!f.IsSelected || string.IsNullOrWhiteSpace(f.FullPath) || !File.Exists(f.FullPath))
                    continue;
                string name = f.FileName;
                if (setup is null && name.Equals("setup.exe", StringComparison.OrdinalIgnoreCase))
                    setup = f.FullPath;
                else if (verify is null &&
                    (name.Equals("Verify BIN files before installation.bat", StringComparison.OrdinalIgnoreCase) ||
                     (name.StartsWith("verify", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))))
                    verify = f.FullPath;
            }

            string outDir = EffectiveOutputFolder;
            if ((setup is null || verify is null) && !string.IsNullOrWhiteSpace(outDir) && Directory.Exists(outDir))
            {
                if (setup is null)
                {
                    string candidate = Path.Combine(outDir, "setup.exe");
                    if (File.Exists(candidate)) setup = candidate;
                }
                if (verify is null)
                {
                    string exactBat = Path.Combine(outDir, "Verify BIN files before installation.bat");
                    if (File.Exists(exactBat))
                    {
                        verify = exactBat;
                    }
                    else
                    {
                        verify = Directory.EnumerateFiles(outDir, "Verify*.bat", SearchOption.TopDirectoryOnly).FirstOrDefault();
                    }
                }
            }
        }
        catch { }

        SetupExePath = setup;
        VerifyBatPath = verify;
        OnPropertyChanged(nameof(HasSetupExe));
        OnPropertyChanged(nameof(HasVerifyBat));
        OnPropertyChanged(nameof(CompletedAtLabel));
    }

    private void ApplyFileFilter()
    {
        string q = FileSearchFilter?.Trim() ?? "";
        int visible = 0;
        foreach (var f in Files)
        {
            bool match = string.IsNullOrEmpty(q) ||
                         f.RelativePath.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                         f.CategoryLabel.Contains(q, StringComparison.OrdinalIgnoreCase);
            f.IsVisibleInFilter = match;
            if (match) visible++;
        }
        VisibleFilesCount = visible;
    }

    private static string GetDriveRootLabel(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "drive";
        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(path));
            return string.IsNullOrWhiteSpace(root) ? "drive" : root.TrimEnd('\\');
        }
        catch
        {
            return "drive";
        }
    }
}
