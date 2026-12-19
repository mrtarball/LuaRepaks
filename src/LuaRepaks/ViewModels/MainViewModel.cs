using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using LuaToolsGui.Services.Downloads;
using LuaToolsGui.Services.Torrents;

namespace LuaToolsGui.ViewModels;

/// <summary>Compact sidebar game entry shown in the Hydra-style Quick Library panel.</summary>
public partial class SidebarGameEntry : ObservableObject
{
    public string Title { get; init; } = "";
    public string Initial => string.IsNullOrWhiteSpace(Title) ? "?" : Title.Trim()[..1].ToUpperInvariant();
    public long? SteamAppId { get; init; }
    public SavedRepackEntry? SavedRepack { get; init; }
    public bool IsRepack => SavedRepack is not null;
    public bool IsFavorite { get; init; }
    public string PlaytimeTooltip { get; init; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCover))]
    private ImageSource? _localCover;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCover))]
    private string? _coverUrl;

    public bool HasCover => LocalCover is not null || !string.IsNullOrWhiteSpace(CoverUrl);
}

/// <summary>One suggestion row in the live top-bar search autocomplete dropdown.</summary>
public sealed record GlobalAutocompleteItem(
    string Section,
    string Title,
    string Subtitle,
    long? SteamAppId,
    SavedRepackEntry? SavedEntry)
{
    public bool HasSteamAppId => SteamAppId.HasValue;
}

public partial class MainViewModel : ObservableObject
{
    private readonly AuthService _auth;
    private readonly SteamService _steam;
    private readonly SettingsService _settings;
    private readonly DownloadQueue _queue;
    private readonly TorrentClientService _torrents;
    private readonly ManageViewModel _manage;
    private readonly CoverCache _covers;
    private readonly SteamAppInfoCache _appInfo;
    private readonly LuaToolsApiClient _api;
    private readonly HardwareAppIdService _hardware;
    private CancellationTokenSource? _sidebarCoverCts;
    private CancellationTokenSource? _autocompleteCts;

    public OnboardingViewModel Onboarding { get; }
    public CommandPaletteViewModel CommandPalette { get; }

    public string VersionLabel { get; } = $"v{ReadVersion()}";

    private static string ReadVersion()
    {
        var info = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var ver = info ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "2.0.0";
        int plus = ver.IndexOf('+');
        return plus >= 0 ? ver[..plus] : ver;
    }

    // ── Navigation Callbacks (wired by MainWindow) ───────────────────
    public Action<string>? NavigateRequested { get; set; }
    public Action<string>? GlobalSearchRequested { get; set; }
    public Action<long>? OpenLibraryGameRequested { get; set; }
    public Action<SavedRepackEntry>? OpenSavedRepackRequested { get; set; }
    public Action<long, string>? OpenSteamGameDetailRequested { get; set; }
    public Action<long, string>? FetchSteamLuaRequested { get; set; }
    public Action? ToggleBigPictureRequested { get; set; }
    public Action? NavigateBackRequested { get; set; }
    public Action? NavigateForwardRequested { get; set; }

    // ── Active Page & History State ──────────────────────────────────
    [ObservableProperty] private string _activePage = "Home";
    [ObservableProperty] private bool _canGoBack;
    [ObservableProperty] private bool _canGoForward;
    [ObservableProperty] private string _globalSearchText = "";
    [ObservableProperty] private bool _isAutocompleteOpen;
    [ObservableProperty] private bool _isFocusMode;
    [ObservableProperty] private bool _showToolsMenu = true;

    public ObservableCollection<GlobalAutocompleteItem> AutocompleteItems { get; } = [];

    partial void OnGlobalSearchTextChanged(string value) => _ = UpdateGlobalAutocompleteAsync(value);

    // ── Layout Customization Bindings ────────────────────────────────
    [ObservableProperty] private double _sidebarWidth = 236;
    [ObservableProperty] private bool _showSidebarQuickLibrary = true;
    [ObservableProperty] private bool _enableBlurEffects = true;

