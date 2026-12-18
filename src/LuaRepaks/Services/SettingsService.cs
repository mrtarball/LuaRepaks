using System.IO;
using System.Text.Json;
using LuaToolsGui.Models;

namespace LuaToolsGui.Services;

public class AppSettings
{
    // ── Legacy & Core Steam / LuaTools Settings ──────────────────────
    public string? SteamPathOverride { get; set; }
    public string? SelectedMode { get; set; }
    public bool? AutoUpdateApps { get; set; }
    public bool? DonateKeys { get; set; }
    public int? ManagePageSize { get; set; }
    public int? FixesPageSize { get; set; }
    public int? BuildsPageSize { get; set; }
    public int? CataloguePageSize { get; set; }
    public string? Language { get; set; }
    public string? HubcapApiKey { get; set; }
    public bool? StartWithWindows { get; set; }
    public bool? MinimizeToTray { get; set; }
    public bool? FastFetch { get; set; }
    public string? DnsMode { get; set; }

    // ── Appearance & Theme Customization ─────────────────────────────
    public string? ThemePresetId { get; set; }          // "hydra-obsidian", "emerald-noir", etc., or custom theme id
    public string? AccentColorOverride { get; set; }    // Optional hex override on top of preset
    public string? SecondaryAccentOverride { get; set; }
    public string? BackgroundOverride { get; set; }
    public string? SidebarOverride { get; set; }
    public string? SurfaceOverride { get; set; }
    public string? WindowBackdrop { get; set; }         // "None" (Hydra matte default), "Mica", "Acrylic", "Tabbed"
    public string? UiDensity { get; set; }              // "Compact", "Comfortable", "Spacious"
    public int? CardCornerRadius { get; set; }          // 4..16 (default 8)
    public int? FontScalePercent { get; set; }          // 90..120 (default 100)
    public int? SidebarWidth { get; set; }              // 190..300 (default 236)
    public bool? ShowSidebarQuickLibrary { get; set; }  // default true (Hydra style)
    public bool? ShowHomeHeroBanner { get; set; }       // default true
    public bool? ShowHomeDropZone { get; set; }         // default true
    public bool? EnableBlurEffects { get; set; }        // default true
    public bool? ReduceAnimations { get; set; }         // default false
    public bool? ShowCardBadges { get; set; }           // default true
    public bool? ShowReleaseDatesOnCards { get; set; }  // default true
    public bool? ShowAppIdsOnCards { get; set; }        // default true
    public string? LibraryViewMode { get; set; }        // "Poster", "Wide", "List" (default "Poster")
    public string? DefaultLibrarySort { get; set; }     // "Recently added", "Name (A–Z)", etc.
    public bool? HideAdultContentByDefault { get; set; }

    // ── Startup & Window Behavior ────────────────────────────────────
    public string? StartupPage { get; set; }            // "Home", "Catalogue", "Library", "Downloads"
    public bool? LaunchMinimized { get; set; }          // default false
    public bool? HideToTrayOnGameLaunch { get; set; }   // default false
    public bool? ConfirmBeforeExit { get; set; }        // default false
    public bool? ConfirmDestructiveActions { get; set; }// default true
    public bool? RememberWindowBounds { get; set; }     // default true
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public bool? WindowMaximized { get; set; }
    public bool? AutoScanLibraryOnStartup { get; set; } // default true
    public bool? CheckLaunchDriftOnStartup { get; set; }// default true
    public bool? AutoBackupLuaBeforeOverwrite { get; set; } // default true

    // ── Downloads & Queue Behavior ───────────────────────────────────
    public string? DownloadsDirectory { get; set; }     // default ~/Downloads/LuaRepaks
    public string? TorrentsDirectory { get; set; }      // null => use DownloadsDirectory
    public string? TorrentClientMode { get; set; }      // "BuiltIn" | "SystemDefault" | "CustomExecutable" | "CopyOnly"
    public string? CustomTorrentClientPath { get; set; }
    public string? CustomTorrentClientArgs { get; set; }
    public bool? TorrentPromptFileSelection { get; set; }     // default true
    public bool? TorrentAutoSkipOptional { get; set; }        // default false
    public int? TorrentDefaultUploadLimitKBps { get; set; }   // default 0 (unlimited)
    public int? TorrentMaxConnectionsPerTorrent { get; set; } // default 60
    public int? TorrentListenPort { get; set; }               // default 0 (automatic)
    public bool? TorrentEnableDht { get; set; }               // default true
    public bool? TorrentEnableLpd { get; set; }               // default true
    public bool? TorrentEnablePortForwarding { get; set; }    // default true
    public bool? TorrentSeedOnComplete { get; set; }          // default false
    public string? SaveBackupsDirectory { get; set; }
    public List<string>? GameScanDirectories { get; set; }
    public List<string>? CustomCollections { get; set; }
    public Dictionary<string, GameUserMeta>? GameMetadata { get; set; }
    public bool? AutoCopyMagnetOnOpen { get; set; }     // default false
    public int? MaxConcurrentDownloads { get; set; }    // 1..8 (default 3)
    public int? SpeedLimitKBps { get; set; }            // 0 = unlimited
    public int? AutoDismissCompletedSeconds { get; set; }// 0 = instant, -1 = never, default 3
    public int? DownloadHistoryLimit { get; set; }      // 25..500 (default 100)
    public bool? AutoExtractArchives { get; set; }      // default false
    public string? PreferredManifestSource { get; set; }// "Auto" | "Ryuu" | "Sushi" | "Skyflare" | "TwentyTwo Cloud" | "Sadie (Morrenus)"

