using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LuaToolsGui.Models;
using LuaToolsGui.Services;

namespace LuaToolsGui.ViewModels;

/// <summary>Unified showcase card displayed in the Hydra-style Home grid &amp; hero banner.</summary>
public class HomeCardItem
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string SourceBadge { get; init; } = "Steam";
    public string? ImageUrl { get; init; }
    public ImageSource? LocalCover { get; init; }
    public long? SteamAppId { get; init; }
    public FitGirlRepack? FitGirlRepack { get; init; }
    public bool IsLibraryItem { get; init; }
    public bool IsFitGirl => FitGirlRepack is not null;
    public string? Description { get; init; }
}

/// <summary>
/// Hydra-inspired Home view: live status strip, cinematic Hero Banner, category filter pills
/// (Hot Now, FitGirl Latest, Pink Paw, New Releases, Recently Added), Surprise Me launcher,
/// 4-column artwork grid, and optional Drop Zone.
/// </summary>
public partial class HomeViewModel : ObservableObject
{
    public Action<long>? NavigateToGame { get; set; }
    public Action<long>? NavigateToSteamCatalogue { get; set; }
    public Action<FitGirlRepack>? NavigateToFitGirlRepack { get; set; }
    public Action? NavigateToCatalogue { get; set; }
    public Action? NavigateToPlugin { get; set; }
    public Action? NavigateToManage { get; set; }
    public Action? NavigateToSettings { get; set; }
    public Action? NavigateToMode { get; set; }

    private readonly SteamService _steam;
    private readonly AuthService _auth;
    private readonly SteamAppListCache _appList;
    private readonly SteamAppInfoCache _appInfo;
    private readonly CoverCache _covers;
    private readonly UnlockerService _unlocker;
    private readonly PluginInstallerService _plugin;
    private readonly ToastService _toast;
    private readonly LuaToolsApiClient _api;
    private readonly FitGirlService _fitgirl;
    private readonly HardwareAppIdService _hardware;
    private readonly SettingsService _settings;

    public DropInstallViewModel Drop { get; }