    // ── Auth & Account State ─────────────────────────────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRealUser))]
    [NotifyPropertyChangedFor(nameof(AccountHeaderTitle))]
    [NotifyPropertyChangedFor(nameof(FooterStatus))]
    private bool _isGuest = true;

    public bool IsRealUser => !IsGuest;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccountHeaderTitle))]
    private string? _displayName;
    [ObservableProperty] private string? _avatarUrl;

    public string AccountHeaderTitle => !IsGuest && !string.IsNullOrWhiteSpace(DisplayName) ? DisplayName! : "Sign in";
    public string FooterStatus => $"{VersionLabel} · {(IsGuest ? Resources.Strings.Nav_Footer_Guest : Resources.Strings.Nav_Footer_LoggedIn)}";

    [ObservableProperty] private bool _isSigningIn;
    [ObservableProperty] private string? _signInError;

    // ── Live Downloads Status Footer & Badge ─────────────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveDownloads))]
    [NotifyPropertyChangedFor(nameof(DownloadStatusFooter))]
    private int _activeDownloadsCount;

    public bool HasActiveDownloads => ActiveDownloadsCount > 0;
    public string DownloadStatusFooter => ActiveDownloadsCount > 0
        ? $"{ActiveDownloadsCount} active download{(ActiveDownloadsCount == 1 ? "" : "s")} in progress"
        : "No downloads in progress";

    // ── Hydra Sidebar Quick Library ──────────────────────────────────
    private List<SidebarGameEntry> _allSidebarGames = [];
    private string? _lastSidebarSignature;
    public ObservableCollection<SidebarGameEntry> SidebarGames { get; } = [];

    [ObservableProperty] private string _sidebarLibraryFilter = "";
    [ObservableProperty] private int _sidebarGamesCount;

    partial void OnSidebarLibraryFilterChanged(string value) => ApplySidebarLibraryFilter();

    public MainViewModel(
        AuthService auth,
        SteamService steam,
        OnboardingViewModel onboarding,
        CommandPaletteViewModel commandPalette,
        SettingsService settings,
        DownloadQueue queue,
        TorrentClientService torrents,
        ManageViewModel manage,
        CoverCache covers,
        SteamAppInfoCache appInfo,
        LuaToolsApiClient api,
        HardwareAppIdService hardware)
    {
        _auth = auth;
        _steam = steam;
        Onboarding = onboarding;
        CommandPalette = commandPalette;
        _settings = settings;
        _queue = queue;
        _torrents = torrents;
        _manage = manage;
        _covers = covers;
        _appInfo = appInfo;
        _api = api;
        _hardware = hardware;

        _auth.AuthStateChanged += RefreshAccountState;
        _queue.StateChanged += RefreshDownloadCount;
        _torrents.StateChanged += RefreshDownloadCount;
        _manage.LibraryUpdated += RefreshSidebarLibrary;
        _settings.SettingChanged += OnSettingChanged;

        SyncLayoutSettings();
        RefreshAccountState();
        RefreshDownloadCount();
        RefreshSidebarLibrary();
    }

    private void OnSettingChanged(string prop)
    {
        if (prop is nameof(SettingsService.SidebarWidth)
            or nameof(SettingsService.ShowSidebarQuickLibrary)
            or nameof(SettingsService.EnableBlurEffects)
            or nameof(SettingsService.GetSavedRepacks)
            or "*")
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                SyncLayoutSettings();
                RefreshSidebarLibrary();
            });
        }
    }

    private void SyncLayoutSettings()
    {
        SidebarWidth = _settings.SidebarWidth;
        ShowSidebarQuickLibrary = _settings.ShowSidebarQuickLibrary;
        EnableBlurEffects = _settings.EnableBlurEffects;
    }

    private void RefreshAccountState()
    {
        IsGuest = _auth.IsGuest;
        DisplayName = _auth.DisplayName;
        AvatarUrl = _auth.AvatarUrl;
    }

    private void RefreshDownloadCount()
    {
        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            ActiveDownloadsCount = _queue.ActiveCount + _torrents.ActiveCount;
        });
    }

    public void RefreshSidebarLibrary()
    {
        // Preserve already-loaded small frozen icons so refreshes never blank out or re-decode existing rows.
        var cachedIcons = new Dictionary<long, ImageSource>();
        foreach (var prev in _allSidebarGames)
            if (prev.SteamAppId is { } id && prev.LocalCover is not null)
                cachedIcons[id] = prev.LocalCover;

        var list = new List<SidebarGameEntry>();

        foreach (var r in _settings.GetSavedRepacks())
        {
            list.Add(new SidebarGameEntry
            {
                Title = r.Title,
                CoverUrl = r.EffectiveCover,
                SavedRepack = r,
                IsFavorite = r.IsFavorite,
                PlaytimeTooltip = $"{r.Title} · {r.PlaytimeLabel}",
            });
        }

        string? steamPath = _steam.EffectivePath;
        foreach (var t in _manage.AllTilesSnapshot)
        {
            var meta = _settings.GetGameMeta($"steam:{t.AppId}");
            ImageSource? icon = cachedIcons.TryGetValue(t.AppId, out var existingIcon) ? existingIcon : t.Cover;
            var entry = new SidebarGameEntry
            {
                Title = t.Name,
                LocalCover = icon,
                SteamAppId = t.AppId,
                IsFavorite = meta.IsFavorite,
                PlaytimeTooltip = $"{t.Name} · {meta.PlaytimeLabel}",
            };
            list.Add(entry);
        }

        // Pin ★ Favorites to the top of the Hydra sidebar
        list = list
            .OrderByDescending(g => g.IsFavorite)
            .ThenBy(g => g.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Skip touching SidebarGames if the sidebar roster is identical (prevents list layout flicker on tab switches).
        string sig = string.Join('\n', list.Select(g =>
            $"{g.SteamAppId}|{g.SavedRepack?.Id}|{g.Title}|{g.IsFavorite}|{g.CoverUrl}|{g.PlaytimeTooltip}"));
        if (sig == _lastSidebarSignature && _allSidebarGames.Count == list.Count)
            return;

        _lastSidebarSignature = sig;
        _allSidebarGames = list;
        SidebarGamesCount = list.Count;
        ApplySidebarLibraryFilter();
        _ = ResolveSidebarIconsAsync(list, steamPath);
    }

    /// <summary>
    /// Resolve crisp small icons for every sidebar Steam game off the UI thread:
    ///   1. Steam's local appcache\librarycache square game icon (exact Hydra look, instant, works for brand-new titles)
    ///   2. CoverCache local disk file (%AppData%\LuaToolsGui\covers\&lt;appid&gt;.jpg)
    ///   3. Remote resolution via appdetails (content-hashed header_image) + Steam CDN fallbacks
    /// </summary>
    private async Task ResolveSidebarIconsAsync(List<SidebarGameEntry> entries, string? steamPath)
    {
        _sidebarCoverCts?.Cancel();
        var cts = _sidebarCoverCts = new CancellationTokenSource();
        var token = cts.Token;

        var steamEntries = entries.Where(e => e.SteamAppId.HasValue && e.LocalCover is null).ToList();
        if (steamEntries.Count == 0) return;

        try
        {
            await Parallel.ForEachAsync(
                steamEntries,
                new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = token },
                async (entry, ct) =>
                {
                    long appId = entry.SteamAppId!.Value;

                    // 1. Instant local disk check: Steam's own square icon or cached cover in CoverCache
                    string? localPath =
                        CoverCache.TryFindSteamLibraryCacheArt(steamPath, appId, preferSquareIcon: true)
                        ?? _covers.GetLocalPath(appId);

                    // 2. Network resolve (appdetails content-hashed URL + CDN fallbacks)
                    if (localPath is null)
                    {
                        try { localPath = await LuaTileViewModel.ResolveCoverFileAsync(appId, _appInfo, _covers); }
                        catch { }
                    }

                    if (localPath is null || ct.IsCancellationRequested) return;

                    var bmp = LoadSmallFrozenIcon(localPath);
                    if (bmp is not null && !ct.IsCancellationRequested)
                    {
                        Application.Current?.Dispatcher.InvokeAsync(() => entry.LocalCover = bmp);
                    }
                });
        }
        catch (OperationCanceledException) { }
    }

    private static ImageSource? LoadSmallFrozenIcon(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 64; // crisp 20px–32px retina thumbnail, tiny memory footprint
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    private void ApplySidebarLibraryFilter()
    {
        string q = SidebarLibraryFilter.Trim();
        SidebarGames.Clear();
        IEnumerable<SidebarGameEntry> seq = string.IsNullOrEmpty(q)
            ? _allSidebarGames
            : _allSidebarGames.Where(g => g.Title.Contains(q, StringComparison.OrdinalIgnoreCase));

        foreach (var item in seq.Take(120))
            SidebarGames.Add(item);
    }

    public async Task InitializeAsync()
    {
        await _auth.InitializeAsync();
        RefreshAccountState();
    }

    // ── Commands ─────────────────────────────────────────────────────
    [RelayCommand] private void Navigate(string pageKey) => NavigateRequested?.Invoke(pageKey);
    [RelayCommand] private void GoBack() => NavigateBackRequested?.Invoke();
    [RelayCommand] private void GoForward() => NavigateForwardRequested?.Invoke();
    [RelayCommand] private void ToggleFocusMode() => IsFocusMode = !IsFocusMode;
    [RelayCommand] private void ToggleToolsMenu() => ShowToolsMenu = !ShowToolsMenu;
    [RelayCommand] private void OpenCommandPalette() => CommandPalette.Open();
    [RelayCommand] private void EnterBigPicture() => ToggleBigPictureRequested?.Invoke();
    [RelayCommand] private void DismissAutocomplete()
    {
        _autocompleteCts?.Cancel();
        IsAutocompleteOpen = false;
    }

    [RelayCommand]
    private void SubmitGlobalSearch()
    {
        _autocompleteCts?.Cancel();
        IsAutocompleteOpen = false;
        if (!string.IsNullOrWhiteSpace(GlobalSearchText))
            GlobalSearchRequested?.Invoke(GlobalSearchText);
    }

    [RelayCommand]
    private void SelectAutocompleteItem(GlobalAutocompleteItem? item)
    {
        if (item is null) return;
        _autocompleteCts?.Cancel();
        IsAutocompleteOpen = false;
        GlobalSearchText = "";
        if (item.SavedEntry is not null)
            OpenSavedRepackRequested?.Invoke(item.SavedEntry);
        else if (item.SteamAppId is { } id)
            OpenSteamGameDetailRequested?.Invoke(id, item.Title);
    }

    [RelayCommand]
    private void FetchLuaAutocompleteItem(GlobalAutocompleteItem? item)
    {
        if (item?.SteamAppId is not { } id) return;
        _autocompleteCts?.Cancel();
        IsAutocompleteOpen = false;
        GlobalSearchText = "";
        FetchSteamLuaRequested?.Invoke(id, item.Title);
    }

    internal static long? TryExtractSearchAppId(string query)
    {
        if (SteamLinkParser.AppIdFrom(query) is { } linkId)
            return linkId;
        if (long.TryParse(query.Trim(), out long numericId) && numericId > 0 && numericId < 2_000_000_000)
            return numericId;
        return null;
    }

    private async Task UpdateGlobalAutocompleteAsync(string rawQuery)
    {
        _autocompleteCts?.Cancel();
        string q = rawQuery.Trim();
        if (q.Length < 2)
        {
            AutocompleteItems.Clear();
            IsAutocompleteOpen = false;
            return;
        }

        var cts = _autocompleteCts = new CancellationTokenSource();
        var ct = cts.Token;

        // 1. Instant local Library matches (Steam tiles + local games)
        var instant = new List<GlobalAutocompleteItem>();
        foreach (var tile in _manage.AllTilesSnapshot.Where(t => t.Matches(q)).Take(5))
            instant.Add(new GlobalAutocompleteItem("In Library", tile.Name, $"AppID {tile.AppId} · {tile.PlaytimeLabel}", tile.AppId, null));
        foreach (var saved in _settings.GetSavedRepacks().Where(r => r.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(4))
            instant.Add(new GlobalAutocompleteItem("In Library", saved.Title, $"{saved.SourceName} · {saved.PlaytimeLabel}", null, saved));

        AutocompleteItems.Clear();
        foreach (var item in instant) AutocompleteItems.Add(item);
        IsAutocompleteOpen = AutocompleteItems.Count > 0;

        // 2. Debounced official Steam Store suggestions (plus Steam URL / numeric AppID lookup)
        try
        {
            await Task.Delay(260, ct);
            var existingIds = new HashSet<long>(instant.Where(i => i.SteamAppId.HasValue).Select(i => i.SteamAppId!.Value));

            long? linkAppId = SteamLinkParser.AppIdFrom(q);
            long? directAppId = TryExtractSearchAppId(q);
            if (directAppId is { } id && !_hardware.IsBlacklisted(id) && !existingIds.Contains(id))
            {
                var details = await _api.GetDetailsAsync(id.ToString(), ct);
                if (ct.IsCancellationRequested) return;
                if (details is not null && !existingIds.Contains(details.AppId))
                {
                    existingIds.Add(details.AppId);
                    AutocompleteItems.Add(new GlobalAutocompleteItem("Steam Store", details.Name, $"AppID {details.AppId}", details.AppId, null));
                }
            }

            if (linkAppId is null)
            {
                var storeResults = await _api.SearchAsync(q, ct);
                if (ct.IsCancellationRequested) return;

                foreach (var r in storeResults.Where(r => !_hardware.IsBlacklisted(r.AppId) && !existingIds.Contains(r.AppId)).Take(5))
                {
                    existingIds.Add(r.AppId);
                    AutocompleteItems.Add(new GlobalAutocompleteItem("Steam Store", r.Name, $"AppID {r.AppId}", r.AppId, null));
                }
            }

            IsAutocompleteOpen = AutocompleteItems.Count > 0;
        }
        catch (OperationCanceledException) { }
        catch { /* offline — keep instant library matches */ }
    }

    [RelayCommand]
    private void OpenSidebarGame(SidebarGameEntry entry)
    {
        if (entry.SteamAppId is { } id)
            OpenLibraryGameRequested?.Invoke(id);
        else if (entry.SavedRepack is not null)
            OpenSavedRepackRequested?.Invoke(entry.SavedRepack);
    }

    [RelayCommand]
    private void QuickScanLibrary() => _manage.RefreshCommand.Execute(null);

    [RelayCommand]
    private async Task SignInAsync()
    {
        if (IsSigningIn) return;
        IsSigningIn = true;
        SignInError = null;
        try
        {
            await _auth.SignInAsync();
            RefreshAccountState();
        }
        catch (Exception ex)
        {
            SignInError = ex.Message;
        }
        finally
        {
            IsSigningIn = false;
        }
    }

    [RelayCommand]
    private void RestartSteam()
    {
        if (_settings.ConfirmDestructiveActions)
        {
            var result = MessageBox.Show(
                Resources.Strings.Main_RestartSteam_Ask,
                Resources.Strings.Manage_RestartSteam_Title,
                MessageBoxButton.OKCancel,
                MessageBoxImage.Question);
            if (result != MessageBoxResult.OK) return;
        }

        if (!_steam.RestartSteam())
            MessageBox.Show(
                Resources.Strings.Manage_RestartSteam_Failed,
                Resources.Strings.Manage_RestartSteam_Title,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
    }
}