    // ── FitGirl Repacks & blazturk/fitgirl-repacks-api ───────────────
    public string? FitGirlProviderMode { get; set; }    // "Native" | "ApiServer" | "Hybrid" (default "Hybrid")
    public string? FitGirlApiBaseUrl { get; set; }      // default "http://localhost:5000" (blazturk/fitgirl-repacks-api)
    public string? FitGirlSiteBaseUrl { get; set; }     // default "https://fitgirl-repacks.site"
    public string? FitGirlPreferredDownload { get; set; }// "Magnet" | "Torrent" | "Direct" (default "Magnet")
    public string? FitGirlPreferredTracker { get; set; }// "Any" | "1337x" | "RuTor" (default "1337x")
    public string? FitGirlPreferredHoster { get; set; } // "Any" | "FuckingFast" | "DataNodes" | "MultiUpload"
    public bool? FitGirlIncludeEmulated { get; set; }   // default true
    public bool? FitGirlIncludeUpdates { get; set; }    // default false
    public bool? FitGirlHideNsfw { get; set; }          // default false
    public bool? FitGirlAutoMatchSteamGames { get; set; }// default true
    public int? FitGirlCacheMinutes { get; set; }       // 0..120 (default 15)
    public List<CustomRepackSource>? CustomSources { get; set; }
    public List<SavedRepackEntry>? SavedRepacks { get; set; }

    // ── Notifications & Toasts ───────────────────────────────────────
    public bool? EnableToasts { get; set; }             // default true
    public string? ToastPosition { get; set; }          // "BottomRight" | "BottomLeft" | "TopRight" | "TopLeft"
    public int? ToastDurationSeconds { get; set; }      // 2..10 (default 3)
    public bool? NotifyDownloadComplete { get; set; }   // default true
    public bool? NotifyDownloadFailed { get; set; }     // default true
    public bool? NotifyRepackFetched { get; set; }      // default true
    public bool? NotifyPluginUpdates { get; set; }      // default true
    public bool? EnableTrayBalloons { get; set; }       // default true

    // ── Network & Privacy ────────────────────────────────────────────
    public string? CustomProxyUrl { get; set; }         // e.g. http://127.0.0.1:7890
    public string? CustomUserAgent { get; set; }
    public int? HttpTimeoutSeconds { get; set; }        // 10..120 (default 30)
    public bool? EnableAnonymousAnalytics { get; set; } // default true (opt-out available)
}

public class SettingsService
{
    public static string DataDir => AppPaths.DataDir;
    private readonly string _dataDir;
    private string FilePath => Path.Combine(_dataDir, "settings.json");
    private string TmpPath => FilePath + ".tmp";
    private string BakPath => FilePath + ".bak";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private AppSettings _settings = new();

    /// <summary>Fired whenever any setting changes so listeners (ThemeService, MainWindow, etc.) can live-update.</summary>
    public event Action<string>? SettingChanged;

    public SettingsService() : this(null) { }

    internal SettingsService(string? customDataDir)
    {
        _dataDir = string.IsNullOrWhiteSpace(customDataDir) ? DataDir : customDataDir;
        Load();
    }

    // Helper for clean change notification + persistence
    private void Commit(string propertyName)
    {
        Save();
        SettingChanged?.Invoke(propertyName);
    }

    // ── Core Steam & LuaTools Settings ───────────────────────────────
    public string? SteamPathOverride
    {
        get => _settings.SteamPathOverride;
        set { _settings.SteamPathOverride = string.IsNullOrWhiteSpace(value) ? null : value; Commit(nameof(SteamPathOverride)); }
    }