    // ── Live Category Collections ────────────────────────────────────
    private List<HomeCardItem> _hotNow = [];
    private List<HomeCardItem> _fitGirlLatest = [];
    private List<HomeCardItem> _pinkPaw = [];
    private List<HomeCardItem> _newReleases = [];
    private List<HomeCardItem> _recentLibrary = [];
    private List<HomeCardItem> _heroPool = [];
    private int _heroIndex;
    private bool _discoveryLoaded;
    private bool _discoveryInFlight;
    private DateTime _lastPluginCheckUtc = DateTime.MinValue;
    private string? _lastLibraryFingerprint;
    private bool _libraryLoadedOnce;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveSectionTitle))]
    private string _activeCategory = "HotNow";

    public string ActiveSectionTitle => ActiveCategory switch
    {
        "FitGirlLatest" => "Latest FitGirl Repacks",
        "PinkPaw" => "Pink Paw Award Repacks",
        "NewReleases" => "New Steam Releases",
        "Recent" => "Recently Added to Library",
        _ => "Hot Now",
    };

    [ObservableProperty]
    private IReadOnlyList<HomeCardItem> _activeCards = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHero))]
    private HomeCardItem? _heroItem;

    public bool HasHero => HeroItem is not null && ShowHeroBanner;

    [ObservableProperty] private bool _isLoadingDiscovery;

    // ── Customization Visibility Toggles ─────────────────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHero))]
    private bool _showHeroBanner = true;

    [ObservableProperty] private bool _showDropZone = true;

    // ── Compact Status Strip Properties ──────────────────────────────
    [ObservableProperty] private int _gameCount;
    [ObservableProperty] private int _savedRepackCount;
    [ObservableProperty] private string _pluginStatusText = Resources.Strings.Plugin_Checking;
    [ObservableProperty] private string _pluginStatusColor = "#A1A1AA";
    [ObservableProperty] private bool _showPluginInstall;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NotInstallingPlugin))]
    private bool _isInstallingPlugin;
    public bool NotInstallingPlugin => !IsInstallingPlugin;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecent))]
    private ObservableCollection<LuaTileViewModel> _recent = [];
    public bool HasRecent => Recent.Count > 0;

    [ObservableProperty] private bool _steamFound;
    [ObservableProperty] private string _steamStatus = Resources.Strings.Home_CheckingSteam;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGuest))]
    private bool _isSignedIn;
    public bool IsGuest => !IsSignedIn;
    [ObservableProperty] private string _accountStatus = Resources.Strings.Home_BrowsingAsGuest;
    [ObservableProperty] private string _modeStatus = Resources.Strings.Home_NoModeSelected;
    [ObservableProperty] private string _fitGirlProviderBadge = "FitGirl: Hybrid";

    public HomeViewModel(
        SteamService steam,
        AuthService auth,
        SteamAppListCache appList,
        SteamAppInfoCache appInfo,
        CoverCache covers,
        DropInstallViewModel drop,
        UnlockerService unlocker,
        PluginInstallerService plugin,
        ToastService toast,
        LuaToolsApiClient api,
        FitGirlService fitgirl,
        HardwareAppIdService hardware,
        SettingsService settings)
    {
        _steam = steam;
        _auth = auth;
        _appList = appList;
        _appInfo = appInfo;
        _covers = covers;
        _unlocker = unlocker;
        _plugin = plugin;
        _toast = toast;
        _api = api;
        _fitgirl = fitgirl;
        _hardware = hardware;
        _settings = settings;
        Drop = drop;

        _auth.AuthStateChanged += RefreshAccount;
        _settings.SettingChanged += OnSettingChanged;
        SyncVisibilitySettings();
    }

    private void OnSettingChanged(string prop)
    {
        if (prop is nameof(SettingsService.ShowHomeHeroBanner)
            or nameof(SettingsService.ShowHomeDropZone)
            or nameof(SettingsService.FitGirlProviderMode)
            or nameof(SettingsService.GetSavedRepacks)
            or "*")
        {
            SyncVisibilitySettings();
        }
    }

    private void SyncVisibilitySettings()
    {
        ShowHeroBanner = _settings.ShowHomeHeroBanner;
        ShowDropZone = _settings.ShowHomeDropZone;
        SavedRepackCount = _settings.GetSavedRepacks().Count;
        FitGirlProviderBadge = $"FitGirl: {_settings.FitGirlProviderMode}";
    }

    partial void OnActiveCategoryChanged(string value) => RebuildActiveCards();

    // ── Commands ─────────────────────────────────────────────────────
    [RelayCommand]
    private void SelectCategory(string category) => ActiveCategory = category;

    [RelayCommand]
    private void OpenCard(HomeCardItem? card)
    {
        if (card is null) return;
        if (card.IsFitGirl && card.FitGirlRepack is not null)
        {
            NavigateToFitGirlRepack?.Invoke(card.FitGirlRepack);
        }
        else if (card.IsLibraryItem && card.SteamAppId is { } libId)
        {
            NavigateToGame?.Invoke(libId);
        }
        else if (card.SteamAppId is { } appId)
        {
            NavigateToSteamCatalogue?.Invoke(appId);
        }
        else
        {
            NavigateToCatalogue?.Invoke();
        }
    }

    [RelayCommand]
    private void OpenHero() => OpenCard(HeroItem);

    [RelayCommand]
    private void NextHero()
    {
        if (_heroPool.Count == 0) return;
        _heroIndex = (_heroIndex + 1) % _heroPool.Count;
        HeroItem = _heroPool[_heroIndex];
    }

    [RelayCommand]
    private void SurpriseMe()
    {
        var pool = _fitGirlLatest.Concat(_pinkPaw).Concat(_hotNow).Concat(_newReleases).ToList();
        if (pool.Count == 0)
        {
            NavigateToCatalogue?.Invoke();
            return;
        }
        var picked = pool[Random.Shared.Next(pool.Count)];
        OpenCard(picked);
    }

    [RelayCommand] private void OpenGame(LuaTileViewModel tile) => NavigateToGame?.Invoke(tile.AppId);
    [RelayCommand] private void OpenPlugin() => NavigateToPlugin?.Invoke();
    [RelayCommand] private void OpenManage() => NavigateToManage?.Invoke();
    [RelayCommand] private void OpenSettings() => NavigateToSettings?.Invoke();
    [RelayCommand] private void OpenMode() => NavigateToMode?.Invoke();
    [RelayCommand] private void OpenCatalogue() => NavigateToCatalogue?.Invoke();

    [RelayCommand]
    private async Task RefreshDiscoveryAsync()
    {
        _discoveryLoaded = false;
        await LoadDiscoveryAsync(force: true);
    }

    [RelayCommand]
    private async Task InstallPlugin()
    {
        if (IsInstallingPlugin) return;
        var confirm = System.Windows.MessageBox.Show(
            Resources.Strings.Plugin_Confirm_RestartBody,
            Resources.Strings.Plugin_Confirm_RestartCaption,
            System.Windows.MessageBoxButton.OKCancel,
            System.Windows.MessageBoxImage.Warning);
        if (confirm != System.Windows.MessageBoxResult.OK) return;

        IsInstallingPlugin = true;
        PluginStatusText = Resources.Strings.Plugin_Checking;
        PluginStatusColor = "#A1A1AA";
        try
        {
            var (ok, error) = await _plugin.InstallAsync(progress: null);
            _toast.Show(Resources.Strings.Plugin_Toast_Title, ok
                ? Resources.Strings.Plugin_Toast_Installed
                : string.Format(Resources.Strings.Plugin_Toast_InstallFailed, error), error: !ok);
        }
        finally
        {
            IsInstallingPlugin = false;
            await RefreshPluginStatusAsync();
        }
    }

    // ── Loading ──────────────────────────────────────────────────────
    public async Task LoadAsync(bool force = false)
    {
        SyncVisibilitySettings();
        RefreshSteam();
        RefreshAccount();
        RefreshMode();
        if (force || DateTime.UtcNow - _lastPluginCheckUtc > TimeSpan.FromSeconds(60))
        {
            _lastPluginCheckUtc = DateTime.UtcNow;
            _ = RefreshPluginStatusAsync();
        }
        _ = LoadDiscoveryAsync(force: force);
        await RefreshLibraryAsync(force: force);
    }

    private async Task LoadDiscoveryAsync(bool force)
    {
        if (_discoveryInFlight) return;
        if (_discoveryLoaded && !force && _hotNow.Count > 0) return;
        _discoveryInFlight = true;
        IsLoadingDiscovery = true;

        try
        {
            var steamTask = _api.GetFeaturedAsync();
            var fgLatestTask = _fitgirl.GetRepacksAsync(categoryId: 5, page: 1, perPage: 12, bypassCache: force);
            var fgPinkPawTask = _fitgirl.GetRepacksAsync(categoryId: 45, page: 1, perPage: 12, bypassCache: force);

            // 1. Render Steam Featured IMMEDIATELY as soon as Steam responds (~300ms) so the Home page never stalls.
            var (topSellers, newReleases) = await steamTask;
            var steamHot = topSellers
                .Where(i => !_hardware.IsBlacklisted(i.Id))
                .Take(12)
                .Select(i => new HomeCardItem
                {
                    Title = i.Name,
                    Subtitle = "Steam · Manifests & FitGirl lookup",
                    SourceBadge = "Steam",
                    ImageUrl = i.LargeCapsuleImage,
                    SteamAppId = i.Id,
                    Description = $"Top trending on Steam (AppID {i.Id}). Inspect manifest sources and matching FitGirl repacks.",
                })
                .ToList();

            _newReleases = newReleases
                .Where(i => !_hardware.IsBlacklisted(i.Id))
                .Take(12)
                .Select(i => new HomeCardItem
                {
                    Title = i.Name,
                    Subtitle = "New Release · Steam & Repacks",
                    SourceBadge = "Steam",
                    ImageUrl = i.LargeCapsuleImage,
                    SteamAppId = i.Id,
                    Description = $"Newly released on Steam (AppID {i.Id}).",
                })
                .ToList();

            _hotNow = steamHot.ToList();
            foreach (var extra in _newReleases)
            {
                if (_hotNow.Count >= 12) break;
                if (!_hotNow.Any(c => string.Equals(c.Title, extra.Title, StringComparison.OrdinalIgnoreCase)))
                    _hotNow.Add(extra);
            }

            if (_hotNow.Count > 0)
            {
                _heroPool = _hotNow.Where(c => !string.IsNullOrWhiteSpace(c.ImageUrl)).Take(6).ToList();
                if (_heroPool.Count > 0) { _heroIndex = 0; HeroItem = _heroPool[0]; }
                RebuildActiveCards();
                // Stop showing spinner over already-populated Steam tabs while secondary feeds finish.
                if (ActiveCategory is "HotNow" or "NewReleases" or "Recent")
                    IsLoadingDiscovery = false;
            }

            // 2. Merge live FitGirl Repacks as soon as they finish downloading.
            await Task.WhenAll(fgLatestTask, fgPinkPawTask);

            _fitGirlLatest = fgLatestTask.Result.Items
                .Select(r => new HomeCardItem
                {
                    Title = r.CleanTitle.Length > 0 ? r.CleanTitle : r.Title,
                    Subtitle = !string.IsNullOrWhiteSpace(r.SizeSummary) ? r.SizeSummary : r.DownloadAvailabilitySummary,
                    SourceBadge = "FitGirl",
                    ImageUrl = r.CoverUrl,
                    FitGirlRepack = r,
                    Description = r.Description ?? $"{r.GenresDisplay} · {r.SizeSummary} · {r.Languages}",
                })
                .ToList();

            _pinkPaw = fgPinkPawTask.Result.Items
                .Select(r => new HomeCardItem
                {
                    Title = r.CleanTitle.Length > 0 ? r.CleanTitle : r.Title,
                    Subtitle = !string.IsNullOrWhiteSpace(r.SizeSummary) ? $"Pink Paw · {r.SizeSummary}" : "Pink Paw Award Repack",
                    SourceBadge = "Pink Paw",
                    ImageUrl = r.CoverUrl,
                    FitGirlRepack = r,
                    Description = r.Description ?? $"{r.GenresDisplay} · {r.SizeSummary}",
                })
                .ToList();

            // Fill any remaining slots in Hot Now up to 12 with Pink Paw & Latest FitGirl Repacks
            foreach (var extra in _pinkPaw.Concat(_fitGirlLatest))
            {
                if (_hotNow.Count >= 12) break;
                if (!_hotNow.Any(c => string.Equals(c.Title, extra.Title, StringComparison.OrdinalIgnoreCase)))
                    _hotNow.Add(extra);
            }

            _heroPool = _hotNow.Take(4).Concat(_pinkPaw.Take(4)).Concat(_fitGirlLatest.Take(4))
                .Where(c => !string.IsNullOrWhiteSpace(c.ImageUrl))
                .ToList();

            if (HeroItem is null && _heroPool.Count > 0)
            {
                _heroIndex = 0;
                HeroItem = _heroPool[0];
            }

            if (_hotNow.Count == 0 && _fitGirlLatest.Count > 0 && ActiveCategory == "HotNow")
                ActiveCategory = "FitGirlLatest";
            else
                RebuildActiveCards();

            if (_hotNow.Count > 0 || _fitGirlLatest.Count > 0)
                _discoveryLoaded = true;
        }
        catch { /* offline safe — leave _discoveryLoaded false so next visit retries */ }
        finally
        {
            _discoveryInFlight = false;
            IsLoadingDiscovery = false;
        }
    }

    private void RebuildActiveCards()
    {
        var list = ActiveCategory switch
        {
            "FitGirlLatest" => _fitGirlLatest,
            "PinkPaw" => _pinkPaw,
            "NewReleases" => _newReleases,
            "Recent" => _recentLibrary,
            _ => _hotNow,
        };

        // Single reference swap fires 1 PropertyChanged instead of Clear + N CollectionChanged layout passes.
        ActiveCards = list.ToList();
    }

    private async Task RefreshPluginStatusAsync()
    {
        try
        {
            var st = await _plugin.GetStatusAsync(force: false);
            bool installed = st.FrontendInstalled && st.DllInstalled;
            ShowPluginInstall = !installed;
            (PluginStatusText, PluginStatusColor) =
                !installed ? (Resources.Strings.Plugin_Status_NotInstalled, "#A1A1AA")
                : st.UpdateAvailable ? (Resources.Strings.Plugin_Badge_UpdateAvailable, "#F59E0B")
                : (st.InstalledTag is { } tag
                      ? $"Plugin {tag}"
                      : Resources.Strings.Plugin_Status_Installed, "#22C55E");
        }
        catch { }
    }

    private void RefreshMode() =>
        ModeStatus = _unlocker.SelectedModeDisplayName is { } name
            ? $"Mode: {name}"
            : Resources.Strings.Home_NoModeSelected;

    private void RefreshSteam()
    {
        SteamFound = _steam.IsValid;
        SteamStatus = SteamFound
            ? "Steam Connected"
            : Resources.Strings.Home_SteamNotFound;
    }

    public async Task RefreshLibraryAsync(bool force = false)
    {
        SavedRepackCount = _settings.GetSavedRepacks().Count;

        string? dir = _steam.StPlugInDir;
        if (dir is null || !Directory.Exists(dir))
        {
            _lastLibraryFingerprint = "";
            _libraryLoadedOnce = true;
            GameCount = 0;
            Recent = [];
            _recentLibrary = [];
            if (ActiveCategory == "Recent") RebuildActiveCards();
            return;
        }

        // Skip redundant disk scan + cover decode when switching back to Home if stplug-in hasn't changed.
        string fingerprint = await Task.Run(() => ManageViewModel.ComputeStPluginFingerprint(dir));
        if (!force && _libraryLoadedOnce && fingerprint == _lastLibraryFingerprint)
            return;

        await _appList.EnsureLoadedAsync();

        var existingById = Recent.ToDictionary(t => t.AppId);
        var tiles = await Task.Run(() =>
            Directory.EnumerateFiles(dir, "*.lua")
                .Select(path => (path, name: Path.GetFileNameWithoutExtension(path)))
                .Where(f => long.TryParse(f.name, out _))
                .Select(f =>
                {
                    long appid = long.Parse(f.name);
                    var info = new FileInfo(f.path);
                    var added = info.LastWriteTime > info.CreationTime ? info.LastWriteTime : info.CreationTime;
                    if (existingById.TryGetValue(appid, out var prev) && prev.AddedAt == added)
                        return prev;
                    string? name = _appList.GetName(appid) ?? _appInfo.GetCached(appid)?.Name;
                    return new LuaTileViewModel(appid, f.path, added, name ?? string.Format(Resources.Strings.Common_AppFallback, appid), name is null);
                })
                .OrderByDescending(t => t.AddedAt)
                .ToList());

        _lastLibraryFingerprint = fingerprint;
        _libraryLoadedOnce = true;
        GameCount = tiles.Count;
        var recent = tiles.Take(12).ToList();
        Recent = new ObservableCollection<LuaTileViewModel>(recent);

        // Resolve recent covers concurrently off-UI instead of serially.
        await Task.WhenAll(recent.Select(t => t.EnsureResolvedAsync(_appInfo, _covers)));

        _recentLibrary = recent.Select(t => new HomeCardItem
        {
            Title = t.Name,
            Subtitle = $"AppID {t.AppId} · {t.AddedLabel}",
            SourceBadge = "Lua",
            LocalCover = t.Cover,
            ImageUrl = t.Cover is null ? SteamAppInfoCache.GuessHeaderImageUrl(t.AppId) : null,
            SteamAppId = t.AppId,
            IsLibraryItem = true,
        }).ToList();

        if (ActiveCategory == "Recent") RebuildActiveCards();
    }

    private void RefreshAccount()
    {
        IsSignedIn = _auth.IsSignedIn;
        AccountStatus = IsSignedIn
            ? (_auth.DisplayName is { } n ? n : Resources.Strings.Home_SignedIn)
            : Resources.Strings.Home_BrowsingAsGuest;
    }
}
