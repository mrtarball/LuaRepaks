using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using Microsoft.Win32;

namespace LuaToolsGui.ViewModels;

public record LanguageOption(string Display, string? Tag);
public record DnsModeOption(string Display, string Tag);

public partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly ThemeService _themes;
    private readonly AuthService _auth;
    private readonly SteamService _steam;
    private readonly HubcapService _hubcap;
    private readonly UpdateService _updates;
    private readonly FitGirlService _fitgirl;
    private readonly CustomRepackSourceService _customSources;
    private readonly ToastService _toast;
    private readonly DiagnosticsLogService _diag;
    private readonly SaveBackupService _saveBackups;
    private readonly PlaytimeTrackerService _playtime;
    private readonly ManageViewModel _manage;

    // ── Active Settings Category Tab (Hydra 2-column Settings) ───────
    [ObservableProperty] private string _activeSection = "General";
    private bool _diagnosticsDirty = true;
    private DateTime _lastHubcapRefreshUtc = DateTime.MinValue;
    private DateTime _lastStorageRefreshUtc = DateTime.MinValue;

    partial void OnActiveSectionChanged(string value)
    {
        if (value == "Storage" && DateTime.UtcNow - _lastStorageRefreshUtc > TimeSpan.FromSeconds(15))
        {
            _lastStorageRefreshUtc = DateTime.UtcNow;
            _ = RefreshStorageStatsAsync();
        }
        else if (value == "Network" && _diagnosticsDirty)
        {
            _diagnosticsDirty = false;
            RebuildFilteredDiagnostics();
        }
    }

    [RelayCommand] private void SelectSection(string section) => ActiveSection = section;

    // ── Account ──────────────────────────────────────────────────────
    [ObservableProperty] private string? _displayName;
    [ObservableProperty] private string? _email;
    [ObservableProperty] private string? _avatarUrl;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRealUser))]
    private bool _isGuest = true;
    public bool IsRealUser => !IsGuest;

    [ObservableProperty] private string? _loginRequiredMessage;
    [RelayCommand] private void DismissLoginRequired() => LoginRequiredMessage = null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBotLinkBanner))]
    private bool _isBotProvisioned;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBotLinkBanner))]
    private bool _botBannerDismissed;
    public bool ShowBotLinkBanner => false;

    [ObservableProperty] private string _codeInput = "";
    [ObservableProperty][NotifyPropertyChangedFor(nameof(CanRedeemCode))] private bool _isRedeemingCode;
    [ObservableProperty] private string? _codeError;
    public bool CanRedeemCode => !IsRedeemingCode;

    // ── General & Startup Behavior ───────────────────────────────────
    private const string RunKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "LuaRepaks";

    [ObservableProperty] private string _downloadsDirectory = "";
    [ObservableProperty] private string _torrentsDirectory = "";
    [ObservableProperty] private string _startupPage = "Home";
    public IReadOnlyList<string> StartupPageOptions { get; } = ["Home", "Catalogue", "Library", "Downloads", "Settings"];

    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _launchMinimized;
    [ObservableProperty] private bool _minimizeToTray;
    [ObservableProperty] private bool _hideToTrayOnGameLaunch;
    [ObservableProperty] private bool _rememberWindowBounds;
    [ObservableProperty] private bool _confirmBeforeExit;
    [ObservableProperty] private bool _confirmDestructiveActions;

    partial void OnStartupPageChanged(string value) { if (!_isInitializing) _settings.StartupPage = value; }
    partial void OnLaunchMinimizedChanged(bool value) { if (!_isInitializing) _settings.LaunchMinimized = value; }
    partial void OnHideToTrayOnGameLaunchChanged(bool value) { if (!_isInitializing) _settings.HideToTrayOnGameLaunch = value; }
    partial void OnRememberWindowBoundsChanged(bool value) { if (!_isInitializing) _settings.RememberWindowBounds = value; }
    partial void OnConfirmBeforeExitChanged(bool value) { if (!_isInitializing) _settings.ConfirmBeforeExit = value; }
    partial void OnConfirmDestructiveActionsChanged(bool value) { if (!_isInitializing) _settings.ConfirmDestructiveActions = value; }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_isInitializing) return;
        _settings.StartWithWindows = value;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null) return;
            if (value) key.SetValue(RunValueName, $"\"{Environment.ProcessPath}\" --minimized");
            else key.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
        catch { }
    }

    partial void OnMinimizeToTrayChanged(bool value)
    {
        if (_isInitializing) return;
        _settings.MinimizeToTray = value;
        if (!value) RequestShowWindow?.Invoke();
    }

    // ── Appearance & Themes ──────────────────────────────────────────
    public ObservableCollection<ThemeDefinition> Themes { get; } = [];
    public IReadOnlyList<AccentSwatch> AccentSwatches => ThemeService.AccentSwatches;

    [ObservableProperty] private string _activeThemeId = "hydra-obsidian";
    [ObservableProperty] private string _accentOverrideInput = "";
    [ObservableProperty] private string _secondaryAccentOverrideInput = "";
    [ObservableProperty] private string _backgroundOverrideInput = "";
    [ObservableProperty] private string _sidebarOverrideInput = "";
    [ObservableProperty] private string _surfaceOverrideInput = "";

    // Interactive Visual HSV Color Picker & Theme Share Codes
    public IReadOnlyList<string> ColorPickerTargets { get; } = ["Primary Accent", "Secondary Accent", "Canvas Background", "Sidebar Background", "Card Surface"];
    [ObservableProperty] private string _selectedColorPickerTarget = "Primary Accent";
    [ObservableProperty] private string _livePickerHex = "#10B981";
    [ObservableProperty] private string _shareableThemeCodeInput = "";

    partial void OnSelectedColorPickerTargetChanged(string value)
    {
        var eff = _themes.ResolveEffectiveTheme();
        LivePickerHex = value switch
        {
            "Secondary Accent" => eff.SecondaryAccent,
            "Canvas Background" => eff.AppBackground,
            "Sidebar Background" => eff.SidebarBackground,
            "Card Surface" => eff.Surface,
            _ => eff.Accent,
        };
    }

    partial void OnLivePickerHexChanged(string value)
    {
        if (_isInitializing || !ThemeService.IsValidHex(value)) return;
        switch (SelectedColorPickerTarget)
        {
            case "Secondary Accent":
                SecondaryAccentOverrideInput = value;
                _settings.SecondaryAccentOverride = value;
                break;
            case "Canvas Background":
                BackgroundOverrideInput = value;
                _settings.BackgroundOverride = value;
                break;
            case "Sidebar Background":
                SidebarOverrideInput = value;
                _settings.SidebarOverride = value;
                break;
            case "Card Surface":
                SurfaceOverrideInput = value;
                _settings.SurfaceOverride = value;
                break;
            default:
                AccentOverrideInput = value;
                _settings.AccentColorOverride = value;
                break;
        }
        _themes.ApplyCurrentTheme();
    }

    // Custom Theme Studio inputs
    [ObservableProperty] private string _newThemeName = "My Custom Theme";
    [ObservableProperty] private string _newThemeBg = "#111216";
    [ObservableProperty] private string _newThemeSidebar = "#0B0C0F";
    [ObservableProperty] private string _newThemeSurface = "#191B22";
    [ObservableProperty] private string _newThemeAccent = "#10B981";
    [ObservableProperty] private string _newThemeSecondary = "#38BDF8";

    public IReadOnlyList<string> WindowBackdropOptions { get; } = ["None", "Mica", "Acrylic", "Tabbed"];
    public IReadOnlyList<string> UiDensityOptions { get; } = ["Compact", "Comfortable", "Spacious"];

    [ObservableProperty] private string _windowBackdrop = "None";
    [ObservableProperty] private string _uiDensity = "Comfortable";
    [ObservableProperty] private int _cardCornerRadius = 8;
    [ObservableProperty] private int _fontScalePercent = 100;
    [ObservableProperty] private int _sidebarWidth = 236;
    [ObservableProperty] private bool _showSidebarQuickLibrary = true;
    [ObservableProperty] private bool _showHomeHeroBanner = true;
    [ObservableProperty] private bool _showHomeDropZone = true;
    [ObservableProperty] private bool _enableBlurEffects = true;
    [ObservableProperty] private bool _reduceAnimations;

    partial void OnWindowBackdropChanged(string value) { if (!_isInitializing) { _settings.WindowBackdrop = value; _themes.ApplyCurrentTheme(); } }
    partial void OnUiDensityChanged(string value) { if (!_isInitializing) { _settings.UiDensity = value; _themes.ApplyCurrentTheme(); } }
    partial void OnCardCornerRadiusChanged(int value) { if (!_isInitializing) { _settings.CardCornerRadius = value; _themes.ApplyCurrentTheme(); } }
    partial void OnFontScalePercentChanged(int value) { if (!_isInitializing) { _settings.FontScalePercent = value; _themes.ApplyCurrentTheme(); } }
    partial void OnSidebarWidthChanged(int value) { if (!_isInitializing) _settings.SidebarWidth = value; }
    partial void OnShowSidebarQuickLibraryChanged(bool value) { if (!_isInitializing) _settings.ShowSidebarQuickLibrary = value; }
    partial void OnShowHomeHeroBannerChanged(bool value) { if (!_isInitializing) _settings.ShowHomeHeroBanner = value; }
    partial void OnShowHomeDropZoneChanged(bool value) { if (!_isInitializing) _settings.ShowHomeDropZone = value; }
    partial void OnEnableBlurEffectsChanged(bool value) { if (!_isInitializing) _settings.EnableBlurEffects = value; }
    partial void OnReduceAnimationsChanged(bool value) { if (!_isInitializing) _settings.ReduceAnimations = value; }

    // ── Downloads & Queue ────────────────────────────────────────────
    public IReadOnlyList<string> TorrentClientModeOptions { get; } = ["BuiltIn", "SystemDefault", "CustomExecutable", "CopyOnly"];
    public IReadOnlyList<int> AutoDismissOptions { get; } = [0, 3, 10, -1];
    public IReadOnlyList<string> ManifestSourceOptions { get; } = ["Auto", "Ryuu", "Sushi", "Skyflare", "TwentyTwo Cloud", "Sadie (Morrenus)"];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBuiltInTorrentClient), nameof(IsCustomExecutableTorrentClient))]
    private string _torrentClientMode = "BuiltIn";
    public bool IsBuiltInTorrentClient => TorrentClientMode == "BuiltIn";
    public bool IsCustomExecutableTorrentClient => TorrentClientMode == "CustomExecutable";

    [ObservableProperty] private string _customTorrentClientPath = "";
    [ObservableProperty] private string _customTorrentClientArgs = "\"{uri}\"";
    [ObservableProperty] private bool _autoCopyMagnetOnOpen;
    [ObservableProperty] private bool _torrentPromptFileSelection = true;
    [ObservableProperty] private bool _torrentAutoSkipOptional;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TorrentUploadCapDisplayLabel))]
    private int _torrentDefaultUploadLimitKBps;
    public string TorrentUploadCapDisplayLabel => TorrentDefaultUploadLimitKBps <= 0
        ? "Unlimited"
        : TorrentDefaultUploadLimitKBps >= 1024
            ? $"{TorrentDefaultUploadLimitKBps / 1024.0:0.#} MB/s"
            : $"{TorrentDefaultUploadLimitKBps} KB/s";

    [ObservableProperty] private int _torrentMaxConnectionsPerTorrent = 60;
    [ObservableProperty] private int _torrentListenPort;
    [ObservableProperty] private bool _torrentEnableDht = true;
    [ObservableProperty] private bool _torrentEnableLpd = true;
    [ObservableProperty] private bool _torrentEnablePortForwarding = true;
    [ObservableProperty] private bool _torrentSeedOnComplete;
    [ObservableProperty] private int _maxConcurrentDownloads = 3;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpeedLimitDisplayLabel))]
    private int _speedLimitKBps;
    public string SpeedLimitDisplayLabel => SpeedLimitKBps <= 0
        ? "Unlimited"
        : SpeedLimitKBps >= 1024
            ? $"{SpeedLimitKBps / 1024.0:0.#} MB/s"
            : $"{SpeedLimitKBps} KB/s";
    [ObservableProperty] private int _autoDismissCompletedSeconds = 3;
    [ObservableProperty] private int _downloadHistoryLimit = 100;
    [ObservableProperty] private bool _autoExtractArchives;
    [ObservableProperty] private string _preferredManifestSource = "Auto";
    [ObservableProperty] private bool _autoUpdateApps;
    [ObservableProperty] private bool _fastFetch;

    partial void OnTorrentClientModeChanged(string value) { if (!_isInitializing) _settings.TorrentClientMode = value; }
    partial void OnCustomTorrentClientArgsChanged(string value) { if (!_isInitializing) _settings.CustomTorrentClientArgs = value; }
    partial void OnAutoCopyMagnetOnOpenChanged(bool value) { if (!_isInitializing) _settings.AutoCopyMagnetOnOpen = value; }
    partial void OnTorrentPromptFileSelectionChanged(bool value) { if (!_isInitializing) _settings.TorrentPromptFileSelection = value; }
    partial void OnTorrentAutoSkipOptionalChanged(bool value) { if (!_isInitializing) _settings.TorrentAutoSkipOptional = value; }
    partial void OnTorrentDefaultUploadLimitKBpsChanged(int value) { if (!_isInitializing) _settings.TorrentDefaultUploadLimitKBps = value; }
    partial void OnTorrentMaxConnectionsPerTorrentChanged(int value) { if (!_isInitializing) _settings.TorrentMaxConnectionsPerTorrent = value; }
    partial void OnTorrentListenPortChanged(int value) { if (!_isInitializing) _settings.TorrentListenPort = value; }
    partial void OnTorrentEnableDhtChanged(bool value) { if (!_isInitializing) _settings.TorrentEnableDht = value; }
    partial void OnTorrentEnableLpdChanged(bool value) { if (!_isInitializing) _settings.TorrentEnableLpd = value; }
    partial void OnTorrentEnablePortForwardingChanged(bool value) { if (!_isInitializing) _settings.TorrentEnablePortForwarding = value; }
    partial void OnTorrentSeedOnCompleteChanged(bool value) { if (!_isInitializing) _settings.TorrentSeedOnComplete = value; }
    partial void OnMaxConcurrentDownloadsChanged(int value) { if (!_isInitializing) _settings.MaxConcurrentDownloads = value; }
    partial void OnSpeedLimitKBpsChanged(int value) { if (!_isInitializing) _settings.SpeedLimitKBps = value; }
    partial void OnAutoDismissCompletedSecondsChanged(int value) { if (!_isInitializing) _settings.AutoDismissCompletedSeconds = value; }
    partial void OnDownloadHistoryLimitChanged(int value) { if (!_isInitializing) _settings.DownloadHistoryLimit = value; }
    partial void OnAutoExtractArchivesChanged(bool value) { if (!_isInitializing) _settings.AutoExtractArchives = value; }
    partial void OnPreferredManifestSourceChanged(string value) { if (!_isInitializing) _settings.PreferredManifestSource = value; }
    partial void OnAutoUpdateAppsChanged(bool value) { if (!_isInitializing) _settings.AutoUpdateApps = value; }
    partial void OnFastFetchChanged(bool value) { if (!_isInitializing) _settings.FastFetch = value; }

    // ── FitGirl Repacks & blazturk/fitgirl-repacks-api ───────────────
    public IReadOnlyList<string> FitGirlProviderOptions { get; } = ["Hybrid", "Native", "ApiServer"];
    public IReadOnlyList<string> FitGirlDownloadPrefOptions { get; } = ["Magnet", "Torrent", "Direct"];
    public IReadOnlyList<string> FitGirlTrackerOptions { get; } = ["1337x", "RuTor", "Any"];
    public IReadOnlyList<string> FitGirlHosterOptions { get; } = ["Any", "FuckingFast", "DataNodes", "MultiUpload"];

    [ObservableProperty] private string _fitGirlProviderMode = "Hybrid";
    [ObservableProperty] private string _fitGirlApiBaseUrl = "http://localhost:5000";
    [ObservableProperty] private string _fitGirlSiteBaseUrl = "https://fitgirl-repacks.site";
    [ObservableProperty] private string _fitGirlPreferredDownload = "Magnet";
    [ObservableProperty] private string _fitGirlPreferredTracker = "1337x";
    [ObservableProperty] private string _fitGirlPreferredHoster = "Any";
    [ObservableProperty] private bool _fitGirlIncludeEmulated = true;
    [ObservableProperty] private bool _fitGirlIncludeUpdates;
    [ObservableProperty] private bool _fitGirlHideNsfw;
    [ObservableProperty] private bool _fitGirlAutoMatchSteamGames = true;
    [ObservableProperty] private int _fitGirlCacheMinutes = 15;

    [ObservableProperty] private string? _fitGirlApiTestStatus;
    [ObservableProperty] private string _fitGirlApiTestColor = "#22C55E";
    [ObservableProperty] private bool _isTestingFitGirlApi;

    partial void OnFitGirlProviderModeChanged(string value) { if (!_isInitializing) _settings.FitGirlProviderMode = value; }
    partial void OnFitGirlPreferredDownloadChanged(string value) { if (!_isInitializing) _settings.FitGirlPreferredDownload = value; }
    partial void OnFitGirlPreferredTrackerChanged(string value) { if (!_isInitializing) _settings.FitGirlPreferredTracker = value; }
    partial void OnFitGirlPreferredHosterChanged(string value) { if (!_isInitializing) _settings.FitGirlPreferredHoster = value; }
    partial void OnFitGirlIncludeEmulatedChanged(bool value) { if (!_isInitializing) _settings.FitGirlIncludeEmulated = value; }
    partial void OnFitGirlIncludeUpdatesChanged(bool value) { if (!_isInitializing) _settings.FitGirlIncludeUpdates = value; }
    partial void OnFitGirlHideNsfwChanged(bool value) { if (!_isInitializing) _settings.FitGirlHideNsfw = value; }
    partial void OnFitGirlAutoMatchSteamGamesChanged(bool value) { if (!_isInitializing) _settings.FitGirlAutoMatchSteamGames = value; }
    partial void OnFitGirlCacheMinutesChanged(int value) { if (!_isInitializing) _settings.FitGirlCacheMinutes = value; }

    // Custom Hydra-compatible JSON Sources
    public ObservableCollection<CustomRepackSource> CustomSources { get; } = [];
    [ObservableProperty] private string _newSourceName = "";
    [ObservableProperty] private string _newSourceUrl = "";
    [ObservableProperty] private string? _customSourceStatus;
    [ObservableProperty] private bool _isSyncingCustomSource;

    // ── Library & Steam ──────────────────────────────────────────────
    [ObservableProperty] private string _steamPath = "";
    [ObservableProperty] private bool _isSteamOverridden;
    [ObservableProperty] private string _steamSource = "";
    [ObservableProperty] private string? _steamWarning;

    public IReadOnlyList<string> LibraryViewModeOptions { get; } = ["Poster", "Wide", "List"];
    public IReadOnlyList<string> LibrarySortOptions { get; } = ["Recently added", "Name (A–Z)", "Release date (newest)", "Metacritic", "Most reviewed"];
    public IReadOnlyList<int> CataloguePageSizeOptions { get; } = [10, 15, 20, 30, 50];

    [ObservableProperty] private string _libraryViewMode = "Poster";
    [ObservableProperty] private string _defaultLibrarySort = "Recently added";
    [ObservableProperty] private int _cataloguePageSize = 20;
    [ObservableProperty] private bool _autoScanLibraryOnStartup = true;
    [ObservableProperty] private bool _checkLaunchDriftOnStartup = true;
    [ObservableProperty] private bool _autoBackupLuaBeforeOverwrite = true;
    [ObservableProperty] private bool _hideAdultContentByDefault;
    [ObservableProperty] private bool _showCardBadges = true;
    [ObservableProperty] private bool _showAppIdsOnCards = true;
    [ObservableProperty] private bool _showReleaseDatesOnCards = true;

    partial void OnLibraryViewModeChanged(string value) { if (!_isInitializing) _settings.LibraryViewMode = value; }
    partial void OnDefaultLibrarySortChanged(string value) { if (!_isInitializing) _settings.DefaultLibrarySort = value; }
    partial void OnCataloguePageSizeChanged(int value) { if (!_isInitializing) _settings.CataloguePageSize = value; }
    partial void OnAutoScanLibraryOnStartupChanged(bool value) { if (!_isInitializing) _settings.AutoScanLibraryOnStartup = value; }
    partial void OnCheckLaunchDriftOnStartupChanged(bool value) { if (!_isInitializing) _settings.CheckLaunchDriftOnStartup = value; }
    partial void OnAutoBackupLuaBeforeOverwriteChanged(bool value) { if (!_isInitializing) _settings.AutoBackupLuaBeforeOverwrite = value; }
    partial void OnHideAdultContentByDefaultChanged(bool value) { if (!_isInitializing) _settings.HideAdultContentByDefault = value; }
    partial void OnShowCardBadgesChanged(bool value) { if (!_isInitializing) _settings.ShowCardBadges = value; }
    partial void OnShowAppIdsOnCardsChanged(bool value) { if (!_isInitializing) _settings.ShowAppIdsOnCards = value; }
    partial void OnShowReleaseDatesOnCardsChanged(bool value) { if (!_isInitializing) _settings.ShowReleaseDatesOnCards = value; }

    // ── Notifications ────────────────────────────────────────────────
    public IReadOnlyList<string> ToastPositionOptions { get; } = ["BottomRight", "BottomLeft", "TopRight", "TopLeft"];

    [ObservableProperty] private bool _enableToasts = true;
    [ObservableProperty] private string _toastPosition = "BottomRight";
    [ObservableProperty] private int _toastDurationSeconds = 3;
    [ObservableProperty] private bool _notifyDownloadComplete = true;
    [ObservableProperty] private bool _notifyDownloadFailed = true;
    [ObservableProperty] private bool _notifyRepackFetched = true;
    [ObservableProperty] private bool _notifyPluginUpdates = true;
    [ObservableProperty] private bool _enableTrayBalloons = true;

    partial void OnEnableToastsChanged(bool value) { if (!_isInitializing) _settings.EnableToasts = value; }
    partial void OnToastPositionChanged(string value) { if (!_isInitializing) _settings.ToastPosition = value; }
    partial void OnToastDurationSecondsChanged(int value) { if (!_isInitializing) _settings.ToastDurationSeconds = value; }
    partial void OnNotifyDownloadCompleteChanged(bool value) { if (!_isInitializing) _settings.NotifyDownloadComplete = value; }
    partial void OnNotifyDownloadFailedChanged(bool value) { if (!_isInitializing) _settings.NotifyDownloadFailed = value; }
    partial void OnNotifyRepackFetchedChanged(bool value) { if (!_isInitializing) _settings.NotifyRepackFetched = value; }
    partial void OnNotifyPluginUpdatesChanged(bool value) { if (!_isInitializing) _settings.NotifyPluginUpdates = value; }
    partial void OnEnableTrayBalloonsChanged(bool value) { if (!_isInitializing) _settings.EnableTrayBalloons = value; }

    // ── Network & Privacy ────────────────────────────────────────────
    public ObservableCollection<DnsModeOption> DnsModeOptions { get; } =
    [
        new(Resources.Strings.Settings_Dns_Auto, "Auto"),
        new(Resources.Strings.Settings_Dns_Always, "Always"),
        new(Resources.Strings.Settings_Dns_Never, "Never"),
    ];
    [ObservableProperty] private DnsModeOption _selectedDnsMode = null!;
    partial void OnSelectedDnsModeChanged(DnsModeOption value) { if (!_isInitializing && value is not null) _settings.DnsMode = value.Tag; }

    [ObservableProperty] private string _customProxyUrl = "";
    [ObservableProperty] private string _customUserAgent = "";
    [ObservableProperty] private int _httpTimeoutSeconds = 30;
    [ObservableProperty] private bool _donateKeys = true;
    [ObservableProperty] private bool _enableAnonymousAnalytics = true;

    partial void OnHttpTimeoutSecondsChanged(int value) { if (!_isInitializing) _settings.HttpTimeoutSeconds = value; }
    partial void OnDonateKeysChanged(bool value) { if (!_isInitializing) _settings.DonateKeys = value; }
    partial void OnEnableAnonymousAnalyticsChanged(bool value) { if (!_isInitializing) _settings.EnableAnonymousAnalytics = value; }

    // ── Storage Diagnostics ──────────────────────────────────────────
    [ObservableProperty] private string _coversCacheLabel = "Calculating…";
    [ObservableProperty] private string _detailsCacheLabel = "Calculating…";
    [ObservableProperty] private string _stagingCacheLabel = "Calculating…";
    [ObservableProperty] private string _dataDirPath = SettingsService.DataDir;

    // ── Local Game Scan Folders, Collections & Save Backups ──────────
    public ObservableCollection<string> GameScanFolders { get; } = [];
    public ObservableCollection<string> CustomCollections { get; } = [];
    [ObservableProperty] private string _newCollectionName = "";
    [ObservableProperty] private string _saveBackupsDirectory = "";

    // ── Live Diagnostics Log Viewer ──────────────────────────────────
    public ObservableCollection<DiagnosticLogEntry> FilteredDiagnostics { get; } = [];
    [ObservableProperty] private string _diagnosticsFilterText = "";
    partial void OnDiagnosticsFilterTextChanged(string value) => RebuildFilteredDiagnostics();

    // ── USB Portable Data Mode ───────────────────────────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PortableModeStatusLabel))]
    [NotifyPropertyChangedFor(nameof(PortableModeActionLabel))]
    private bool _isPortableMarkerPresent;

    public bool IsRunningPortable => AppPaths.IsPortableMode;
    public string PortableModeStatusLabel => IsRunningPortable
        ? $"Active — storing all data in {AppPaths.DataDir}"
        : IsPortableMarkerPresent
            ? "Marker created (portable.txt) — restart LuaRepaks to switch to local .\\data\\"
            : $"Standard %AppData% mode ({AppPaths.DataDir})";
    public string PortableModeActionLabel => IsPortableMarkerPresent
        ? "Disable Portable Mode (remove portable.txt)"
        : "Enable Portable Mode (create portable.txt)";

    // ── Language ─────────────────────────────────────────────────────
    public ObservableCollection<LanguageOption> LanguageOptions { get; } =
    [
        new(Resources.Strings.Settings_Language_SystemDefault, null),
        new("English", "en"),
        new("简体中文", "zh-Hans"),
        new("繁體中文", "zh-Hant"),
        new("日本語", "ja"),
        new("한국어", "ko"),
        new("Español (España)", "es"),
        new("Español (Latinoamérica)", "es-419"),
        new("Português (Brasil)", "pt-BR"),
        new("Português (Portugal)", "pt-PT"),
        new("Français", "fr"),
        new("Deutsch", "de"),
        new("Italiano", "it"),
        new("Nederlands", "nl"),
        new("Polski", "pl"),
        new("Русский", "ru"),
        new("Українська", "uk"),
        new("العربية", "ar"),
        new("Čeština", "cs"),
        new("Magyar", "hu"),
        new("Română", "ro"),
        new("Türkçe", "tr"),
        new("Ελληνικά", "el"),
        new("Български", "bg"),
        new("ไทย", "th"),
        new("Tiếng Việt", "vi"),
        new("Bahasa Indonesia", "id"),
        new("Dansk", "da"),
        new("Suomi", "fi"),
        new("Norsk", "nb"),
        new("Svenska", "sv"),
    ];

    [ObservableProperty] private LanguageOption _selectedLanguage = null!;
    private bool _isInitializing = true;

    partial void OnSelectedLanguageChanged(LanguageOption value)
    {
        if (value is null || _isInitializing) return;
        _settings.Language = value.Tag;
        RequestRestartPrompt?.Invoke();
    }

    // ── Hubcap API Key ───────────────────────────────────────────────
    [ObservableProperty] private string _hubcapKeyInput = "";
    [ObservableProperty] private string? _hubcapKeyStatus;
    [ObservableProperty] private string _hubcapKeyStatusColor = "#22C55E";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowHubcapStats))]
    [NotifyPropertyChangedFor(nameof(HubcapStatsPending))]
    [NotifyPropertyChangedFor(nameof(HubcapStatsText))]
    private bool _hubcapIsKeyConfigured;

    [ObservableProperty][NotifyPropertyChangedFor(nameof(CanEditHubcapKey))] private bool _isValidatingHubcapKey;
    public bool CanEditHubcapKey => !IsValidatingHubcapKey;
    [ObservableProperty] private bool _isRefreshingHubcapStats;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HubcapStatsDisplay))]
    [NotifyPropertyChangedFor(nameof(HubcapStatsText))]
    [NotifyPropertyChangedFor(nameof(HubcapStatsPending))]
    [NotifyPropertyChangedFor(nameof(HubcapUsagePercent))]
    [NotifyPropertyChangedFor(nameof(ShowHubcapStats))]
    private HubcapStats? _hubcapStats;

    public string? HubcapStatsDisplay => HubcapStats is not null ? FormatHubcapStats(HubcapStats) : null;
    public double HubcapUsagePercent => HubcapStats is { DailyLimit: > 0 } ? (double)HubcapStats.DailyUsage / HubcapStats.DailyLimit : 0;
    public bool ShowHubcapStats => HubcapIsKeyConfigured;
    public bool HubcapStatsPending => HubcapIsKeyConfigured && HubcapStats is null;
    public string HubcapStatsText => HubcapStatsDisplay ?? Resources.Strings.Common_Loading;

    // ── Callbacks wired by App ───────────────────────────────────────
    public Func<Task>? RequestSignIn { get; set; }
    public Action? RequestRestart { get; set; }
    public Action? RequestRestartPrompt { get; set; }
    public Action? RequestUpdateRestartPrompt { get; set; }
    public Action? RequestShowWindow { get; set; }

    // ── About / Updates ──────────────────────────────────────────────
    public string AppVersion => "LuaRepaks v" + (
        _updates.CurrentVersion
        ?? (typeof(SettingsViewModel).Assembly
                .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .FirstOrDefault() as System.Reflection.AssemblyInformationalVersionAttribute)
            ?.InformationalVersion.Split('+')[0]
        ?? "2.0.0");

    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))] private bool _isCheckingForUpdates;
    [ObservableProperty] private string? _updateStatus;

    public SettingsViewModel(
        SettingsService settings,
        ThemeService themes,
        AuthService auth,
        SteamService steam,
        HubcapService hubcap,
        UpdateService updates,
        FitGirlService fitgirl,
        CustomRepackSourceService customSources,
        ToastService toast,
        DiagnosticsLogService diag,
        SaveBackupService saveBackups,
        PlaytimeTrackerService playtime,
        ManageViewModel manage)
    {
        _settings = settings;
        _themes = themes;
        _auth = auth;
        _steam = steam;
        _hubcap = hubcap;
        _updates = updates;
        _fitgirl = fitgirl;
        _customSources = customSources;
        _toast = toast;
        _diag = diag;
        _saveBackups = saveBackups;
        _playtime = playtime;
        _manage = manage;

        _auth.AuthStateChanged += RefreshAccount;
        _diag.Entries.CollectionChanged += (_, _) =>
        {
            if (ActiveSection == "Network")
            {
                _diagnosticsDirty = false;
                RebuildFilteredDiagnostics();
            }
            else
            {
                _diagnosticsDirty = true;
            }
        };
        LoadAllFromSettings();
    }

    private void LoadAllFromSettings()
    {
        _isInitializing = true;
        try
        {
            RefreshAccount();
            RefreshSteam();
            ReloadThemeList();
            ReloadCustomSources();

            DownloadsDirectory = _settings.DownloadsDirectory;
            TorrentsDirectory = _settings.TorrentsDirectory ?? "";
            StartupPage = _settings.StartupPage;
            StartWithWindows = _settings.StartWithWindows;
            LaunchMinimized = _settings.LaunchMinimized;
            MinimizeToTray = _settings.MinimizeToTray;
            HideToTrayOnGameLaunch = _settings.HideToTrayOnGameLaunch;
            RememberWindowBounds = _settings.RememberWindowBounds;
            ConfirmBeforeExit = _settings.ConfirmBeforeExit;
            ConfirmDestructiveActions = _settings.ConfirmDestructiveActions;

            ActiveThemeId = _settings.ThemePresetId;
            AccentOverrideInput = _settings.AccentColorOverride ?? "";
            SecondaryAccentOverrideInput = _settings.SecondaryAccentOverride ?? "";
            BackgroundOverrideInput = _settings.BackgroundOverride ?? "";
            SidebarOverrideInput = _settings.SidebarOverride ?? "";
            SurfaceOverrideInput = _settings.SurfaceOverride ?? "";
            WindowBackdrop = _settings.WindowBackdrop;
            UiDensity = _settings.UiDensity;
            CardCornerRadius = _settings.CardCornerRadius;
            FontScalePercent = _settings.FontScalePercent;
            SidebarWidth = _settings.SidebarWidth;
            ShowSidebarQuickLibrary = _settings.ShowSidebarQuickLibrary;
            ShowHomeHeroBanner = _settings.ShowHomeHeroBanner;
            ShowHomeDropZone = _settings.ShowHomeDropZone;
            EnableBlurEffects = _settings.EnableBlurEffects;
            ReduceAnimations = _settings.ReduceAnimations;

            TorrentClientMode = _settings.TorrentClientMode;
            CustomTorrentClientPath = _settings.CustomTorrentClientPath ?? "";
            CustomTorrentClientArgs = _settings.CustomTorrentClientArgs;
            AutoCopyMagnetOnOpen = _settings.AutoCopyMagnetOnOpen;
            TorrentPromptFileSelection = _settings.TorrentPromptFileSelection;
            TorrentAutoSkipOptional = _settings.TorrentAutoSkipOptional;
            TorrentDefaultUploadLimitKBps = _settings.TorrentDefaultUploadLimitKBps;
            TorrentMaxConnectionsPerTorrent = _settings.TorrentMaxConnectionsPerTorrent;
            TorrentListenPort = _settings.TorrentListenPort;
            TorrentEnableDht = _settings.TorrentEnableDht;
            TorrentEnableLpd = _settings.TorrentEnableLpd;
            TorrentEnablePortForwarding = _settings.TorrentEnablePortForwarding;
            TorrentSeedOnComplete = _settings.TorrentSeedOnComplete;
            MaxConcurrentDownloads = _settings.MaxConcurrentDownloads;
            SpeedLimitKBps = _settings.SpeedLimitKBps;
            AutoDismissCompletedSeconds = _settings.AutoDismissCompletedSeconds;
            DownloadHistoryLimit = _settings.DownloadHistoryLimit;
            AutoExtractArchives = _settings.AutoExtractArchives;
            PreferredManifestSource = _settings.PreferredManifestSource;
            AutoUpdateApps = _settings.AutoUpdateApps;
            FastFetch = _settings.FastFetch;

            FitGirlProviderMode = _settings.FitGirlProviderMode;
            FitGirlApiBaseUrl = _settings.FitGirlApiBaseUrl;
            FitGirlSiteBaseUrl = _settings.FitGirlSiteBaseUrl;
            FitGirlPreferredDownload = _settings.FitGirlPreferredDownload;
            FitGirlPreferredTracker = _settings.FitGirlPreferredTracker;
            FitGirlPreferredHoster = _settings.FitGirlPreferredHoster;
            FitGirlIncludeEmulated = _settings.FitGirlIncludeEmulated;
            FitGirlIncludeUpdates = _settings.FitGirlIncludeUpdates;
            FitGirlHideNsfw = _settings.FitGirlHideNsfw;
            FitGirlAutoMatchSteamGames = _settings.FitGirlAutoMatchSteamGames;
            FitGirlCacheMinutes = _settings.FitGirlCacheMinutes;

            LibraryViewMode = _settings.LibraryViewMode;
            DefaultLibrarySort = _settings.DefaultLibrarySort;
            CataloguePageSize = _settings.CataloguePageSize;
            AutoScanLibraryOnStartup = _settings.AutoScanLibraryOnStartup;
            CheckLaunchDriftOnStartup = _settings.CheckLaunchDriftOnStartup;
            AutoBackupLuaBeforeOverwrite = _settings.AutoBackupLuaBeforeOverwrite;
            HideAdultContentByDefault = _settings.HideAdultContentByDefault;
            ShowCardBadges = _settings.ShowCardBadges;
            ShowAppIdsOnCards = _settings.ShowAppIdsOnCards;
            ShowReleaseDatesOnCards = _settings.ShowReleaseDatesOnCards;

            EnableToasts = _settings.EnableToasts;
            ToastPosition = _settings.ToastPosition;
            ToastDurationSeconds = _settings.ToastDurationSeconds;
            NotifyDownloadComplete = _settings.NotifyDownloadComplete;
            NotifyDownloadFailed = _settings.NotifyDownloadFailed;
            NotifyRepackFetched = _settings.NotifyRepackFetched;
            NotifyPluginUpdates = _settings.NotifyPluginUpdates;
            EnableTrayBalloons = _settings.EnableTrayBalloons;

            CustomProxyUrl = _settings.CustomProxyUrl ?? "";
            CustomUserAgent = _settings.CustomUserAgent ?? "";
            HttpTimeoutSeconds = _settings.HttpTimeoutSeconds;
            DonateKeys = _settings.DonateKeys;
            EnableAnonymousAnalytics = _settings.EnableAnonymousAnalytics;

            HubcapIsKeyConfigured = !string.IsNullOrEmpty(_settings.HubcapApiKey);
            SelectedLanguage = LanguageOptions.FirstOrDefault(o => o.Tag == _settings.Language) ?? LanguageOptions[0];
            SelectedDnsMode = DnsModeOptions.FirstOrDefault(o => o.Tag == _settings.DnsMode) ?? DnsModeOptions[0];

            LivePickerHex = _themes.ResolveEffectiveTheme().Accent;
            SaveBackupsDirectory = _settings.SaveBackupsDirectory;
            ReloadScanFoldersAndCollections();
            IsPortableMarkerPresent = File.Exists(AppPaths.PortableMarkerPath);
            RebuildFilteredDiagnostics();
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void ReloadScanFoldersAndCollections()
    {
        GameScanFolders.Clear();
        foreach (string d in _settings.GetGameScanDirectories()) GameScanFolders.Add(d);

        CustomCollections.Clear();
        foreach (string c in _settings.GetCustomCollections()) CustomCollections.Add(c);
    }

    private void RebuildFilteredDiagnostics()
    {
        string q = DiagnosticsFilterText.Trim();
        FilteredDiagnostics.Clear();
        foreach (var entry in _diag.Entries)
        {
            if (string.IsNullOrEmpty(q) ||
                entry.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                entry.Message.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                entry.LevelTag.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredDiagnostics.Add(entry);
            }
            if (FilteredDiagnostics.Count >= 150) break;
        }
    }

    [RelayCommand]
    private void CopyThemeShareCode()
    {
        string code = ThemeService.EncodeShareableThemeCode(_themes.ResolveEffectiveTheme());
        if (SteamService.CopyToClipboard(code))
            _toast.Show("Theme Code Copied", "Paste this LUAREPAKS-THEME code on another machine to share your palette.");
    }

    [RelayCommand]
    private void ImportThemeShareCode()
    {
        string raw = string.IsNullOrWhiteSpace(ShareableThemeCodeInput)
            ? (System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : "")
            : ShareableThemeCodeInput;

        var imported = _themes.ImportShareableThemeCode(raw);
        if (imported is not null)
        {
            ShareableThemeCodeInput = "";
            ReloadThemeList();
            ApplyThemePreset(imported);
            _toast.Show("Theme Imported", $"Activated \"{imported.Name}\".");
        }
        else
        {
            _toast.Show("Invalid Theme Code", "Paste a valid LUAREPAKS-THEME:... string or theme JSON.", error: true);
        }
    }

    [RelayCommand]
    private void AddGameScanFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Add local game install folder to scan" };
        if (dlg.ShowDialog() != true) return;
        var list = _settings.GetGameScanDirectories();
        if (!list.Contains(dlg.FolderName, StringComparer.OrdinalIgnoreCase))
        {
            list.Add(dlg.FolderName);
            _settings.SaveGameScanDirectories(list);
            ReloadScanFoldersAndCollections();
        }
    }

    [RelayCommand]
    private void RemoveGameScanFolder(string folder)
    {
        var list = _settings.GetGameScanDirectories();
        list.RemoveAll(d => d.Equals(folder, StringComparison.OrdinalIgnoreCase));
        _settings.SaveGameScanDirectories(list);
        ReloadScanFoldersAndCollections();
    }

    [RelayCommand]
    private async Task ScanLocalFoldersNowAsync()
    {
        var dirs = _settings.GetGameScanDirectories();
        if (dirs.Count == 0)
        {
            AddGameScanFolder();
            dirs = _settings.GetGameScanDirectories();
            if (dirs.Count == 0) return;
        }
        var found = await _playtime.ScanFoldersForGamesAsync(dirs, addToLibrary: true);
        _manage.RefreshSavedRepacks();
        _toast.Show("Folder Scan Complete", found.Count > 0
            ? $"Discovered and added {found.Count} local game(s)."
            : "No new game executables found.");
    }

    [RelayCommand]
    private void AddCustomCollection()
    {
        string name = NewCollectionName.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        var list = _settings.GetCustomCollections();
        if (!list.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            list.Add(name);
            _settings.SaveCustomCollections(list);
            ReloadScanFoldersAndCollections();
        }
        NewCollectionName = "";
    }

    [RelayCommand]
    private void RemoveCustomCollection(string name)
    {
        var list = _settings.GetCustomCollections();
        list.RemoveAll(c => c.Equals(name, StringComparison.OrdinalIgnoreCase));
        _settings.SaveCustomCollections(list);
        ReloadScanFoldersAndCollections();
    }

    [RelayCommand]
    private void BrowseSaveBackupsFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Select Save-Game Backups Folder", InitialDirectory = SaveBackupsDirectory };
        if (dlg.ShowDialog() == true)
        {
            SaveBackupsDirectory = dlg.FolderName;
            _settings.SaveBackupsDirectory = dlg.FolderName;
        }
    }

    [RelayCommand]
    private void OpenSaveBackupsFolder()
    {
        Directory.CreateDirectory(SaveBackupsDirectory);
        Process.Start(new ProcessStartInfo(SaveBackupsDirectory) { UseShellExecute = true });
    }

    [RelayCommand]
    public async Task BackupAllDetectedSavesAsync()
    {
        var games = new List<(string, string, long?, string?)>();
        foreach (var tile in _manage.AllTilesSnapshot)
            games.Add(($"steam:{tile.AppId}", tile.Name, tile.AppId, _settings.GetGameMeta($"steam:{tile.AppId}").CustomSavePath));
        foreach (var saved in _settings.GetSavedRepacks())
            games.Add((saved.Id, saved.Title, null, saved.CustomSavePath));

        var (ok, skipped) = await _saveBackups.BackupAllKnownGamesAsync(games);
        _toast.Show("Save Backups Complete", $"Backed up {ok} game(s) ({skipped} without a detected save folder).");
    }

    [RelayCommand]
    private void CopyAllDiagnostics()
    {
        string text = _diag.ExportAllText();
        if (string.IsNullOrWhiteSpace(text))
            _toast.Show("Diagnostics Empty", "No events have been recorded yet.");
        else if (SteamService.CopyToClipboard(text))
            _toast.Show("Diagnostics Copied", $"Copied {_diag.Entries.Count} log entries to clipboard.");
    }

    [RelayCommand]
    private void ExportDiagnosticsLog()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export Diagnostics Log",
            Filter = "Log files (*.log)|*.log|Text files (*.txt)|*.txt",
            FileName = $"luarepaks-diagnostics-{DateTime.Now:yyyyMMdd-HHmm}.log",
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, _diag.ExportAllText());
            _toast.Show("Diagnostics Exported", Path.GetFileName(dlg.FileName));
        }
    }

    [RelayCommand]
    private void ClearDiagnostics()
    {
        _diag.Clear();
        RebuildFilteredDiagnostics();
    }

    [RelayCommand]
    private void TogglePortableMode()
    {
        bool enable = !IsPortableMarkerPresent;
        var (ok, msg) = AppPaths.SetPortableMarker(enable);
        if (ok)
        {
            IsPortableMarkerPresent = File.Exists(AppPaths.PortableMarkerPath);
            _diag.Info("Portable", msg);
            _toast.Show(enable ? "Portable Mode Enabled" : "Portable Mode Disabled", msg);
            RequestRestartPrompt?.Invoke();
        }
        else
        {
            _toast.Show("Portable Toggle Failed", msg, error: true);
        }
    }

    public void OnViewLoaded()
    {
        FastFetch = _settings.FastFetch;
        if (HubcapIsKeyConfigured && DateTime.UtcNow - _lastHubcapRefreshUtc > TimeSpan.FromSeconds(60))
        {
            _lastHubcapRefreshUtc = DateTime.UtcNow;
            RefreshHubcapStatsCommand.Execute(null);
        }
        if (ActiveSection == "Storage" && DateTime.UtcNow - _lastStorageRefreshUtc > TimeSpan.FromSeconds(15))
        {
            _lastStorageRefreshUtc = DateTime.UtcNow;
            _ = RefreshStorageStatsAsync();
        }
        else if (ActiveSection == "Network" && _diagnosticsDirty)
        {
            _diagnosticsDirty = false;
            RebuildFilteredDiagnostics();
        }
    }

    // ── Theme & Appearance Commands ──────────────────────────────────
    private void ReloadThemeList()
    {
        Themes.Clear();
        foreach (var t in _themes.GetAllThemes()) Themes.Add(t);
    }

    [RelayCommand]
    private void ApplyThemePreset(ThemeDefinition theme)
    {
        ActiveThemeId = theme.Id;
        _settings.ThemePresetId = theme.Id;
        // Clear manual hex overrides when switching full preset so the preset shines accurately
        _settings.AccentColorOverride = null;
        _settings.SecondaryAccentOverride = null;
        _settings.BackgroundOverride = null;
        _settings.SidebarOverride = null;
        _settings.SurfaceOverride = null;
        AccentOverrideInput = "";
        SecondaryAccentOverrideInput = "";
        BackgroundOverrideInput = "";
        SidebarOverrideInput = "";
        SurfaceOverrideInput = "";
        _themes.ApplyCurrentTheme();
        _toast.Show("Theme Applied", theme.Name);
    }

    [RelayCommand]
    private void PickAccentSwatch(AccentSwatch swatch)
    {
        AccentOverrideInput = swatch.Hex;
        _settings.AccentColorOverride = swatch.Hex;
        _themes.ApplyCurrentTheme();
    }

    [RelayCommand]
    private void ApplyColorOverrides()
    {
        _settings.AccentColorOverride = ThemeService.IsValidHex(AccentOverrideInput) ? AccentOverrideInput : null;
        _settings.SecondaryAccentOverride = ThemeService.IsValidHex(SecondaryAccentOverrideInput) ? SecondaryAccentOverrideInput : null;
        _settings.BackgroundOverride = ThemeService.IsValidHex(BackgroundOverrideInput) ? BackgroundOverrideInput : null;
        _settings.SidebarOverride = ThemeService.IsValidHex(SidebarOverrideInput) ? SidebarOverrideInput : null;
        _settings.SurfaceOverride = ThemeService.IsValidHex(SurfaceOverrideInput) ? SurfaceOverrideInput : null;
        _themes.ApplyCurrentTheme();
        _toast.Show("Appearance Updated", "Custom color overrides applied live.");
    }

    [RelayCommand]
    private void ClearColorOverrides()
    {
        AccentOverrideInput = "";
        SecondaryAccentOverrideInput = "";
        BackgroundOverrideInput = "";
        SidebarOverrideInput = "";
        SurfaceOverrideInput = "";
        _settings.AccentColorOverride = null;
        _settings.SecondaryAccentOverride = null;
        _settings.BackgroundOverride = null;
        _settings.SidebarOverride = null;
        _settings.SurfaceOverride = null;
        _themes.ApplyCurrentTheme();
        _toast.Show("Appearance Reset", "Restored preset colors.");
    }

    [RelayCommand]
    private void CreateCustomTheme()
    {
        if (string.IsNullOrWhiteSpace(NewThemeName))
        {
            _toast.Show("Theme Name Required", "Enter a name for your custom theme.", error: true);
            return;
        }
        var def = _themes.ResolveEffectiveTheme().Clone("", NewThemeName.Trim());
        def.Description = "User-created custom theme.";
        if (ThemeService.IsValidHex(NewThemeBg)) def.AppBackground = NewThemeBg.Trim();
        if (ThemeService.IsValidHex(NewThemeSidebar)) { def.SidebarBackground = NewThemeSidebar.Trim(); def.TitleBarBackground = NewThemeSidebar.Trim(); }
        if (ThemeService.IsValidHex(NewThemeSurface))
        {
            def.Surface = NewThemeSurface.Trim();
            def.SurfaceHover = ThemeService.LightenHex(def.Surface, 0.06);
            def.SurfaceElevated = ThemeService.LightenHex(def.Surface, 0.04);
        }
        if (ThemeService.IsValidHex(NewThemeAccent))
        {
            def.Accent = NewThemeAccent.Trim();
            def.AccentHover = ThemeService.LightenHex(def.Accent, 0.12);
            def.AccentForeground = ThemeService.GetContrastingForeground(def.Accent);
        }
        if (ThemeService.IsValidHex(NewThemeSecondary)) def.SecondaryAccent = NewThemeSecondary.Trim();

        var saved = _themes.SaveCustomTheme(def);
        ReloadThemeList();
        ApplyThemePreset(saved);
    }

    [RelayCommand]
    private void DeleteCustomTheme(ThemeDefinition theme)
    {
        if (theme.IsBuiltIn) return;
        if (_themes.DeleteCustomTheme(theme.Id))
        {
            ReloadThemeList();
            ActiveThemeId = _settings.ThemePresetId;
            _toast.Show("Theme Deleted", theme.Name);
        }
    }

    [RelayCommand]
    private void ExportCurrentTheme()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export LuaRepaks Theme",
            Filter = "Theme JSON (*.json)|*.json",
            FileName = $"{ActiveThemeId}.json",
        };
        if (dlg.ShowDialog() == true)
        {
            var eff = _themes.ResolveEffectiveTheme();
            File.WriteAllText(dlg.FileName, JsonSerializer.Serialize(eff, new JsonSerializerOptions { WriteIndented = true }));
            _toast.Show("Theme Exported", Path.GetFileName(dlg.FileName));
        }
    }

    [RelayCommand]
    private void ImportTheme()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Import LuaRepaks Theme JSON",
            Filter = "Theme JSON (*.json)|*.json",
        };
        if (dlg.ShowDialog() == true)
        {
            var imported = _themes.ImportCustomTheme(File.ReadAllText(dlg.FileName));
            if (imported is not null)
            {
                ReloadThemeList();
                ApplyThemePreset(imported);
            }
            else
            {
                _toast.Show("Invalid Theme", "Could not parse theme JSON file.", error: true);
            }
        }
    }

    // ── Downloads & FitGirl Commands ─────────────────────────────────
    [RelayCommand]
    private void BrowseDownloadsFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Select Default Downloads Folder", InitialDirectory = DownloadsDirectory };
        if (dlg.ShowDialog() == true)
        {
            DownloadsDirectory = dlg.FolderName;
            _settings.DownloadsDirectory = dlg.FolderName;
        }
    }

    [RelayCommand]
    private void OpenDownloadsFolder()
    {
        Directory.CreateDirectory(DownloadsDirectory);
        Process.Start(new ProcessStartInfo(DownloadsDirectory) { UseShellExecute = true });
    }

    [RelayCommand]
    private void BrowseTorrentsFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Select .torrent Save Folder", InitialDirectory = _settings.EffectiveTorrentsDirectory };
        if (dlg.ShowDialog() == true)
        {
            TorrentsDirectory = dlg.FolderName;
            _settings.TorrentsDirectory = dlg.FolderName;
        }
    }

    [RelayCommand]
    private void ClearTorrentsFolder()
    {
        TorrentsDirectory = "";
        _settings.TorrentsDirectory = null;
    }

    [RelayCommand]
    private void BrowseCustomTorrentClient()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select Torrent Client Executable (e.g. qbittorrent.exe)",
            Filter = "Executables (*.exe)|*.exe",
        };
        if (dlg.ShowDialog() == true)
        {
            CustomTorrentClientPath = dlg.FileName;
            _settings.CustomTorrentClientPath = dlg.FileName;
        }
    }

    [RelayCommand]
    private void SaveFitGirlUrls()
    {
        _settings.FitGirlApiBaseUrl = FitGirlApiBaseUrl;
        _settings.FitGirlSiteBaseUrl = FitGirlSiteBaseUrl;
        _fitgirl.ClearCache();
        _toast.Show("FitGirl Endpoints Saved", $"API: {_settings.FitGirlApiBaseUrl} · Site: {_settings.FitGirlSiteBaseUrl}");
    }

    [RelayCommand]
    private async Task TestFitGirlApiAsync()
    {
        _settings.FitGirlApiBaseUrl = FitGirlApiBaseUrl;
        IsTestingFitGirlApi = true;
        FitGirlApiTestStatus = "Testing connection to blazturk/fitgirl-repacks-api…";
        FitGirlApiTestColor = "#A1A1AA";
        try
        {
            var (ok, msg) = await _fitgirl.TestApiServerAsync(FitGirlApiBaseUrl);
            FitGirlApiTestStatus = msg;
            FitGirlApiTestColor = ok ? "#22C55E" : "#F59E0B";
        }
        finally
        {
            IsTestingFitGirlApi = false;
        }
    }

    [RelayCommand]
    private void ClearFitGirlCache()
    {
        _fitgirl.ClearCache();
        _customSources.ClearCache();
        _toast.Show("FitGirl Cache Cleared", "Next browse/search will fetch fresh live data.");
    }

    // Custom Hydra JSON Sources
    private void ReloadCustomSources()
    {
        CustomSources.Clear();
        foreach (var s in _settings.GetCustomSources()) CustomSources.Add(s);
    }

    [RelayCommand]
    private async Task AddCustomSourceAsync()
    {
        string url = NewSourceUrl.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out _))
        {
            CustomSourceStatus = "Please enter a valid http(s) JSON source URL.";
            return;
        }

        IsSyncingCustomSource = true;
        CustomSourceStatus = "Fetching & validating Hydra JSON source…";
        try
        {
            var src = new CustomRepackSource
            {
                Name = NewSourceName.Trim(),
                Url = url,
                Enabled = true,
            };
            var (ok, name, count, err) = await _customSources.SyncSourceAsync(src);
            if (!ok)
            {
                CustomSourceStatus = $"Sync failed: {err}";
                return;
            }
            var list = _settings.GetCustomSources();
            list.Add(src);
            _settings.SaveCustomSources(list);
            ReloadCustomSources();
            NewSourceName = "";
            NewSourceUrl = "";
            CustomSourceStatus = $"Added \"{name}\" ({count:N0} repacks).";
        }
        finally
        {
            IsSyncingCustomSource = false;
        }
    }

    [RelayCommand]
    private void ToggleCustomSource(CustomRepackSource src)
    {
        var list = _settings.GetCustomSources();
        var item = list.FirstOrDefault(x => x.Id == src.Id);
        if (item is not null)
        {
            item.Enabled = !item.Enabled;
            _settings.SaveCustomSources(list);
            ReloadCustomSources();
        }
    }

    [RelayCommand]
    private async Task SyncCustomSourceAsync(CustomRepackSource src)
    {
        IsSyncingCustomSource = true;
        try
        {
            var list = _settings.GetCustomSources();
            var item = list.FirstOrDefault(x => x.Id == src.Id);
            if (item is null) return;
            var (ok, name, count, err) = await _customSources.SyncSourceAsync(item);
            _settings.SaveCustomSources(list);
            ReloadCustomSources();
            _toast.Show(ok ? "Source Synced" : "Sync Failed", ok ? $"{name}: {count:N0} items" : (err ?? "Error"), error: !ok);
        }
        finally { IsSyncingCustomSource = false; }
    }

    [RelayCommand]
    private void RemoveCustomSource(CustomRepackSource src)
    {
        var list = _settings.GetCustomSources();
        list.RemoveAll(x => x.Id == src.Id);
        _settings.SaveCustomSources(list);
        ReloadCustomSources();
    }

    // ── Network & Notifications Commands ─────────────────────────────
    [RelayCommand]
    private void SaveNetworkOverrides()
    {
        _settings.CustomProxyUrl = CustomProxyUrl;
        _settings.CustomUserAgent = CustomUserAgent;
        _toast.Show("Network Saved", "Proxy and User-Agent settings updated.");
    }

    [RelayCommand]
    private void SendTestNotification() =>
        _toast.Show("LuaRepaks Notification", $"Toast active at {ToastPosition} for {ToastDurationSeconds}s.");

    // ── Storage & Settings Export/Import/Reset ───────────────────────
    [RelayCommand]
    private async Task RefreshStorageStatsAsync()
    {
        var (covers, details, staging) = await Task.Run(() => (
            StorageDiagnosticsService.InspectFolder("Covers", StorageDiagnosticsService.CoversDir),
            StorageDiagnosticsService.InspectFolder("AppInfo", StorageDiagnosticsService.DetailsDir),
            StorageDiagnosticsService.InspectFolder("Staging", StorageDiagnosticsService.StagingDir)));

        CoversCacheLabel = $"{covers.SizeLabel} ({covers.FileCount} files)";
        DetailsCacheLabel = $"{details.SizeLabel} ({details.FileCount} files)";
        StagingCacheLabel = $"{staging.SizeLabel} ({staging.FileCount} files)";
    }

    [RelayCommand]
    private async Task ClearCoversCacheAsync()
    {
        int n = await Task.Run(() => StorageDiagnosticsService.ClearFolder(StorageDiagnosticsService.CoversDir));
        ImagePathToSourceConverter.ClearCache();
        await RefreshStorageStatsAsync();
        _toast.Show("Covers Cache Cleared", $"Removed {n} cached cover images.");
    }

    [RelayCommand]
    private async Task ClearDetailsCacheAsync()
    {
        int n = await Task.Run(() => StorageDiagnosticsService.ClearFolder(StorageDiagnosticsService.DetailsDir));
        await RefreshStorageStatsAsync();
        _toast.Show("AppInfo Cache Cleared", $"Removed {n} cached app metadata files.");
    }

    [RelayCommand]
    private async Task ClearStagingCacheAsync()
    {
        int n = await Task.Run(() => StorageDiagnosticsService.ClearFolder(StorageDiagnosticsService.StagingDir));
        await RefreshStorageStatsAsync();
        _toast.Show("Staging Cleared", $"Removed {n} temporary download files.");
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        Directory.CreateDirectory(SettingsService.DataDir);
        Process.Start(new ProcessStartInfo(SettingsService.DataDir) { UseShellExecute = true });
    }

    [RelayCommand]
    private void ExportSettings()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export LuaRepaks Settings",
            Filter = "JSON File (*.json)|*.json",
            FileName = $"luarepaks-settings-{DateTime.Now:yyyyMMdd}.json",
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, _settings.ExportToJson());
            _toast.Show("Settings Exported", Path.GetFileName(dlg.FileName));
        }
    }

    [RelayCommand]
    private void ImportSettings()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Import LuaRepaks Settings",
            Filter = "JSON File (*.json)|*.json",
        };
        if (dlg.ShowDialog() == true)
        {
            if (_settings.ImportFromJson(File.ReadAllText(dlg.FileName)))
            {
                LoadAllFromSettings();
                _themes.ApplyCurrentTheme();
                _toast.Show("Settings Imported", "Preferences restored and applied live.");
            }
            else
            {
                _toast.Show("Import Failed", "The selected file is not a valid LuaRepaks settings JSON.", error: true);
            }
        }
    }

    [RelayCommand]
    private void ResetAllSettings()
    {
        var res = System.Windows.MessageBox.Show(
            "Reset all LuaRepaks visual, download, FitGirl, and behavior settings back to Hydra Obsidian defaults? (Your Steam path, unlocker mode, and saved repacks will be kept.)",
            "Reset Settings",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Warning);
        if (res != System.Windows.MessageBoxResult.Yes) return;

        _settings.ResetToDefaults(keepAccountAndSteam: true);
        LoadAllFromSettings();
        _themes.ApplyCurrentTheme();
        _toast.Show("Settings Reset", "All preferences restored to defaults.");
    }

    // ── Account, Steam, Hubcap, Updates (preserved from LuaTools) ────
    private void RefreshSteam()
    {
        string? path = _steam.EffectivePath;
        IsSteamOverridden = _steam.IsOverridden;
        SteamPath = path ?? Resources.Strings.Settings_SteamNotFound;
        SteamSource = IsSteamOverridden ? Resources.Strings.Settings_SteamSource_Custom
            : path is null ? Resources.Strings.Settings_SteamSource_NotFound
            : Resources.Strings.Settings_SteamSource_Auto;
        SteamWarning = path is not null && !_steam.IsValid ? Resources.Strings.Settings_SteamWarning_NoExe : null;
    }

    public void RefreshAccount()
    {
        IsGuest = _auth.IsGuest;
        DisplayName = _auth.DisplayName;
        Email = _auth.Email;
        AvatarUrl = _auth.AvatarUrl;
        IsBotProvisioned = _auth.IsBotProvisioned;
        if (!IsGuest) LoginRequiredMessage = null;
    }

    [RelayCommand] private void DismissBotBanner() => BotBannerDismissed = true;
    [RelayCommand] private async Task SignInAsync() { if (RequestSignIn is not null) await RequestSignIn(); }
    [RelayCommand] private void SignOut() => _auth.SignOut();

    [RelayCommand]
    private async Task SignInWithCodeAsync()
    {
        string code = CodeInput.Trim();
        if (code.Length != 6) return;
        IsRedeemingCode = true;
        CodeError = null;
        try
        {
            await _auth.SignInWithCodeAsync(code);
            CodeInput = "";
        }
        catch (Exception ex) { CodeError = ex.Message; }
        finally { IsRedeemingCode = false; }
    }

    [RelayCommand]
    private void OverrideSteamFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = Resources.Strings.Settings_ChooseSteamFolder,
            InitialDirectory = _steam.EffectivePath ?? "",
        };
        if (dialog.ShowDialog() == true)
        {
            _settings.SteamPathOverride = dialog.FolderName;
            RefreshSteam();
        }
    }

    [RelayCommand]
    private void ClearSteamOverride()
    {
        _settings.SteamPathOverride = null;
        RefreshSteam();
    }

    [RelayCommand]
    private void OpenSteamFolder()
    {
        string? path = _steam.EffectivePath;
        if (path is not null && Directory.Exists(path))
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    [RelayCommand] private void OpenWebsite() => Process.Start(new ProcessStartInfo(AppConfig.ApiBaseUrl) { UseShellExecute = true });
    [RelayCommand] private void OpenHubcap() => Process.Start(new ProcessStartInfo(AppConfig.HubcapBaseUrl) { UseShellExecute = true });
    [RelayCommand] private void OpenFitGirlApiRepo() => Process.Start(new ProcessStartInfo("https://github.com/blazturk/fitgirl-repacks-api") { UseShellExecute = true });

    [RelayCommand]
    private async Task RefreshHubcapStatsAsync()
    {
        string? key = _settings.HubcapApiKey;
        if (string.IsNullOrEmpty(key)) return;
        IsRefreshingHubcapStats = true;
        try { HubcapStats = await _hubcap.GetStatsAsync(key); }
        catch { HubcapStats = null; }
        finally { IsRefreshingHubcapStats = false; }
    }

    [RelayCommand]
    private async Task ValidateAndSaveHubcapKeyAsync()
    {
        string key = HubcapKeyInput.Trim();
        if (!HubcapService.IsValidKeyFormat(key))
        {
            ShowHubcapStatus(Resources.Strings.Settings_HubcapKeyBad, isError: true);
            return;
        }
        IsValidatingHubcapKey = true;
        try
        {
            var stats = await _hubcap.GetStatsAsync(key);
            if (stats is null)
            {
                ShowHubcapStatus(Resources.Strings.Settings_HubcapKeyError, isError: true);
                return;
            }
            _settings.HubcapApiKey = key;
            HubcapIsKeyConfigured = true;
            HubcapKeyInput = "";
            HubcapKeyStatus = null;
            HubcapStats = stats;
        }
        finally { IsValidatingHubcapKey = false; }
    }

    [RelayCommand]
    private void ClearHubcapKey()
    {
        _settings.HubcapApiKey = null;
        HubcapIsKeyConfigured = false;
        HubcapKeyInput = "";
        HubcapKeyStatus = null;
        HubcapStats = null;
    }

    private void ShowHubcapStatus(string text, bool isError)
    {
        HubcapKeyStatus = text;
        HubcapKeyStatusColor = isError ? "#EF4444" : "#22C55E";
    }

    private static string FormatHubcapStats(HubcapStats stats)
    {
        string usage = string.Format(Resources.Strings.Settings_HubcapKeyOk, stats.DailyUsage, stats.DailyLimit);
        if (DateTimeOffset.TryParse(stats.ApiKeyExpiresAt, out var expiry))
            return string.Format(Resources.Strings.Settings_HubcapKeyOkExpiry, stats.DailyUsage, stats.DailyLimit, expiry.ToString("yyyy-MM-dd"));
        return usage;
    }

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private async Task CheckForUpdatesAsync()
    {
        IsCheckingForUpdates = true;
        UpdateStatus = Resources.Strings.Settings_Update_Checking;
        try
        {
            var result = await _updates.CheckAndStageAsync();
            UpdateStatus = result switch
            {
                UpdateCheckResult.Ready => string.Format(Resources.Strings.Settings_Update_Ready, _updates.StagedVersion),
                UpdateCheckResult.UpToDate => Resources.Strings.Plugin_Toast_UpToDate,
                UpdateCheckResult.NotInstalled => Resources.Strings.Settings_Update_DevBuild,
                _ => Resources.Strings.Err_UpdateServerUnreachable,
            };
            if (result == UpdateCheckResult.Ready) RequestUpdateRestartPrompt?.Invoke();
        }
        finally { IsCheckingForUpdates = false; }
    }

    private bool CanCheckForUpdates() => !IsCheckingForUpdates;
}
