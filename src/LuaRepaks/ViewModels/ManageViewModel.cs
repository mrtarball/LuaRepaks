using System.Diagnostics;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using LuaToolsGui.Services.Torrents;
using Microsoft.Win32;

namespace LuaToolsGui.ViewModels;

/// <summary>One installed lua file (a game added to Steam via config\stplug-in\&lt;appid&gt;.lua).</summary>
public partial class LuaTileViewModel : ObservableObject
{
    public long AppId { get; }
    public string FilePath { get; }
    public DateTime AddedAt { get; }
    // Invariant culture so the month is always the 3-letter abbreviation ("Jun", not "June" or a
    // localized long form), 2-digit year ("'26"). Keeps the combined "Added … • Released …" line
    // short enough to fit the card.
    public string AddedLabel =>
        "Added " + AddedAt.ToString(@"MMM d, \'yy", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Steam release date for the card (e.g. "Released Feb 24, 2022"), or "" until details
    /// are cached. Set by <see cref="UpdateReleaseLabel"/> once the appdetails blob is available.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddedReleaseLabel))]
    private string _releaseLabel = "";

    /// <summary>Single-line combined label for the card: "Added … • Released …" (just the Added part
    /// until the release date is known). Keeps both dates on one row so they don't clip the card.</summary>
    public string AddedReleaseLabel =>
        string.IsNullOrEmpty(ReleaseLabel) ? AddedLabel : $"{AddedLabel}  •  {ReleaseLabel}";

    private int _resolving; // 0/1 in-progress guard; retries on later views while Cover is still null
    private bool _nameIsPlaceholder; // cleared once a real name is resolved, so we stop re-fetching

    [ObservableProperty] private string _name;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EffectivePoster))]
    private ImageSource? _cover;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EffectivePoster))]
    private ImageSource? _posterCover;

    public ImageSource? EffectivePoster => PosterCover ?? Cover;

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isFavorite;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string _status = "None";

    public bool HasStatus => !string.IsNullOrWhiteSpace(Status) && !Status.Equals("None", StringComparison.OrdinalIgnoreCase);

    [ObservableProperty] private string _playtimeLabel = "0 minutes";
    public List<string> Collections { get; set; } = [];

    public void ApplyUserMeta(GameUserMeta meta)
    {
        IsFavorite = meta.IsFavorite;
        Status = string.IsNullOrWhiteSpace(meta.Status) ? "None" : meta.Status;
        PlaytimeLabel = meta.PlaytimeLabel;
        Collections = meta.Collections.ToList();
    }

    /// <summary>True once this app's full details are cached (so filters/sort can use it).</summary>
    [ObservableProperty] private bool _detailsLoaded;

    /// <summary>Which stored lua this game is currently running ("Default", "Build 18234567", …), shown
    /// on the Builds page's game list. Null on the Manage page, which doesn't display it.</summary>
    [ObservableProperty] private string? _variantBadge;

    /// <summary>Populate <see cref="ReleaseLabel"/> from cached app-details (no-op until they exist).
    /// Shows Steam's own date string ("Released 24 Feb, 2022"); blank for unreleased/unknown.</summary>
    public void UpdateReleaseLabel(SteamAppInfoCache appInfo)
    {
        var data = appInfo.GetFilterData(AppId);
        string? text = data?.ReleaseDateText;
        if (string.IsNullOrWhiteSpace(text)) { ReleaseLabel = ""; return; }

        // Shorten a 4-digit year to 2 digits ("May 26, 2025" → "May 26, '25") to keep the combined
        // line on one row. Leaves non-date wording ("Coming soon") untouched.
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\b(19|20)(\d{2})\b", "'$2");
        ReleaseLabel = $"Released {text}";
    }

    /// <summary>Raised when IsSelected changes so the page can update its selection count/bar.</summary>
    public Action? SelectionChanged { get; set; }
    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke();

    public LuaTileViewModel(long appId, string filePath, DateTime addedAt, string name, bool nameIsPlaceholder)
    {
        AppId = appId;
        FilePath = filePath;
        AddedAt = addedAt;
        _name = name;
        _nameIsPlaceholder = nameIsPlaceholder;
        // Cover stays blank until resolved: avoids flashing Steam's "Header Capsule" placeholder.
    }

    /// <summary>
    /// For a VISIBLE tile: ensure the cover + 600x900 vertical poster files (warming if needed), decode off-UI, show them.
    /// Retries on later views while Cover is still null (so transient failures self-heal).
    /// </summary>
    public async Task EnsureResolvedAsync(SteamAppInfoCache appInfo, CoverCache covers, string? steamPath = null)
    {
        // Refresh the release label whenever a card is (re)shown. Its details may have backfilled
        // since the last ApplyFilter pass. Cheap (reads the memoized filter cache).
        if (string.IsNullOrEmpty(ReleaseLabel)) OnUi(() => UpdateReleaseLabel(appInfo));

        if (Cover is not null && PosterCover is not null) return;
        if (Interlocked.Exchange(ref _resolving, 1) == 1) return;
        try
        {
            string? customPath = CoverCache.GetCustomCoverPath($"steam:{AppId}");
            if (customPath is not null)
            {
                var customImg = await Task.Run(() => LoadFrozen(customPath, 300));
                if (customImg is not null) OnUi(() => { PosterCover = customImg; Cover = customImg; });
                return;
            }

            if (Cover is null)
            {
                string? local = await ResolveCoverFileAsync(AppId, appInfo, covers,
                    name => { if (_nameIsPlaceholder) SetName(name); });

                if (_nameIsPlaceholder)
                {
                    var info = appInfo.GetCached(AppId) ?? await appInfo.ResolveAsync(AppId);
                    if (!string.IsNullOrWhiteSpace(info?.Name)) SetName(info!.Name);
                }

                if (local is not null)
                {
                    var image = await Task.Run(() => LoadFrozen(local, 248));
                    if (image is not null) OnUi(() => Cover = image);
                }
            }

            if (PosterCover is null)
            {
                string? posterPath = await covers.EnsurePosterAsync(AppId, steamPath);
                if (posterPath is not null)
                {
                    var posterImg = await Task.Run(() => LoadFrozen(posterPath, 300));
                    if (posterImg is not null) OnUi(() => PosterCover = posterImg);
                }
            }
        }
        finally
        {
            Interlocked.Exchange(ref _resolving, 0);
        }
    }

    public async Task ReloadCoversAsync(SteamAppInfoCache appInfo, CoverCache covers, string? steamPath)
    {
        OnUi(() => { Cover = null; PosterCover = null; });
        await EnsureResolvedAsync(appInfo, covers, steamPath);
    }

    /// <summary>
    /// Ensure the cover image FILE exists on disk (no decode, no UI). Used by the background prefetch
    /// so the visible page can decode instantly. Order: disk → CDN guess → appdetails header_image.
    /// Only flags "no cover" when Steam definitively has none, never on a transient rate-limit.
    /// </summary>
    public static async Task<string?> ResolveCoverFileAsync(
        long appId, SteamAppInfoCache appInfo, CoverCache covers, Action<string>? onName = null)
    {
        string? local = covers.GetLocalPath(appId);
        if (local is not null) return local;
        if (covers.IsKnownMissing(appId)) return null;

        // Fast path: predictable CDN URL. The grey "Header Capsule" placeholder it can serve for newer
        // apps is fingerprinted + rejected by CoverCache, so this falls through to header_image below.
        local = await covers.EnsureAsync(appId, SteamAppInfoCache.GuessHeaderImageUrl(appId));
        if (local is not null) return local;

        // Slow path: appdetails header_image (throttled) + optional name backfill.
        var info = appInfo.GetCached(appId) ?? await appInfo.ResolveAsync(appId);
        if (onName is not null && !string.IsNullOrWhiteSpace(info?.Name)) onName(info!.Name);
        if (!string.IsNullOrWhiteSpace(info?.HeaderImage))
            local = await covers.EnsureAsync(appId, info!.HeaderImage!);

        // Extra CDN fallbacks for newer or unusual apps whose header_image missed
        if (local is null)
        {
            string[] fallbacks =
            [
                $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg",
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/capsule_231x87.jpg",
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg",
            ];
            foreach (string url in fallbacks)
            {
                local = await covers.EnsureAsync(appId, url);
                if (local is not null) break;
            }
        }

        // info != null means appdetails answered (so an empty header = genuinely no cover).
        // info == null means we couldn't reach it (rate-limited/offline). Don't give up, retry later.
        if (local is null && info is not null) covers.MarkMissing(appId);
        return local;
    }

    /// <summary>Decode a local image file into a frozen, thumbnail-sized bitmap (off-UI, lock-free).</summary>
    private static ImageSource? LoadFrozen(string path, int decodeWidth = 248)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad; // load fully, release the file handle
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null; // unreadable file → leave blank
        }
    }

    private void SetName(string name)
    {
        _nameIsPlaceholder = false; // got a real name. Don't re-resolve
        OnUi(() => Name = name);
    }

    private static void OnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) action();
        else dispatcher.Invoke(action);
    }

    public bool Matches(string q) =>
        Name.Contains(q, StringComparison.OrdinalIgnoreCase) || AppId.ToString().Contains(q);
}