    public string? SelectedMode
    {
        get => _settings.SelectedMode;
        set { _settings.SelectedMode = string.IsNullOrWhiteSpace(value) ? null : value; Commit(nameof(SelectedMode)); }
    }

    public bool AutoUpdateApps
    {
        get => _settings.AutoUpdateApps ?? true;
        set { _settings.AutoUpdateApps = value; Commit(nameof(AutoUpdateApps)); }
    }

    public bool DonateKeys
    {
        get => _settings.DonateKeys ?? true;
        set { _settings.DonateKeys = value; Commit(nameof(DonateKeys)); }
    }

    public int ManagePageSize
    {
        get => _settings.ManagePageSize ?? 24;
        set { _settings.ManagePageSize = value; Commit(nameof(ManagePageSize)); }
    }

    public int FixesPageSize
    {
        get => _settings.FixesPageSize ?? 24;
        set { _settings.FixesPageSize = value; Commit(nameof(FixesPageSize)); }
    }

    public int BuildsPageSize
    {
        get => _settings.BuildsPageSize ?? 10;
        set { _settings.BuildsPageSize = value; Commit(nameof(BuildsPageSize)); }
    }

    public int CataloguePageSize
    {
        get => _settings.CataloguePageSize ?? 20;
        set { _settings.CataloguePageSize = Math.Clamp(value, 5, 50); Commit(nameof(CataloguePageSize)); }
    }

    public string? Language
    {
        get => _settings.Language;
        set { _settings.Language = string.IsNullOrWhiteSpace(value) ? null : value; Commit(nameof(Language)); }
    }

    public string? HubcapApiKey
    {
        get => _settings.HubcapApiKey;
        set { _settings.HubcapApiKey = string.IsNullOrWhiteSpace(value) ? null : value; Commit(nameof(HubcapApiKey)); }
    }

    public bool StartWithWindows
    {
        get => _settings.StartWithWindows ?? false;
        set { _settings.StartWithWindows = value; Commit(nameof(StartWithWindows)); }
    }

    public bool MinimizeToTray
    {
        get => _settings.MinimizeToTray ?? false;
        set { _settings.MinimizeToTray = value; Commit(nameof(MinimizeToTray)); }
    }

    public bool FastFetch
    {
        get => _settings.FastFetch ?? false;
        set { _settings.FastFetch = value; Commit(nameof(FastFetch)); }
    }

    public string DnsMode
    {
        get => _settings.DnsMode is "Always" or "Never" ? _settings.DnsMode : "Auto";
        set { _settings.DnsMode = value; Commit(nameof(DnsMode)); }
    }

    // ── Appearance & Theme Customization ─────────────────────────────
    public string ThemePresetId
    {
        get => string.IsNullOrWhiteSpace(_settings.ThemePresetId) ? "hydra-obsidian" : _settings.ThemePresetId!;
        set { _settings.ThemePresetId = string.IsNullOrWhiteSpace(value) ? "hydra-obsidian" : value; Commit(nameof(ThemePresetId)); }
    }