public partial class ManageViewModel : PagedListViewModel<LuaTileViewModel>
{
    private readonly SteamService _steam;
    private readonly SteamAppListCache _appList;
    private readonly SteamAppInfoCache _appInfo;
    private readonly CoverCache _covers;
    private readonly ToastService _toast;
    private readonly SettingsService _settings;
    private readonly SteamlessService _steamless;
    private readonly FitGirlService _fitgirl;
    private readonly TorrentClientService _torrents;
    private readonly PlaytimeTrackerService _playtime;
    private readonly SaveBackupService _saveBackups;

    private List<LuaTileViewModel> _all = [];
    private CancellationTokenSource? _prefetchCts;
    private Task? _activeLoadTask;
    private string? _lastStPluginFingerprint;

    /// <summary>Set by App so "Update" can navigate to the Add page pre-seeded with the appid.</summary>
    public Action<long>? NavigateToAdd { get; set; }

    /// <summary>Set by App so "Manage Build" can open this game on the Builds page.</summary>
    public Action<long>? NavigateToBuilds { get; set; }

    /// <summary>Set by App so "Find FitGirl Repack" jumps to Catalogue filtered to that title.</summary>
    public Action<string>? NavigateToFitGirlSearch { get; set; }

    /// <summary>Set by App so the "+" Library button opens Catalogue.</summary>
    public Action? NavigateToCatalogue { get; set; }

    /// <summary>Set by App so clicking "Open Full Page" navigates to the Hydra Game Detail hub.</summary>
    public Action<long>? NavigateToGameDetail { get; set; }

    /// <summary>Set by App so clicking a local/saved game opens its full Game Detail hub.</summary>
    public Action<SavedRepackEntry>? NavigateToSavedGameDetail { get; set; }

    /// <summary>Set by App to jump to the Downloads tab after queueing an in-app torrent.</summary>
    public Action? RequestShowDownloads { get; set; }

    /// <summary>Fired whenever the library list changes so the Hydra sidebar quick list stays synced.</summary>
    public event Action? LibraryUpdated;

    // ── Hydra Library View Mode & Source Filter ──────────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllTab))]
    [NotifyPropertyChangedFor(nameof(IsLuaTab))]
    [NotifyPropertyChangedFor(nameof(IsRepacksTab))]
    [NotifyPropertyChangedFor(nameof(ShowLuaSection))]
    [NotifyPropertyChangedFor(nameof(ShowRepacksSection))]
    private string _libraryTab = "All"; // "All" | "Lua" | "Repacks"

    public bool IsAllTab => LibraryTab == "All";
    public bool IsLuaTab => LibraryTab == "Lua";
    public bool IsRepacksTab => LibraryTab == "Repacks";
    public bool ShowLuaSection => LibraryTab is "All" or "Lua";
    public bool ShowRepacksSection => (LibraryTab is "All" or "Repacks") && SavedRepacks.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPosterView))]
    [NotifyPropertyChangedFor(nameof(IsWideView))]
    [NotifyPropertyChangedFor(nameof(IsListView))]
    private string _viewMode = "Poster"; // "Poster" | "Wide" | "List"

    public bool IsPosterView => ViewMode == "Poster";
    public bool IsWideView => ViewMode == "Wide";
    public bool IsListView => ViewMode == "List";

    partial void OnViewModeChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            _settings.LibraryViewMode = value;
    }

    [ObservableProperty] private bool _showAppIdsOnCards = true;
    [ObservableProperty] private bool _showReleaseDatesOnCards = true;
    [ObservableProperty] private bool _showCardBadges = true;

    public ObservableCollection<SavedRepackEntry> SavedRepacks { get; } = [];
    public bool HasSavedRepacks => SavedRepacks.Count > 0;
    public IReadOnlyList<LuaTileViewModel> AllTilesSnapshot => _all;

    // Paging (Items/PageSize/CurrentPage/…), the filtered slice, refresh cooldown, IsLoading/EmptyMessage
    // and the empty-state gating all live in PagedListViewModel<LuaTileViewModel>.

    [ObservableProperty] private string _searchText = "";

    // ── Filters & sort (Manage page) ─────────────────────────────────
    [ObservableProperty] private bool _isFilterPanelOpen;

    // "Any" sentinel = no filter for that category.
    public const string AnyOption = "Any";

    // Dropdown option lists. Seeded with "Any" so the default shows before library details load
    // (PopulateFilterOptions re-adds the real values, keeping "Any" first).
    public ObservableCollection<string> TypeOptions { get; } = [AnyOption];
    public ObservableCollection<string> GenreOptions { get; } = [AnyOption];
    public ObservableCollection<string> YearOptions { get; } = [AnyOption];
    public ObservableCollection<string> PriceOptions { get; } = [AnyOption, "Free", "Paid"];
    // Static like Price: stored VALUES stay English (localized for display via FilterOptionDisplayConverter).
    public ObservableCollection<string> ContentOptions { get; } = [AnyOption, "Hide adult", "Adult only"];
    public ObservableCollection<string> StatusOptions { get; } = [AnyOption, "Playing", "Backlog", "Completed", "Dropped"];
    public ObservableCollection<string> CollectionOptions { get; } = [AnyOption];
    public ObservableCollection<string> SortOptions { get; } =
        ["Recently added", "Name (A–Z)", "Favorites first", "Release date (newest)", "Metacritic", "Most reviewed"];

    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasActiveFilters))] private string _selectedType = AnyOption;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasActiveFilters))] private string _selectedGenre = AnyOption;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasActiveFilters))] private string _selectedYear = AnyOption;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasActiveFilters))] private string _selectedPrice = AnyOption;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasActiveFilters))] private string _selectedContent = AnyOption;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasActiveFilters))] private string _selectedStatus = AnyOption;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasActiveFilters))] private string _selectedCollection = AnyOption;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasActiveFilters))] private bool _favoritesOnly;
    [ObservableProperty] private string _selectedSort = "Recently added";
    [ObservableProperty] private string _newCollectionInput = "";

    // Pagination (PageSizeOptions/SelectedPageSize/CurrentPage/PageNumbers/Prev-Next-GoToPage/…) is
    // inherited from PagedListViewModel<LuaTileViewModel>; page size persists via SavePageSizeSetting below.
    protected override void SavePageSizeSetting(int size) => _settings.ManagePageSize = size;

    public bool HasActiveFilters =>
        SelectedType != AnyOption || SelectedGenre != AnyOption || SelectedYear != AnyOption ||
        SelectedPrice != AnyOption || SelectedContent != AnyOption ||
        SelectedStatus != AnyOption || SelectedCollection != AnyOption || FavoritesOnly;

    // How many library apps still lack cached details while a filter is active (can't be filtered yet).
    // The text updates as the count ticks down. HasPendingDetails (which drives the spinner's
    // Visibility) is a SEPARATE bool that only flips at the 0/non-0 boundary, so a count change
    // doesn't re-fire the visibility binding and restart the ProgressRing animation.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilterPendingText))]
    private int _pendingDetailsCount;

    [ObservableProperty] private bool _hasPendingDetails;

    partial void OnPendingDetailsCountChanged(int value) => HasPendingDetails = value > 0;

    public string FilterPendingText =>
        string.Format(Resources.Strings.Manage_FetchingDetails, PendingDetailsCount);

    partial void OnSelectedTypeChanged(string value) => ApplyFilter();
    partial void OnSelectedGenreChanged(string value) => ApplyFilter();
    partial void OnSelectedYearChanged(string value) => ApplyFilter();
    partial void OnSelectedPriceChanged(string value) => ApplyFilter();
    partial void OnSelectedContentChanged(string value) => ApplyFilter();
    partial void OnSelectedStatusChanged(string value) => ApplyFilter();
    partial void OnSelectedCollectionChanged(string value) => ApplyFilter();
    partial void OnFavoritesOnlyChanged(bool value) { ApplyFilter(); RefreshSavedRepacks(); }
    partial void OnSelectedSortChanged(string value) => ApplyFilter();

    // IsLoading, EmptyMessage and the HasItems/ShowItems/IsEmpty gating are inherited from the base.

    // ── Detail flyout ───────────────────────────────────────────────
    // The depot/DLC breakdown that used to live here now belongs to the Builds page (BuildsViewModel),
    // where it can also show manifest pins per build. This flyout is cover + title + actions only.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen))]
    private LuaTileViewModel? _selectedTile;

    public bool IsDetailOpen => SelectedTile is not null;

    // ── Multi-select ────────────────────────────────────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelecting))]
    [NotifyPropertyChangedFor(nameof(SelectionLabel))]
    private int _selectedCount;

    public bool IsSelecting => SelectedCount > 0;
    public string SelectionLabel => string.Format(Resources.Strings.Manage_SelectionLabel, SelectedCount);

    public ManageViewModel(SteamService steam, SteamAppListCache appList, SteamAppInfoCache appInfo,
        CoverCache covers, ToastService toast, SettingsService settings,
        SteamlessService steamless, FitGirlService fitgirl, TorrentClientService torrents,
        PlaytimeTrackerService playtime, SaveBackupService saveBackups)
    {
        _steam = steam;
        _appList = appList;
        _appInfo = appInfo;
        _covers = covers;
        _toast = toast;
        _settings = settings;
        _steamless = steamless;
        _fitgirl = fitgirl;
        _torrents = torrents;
        _playtime = playtime;
        _saveBackups = saveBackups;
        InitPageSize(settings.ManagePageSize);

        _viewMode = settings.LibraryViewMode;
        _selectedSort = settings.DefaultLibrarySort;
        if (settings.HideAdultContentByDefault) _selectedContent = "Hide adult";
        SyncDisplaySettings();
        RebuildCollectionOptions();
        RefreshSavedRepacks();

        _playtime.PlaytimeUpdated += () => OnUi(RefreshSavedRepacks);

        _settings.SettingChanged += prop =>
        {
            if (prop is nameof(SettingsService.LibraryViewMode)
                or nameof(SettingsService.ShowAppIdsOnCards)
                or nameof(SettingsService.ShowReleaseDatesOnCards)
                or nameof(SettingsService.ShowCardBadges)
                or nameof(SettingsService.GetSavedRepacks)
                or nameof(SettingsService.GetCustomCollections)
                or nameof(SettingsService.GetGameMeta)
                or "*")
            {
                OnUi(() =>
                {
                    SyncDisplaySettings();
                    RebuildCollectionOptions();
                    RefreshTileMetadata();
                    RefreshSavedRepacks();
                });
            }
        };
    }

    private void RebuildCollectionOptions() =>
        RebuildOptionList(CollectionOptions, _settings.GetCustomCollections());

    private void RefreshTileMetadata()
    {
        foreach (var tile in _all)
            tile.ApplyUserMeta(_settings.GetGameMeta($"steam:{tile.AppId}"));
    }

    private void SyncDisplaySettings()
    {
        ViewMode = _settings.LibraryViewMode;
        ShowAppIdsOnCards = _settings.ShowAppIdsOnCards;
        ShowReleaseDatesOnCards = _settings.ShowReleaseDatesOnCards;
        ShowCardBadges = _settings.ShowCardBadges;
    }

    public void RefreshSavedRepacks()
    {
        SavedRepacks.Clear();
        string q = SearchText.Trim();
        foreach (var r in _settings.GetSavedRepacks()
            .OrderByDescending(x => x.IsFavorite)
            .ThenByDescending(x => x.LastPlayedAt ?? x.SavedAt))
        {
            if (FavoritesOnly && !r.IsFavorite) continue;
            if (SelectedStatus != AnyOption && !string.Equals(r.Status, SelectedStatus, StringComparison.OrdinalIgnoreCase)) continue;
            if (SelectedCollection != AnyOption && !r.Collections.Contains(SelectedCollection, StringComparer.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrEmpty(q) || r.Title.Contains(q, StringComparison.OrdinalIgnoreCase))
                SavedRepacks.Add(r);
        }
        OnPropertyChanged(nameof(HasSavedRepacks));
        OnPropertyChanged(nameof(ShowRepacksSection));
    }

    [RelayCommand] private void SetLibraryTab(string tab) => LibraryTab = tab;
    [RelayCommand] private void SetViewMode(string mode) => ViewMode = mode;
    [RelayCommand] private void OpenCatalogue() => NavigateToCatalogue?.Invoke();
    [RelayCommand] private void ToggleFavoritesFilter() => FavoritesOnly = !FavoritesOnly;

    [RelayCommand]
    private void OpenFullGamePage(LuaTileViewModel? tile)
    {
        tile ??= SelectedTile;
        if (tile is null) return;
        CloseDetail();
        NavigateToGameDetail?.Invoke(tile.AppId);
    }

    [RelayCommand]
    private void OpenSavedGameDetail(SavedRepackEntry? entry)
    {
        if (entry is null) return;
        NavigateToSavedGameDetail?.Invoke(entry);
    }

    [RelayCommand]
    private void ToggleFavorite(LuaTileViewModel? tile)
    {
        tile ??= SelectedTile;
        if (tile is null) return;
        _settings.UpdateGameMeta($"steam:{tile.AppId}", m => m.IsFavorite = !m.IsFavorite);
        tile.ApplyUserMeta(_settings.GetGameMeta($"steam:{tile.AppId}"));
        ApplyFilter(resetPage: false);
        LibraryUpdated?.Invoke();
    }

    [RelayCommand]
    private void ToggleSavedFavorite(SavedRepackEntry? entry)
    {
        if (entry is null) return;
        entry.IsFavorite = !entry.IsFavorite;
        _settings.AddOrUpdateSavedRepack(entry);
        RefreshSavedRepacks();
        LibraryUpdated?.Invoke();
    }

    [RelayCommand] private void SetStatusPlaying(LuaTileViewModel? t) => SetTileStatus(t, "Playing");
    [RelayCommand] private void SetStatusBacklog(LuaTileViewModel? t) => SetTileStatus(t, "Backlog");
    [RelayCommand] private void SetStatusCompleted(LuaTileViewModel? t) => SetTileStatus(t, "Completed");
    [RelayCommand] private void SetStatusDropped(LuaTileViewModel? t) => SetTileStatus(t, "Dropped");
    [RelayCommand] private void ClearTileStatus(LuaTileViewModel? t) => SetTileStatus(t, "None");

    private void SetTileStatus(LuaTileViewModel? tile, string status)
    {
        tile ??= SelectedTile;
        if (tile is null) return;
        _settings.UpdateGameMeta($"steam:{tile.AppId}", m => m.Status = status);
        tile.ApplyUserMeta(_settings.GetGameMeta($"steam:{tile.AppId}"));
        ApplyFilter(resetPage: false);
        _toast.Show(tile.Name, status == "None" ? "Status cleared." : $"Marked as {status}.");
    }

    [RelayCommand]
    private void AddNewCollection()
    {
        string name = NewCollectionInput.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        var list = _settings.GetCustomCollections();
        if (!list.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            list.Add(name);
            _settings.SaveCustomCollections(list);
            RebuildCollectionOptions();
        }
        NewCollectionInput = "";
        SelectedCollection = name;
        _toast.Show("Collection Created", $"Added collection \"{name}\".");
    }

    [RelayCommand]
    private void AddTileToSelectedCollection(LuaTileViewModel? tile)
    {
        tile ??= SelectedTile;
        if (tile is null) return;
        string target = SelectedCollection != AnyOption
            ? SelectedCollection
            : _settings.GetCustomCollections().FirstOrDefault() ?? "Favorites";
        _settings.UpdateGameMeta($"steam:{tile.AppId}", m =>
        {
            if (m.Collections.Contains(target, StringComparer.OrdinalIgnoreCase))
                m.Collections.RemoveAll(c => c.Equals(target, StringComparison.OrdinalIgnoreCase));
            else
                m.Collections.Add(target);
        });
        tile.ApplyUserMeta(_settings.GetGameMeta($"steam:{tile.AppId}"));
        ApplyFilter(resetPage: false);
        bool inCol = tile.Collections.Contains(target, StringComparer.OrdinalIgnoreCase);
        _toast.Show(tile.Name, inCol ? $"Added to \"{target}\"." : $"Removed from \"{target}\".");
    }

    [RelayCommand]
    private async Task SetCustomCoverAsync(LuaTileViewModel? tile)
    {
        tile ??= SelectedTile;
        if (tile is null) return;
        var dlg = new OpenFileDialog
        {
            Title = $"Choose custom poster/cover for {tile.Name}",
            Filter = "Images (*.jpg;*.jpeg;*.png;*.webp;*.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp",
        };
        if (dlg.ShowDialog() != true) return;
        string? saved = CoverCache.SaveCustomCover($"steam:{tile.AppId}", dlg.FileName);
        if (saved is null)
        {
            _toast.Show("Custom Cover Failed", "Could not copy the selected image.", error: true);
            return;
        }
        _settings.UpdateGameMeta($"steam:{tile.AppId}", m => m.CustomCoverPath = saved);
        await tile.ReloadCoversAsync(_appInfo, _covers, _steam.EffectivePath);
        LibraryUpdated?.Invoke();
        _toast.Show("Custom Cover Set", $"Updated artwork for {tile.Name}.");
    }

    [RelayCommand]
    private async Task ResetCustomCoverAsync(LuaTileViewModel? tile)
    {
        tile ??= SelectedTile;
        if (tile is null) return;
        CoverCache.ClearCustomCover($"steam:{tile.AppId}");
        _settings.UpdateGameMeta($"steam:{tile.AppId}", m => m.CustomCoverPath = null);
        await tile.ReloadCoversAsync(_appInfo, _covers, _steam.EffectivePath);
        LibraryUpdated?.Invoke();
        _toast.Show("Cover Reset", $"Restored default Steam artwork for {tile.Name}.");
    }

    [RelayCommand]
    private async Task BackupSaveNowAsync(LuaTileViewModel? tile)
    {
        tile ??= SelectedTile;
        if (tile is null) return;
        string key = $"steam:{tile.AppId}";
        var meta = _settings.GetGameMeta(key);
        string? folder = _saveBackups.DetectSaveFolder(tile.Name, tile.AppId, meta.CustomSavePath);
        if (folder is null)
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = $"Select save-game folder for {tile.Name}",
                UseDescriptionForTitle = true,
            };
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrWhiteSpace(dlg.SelectedPath))
                return;
            folder = dlg.SelectedPath;
            _settings.UpdateGameMeta(key, m => m.CustomSavePath = folder);
        }

        var (ok, msg, _) = await _saveBackups.CreateBackupAsync(key, tile.Name, folder);
        _toast.Show(ok ? $"Save Backed Up — {tile.Name}" : "Save Backup Failed", msg, error: !ok);
    }

    [RelayCommand]
    private async Task ScanLocalFoldersAsync()
    {
        var dirs = _settings.GetGameScanDirectories();
        if (dirs.Count == 0)
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Choose a folder containing installed local games (e.g. D:\\Games)",
                UseDescriptionForTitle = true,
            };
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrWhiteSpace(dlg.SelectedPath))
                return;
            dirs.Add(dlg.SelectedPath);
            _settings.SaveGameScanDirectories(dirs);
        }

        var found = await _playtime.ScanFoldersForGamesAsync(dirs, addToLibrary: true);
        RefreshSavedRepacks();
        LibraryUpdated?.Invoke();
        _toast.Show("Local Folder Scan", found.Count > 0
            ? $"Added {found.Count} local game(s) to your library."
            : "No new game executables found in your scan folders.");
    }

    [RelayCommand]
    private void FindFitGirlRepack(LuaTileViewModel tile)
    {
        CloseDetail();
        NavigateToFitGirlSearch?.Invoke(tile.Name);
    }

    [RelayCommand]
    private async Task LaunchSavedRepackMagnetAsync(SavedRepackEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.MagnetUrl))
        {
            OpenSavedRepackPage(entry);
            return;
        }
        if (_settings.TorrentClientMode == "BuiltIn")
        {
            try
            {
                var (_, alreadyExisted) = await _torrents.AddMagnetWithStatusAsync(
                    entry.MagnetUrl,
                    title: entry.Title,
                    coverUrl: entry.EffectiveCover,
                    pageUrl: entry.PageUrl,
                    sourceName: entry.SourceName);
                _toast.Show(entry.Title, alreadyExisted
                    ? "Already queued in Downloads."
                    : "Added magnet to built-in BitTorrent client.");
                RequestShowDownloads?.Invoke();
            }
            catch (Exception ex)
            {
                _toast.Show("BitTorrent Error", ex.Message, error: true);
            }
            return;
        }
        var (ok, msg) = _fitgirl.LaunchMagnet(entry.MagnetUrl);
        _toast.Show(entry.Title, msg, error: !ok);
    }

    [RelayCommand]
    private void OpenSavedRepackPage(SavedRepackEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.PageUrl)) return;
        try { Process.Start(new ProcessStartInfo(entry.PageUrl) { UseShellExecute = true }); }
        catch { }
    }

    [RelayCommand]
    private void AttachOrLaunchExe(SavedRepackEntry entry)
    {
        if (entry.HasLocalExe && File.Exists(entry.LocalExecutablePath))
        {
            var (ok, msg) = _playtime.LaunchTrackedGame(entry);
            _toast.Show(ok ? "Launching Game" : "Launch Failed", msg, error: !ok);
            return;
        }

        var dlg = new OpenFileDialog
        {
            Title = $"Select game executable for {entry.Title}",
            Filter = "Executables (*.exe)|*.exe|All files (*.*)|*.*",
        };
        if (dlg.ShowDialog() == true)
        {
            var all = _settings.GetSavedRepacks();
            var match = all.FirstOrDefault(x => x.Id == entry.Id);
            if (match is not null)
            {
                match.LocalExecutablePath = dlg.FileName;
                _settings.SaveRepacks(all);
                RefreshSavedRepacks();
                _toast.Show("Executable Linked", $"{entry.Title} → {Path.GetFileName(dlg.FileName)}");
            }
        }
    }

    [RelayCommand]
    private void RemoveSavedRepack(SavedRepackEntry entry)
    {
        var all = _settings.GetSavedRepacks();
        all.RemoveAll(x => x.Id == entry.Id);
        _settings.SaveRepacks(all);
        RefreshSavedRepacks();
        LibraryUpdated?.Invoke();
    }

    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
        RefreshSavedRepacks();
    }

    /// <summary>Called by the view as a tile scrolls into view. Resolves its cover + 600x900 vertical poster.</summary>
    public void ResolveTile(LuaTileViewModel tile) => _ = tile.EnsureResolvedAsync(_appInfo, _covers, _steam.EffectivePath);

    /// <summary>
    /// Open a game's detail flyout by appid (Home "recently added" / Add page "Reveal"). Re-scans if
    /// the tile isn't found. The library may be stale (e.g. the game was removed then re-added, or
    /// this VM hasn't loaded yet). If it's genuinely gone, tell the user instead of failing silently.
    /// </summary>
    public async Task OpenDetailForAppIdAsync(long appId)
    {
        var tile = _all.FirstOrDefault(t => t.AppId == appId);
        if (tile is null)
        {
            await LoadAsync();
            tile = _all.FirstOrDefault(t => t.AppId == appId);
        }

        if (tile is not null) await OpenDetailAsync(tile);
        else _toast.Show(Resources.Strings.Manage_Toast_NotFound_Title, Resources.Strings.Manage_Toast_NotFound_Body, error: true);
    }

    // ── Tile actions ────────────────────────────────────────────────

    /// <summary>Blurb + studio + genres for the open flyout, read from the cached appdetails blob.
    /// Null when this game has no details cached (the section collapses).</summary>
    [ObservableProperty] private AppOverview? _overview;

    /// <summary>Open the detail flyout for a tile (cover, title, game info, actions).</summary>
    [RelayCommand]
    private async Task OpenDetailAsync(LuaTileViewModel tile)
    {
        SelectedTile = tile;
        Overview = _appInfo.GetOverview(tile.AppId); // instant when the blob is already on disk

        // The flyout binds its cover to SelectedTile.Cover. When opened from outside Manage
        // (Home → game detail) the tile was never rendered/scrolled into view, so its cover
        // was never resolved and the pullout image is blank. Ensure it here (idempotent).
        await tile.EnsureResolvedAsync(_appInfo, _covers, _steam.EffectivePath);

        // No cached blob yet (the background backfill hasn't reached this game). Fetch it at
        // interactive priority, then fill the section in. Re-checked afterwards because the user can
        // close the flyout or switch games while that request is in flight.
        if (Overview is null && await _appInfo.EnsureFullDetailsAsync(tile.AppId) && SelectedTile == tile)
            Overview = _appInfo.GetOverview(tile.AppId);
    }

    [RelayCommand]
    private void CloseDetail()
    {
        SelectedTile = null;
        Overview = null;
    }

    /// <summary>Open this game on the Builds page (switch build, inspect depots/manifests, edit).</summary>
    [RelayCommand]
    private void ManageBuild(LuaTileViewModel tile) => NavigateToBuilds?.Invoke(tile.AppId);

    /// <summary>Set by App. Opens the launch-option editor for a game (appid, name).</summary>
    public Action<long, string>? OpenLaunchOptions { get; set; }

    /// <summary>Edit this game's Steam launch options (the entries behind the Play button).</summary>
    [RelayCommand]
    private void EditLaunchOptions(LuaTileViewModel tile) => OpenLaunchOptions?.Invoke(tile.AppId, tile.Name);

    [RelayCommand]
    private static void OpenStorePage(LuaTileViewModel tile) =>
        SteamService.OpenUrl($"steam://store/{tile.AppId}");

    [RelayCommand]
    private static void OpenInSteam(LuaTileViewModel tile) =>
        SteamService.OpenUrl($"steam://nav/games/details/{tile.AppId}");

    [RelayCommand]
    private static void RevealFile(LuaTileViewModel tile) =>
        SteamService.RevealInExplorer(tile.FilePath);

    [RelayCommand]
    private void CopyAppId(LuaTileViewModel tile)
    {
        if (!SteamService.CopyToClipboard(tile.AppId.ToString()))
            _toast.Show(Resources.Strings.Common_CopyAppId, Resources.Strings.Err_ClipboardBusy, error: true);
    }

    [RelayCommand]
    private void Update(LuaTileViewModel tile) => NavigateToAdd?.Invoke(tile.AppId);

    // ── Steamless: remove SteamStub DRM ──────────────────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NotBusy))]
    private bool _isBusy;
    public bool NotBusy => !IsBusy;

    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _isProgressIndeterminate;

    /// <summary>Download Steamless (once) and strip SteamStub DRM from this game's executable(s).</summary>
    [RelayCommand]
    private async Task RemoveDrm(LuaTileViewModel? tile)
    {
        if (tile is null || IsBusy) return;

        var confirm = MessageBox.Show(
            Resources.Strings.Manage_Steamless_Confirm_Body,
            Resources.Strings.Manage_Steamless_Confirm_Title,
            MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.OK) return;

        IsBusy = true;
        IsProgressIndeterminate = true;
        Progress = 0;
        var prog = new Progress<double?>(p =>
        {
            IsProgressIndeterminate = p is null;
            if (p is not null) Progress = p.Value * 100;
        });

        try
        {
            var result = await _steamless.PatchGameAsync(tile.AppId, prog);
            if (result.Failed)
            {
                string msg = result.Error switch
                {
                    "no-install" => Resources.Strings.Manage_Steamless_NoInstall,
                    "no-exe" => Resources.Strings.Manage_Steamless_NoInstall,
                    _ => string.Format(Resources.Strings.Manage_Steamless_Failed, ""),
                };
                _toast.Show(Resources.Strings.Manage_Action_RemoveDrm, msg, error: true);
            }
            else
            {
                _toast.Show(Resources.Strings.Manage_Action_RemoveDrm,
                    string.Format(Resources.Strings.Manage_Toast_Steamless_Done, result.Patched, result.Unchanged));
            }
        }
        catch (Exception ex)
        {
            _toast.Show(Resources.Strings.Manage_Action_RemoveDrm,
                string.Format(Resources.Strings.Manage_Steamless_Failed, ex.Message), error: true);
        }
        finally
        {
            IsBusy = false;
            IsProgressIndeterminate = false;
        }
    }

    /// <summary>Confirm, then delete the &lt;appid&gt;.lua file and remove the tile from the grid.</summary>
    [RelayCommand]
    private void Delete(LuaTileViewModel tile)
    {
        var result = MessageBox.Show(
            string.Format(Resources.Strings.Manage_Delete_Body, tile.Name, tile.AppId),
            Resources.Strings.Manage_Delete_Title,
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.OK) return;

        try
        {
            if (File.Exists(tile.FilePath)) File.Delete(tile.FilePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(string.Format(Resources.Strings.Manage_RemoveFailed_File, ex.Message), Resources.Strings.Manage_RemoveFailed_Title,
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (!TryDeleteFile(tile.FilePath, tile.Name)) return;
        RemoveTile(tile);
    }

    private void RecountSelection() => SelectedCount = _all.Count(t => t.IsSelected);

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var t in _all.Where(t => t.IsSelected)) t.IsSelected = false;
        SelectedCount = 0;
    }

    /// <summary>Delete all selected lua files after one confirm; offer a Steam restart afterwards.</summary>
    [RelayCommand]
    private void DeleteSelected()
    {
        var targets = _all.Where(t => t.IsSelected).ToList();
        if (targets.Count == 0) return;

        var result = MessageBox.Show(
            string.Format(Resources.Strings.Manage_DeleteMany_Body, targets.Count),
            Resources.Strings.Manage_DeleteMany_Title,
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.OK) return;

        int failed = 0;
        foreach (var t in targets)
        {
            if (TryDeleteFile(t.FilePath, t.Name, silent: true))
            {
                t.SelectionChanged = null;
                _all.Remove(t);
                if (SelectedTile == t) CloseDetail();
            }
            else failed++;
        }
        // Rebuild the (filtered) grid in one pass: reliable refresh vs. per-item Tiles.Remove on the
        // virtualized panel, which didn't always visually update when filters were active.
        ApplyFilter();
        SelectedCount = _all.Count(t => t.IsSelected);

        if (failed > 0)
            MessageBox.Show(string.Format(Resources.Strings.Manage_RemoveFailed_Count, failed),
                Resources.Strings.Manage_RemoveFailed_Title, MessageBoxButton.OK, MessageBoxImage.Warning);

        // No restart prompt: OST/BST watch config/stplug-in, so deleting a lua un-applies it live.
    }

    /// <summary>Delete one lua file; returns false (and warns, unless silent) on failure.</summary>
    private static bool TryDeleteFile(string path, string name, bool silent = false)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        catch (Exception ex)
        {
            if (!silent)
                MessageBox.Show(string.Format(Resources.Strings.Manage_RemoveFailed_Named, name, ex.Message), Resources.Strings.Manage_RemoveFailed_Title,
                    MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    /// <summary>Remove a tile from the lists after its file is gone; update empty/detail state.</summary>
    private void RemoveTile(LuaTileViewModel tile)
    {
        tile.SelectionChanged = null;
        _all.Remove(tile);
        if (SelectedTile == tile) CloseDetail();
        ApplyFilter(); // rebuild the (filtered) grid in one pass. Reliable virtualized refresh
    }

    /// <summary>Compute a lightweight fingerprint of numeric &lt;appid&gt;.lua files in stplug-in (no file reads).</summary>
    internal static string ComputeStPluginFingerprint(string? dir)
    {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return "";
        long count = 0;
        long hash = 17;
        try
        {
            foreach (var f in LuaInstaller.EnumerateInstalled(dir))
            {
                count++;
                var info = new FileInfo(f.Path);
                unchecked
                {
                    hash = hash * 31 + f.AppId;
                    hash = hash * 31 + info.LastWriteTimeUtc.Ticks;
                    hash = hash * 31 + info.Length;
                }
            }
        }
        catch { return Guid.NewGuid().ToString("N"); }
        return $"{dir}|{count}|{hash}";
    }

    /// <summary>Scan config\stplug-in for &lt;appid&gt;.lua files. Skips work when nothing changed on disk unless <paramref name="force"/> is true.</summary>
    public Task LoadAsync(bool force = false)
    {
        if (_activeLoadTask is { IsCompleted: false } existing) return existing;
        var task = LoadInternalAsync(force);
        _activeLoadTask = task;
        return task;
    }

    private async Task LoadInternalAsync(bool force)
    {
        if (IsLoading) return;

        string? steamPath = _steam.EffectivePath;
        string? dir = steamPath is null ? null : Path.Combine(steamPath, "config", "stplug-in");

        // Fast path: when returning to the Library tab and nothing changed on disk, do zero UI churn!
        if (!force && _all.Count > 0 && _lastStPluginFingerprint is not null)
        {
            string currentFp = await Task.Run(() => ComputeStPluginFingerprint(dir));
            if (currentFp == _lastStPluginFingerprint)
                return;
        }

        IsLoading = true;
        try
        {
            if (steamPath is null)
            {
                _lastStPluginFingerprint = "";
                _all = [];
                ApplyFilter();
                SetEmpty(Resources.Strings.Manage_Empty_NoSteam);
                return;
            }

            if (dir is null || !Directory.Exists(dir))
            {
                _lastStPluginFingerprint = "";
                _all = [];
                ApplyFilter();
                SetEmpty(Resources.Strings.Manage_Empty_NoLuas);
                return;
            }

            // Bulk game-name list (downloaded once, cached). Gives every game a name with no rate limit.
            await _appList.EnsureLoadedAsync();

            // Preserve already-decoded Cover & PosterCover bitmaps across incremental rescans.
            var existingById = _all.ToDictionary(t => t.AppId);
            string newFingerprint = "";

            var tiles = await Task.Run(() =>
            {
                newFingerprint = ComputeStPluginFingerprint(dir);
                return LuaInstaller.EnumerateInstalled(dir) // shared scan rule (skips Steamtools.lua etc.)
                    .Select(f =>
                    {
                        var info = new FileInfo(f.Path);
                        var added = info.LastWriteTime > info.CreationTime ? info.LastWriteTime : info.CreationTime;
                        if (existingById.TryGetValue(f.AppId, out var prev) && prev.AddedAt == added && prev.FilePath == f.Path)
                            return prev;

                        string? name = _appList.GetName(f.AppId) ?? ParseLuaName(f.Path) ?? _appInfo.GetCached(f.AppId)?.Name;
                        bool placeholder = name is null;
                        var created = new LuaTileViewModel(f.AppId, f.Path, added, name ?? string.Format(Resources.Strings.Common_AppFallback, f.AppId), placeholder);
                        if (prev is not null)
                        {
                            created.Cover = prev.Cover;
                            created.PosterCover = prev.PosterCover;
                        }
                        return created;
                    })
                    .OrderByDescending(t => t.AddedAt)
                    .ToList();
            });

            foreach (var t in tiles)
            {
                t.SelectionChanged = RecountSelection;
                t.ApplyUserMeta(_settings.GetGameMeta($"steam:{t.AppId}"));
            }
            _lastStPluginFingerprint = newFingerprint;
            _all = tiles;
            SelectedCount = 0; // fresh scan clears any prior selection
            PopulateFilterOptions();
            ApplyFilter();
            if (_all.Count == 0) SetEmpty(Resources.Strings.Manage_Empty_NoLuas);

            StartCoverPrefetch(_all);
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// Warm cover FILES for the whole library in the background (download only, no decode, no UI),
    /// so when you jump to any page it decodes instantly from disk.
    /// </summary>
    private void StartCoverPrefetch(IReadOnlyList<LuaTileViewModel> tiles)
    {
        _prefetchCts?.Cancel();
        var cts = _prefetchCts = new CancellationTokenSource();
        var appids = tiles.Select(t => t.AppId).ToList();
        _ = Task.Run(async () =>
        {
            try
            {
                // 1. Priority: warm cover images + names for the whole library (CDN-first, fast).
                await Parallel.ForEachAsync(
                    appids,
                    new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cts.Token },
                    async (appid, _) =>
                    {
                        try { await LuaTileViewModel.ResolveCoverFileAsync(appid, _appInfo, _covers); }
                        catch { /* one cover failing shouldn't stop the rest */ }
                    });

                // 2. Then: gently backfill full app-details (for filters) for any not yet cached.
                //    Trickles under the rate cap and yields to interactive lookups. As details arrive,
                //    refresh the dropdowns + pending count live (throttled, so we don't re-render per app).
                var lastUi = DateTime.MinValue;
                await _appInfo.BackfillFullDetailsAsync(appids, onProgress: () =>
                {
                    if (cts.Token.IsCancellationRequested) return;
                    if (DateTime.UtcNow - lastUi < TimeSpan.FromSeconds(2)) return;
                    lastUi = DateTime.UtcNow;
                    OnUi(() => { PopulateFilterOptions(); RefreshPendingCount(); });
                }, cts.Token);

                // Final refresh once backfill completes (dropdowns + counts + re-apply current filters).
                // resetPage:false so a user who's paged away isn't yanked back to page 1.
                if (!cts.Token.IsCancellationRequested)
                    OnUi(() => { PopulateFilterOptions(); ApplyFilter(resetPage: false); });
            }
            catch (OperationCanceledException) { /* superseded by a newer load */ }
        });
    }

    private static void OnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) action();
        else dispatcher.Invoke(action);
    }

    [RelayCommand]
    private Task Refresh() => RefreshWithCooldownAsync(async () =>
    {
        if (!string.IsNullOrEmpty(SearchText)) SearchText = ""; // reset filter → full library visible
        await LoadAsync(force: true);
        _toast.Show(Resources.Strings.Manage_Toast_Refreshed_Title, string.Format(Resources.Strings.Manage_Toast_Refreshed_Body, _all.Count));
    });

    // IsEmpty is computed (in the base) from Items + IsLoading; this just sets the message for that state.
    private void SetEmpty(string message) => EmptyMessage = message;

    /// <summary>Recount library apps still missing details (drives the "fetching details" notice).</summary>
    private void RefreshPendingCount() =>
        PendingDetailsCount = _all.Count(t => _appInfo.GetFilterData(t.AppId) is null);

    /// <param name="resetPage">True (default) for a user-initiated filter/search/sort/page-size change.
    /// Jump back to page 1. False for passive re-renders (backfill completing) so the user stays on
    /// their current page; the page is still clamped into range below.</param>
    private void ApplyFilter(bool resetPage = true)
    {
        string q = SearchText.Trim();
        bool filtersActive = HasActiveFilters;

        IEnumerable<LuaTileViewModel> result = _all;

        // Text search (name / appid) + user tags (favorites / status / collection).
        if (!string.IsNullOrEmpty(q)) result = result.Where(t => t.Matches(q));
        if (FavoritesOnly) result = result.Where(t => t.IsFavorite);
        if (SelectedStatus != AnyOption)
            result = result.Where(t => string.Equals(t.Status, SelectedStatus, StringComparison.OrdinalIgnoreCase));
        if (SelectedCollection != AnyOption)
            result = result.Where(t => t.Collections.Contains(SelectedCollection, StringComparer.OrdinalIgnoreCase));

        bool detailFiltersActive =
            SelectedType != AnyOption || SelectedGenre != AnyOption || SelectedYear != AnyOption ||
            SelectedPrice != AnyOption || SelectedContent != AnyOption;

        // Detail-based filters. A tile with no cached details yet can't be confirmed to match. Keep
        // it visible while details are still being fetched.
        result = result.Where(t =>
        {
            var data = _appInfo.GetFilterData(t.AppId);
            t.DetailsLoaded = data is not null;
            t.UpdateReleaseLabel(_appInfo);
            if (!detailFiltersActive) return true;
            if (data is null) return false;
            return MatchesFilters(data);
        });

        var list = result.ToList();
        list = SortTiles(list);

        // How many library apps still lack details: shown always while backfilling (even with no
        // filters), since on startup nothing's filtered but details are still loading.
        PendingDetailsCount = _all.Count(t => _appInfo.GetFilterData(t.AppId) is null);

        EmptyMessage = _all.Count > 0
            ? Resources.Strings.Manage_Empty_NoMatch
            : Resources.Strings.Manage_Empty_NoLuas;

        // Hand the filtered+sorted list to the base, which re-slices the visible page (clamping the
        // current page into range for the resetPage:false backfill path).
        SetFiltered(list, resetPage);
        LibraryUpdated?.Invoke();
    }

    private bool MatchesFilters(AppFilterData d)
    {
        if (SelectedType != AnyOption &&
            !string.Equals(d.Type, SelectedType, StringComparison.OrdinalIgnoreCase)) return false;

        if (SelectedGenre != AnyOption &&
            !d.Genres.Any(g => string.Equals(g, SelectedGenre, StringComparison.OrdinalIgnoreCase))) return false;

        if (SelectedYear != AnyOption &&
            (d.ReleaseYear is null || d.ReleaseYear.Value.ToString() != SelectedYear)) return false;

        if (SelectedPrice != AnyOption)
        {
            if (SelectedPrice == "Free" && !d.IsFree) return false;
            if (SelectedPrice == "Paid" && d.IsFree) return false;
        }

        if (SelectedContent == "Hide adult" && d.IsAdult) return false;
        if (SelectedContent == "Adult only" && !d.IsAdult) return false;

        return true;
    }

    private List<LuaTileViewModel> SortTiles(List<LuaTileViewModel> tiles) => SelectedSort switch
    {
        "Name (A–Z)" => tiles.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList(),
        "Favorites first" => tiles.OrderByDescending(t => t.IsFavorite).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList(),
        "Release date (newest)" => tiles
            .OrderByDescending(t => _appInfo.GetFilterData(t.AppId)?.ReleaseDate ?? DateTime.MinValue).ToList(),
        "Metacritic" => tiles
            .OrderByDescending(t => _appInfo.GetFilterData(t.AppId)?.Metacritic ?? int.MinValue).ToList(),
        "Most reviewed" => tiles
            .OrderByDescending(t => _appInfo.GetFilterData(t.AppId)?.Reviews ?? long.MinValue).ToList(),
        _ => tiles.OrderByDescending(t => t.AddedAt).ToList(), // "Recently added" (default)
    };

    /// <summary>Reset every filter (keeps the search text and sort).</summary>
    [RelayCommand]
    private void ClearFilters()
    {
        SelectedType = AnyOption;
        SelectedGenre = AnyOption;
        SelectedYear = AnyOption;
        SelectedPrice = AnyOption;
        SelectedContent = AnyOption;
        SelectedStatus = AnyOption;
        SelectedCollection = AnyOption;
        FavoritesOnly = false;
        OnPropertyChanged(nameof(HasActiveFilters));
        ApplyFilter();
        RefreshSavedRepacks();
    }

    [RelayCommand]
    private void ToggleFilterPanel() => IsFilterPanelOpen = !IsFilterPanelOpen;

    /// <summary>Build the Type/Genre/Year dropdown options from whatever library details are cached.</summary>
    private void PopulateFilterOptions()
    {
        var types = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var genres = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var years = new SortedSet<int>();

        foreach (var t in _all)
        {
            var d = _appInfo.GetFilterData(t.AppId);
            if (d is null) continue;
            if (!string.IsNullOrWhiteSpace(d.Type)) types.Add(d.Type!);
            foreach (var g in d.Genres) genres.Add(g);
            if (d.ReleaseYear is { } y) years.Add(y);
        }

        RebuildOptionList(TypeOptions, types);
        RebuildOptionList(GenreOptions, genres);
        RebuildOptionList(YearOptions, years.OrderByDescending(y => y).Select(y => y.ToString()));
    }

    /// <summary>Sync a dropdown's options to <paramref name="values"/> WITHOUT a full Clear(). Clearing
    /// drops the ComboBox's bound SelectedItem (which made Type/Genre/Year render blank). "Any" stays
    /// at index 0; we add new values and remove stale ones in place.</summary>
    private static void RebuildOptionList(ObservableCollection<string> target, IEnumerable<string> values)
    {
        var wanted = values.ToList();
        if (target.Count == 0 || target[0] != AnyOption) target.Insert(0, AnyOption);

        // Remove options no longer present (skip index 0 = "Any").
        for (int i = target.Count - 1; i >= 1; i--)
            if (!wanted.Contains(target[i]))
                target.RemoveAt(i);

        // Add any new ones (append; order is best-effort).
        foreach (var v in wanted)
            if (!target.Contains(v))
                target.Add(v);
    }

    /// <summary>Best-effort name from the lua header comment (Morrenus/Hubcap). Fallback when the app list misses.</summary>
    private static string? ParseLuaName(string path)
    {
        try
        {
            using var reader = new StreamReader(path);
            string? line0 = reader.ReadLine();
            string? line1 = reader.ReadLine();
            if (line0 is not null && line1 is not null &&
                line0.Contains("Created by", StringComparison.OrdinalIgnoreCase) &&
                line1.StartsWith("--"))
            {
                string name = line1.TrimStart('-', ' ').Trim();
                return string.IsNullOrWhiteSpace(name) ? null : name;
            }
        }
        catch { /* unreadable. Fall back to appid */ }
        return null;
    }
}