    public string? AccentColorOverride
    {
        get => _settings.AccentColorOverride;
        set { _settings.AccentColorOverride = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(AccentColorOverride)); }
    }

    public string? SecondaryAccentOverride
    {
        get => _settings.SecondaryAccentOverride;
        set { _settings.SecondaryAccentOverride = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(SecondaryAccentOverride)); }
    }

    public string? BackgroundOverride
    {
        get => _settings.BackgroundOverride;
        set { _settings.BackgroundOverride = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(BackgroundOverride)); }
    }

    public string? SidebarOverride
    {
        get => _settings.SidebarOverride;
        set { _settings.SidebarOverride = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(SidebarOverride)); }
    }

    public string? SurfaceOverride
    {
        get => _settings.SurfaceOverride;
        set { _settings.SurfaceOverride = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(SurfaceOverride)); }
    }

    public string WindowBackdrop
    {
        get => _settings.WindowBackdrop is "Mica" or "Acrylic" or "Tabbed" or "None" ? _settings.WindowBackdrop : "None";
        set { _settings.WindowBackdrop = value; Commit(nameof(WindowBackdrop)); }
    }

    public string UiDensity
    {
        get => _settings.UiDensity is "Compact" or "Spacious" ? _settings.UiDensity : "Comfortable";
        set { _settings.UiDensity = value; Commit(nameof(UiDensity)); }
    }

    public int CardCornerRadius
    {
        get => Math.Clamp(_settings.CardCornerRadius ?? 8, 2, 18);
        set { _settings.CardCornerRadius = Math.Clamp(value, 2, 18); Commit(nameof(CardCornerRadius)); }
    }

    public int FontScalePercent
    {
        get => Math.Clamp(_settings.FontScalePercent ?? 100, 85, 125);
        set { _settings.FontScalePercent = Math.Clamp(value, 85, 125); Commit(nameof(FontScalePercent)); }
    }

    public int SidebarWidth
    {
        get => Math.Clamp(_settings.SidebarWidth ?? 236, 180, 320);
        set { _settings.SidebarWidth = Math.Clamp(value, 180, 320); Commit(nameof(SidebarWidth)); }
    }

    public bool ShowSidebarQuickLibrary
    {
        get => _settings.ShowSidebarQuickLibrary ?? true;
        set { _settings.ShowSidebarQuickLibrary = value; Commit(nameof(ShowSidebarQuickLibrary)); }
    }

    public bool ShowHomeHeroBanner
    {
        get => _settings.ShowHomeHeroBanner ?? true;
        set { _settings.ShowHomeHeroBanner = value; Commit(nameof(ShowHomeHeroBanner)); }
    }

    public bool ShowHomeDropZone
    {
        get => _settings.ShowHomeDropZone ?? true;
        set { _settings.ShowHomeDropZone = value; Commit(nameof(ShowHomeDropZone)); }
    }

    public bool EnableBlurEffects
    {
        get => _settings.EnableBlurEffects ?? true;
        set { _settings.EnableBlurEffects = value; Commit(nameof(EnableBlurEffects)); }
    }

    public bool ReduceAnimations
    {
        get => _settings.ReduceAnimations ?? false;
        set { _settings.ReduceAnimations = value; Commit(nameof(ReduceAnimations)); }
    }

    public bool ShowCardBadges
    {
        get => _settings.ShowCardBadges ?? true;
        set { _settings.ShowCardBadges = value; Commit(nameof(ShowCardBadges)); }
    }

    public bool ShowReleaseDatesOnCards
    {
        get => _settings.ShowReleaseDatesOnCards ?? true;
        set { _settings.ShowReleaseDatesOnCards = value; Commit(nameof(ShowReleaseDatesOnCards)); }
    }

    public bool ShowAppIdsOnCards
    {
        get => _settings.ShowAppIdsOnCards ?? true;
        set { _settings.ShowAppIdsOnCards = value; Commit(nameof(ShowAppIdsOnCards)); }
    }

    public string LibraryViewMode
    {
        get => _settings.LibraryViewMode is "Wide" or "List" ? _settings.LibraryViewMode : "Poster";
        set { _settings.LibraryViewMode = value; Commit(nameof(LibraryViewMode)); }
    }

    public string DefaultLibrarySort
    {
        get => string.IsNullOrWhiteSpace(_settings.DefaultLibrarySort) ? "Recently added" : _settings.DefaultLibrarySort!;
        set { _settings.DefaultLibrarySort = value; Commit(nameof(DefaultLibrarySort)); }
    }

    public bool HideAdultContentByDefault
    {
        get => _settings.HideAdultContentByDefault ?? false;
        set { _settings.HideAdultContentByDefault = value; Commit(nameof(HideAdultContentByDefault)); }
    }

    // ── Startup & Window Behavior ────────────────────────────────────
    public string StartupPage
    {
        get => _settings.StartupPage is "Catalogue" or "Library" or "Downloads" or "Settings" ? _settings.StartupPage : "Home";
        set { _settings.StartupPage = value; Commit(nameof(StartupPage)); }
    }

    public bool LaunchMinimized
    {
        get => _settings.LaunchMinimized ?? false;
        set { _settings.LaunchMinimized = value; Commit(nameof(LaunchMinimized)); }
    }

    public bool HideToTrayOnGameLaunch
    {
        get => _settings.HideToTrayOnGameLaunch ?? false;
        set { _settings.HideToTrayOnGameLaunch = value; Commit(nameof(HideToTrayOnGameLaunch)); }
    }

    public bool ConfirmBeforeExit
    {
        get => _settings.ConfirmBeforeExit ?? false;
        set { _settings.ConfirmBeforeExit = value; Commit(nameof(ConfirmBeforeExit)); }
    }

    public bool ConfirmDestructiveActions
    {
        get => _settings.ConfirmDestructiveActions ?? true;
        set { _settings.ConfirmDestructiveActions = value; Commit(nameof(ConfirmDestructiveActions)); }
    }

    public bool RememberWindowBounds
    {
        get => _settings.RememberWindowBounds ?? true;
        set { _settings.RememberWindowBounds = value; Commit(nameof(RememberWindowBounds)); }
    }

    public (double? Width, double? Height, double? Left, double? Top, bool Maximized) GetWindowBounds() =>
        (_settings.WindowWidth, _settings.WindowHeight, _settings.WindowLeft, _settings.WindowTop, _settings.WindowMaximized ?? false);

    public void SaveWindowBounds(double width, double height, double left, double top, bool maximized)
    {
        _settings.WindowWidth = width;
        _settings.WindowHeight = height;
        _settings.WindowLeft = left;
        _settings.WindowTop = top;
        _settings.WindowMaximized = maximized;
        Save();
    }

    public bool AutoScanLibraryOnStartup
    {
        get => _settings.AutoScanLibraryOnStartup ?? true;
        set { _settings.AutoScanLibraryOnStartup = value; Commit(nameof(AutoScanLibraryOnStartup)); }
    }

    public bool CheckLaunchDriftOnStartup
    {
        get => _settings.CheckLaunchDriftOnStartup ?? true;
        set { _settings.CheckLaunchDriftOnStartup = value; Commit(nameof(CheckLaunchDriftOnStartup)); }
    }

    public bool AutoBackupLuaBeforeOverwrite
    {
        get => _settings.AutoBackupLuaBeforeOverwrite ?? true;
        set { _settings.AutoBackupLuaBeforeOverwrite = value; Commit(nameof(AutoBackupLuaBeforeOverwrite)); }
    }

    // ── Downloads & Queue Behavior ───────────────────────────────────
    public static string DefaultDownloadsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "LuaRepaks");

    public string DownloadsDirectory
    {
        get => string.IsNullOrWhiteSpace(_settings.DownloadsDirectory) ? DefaultDownloadsPath : _settings.DownloadsDirectory!;
        set { _settings.DownloadsDirectory = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(DownloadsDirectory)); }
    }

    public string? TorrentsDirectory
    {
        get => _settings.TorrentsDirectory;
        set { _settings.TorrentsDirectory = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(TorrentsDirectory)); }
    }

    public string EffectiveTorrentsDirectory =>
        string.IsNullOrWhiteSpace(_settings.TorrentsDirectory) ? DownloadsDirectory : _settings.TorrentsDirectory!;

    public string TorrentClientMode
    {
        get => _settings.TorrentClientMode is "SystemDefault" or "CustomExecutable" or "CopyOnly"
            ? _settings.TorrentClientMode : "BuiltIn";
        set { _settings.TorrentClientMode = value; Commit(nameof(TorrentClientMode)); }
    }

    public bool TorrentPromptFileSelection
    {
        get => _settings.TorrentPromptFileSelection ?? true;
        set { _settings.TorrentPromptFileSelection = value; Commit(nameof(TorrentPromptFileSelection)); }
    }

    public bool TorrentAutoSkipOptional
    {
        get => _settings.TorrentAutoSkipOptional ?? false;
        set { _settings.TorrentAutoSkipOptional = value; Commit(nameof(TorrentAutoSkipOptional)); }
    }

    public int TorrentDefaultUploadLimitKBps
    {
        get => Math.Max(0, _settings.TorrentDefaultUploadLimitKBps ?? 0);
        set { _settings.TorrentDefaultUploadLimitKBps = Math.Max(0, value); Commit(nameof(TorrentDefaultUploadLimitKBps)); }
    }

    public int TorrentMaxConnectionsPerTorrent
    {
        get => Math.Clamp(_settings.TorrentMaxConnectionsPerTorrent ?? 60, 10, 300);
        set { _settings.TorrentMaxConnectionsPerTorrent = Math.Clamp(value, 10, 300); Commit(nameof(TorrentMaxConnectionsPerTorrent)); }
    }

    public int TorrentListenPort
    {
        get => Math.Clamp(_settings.TorrentListenPort ?? 0, 0, 65535);
        set { _settings.TorrentListenPort = Math.Clamp(value, 0, 65535); Commit(nameof(TorrentListenPort)); }
    }

    public bool TorrentEnableDht
    {
        get => _settings.TorrentEnableDht ?? true;
        set { _settings.TorrentEnableDht = value; Commit(nameof(TorrentEnableDht)); }
    }

    public bool TorrentEnableLpd
    {
        get => _settings.TorrentEnableLpd ?? true;
        set { _settings.TorrentEnableLpd = value; Commit(nameof(TorrentEnableLpd)); }
    }

    public bool TorrentEnablePortForwarding
    {
        get => _settings.TorrentEnablePortForwarding ?? true;
        set { _settings.TorrentEnablePortForwarding = value; Commit(nameof(TorrentEnablePortForwarding)); }
    }

    public bool TorrentSeedOnComplete
    {
        get => _settings.TorrentSeedOnComplete ?? false;
        set { _settings.TorrentSeedOnComplete = value; Commit(nameof(TorrentSeedOnComplete)); }
    }

    public string SaveBackupsDirectory
    {
        get => string.IsNullOrWhiteSpace(_settings.SaveBackupsDirectory) ? AppPaths.DefaultSaveBackupsDir : _settings.SaveBackupsDirectory!;
        set { _settings.SaveBackupsDirectory = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(SaveBackupsDirectory)); }
    }

    public List<string> GetGameScanDirectories() => (_settings.GameScanDirectories ?? []).ToList();

    public void SaveGameScanDirectories(IEnumerable<string> dirs)
    {
        _settings.GameScanDirectories = dirs.Where(d => !string.IsNullOrWhiteSpace(d))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Commit(nameof(GetGameScanDirectories));
    }

    public List<string> GetCustomCollections() => (_settings.CustomCollections ?? ["Favorites", "Co-op", "To Finish"]).ToList();

    public void SaveCustomCollections(IEnumerable<string> collections)
    {
        _settings.CustomCollections = collections.Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Commit(nameof(GetCustomCollections));
    }

    public GameUserMeta GetGameMeta(string key)
    {
        if (_settings.GameMetadata is not null && _settings.GameMetadata.TryGetValue(key, out var m))
            return m;
        return new GameUserMeta();
    }

    public void UpdateGameMeta(string key, Action<GameUserMeta> mutate)
    {
        _settings.GameMetadata ??= new(StringComparer.OrdinalIgnoreCase);
        if (!_settings.GameMetadata.TryGetValue(key, out var meta))
        {
            meta = new GameUserMeta();
            _settings.GameMetadata[key] = meta;
        }
        mutate(meta);
        Commit(nameof(GetGameMeta));
    }

    public string? CustomTorrentClientPath
    {
        get => _settings.CustomTorrentClientPath;
        set { _settings.CustomTorrentClientPath = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(CustomTorrentClientPath)); }
    }

    public string CustomTorrentClientArgs
    {
        get => string.IsNullOrWhiteSpace(_settings.CustomTorrentClientArgs) ? "\"{uri}\"" : _settings.CustomTorrentClientArgs!;
        set { _settings.CustomTorrentClientArgs = string.IsNullOrWhiteSpace(value) ? null : value; Commit(nameof(CustomTorrentClientArgs)); }
    }

    public bool AutoCopyMagnetOnOpen
    {
        get => _settings.AutoCopyMagnetOnOpen ?? false;
        set { _settings.AutoCopyMagnetOnOpen = value; Commit(nameof(AutoCopyMagnetOnOpen)); }
    }

    public int MaxConcurrentDownloads
    {
        get => Math.Clamp(_settings.MaxConcurrentDownloads ?? 3, 1, 8);
        set { _settings.MaxConcurrentDownloads = Math.Clamp(value, 1, 8); Commit(nameof(MaxConcurrentDownloads)); }
    }

    public int SpeedLimitKBps
    {
        get => Math.Max(0, _settings.SpeedLimitKBps ?? 0);
        set { _settings.SpeedLimitKBps = Math.Max(0, value); Commit(nameof(SpeedLimitKBps)); }
    }

    public int AutoDismissCompletedSeconds
    {
        get => _settings.AutoDismissCompletedSeconds ?? 3;
        set { _settings.AutoDismissCompletedSeconds = value; Commit(nameof(AutoDismissCompletedSeconds)); }
    }

    public int DownloadHistoryLimit
    {
        get => Math.Clamp(_settings.DownloadHistoryLimit ?? 100, 10, 500);
        set { _settings.DownloadHistoryLimit = Math.Clamp(value, 10, 500); Commit(nameof(DownloadHistoryLimit)); }
    }

    public bool AutoExtractArchives
    {
        get => _settings.AutoExtractArchives ?? false;
        set { _settings.AutoExtractArchives = value; Commit(nameof(AutoExtractArchives)); }
    }

    public string PreferredManifestSource
    {
        get => string.IsNullOrWhiteSpace(_settings.PreferredManifestSource) ? "Auto" : _settings.PreferredManifestSource!;
        set { _settings.PreferredManifestSource = value; Commit(nameof(PreferredManifestSource)); }
    }

    // ── FitGirl Repacks & blazturk/fitgirl-repacks-api ───────────────
    public string FitGirlProviderMode
    {
        get => _settings.FitGirlProviderMode is "Native" or "ApiServer" ? _settings.FitGirlProviderMode : "Hybrid";
        set { _settings.FitGirlProviderMode = value; Commit(nameof(FitGirlProviderMode)); }
    }

    public string FitGirlApiBaseUrl
    {
        get => string.IsNullOrWhiteSpace(_settings.FitGirlApiBaseUrl) ? "http://localhost:5000" : _settings.FitGirlApiBaseUrl!.TrimEnd('/');
        set { _settings.FitGirlApiBaseUrl = string.IsNullOrWhiteSpace(value) ? null : value.Trim().TrimEnd('/'); Commit(nameof(FitGirlApiBaseUrl)); }
    }

    public string FitGirlSiteBaseUrl
    {
        get => string.IsNullOrWhiteSpace(_settings.FitGirlSiteBaseUrl) ? "https://fitgirl-repacks.site" : _settings.FitGirlSiteBaseUrl!.TrimEnd('/');
        set { _settings.FitGirlSiteBaseUrl = string.IsNullOrWhiteSpace(value) ? null : value.Trim().TrimEnd('/'); Commit(nameof(FitGirlSiteBaseUrl)); }
    }

    public string FitGirlPreferredDownload
    {
        get => _settings.FitGirlPreferredDownload is "Torrent" or "Direct" ? _settings.FitGirlPreferredDownload : "Magnet";
        set { _settings.FitGirlPreferredDownload = value; Commit(nameof(FitGirlPreferredDownload)); }
    }

    public string FitGirlPreferredTracker
    {
        get => _settings.FitGirlPreferredTracker is "RuTor" or "Any" ? _settings.FitGirlPreferredTracker : "1337x";
        set { _settings.FitGirlPreferredTracker = value; Commit(nameof(FitGirlPreferredTracker)); }
    }

    public string FitGirlPreferredHoster
    {
        get => _settings.FitGirlPreferredHoster is "FuckingFast" or "DataNodes" or "MultiUpload" ? _settings.FitGirlPreferredHoster : "Any";
        set { _settings.FitGirlPreferredHoster = value; Commit(nameof(FitGirlPreferredHoster)); }
    }

    public bool FitGirlIncludeEmulated
    {
        get => _settings.FitGirlIncludeEmulated ?? true;
        set { _settings.FitGirlIncludeEmulated = value; Commit(nameof(FitGirlIncludeEmulated)); }
    }

    public bool FitGirlIncludeUpdates
    {
        get => _settings.FitGirlIncludeUpdates ?? false;
        set { _settings.FitGirlIncludeUpdates = value; Commit(nameof(FitGirlIncludeUpdates)); }
    }

    public bool FitGirlHideNsfw
    {
        get => _settings.FitGirlHideNsfw ?? false;
        set { _settings.FitGirlHideNsfw = value; Commit(nameof(FitGirlHideNsfw)); }
    }

    public bool FitGirlAutoMatchSteamGames
    {
        get => _settings.FitGirlAutoMatchSteamGames ?? true;
        set { _settings.FitGirlAutoMatchSteamGames = value; Commit(nameof(FitGirlAutoMatchSteamGames)); }
    }

    public int FitGirlCacheMinutes
    {
        get => Math.Clamp(_settings.FitGirlCacheMinutes ?? 15, 0, 120);
        set { _settings.FitGirlCacheMinutes = Math.Clamp(value, 0, 120); Commit(nameof(FitGirlCacheMinutes)); }
    }

    public List<CustomRepackSource> GetCustomSources() =>
        (_settings.CustomSources ?? []).Select(s => new CustomRepackSource
        {
            Id = s.Id, Name = s.Name, Url = s.Url, Enabled = s.Enabled,
            ItemCount = s.ItemCount, LastSynced = s.LastSynced, LastError = s.LastError,
        }).ToList();

    public void SaveCustomSources(IEnumerable<CustomRepackSource> sources)
    {
        _settings.CustomSources = sources.ToList();
        Commit(nameof(GetCustomSources));
    }

    public List<SavedRepackEntry> GetSavedRepacks() =>
        (_settings.SavedRepacks ?? []).ToList();

    public void SaveRepacks(IEnumerable<SavedRepackEntry> repacks)
    {
        _settings.SavedRepacks = repacks.ToList();
        Commit(nameof(GetSavedRepacks));
    }

    public void AddOrUpdateSavedRepack(SavedRepackEntry entry)
    {
        var list = GetSavedRepacks();
        int idx = list.FindIndex(r => string.Equals(r.Id, entry.Id, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) list[idx] = entry;
        else list.Insert(0, entry);
        SaveRepacks(list);
    }

    // ── Notifications & Toasts ───────────────────────────────────────
    public bool EnableToasts
    {
        get => _settings.EnableToasts ?? true;
        set { _settings.EnableToasts = value; Commit(nameof(EnableToasts)); }
    }

    public string ToastPosition
    {
        get => _settings.ToastPosition is "BottomLeft" or "TopRight" or "TopLeft" ? _settings.ToastPosition : "BottomRight";
        set { _settings.ToastPosition = value; Commit(nameof(ToastPosition)); }
    }

    public int ToastDurationSeconds
    {
        get => Math.Clamp(_settings.ToastDurationSeconds ?? 3, 2, 10);
        set { _settings.ToastDurationSeconds = Math.Clamp(value, 2, 10); Commit(nameof(ToastDurationSeconds)); }
    }

    public bool NotifyDownloadComplete
    {
        get => _settings.NotifyDownloadComplete ?? true;
        set { _settings.NotifyDownloadComplete = value; Commit(nameof(NotifyDownloadComplete)); }
    }

    public bool NotifyDownloadFailed
    {
        get => _settings.NotifyDownloadFailed ?? true;
        set { _settings.NotifyDownloadFailed = value; Commit(nameof(NotifyDownloadFailed)); }
    }

    public bool NotifyRepackFetched
    {
        get => _settings.NotifyRepackFetched ?? true;
        set { _settings.NotifyRepackFetched = value; Commit(nameof(NotifyRepackFetched)); }
    }

    public bool NotifyPluginUpdates
    {
        get => _settings.NotifyPluginUpdates ?? true;
        set { _settings.NotifyPluginUpdates = value; Commit(nameof(NotifyPluginUpdates)); }
    }

    public bool EnableTrayBalloons
    {
        get => _settings.EnableTrayBalloons ?? true;
        set { _settings.EnableTrayBalloons = value; Commit(nameof(EnableTrayBalloons)); }
    }

    // ── Network & Privacy ────────────────────────────────────────────
    public string? CustomProxyUrl
    {
        get => _settings.CustomProxyUrl;
        set { _settings.CustomProxyUrl = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(CustomProxyUrl)); }
    }

    public string? CustomUserAgent
    {
        get => _settings.CustomUserAgent;
        set { _settings.CustomUserAgent = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Commit(nameof(CustomUserAgent)); }
    }

    public int HttpTimeoutSeconds
    {
        get => Math.Clamp(_settings.HttpTimeoutSeconds ?? 30, 10, 120);
        set { _settings.HttpTimeoutSeconds = Math.Clamp(value, 10, 120); Commit(nameof(HttpTimeoutSeconds)); }
    }

    public bool EnableAnonymousAnalytics
    {
        get => _settings.EnableAnonymousAnalytics ?? true;
        set { _settings.EnableAnonymousAnalytics = value; Commit(nameof(EnableAnonymousAnalytics)); }
    }

    // ── Export / Import / Reset ──────────────────────────────────────
    public string ExportToJson() => JsonSerializer.Serialize(_settings, JsonOptions);

    public bool ImportFromJson(string json)
    {
        try
        {
            var imported = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (imported is null) return false;
            // Preserve sensitive Hubcap key if the imported file omitted it
            imported.HubcapApiKey ??= _settings.HubcapApiKey;
            _settings = imported;
            Commit("*");
            return true;
        }
        catch { return false; }
    }

    public void ResetToDefaults(bool keepAccountAndSteam = true)
    {
        string? steam = keepAccountAndSteam ? _settings.SteamPathOverride : null;
        string? mode = keepAccountAndSteam ? _settings.SelectedMode : null;
        string? hubcap = keepAccountAndSteam ? _settings.HubcapApiKey : null;
        var saved = keepAccountAndSteam ? _settings.SavedRepacks : null;

        _settings = new AppSettings
        {
            SteamPathOverride = steam,
            SelectedMode = mode,
            HubcapApiKey = hubcap,
            SavedRepacks = saved,
        };
        Commit("*");
    }

    // ── Persistence ──────────────────────────────────────────────────
    private void Load()
    {
        if (TryLoad(FilePath)) return;
        PreserveCorrupt(FilePath);
        if (TryLoad(BakPath)) return;
        _settings = new AppSettings();
    }

    private bool TryLoad(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            if (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions) is { } loaded)
            {
                _settings = loaded;
                return true;
            }
        }
        catch { /* missing / truncated / invalid JSON */ }
        return false;
    }

    private static void PreserveCorrupt(string path)
    {
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length > 0)
                File.Move(path, path + ".corrupt", overwrite: true);
        }
        catch { }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(_dataDir);
            string json = JsonSerializer.Serialize(_settings, JsonOptions);
            File.WriteAllText(TmpPath, json);
            try { if (File.Exists(FilePath)) File.Copy(FilePath, BakPath, overwrite: true); } catch { }
            File.Move(TmpPath, FilePath, overwrite: true);
        }
        catch { /* best effort in test/sandboxed environments */ }
    }
}
