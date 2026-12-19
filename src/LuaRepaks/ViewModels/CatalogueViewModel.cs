using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using LuaToolsGui.Services.Downloads;
using LuaToolsGui.Services.Torrents;

namespace LuaToolsGui.ViewModels;

public partial class GenreFilterItem : ObservableObject
{
    public string Name { get; }
    private readonly Action _onChanged;

    [ObservableProperty] private bool _isSelected;
    partial void OnIsSelectedChanged(bool value) => _onChanged();

    public GenreFilterItem(string name, Action onChanged)
    {
        Name = name;
        _onChanged = onChanged;
    }
}

/// <summary>
/// Hydra-style unified Catalogue combining:
///   1. FitGirl Repacks live catalog (WP REST API + native HTML parser + blazturk/fitgirl-repacks-api client)
///   2. Steam Manifests &amp; DLC browser (delegates to DownloadViewModel so zero LuaTools features are lost,
///      plus auto-matches FitGirl Repacks for any selected Steam game!)
///   3. Custom Hydra-compatible JSON download sources
/// </summary>
public partial class CatalogueViewModel : ObservableObject
{
    private readonly FitGirlService _fitgirl;
    private readonly CustomRepackSourceService _customSources;
    private readonly SettingsService _settings;
    private readonly DownloadQueue _queue;
    private readonly TorrentClientService _torrents;
    private readonly ToastService _toast;

    /// <summary>Existing LuaTools Steam manifest + DLC + drop-zone VM embedded in the Steam tab.</summary>
    public DownloadViewModel Steam { get; }

    /// <summary>Set by App to navigate straight to the Downloads tab when starting an in-app BitTorrent download.</summary>
    public Action? RequestShowDownloads { get; set; }

    /// <summary>Notifies Library / Sidebar when saved repacks change.</summary>
    public event Action? SavedRepacksChanged;

    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _matchCts;
    private CancellationTokenSource? _steamMatchCts;
    private List<FitGirlRepack> _rawPageItems = [];
    private bool _hasLoadedInitial;

    public CatalogueViewModel(
        FitGirlService fitgirl,
        CustomRepackSourceService customSources,
        SettingsService settings,
        DownloadQueue queue,
        TorrentClientService torrents,
        ToastService toast,
        DownloadViewModel steam)
    {
        _fitgirl = fitgirl;
        _customSources = customSources;
        _settings = settings;
        _queue = queue;
        _torrents = torrents;
        _toast = toast;
        Steam = steam;

        _settings.SettingChanged += prop =>
        {
            if (prop is nameof(SettingsService.TorrentClientMode) or "*")
                OnPropertyChanged(nameof(IsBuiltInTorrentClient));
        };

        // Whenever a Steam game is selected in DownloadViewModel, optionally auto-search matching FitGirl repacks!
        Steam.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DownloadViewModel.Details))
                _ = AutoMatchSteamGameOnFitGirlAsync(Steam.Details);
        };
    }

    public bool IsBuiltInTorrentClient => _settings.TorrentClientMode == "BuiltIn";

    // ── Source Mode ("FitGirl" | "Steam" | "Custom") ─────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFitGirlMode))]
    [NotifyPropertyChangedFor(nameof(IsSteamMode))]
    [NotifyPropertyChangedFor(nameof(IsCustomMode))]
    [NotifyPropertyChangedFor(nameof(IsRepackListMode))]
    private string _sourceMode = "FitGirl";

    public bool IsFitGirlMode => SourceMode == "FitGirl";
    public bool IsSteamMode => SourceMode == "Steam";
    public bool IsCustomMode => SourceMode == "Custom";
    public bool IsRepackListMode => SourceMode is "FitGirl" or "Custom";

    partial void OnSourceModeChanged(string value)
    {
        if (value == "FitGirl" && (!_hasLoadedInitial || Repacks.Count == 0))
            _ = LoadRepacksAsync(resetPage: true);
        else if (value == "Custom")
            _ = LoadCustomSourcesAsync();
    }

    // ── Search & Filters ─────────────────────────────────────────────
    [ObservableProperty] private string _searchQuery = "";
    [ObservableProperty] private string _directUrlInput = "";
    [ObservableProperty] private string _genreSearchFilter = "";

    public IReadOnlyList<FitGirlCategoryOption> Categories => FitGirlService.Categories;

    [ObservableProperty] private FitGirlCategoryOption _selectedCategory = FitGirlService.Categories[0];

    public IReadOnlyList<string> SizeFilterOptions { get; } = ["Any", "< 5 GB", "5–20 GB", "20–50 GB", "50+ GB"];
    [ObservableProperty] private string _selectedSizeFilter = "Any";

    public IReadOnlyList<string> SortOptions { get; } = ["Newest", "Title (A–Z)", "Title (Z–A)", "Smallest Repack", "Largest Repack"];
    [ObservableProperty] private string _selectedSort = "Newest";

    partial void OnSelectedCategoryChanged(FitGirlCategoryOption value)
    {
        if (IsFitGirlMode && value is not null) _ = LoadRepacksAsync(resetPage: true);
    }

    partial void OnSelectedSizeFilterChanged(string value) => ApplyLocalFiltersAndSort();
    partial void OnSelectedSortChanged(string value) => ApplyLocalFiltersAndSort();
    partial void OnGenreSearchFilterChanged(string value) => RebuildVisibleGenres();

    // ── Repack Results & Pagination ──────────────────────────────────
    public ObservableCollection<FitGirlRepack> Repacks { get; } = [];
    public ObservableCollection<GenreFilterItem> VisibleGenres { get; } = [];
    private readonly List<GenreFilterItem> _allGenres = [];

    [ObservableProperty] private int _totalGenreCount;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private int _totalResults;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _totalPages = 1;

    public string ResultsSummary => TotalResults > 0
        ? $"{TotalResults:N0} results"
        : (IsLoading ? "Loading catalogue…" : "No results");

    public string PageSummary => $"Page {CurrentPage} of {Math.Max(1, TotalPages)}";
    public bool CanPrevPage => CurrentPage > 1 && !IsLoading;
    public bool CanNextPage => CurrentPage < TotalPages && !IsLoading;
    public bool ShowEmptyState => !IsLoading && Repacks.Count == 0 && string.IsNullOrEmpty(ErrorMessage);

    partial void OnTotalResultsChanged(int value) => OnPropertyChanged(nameof(ResultsSummary));
    partial void OnCurrentPageChanged(int value)
    {
        OnPropertyChanged(nameof(PageSummary));
        OnPropertyChanged(nameof(CanPrevPage));
        OnPropertyChanged(nameof(CanNextPage));
    }
    partial void OnTotalPagesChanged(int value)
    {
        OnPropertyChanged(nameof(PageSummary));
        OnPropertyChanged(nameof(CanNextPage));
    }
    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(ResultsSummary));
        OnPropertyChanged(nameof(CanPrevPage));
        OnPropertyChanged(nameof(CanNextPage));
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    // ── Auto-Matched FitGirl Repacks for Steam Games ─────────────────
    public ObservableCollection<FitGirlRepack> SteamMatchedRepacks { get; } = [];
    [ObservableProperty] private bool _isMatchingSteamRepacks;
    public bool HasSteamMatchedRepacks => SteamMatchedRepacks.Count > 0;

    // ── Auto-Matched Steam & Lua Games for Repack / Global Search ────
    public ObservableCollection<SteamSearchResult> RepackModeSteamMatches { get; } = [];
    [ObservableProperty] private bool _isSearchingSteamMatches;
    public bool HasRepackModeSteamMatches => RepackModeSteamMatches.Count > 0;

    // ── Slide-In Repack Detail Drawer ────────────────────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen))]
    [NotifyPropertyChangedFor(nameof(IsSelectedRepackSaved))]
    private FitGirlRepack? _selectedRepack;

    public bool IsDetailOpen => SelectedRepack is not null;

    [ObservableProperty] private bool _isFetchingApiLinks;
    [ObservableProperty] private string? _apiFetchStatus;

    public bool IsSelectedRepackSaved => SelectedRepack is not null &&
        _settings.GetSavedRepacks().Any(r =>
            string.Equals(r.PageUrl, SelectedRepack.PageUrl, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(r.Title, SelectedRepack.Title, StringComparison.OrdinalIgnoreCase));

    // ── Public Navigation Helpers ────────────────────────────────────
    public async Task EnsureLoadedAsync()
    {
        // Always warm Steam Featured concurrently so Steam tab never stalls behind other feeds.
        _ = Steam.LoadFeaturedAsync();

        if (SourceMode == "Steam") return;
        if (IsLoading) return;
        if (_hasLoadedInitial && Repacks.Count > 0) return;

        if (SourceMode == "Custom")
            await LoadCustomSourcesAsync();
        else
            await LoadRepacksAsync(resetPage: true);

        if (Repacks.Count > 0)
            _hasLoadedInitial = true;
    }

    /// <summary>Called by the global top search bar or cross-page links.</summary>
    public async Task SearchFromGlobalAsync(string query)
    {
        string trimmed = query.Trim();
        if (string.IsNullOrEmpty(trimmed)) return;

        // Direct FitGirl page URL pasted in global search → fetch immediately!
        if (FitGirlService.IsFitGirlUrl(trimmed))
        {
            SourceMode = "FitGirl";
            DirectUrlInput = trimmed;
            await FetchDirectUrlAsync();
            return;
        }

        // Steam store/community/SteamDB URL or pure numeric Steam AppID → switch to Steam tab & load details!
        if (SteamLinkParser.AppIdFrom(trimmed) is { } parsedAppId)
        {
            SourceMode = "Steam";
            Steam.SeedSearch(parsedAppId);
            return;
        }
        if (long.TryParse(trimmed, out long appId) && appId > 0 && appId < 2_000_000_000)
        {
            SourceMode = "Steam";
            Steam.SeedSearch(appId);
            return;
        }

        // General title query: search in active mode AND populate Steam search + Steam & Lua matches!
        SearchQuery = trimmed;
        Steam.SearchText = trimmed;
        if (SourceMode == "Steam")
            return;

        _ = SearchSteamMatchesForRepackQueryAsync(trimmed);
        if (SourceMode == "Custom")
            await LoadCustomSourcesAsync();
        else
            await LoadRepacksAsync(resetPage: true);
    }

    public void OpenFitGirlRepackDetail(FitGirlRepack repack)
    {
        SourceMode = repack.IsCustomSource ? "Custom" : "FitGirl";
        SelectedRepack = repack;
        ApiFetchStatus = null;
    }

    public void OpenSteamApp(long appId)
    {
        SelectedRepack = null;
        SourceMode = "Steam";
        Steam.SeedSearch(appId);
    }

    public async Task SearchFitGirlForGameAsync(string gameName)
    {
        SelectedRepack = null;
        SourceMode = "FitGirl";
        SearchQuery = gameName;
        await LoadRepacksAsync(resetPage: true);
    }

    // ── Commands ─────────────────────────────────────────────────────
    [RelayCommand]
    private void SwitchMode(string mode) => SourceMode = mode;

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (FitGirlService.IsFitGirlUrl(SearchQuery))
        {
            DirectUrlInput = SearchQuery;
            await FetchDirectUrlAsync();
            return;
        }

        if (!string.IsNullOrWhiteSpace(SearchQuery))
            Steam.SearchText = SearchQuery.Trim();
        _ = SearchSteamMatchesForRepackQueryAsync(SearchQuery);

        if (SourceMode == "Custom")
            await LoadCustomSourcesAsync();
        else
            await LoadRepacksAsync(resetPage: true);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (SourceMode == "Custom")
        {
            _customSources.ClearCache();
            await LoadCustomSourcesAsync();
        }
        else
        {
            await LoadRepacksAsync(resetPage: false, bypassCache: true);
        }
    }

    [RelayCommand]
    private async Task PrevPageAsync()
    {
        if (!CanPrevPage) return;
        CurrentPage--;
        await LoadRepacksAsync(resetPage: false);
    }

    [RelayCommand]
    private async Task NextPageAsync()
    {
        if (!CanNextPage) return;
        CurrentPage++;
        await LoadRepacksAsync(resetPage: false);
    }

    [RelayCommand]
    private void SelectCategory(FitGirlCategoryOption option) => SelectedCategory = option;

    [RelayCommand]
    private void ClearFilters()
    {
        SearchQuery = "";
        SelectedSizeFilter = "Any";
        SelectedSort = "Newest";
        GenreSearchFilter = "";
        foreach (var g in _allGenres) g.IsSelected = false;
        SelectedCategory = FitGirlService.Categories[0];
        _steamMatchCts?.Cancel();
        RepackModeSteamMatches.Clear();
        OnPropertyChanged(nameof(HasRepackModeSteamMatches));
        if (IsFitGirlMode) _ = LoadRepacksAsync(resetPage: true);
        else ApplyLocalFiltersAndSort();
    }

    [RelayCommand]
    private void OpenSteamMatch(SteamSearchResult? match)
    {
        if (match is null) return;
        SourceMode = "Steam";
        _ = Steam.LoadForAppAsync(match.AppId, match.Name);
    }

    [RelayCommand]
    private async Task FetchSteamMatchViaLuaAsync(SteamSearchResult? match)
    {
        if (match is null) return;
        SourceMode = "Steam";
        await Steam.LoadForAppAsync(match.AppId, match.Name);
        if (Steam.FetchCommand.CanExecute(null))
            await Steam.FetchCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private void OpenDetail(FitGirlRepack repack)
    {
        SelectedRepack = repack;
        ApiFetchStatus = null;
    }

    [RelayCommand]
    private void CloseDetail() => SelectedRepack = null;

    /// <summary>Fetch any FitGirl Repacks page URL directly using FitGirlService + blazturk/fitgirl-repacks-api.</summary>
    [RelayCommand]
    private async Task FetchDirectUrlAsync()
    {
        string url = DirectUrlInput.Trim();
        if (string.IsNullOrWhiteSpace(url)) return;

        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var (repack, error) = await _fitgirl.FetchRepackByPageUrlAsync(url);
            if (repack is not null)
            {
                SelectedRepack = repack;
                ApiFetchStatus = $"Fetched via {_settings.FitGirlProviderMode} provider ({repack.Magnets.Count} magnet, {repack.TorrentLinks.Count} .torrent, {repack.DirectMirrors.Count} direct).";
                if (_settings.NotifyRepackFetched)
                    _toast.Show("FitGirl Repack Fetched", repack.CleanTitle);
            }
            else
            {
                ErrorMessage = error ?? "Could not fetch repack from that URL.";
                _toast.Show("FitGirl Fetch Failed", ErrorMessage, error: true);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Explicitly query blazturk/fitgirl-repacks-api (/magnet &amp; /torrent) for the selected repack.</summary>
    [RelayCommand]
    private async Task FetchViaFitGirlApiAsync()
    {
        if (SelectedRepack is null || string.IsNullOrWhiteSpace(SelectedRepack.PageUrl)) return;
        IsFetchingApiLinks = true;
        ApiFetchStatus = $"Querying FitGirl provider ({_settings.FitGirlProviderMode})…";
        try
        {
            var res = await _fitgirl.FetchLinksByPageUrlAsync(SelectedRepack.PageUrl);
            int added = 0;
            if (!string.IsNullOrWhiteSpace(res.MagnetUrl) &&
                !SelectedRepack.Magnets.Any(m => string.Equals(m.Url, res.MagnetUrl, StringComparison.OrdinalIgnoreCase)))
            {
                SelectedRepack.Magnets.Insert(0, new RepackLink(
                    res.UsedExternalApi ? "FitGirl API Magnet" : "Direct Magnet",
                    res.MagnetUrl!, RepackLinkKind.Magnet, res.UsedExternalApi ? "API" : "Native"));
                added++;
            }
            if (!string.IsNullOrWhiteSpace(res.TorrentUrl) &&
                !SelectedRepack.TorrentLinks.Any(t => string.Equals(t.Url, res.TorrentUrl, StringComparison.OrdinalIgnoreCase)))
            {
                SelectedRepack.TorrentLinks.Insert(0, new RepackLink(
                    res.UsedExternalApi ? "FitGirl API (.torrent)" : "Direct (.torrent)",
                    res.TorrentUrl!, RepackLinkKind.Torrent, res.UsedExternalApi ? "API" : "Native"));
                added++;
            }

            // Refresh UI bindings on SelectedRepack
            var current = SelectedRepack;
            SelectedRepack = null;
            SelectedRepack = current;

            if (!string.IsNullOrWhiteSpace(res.MagnetUrl) || !string.IsNullOrWhiteSpace(res.TorrentUrl))
            {
                string via = res.UsedExternalApi ? $"blazturk API ({_settings.FitGirlApiBaseUrl})" : "Built-in Native Parser";
                ApiFetchStatus = $"Resolved via {via} — Magnet: {(res.MagnetUrl is not null ? "OK" : "None")} · .torrent: {(res.TorrentUrl is not null ? "OK" : "None")}" +
                                 (added > 0 ? $" (+{added} new)" : "");
            }
            else
            {
                ApiFetchStatus = res.Error ?? "No links returned.";
            }
        }
        finally
        {
            IsFetchingApiLinks = false;
        }
    }

    [RelayCommand]
    private async Task LaunchPrimaryMagnetAsync(FitGirlRepack? repack)
    {
        repack ??= SelectedRepack;
        if (repack is null) return;
        string? magnet = _fitgirl.PickPreferredMagnet(repack);
        if (magnet is null)
        {
            _toast.Show("No Magnet Link", "No magnet URI was found for this repack. Try direct mirrors or open the page.", error: true);
            return;
        }

        if (_settings.TorrentClientMode == "BuiltIn")
        {
            await StartBuiltInMagnetAsync(repack, magnet);
            return;
        }

        var (ok, msg) = _fitgirl.LaunchMagnet(magnet);
        _toast.Show(repack.CleanTitle, msg, error: !ok);
    }

    [RelayCommand]
    private async Task LaunchLinkAsync(RepackLink link)
    {
        if (link.Kind == RepackLinkKind.Magnet)
        {
            if (_settings.TorrentClientMode == "BuiltIn")
            {
                await StartBuiltInMagnetAsync(SelectedRepack, link.Url);
                return;
            }
            var (ok, msg) = _fitgirl.LaunchMagnet(link.Url);
            _toast.Show(link.Label, msg, error: !ok);
        }
        else if (link.Kind == RepackLinkKind.Torrent && SelectedRepack is not null)
        {
            await DownloadTorrentLinkAsync(SelectedRepack, link.Url);
        }
        else
        {
            try { Process.Start(new ProcessStartInfo(link.Url) { UseShellExecute = true }); }
            catch (Exception ex) { _toast.Show("Open Link Failed", ex.Message, error: true); }
        }
    }

    [RelayCommand]
    private void CopyLink(RepackLink link)
    {
        if (SteamService.CopyToClipboard(link.Url))
            _toast.Show("Copied", $"{link.Label} copied to clipboard.");
    }

    [RelayCommand]
    private void CopyPrimaryMagnet(FitGirlRepack? repack)
    {
        repack ??= SelectedRepack;
        string? magnet = repack is not null ? _fitgirl.PickPreferredMagnet(repack) : null;
        if (magnet is not null && SteamService.CopyToClipboard(magnet))
            _toast.Show("Magnet Copied", repack!.CleanTitle);
        else
            _toast.Show("No Magnet", "No magnet link available to copy.", error: true);
    }

    [RelayCommand]
    private async Task DownloadPrimaryTorrentAsync(FitGirlRepack? repack)
    {
        repack ??= SelectedRepack;
        if (repack?.PrimaryTorrent is null)
        {
            _toast.Show("No .torrent Link", "No .torrent link found for this repack.", error: true);
            return;
        }
        await DownloadTorrentLinkAsync(repack, repack.PrimaryTorrent);
    }

    private async Task StartBuiltInMagnetAsync(FitGirlRepack? repack, string magnetUrl)
    {
        try
        {
            if (_settings.AutoCopyMagnetOnOpen)
                SteamService.CopyToClipboard(magnetUrl);

            string title = repack is not null
                ? (string.IsNullOrWhiteSpace(repack.CleanTitle) ? repack.Title : repack.CleanTitle)
                : "BitTorrent Download";

            var (_, alreadyExisted) = await _torrents.AddMagnetWithStatusAsync(
                magnetUrl,
                title: title,
                coverUrl: repack?.CoverUrl,
                pageUrl: repack?.PageUrl,
                sourceName: repack?.SourceName ?? "FitGirl Repacks");

            _toast.Show(title, alreadyExisted
                ? "Already queued in Downloads."
                : "Added magnet to built-in BitTorrent client.");
            RequestShowDownloads?.Invoke();
        }
        catch (Exception ex)
        {
            _toast.Show("BitTorrent Error", ex.Message, error: true);
        }
    }

    private async Task DownloadTorrentLinkAsync(FitGirlRepack repack, string url)
    {
        if (_settings.TorrentClientMode == "BuiltIn")
        {
            string title = string.IsNullOrWhiteSpace(repack.CleanTitle) ? repack.Title : repack.CleanTitle;
            var (bytes, _, isHtmlPaste, err) = await _fitgirl.DownloadTorrentBytesAsync(url);
            if (bytes is not null)
            {
                try
                {
                    var (_, alreadyExisted) = await _torrents.AddTorrentBytesWithStatusAsync(
                        bytes,
                        title: title,
                        coverUrl: repack.CoverUrl,
                        pageUrl: repack.PageUrl,
                        sourceName: repack.SourceName);
                    _toast.Show(title, alreadyExisted
                        ? "Already queued in Downloads."
                        : "Added .torrent to built-in BitTorrent client.");
                    RequestShowDownloads?.Invoke();
                }
                catch (Exception ex)
                {
                    _toast.Show("BitTorrent Error", ex.Message, error: true);
                }
                return;
            }

            if (isHtmlPaste)
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
                _toast.Show(title, repack.HasMagnet
                    ? "Opened .torrent paste page in browser. Tip: click Magnet to download directly in LuaRepaks."
                    : "Opened .torrent paste page in your browser.");
                return;
            }

            _toast.Show("Torrent Fetch Failed", err ?? "Could not load .torrent file.", error: true);
            return;
        }

        var job = _fitgirl.CreateTorrentDownloadJob(repack, url, (item, res) =>
        {
            if (res?.Ok == true && _settings.NotifyDownloadComplete)
                _toast.Show("Torrent Downloaded", res.Message ?? repack.CleanTitle);
        });
        _queue.Enqueue(job);
        _toast.Show("Queued .torrent", $"Fetching .torrent for {repack.CleanTitle}…");
    }

    [RelayCommand]
    private void OpenPage(FitGirlRepack? repack)
    {
        repack ??= SelectedRepack;
        if (string.IsNullOrWhiteSpace(repack?.PageUrl)) return;
        try { Process.Start(new ProcessStartInfo(repack.PageUrl) { UseShellExecute = true }); }
        catch { }
    }

    [RelayCommand]
    private void CheckSteamManifestsForRepack(FitGirlRepack? repack)
    {
        repack ??= SelectedRepack;
        if (repack is null) return;
        string title = string.IsNullOrWhiteSpace(repack.CleanTitle) ? repack.Title : repack.CleanTitle;
        SelectedRepack = null;
        SourceMode = "Steam";
        Steam.SearchText = title;
    }

    [RelayCommand]
    private void ToggleSaveRepack(FitGirlRepack? repack)
    {
        repack ??= SelectedRepack;
        if (repack is null) return;

        var saved = _settings.GetSavedRepacks();
        var existing = saved.FirstOrDefault(r =>
            string.Equals(r.PageUrl, repack.PageUrl, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(r.Title, repack.Title, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            saved.Remove(existing);
            _settings.SaveRepacks(saved);
            _toast.Show("Removed from Library", repack.CleanTitle);
        }
        else
        {
            saved.Insert(0, new SavedRepackEntry
            {
                Id = repack.PostId > 0 ? $"fg-{repack.PostId}" : Guid.NewGuid().ToString("N")[..8],
                Title = string.IsNullOrWhiteSpace(repack.CleanTitle) ? repack.Title : repack.CleanTitle,
                PageUrl = repack.PageUrl,
                CoverUrl = repack.CoverUrl,
                RepackSize = repack.RepackSize,
                OriginalSize = repack.OriginalSize,
                Version = repack.Version,
                MagnetUrl = _fitgirl.PickPreferredMagnet(repack),
                TorrentUrl = repack.PrimaryTorrent,
                SourceName = repack.SourceName,
                Genres = repack.Genres.Take(5).ToList(),
                SavedAt = DateTime.UtcNow,
            });
            _settings.SaveRepacks(saved);
            _toast.Show("Saved to Library", repack.CleanTitle);
        }

        OnPropertyChanged(nameof(IsSelectedRepackSaved));
        SavedRepacksChanged?.Invoke();
    }

    // ── Data Loading ─────────────────────────────────────────────────
    public async Task LoadRepacksAsync(bool resetPage = false, bool bypassCache = false)
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();

        if (resetPage) CurrentPage = 1;
        IsLoading = true;
        ErrorMessage = null;

        try
        {
            var result = await _fitgirl.GetRepacksAsync(
                search: string.IsNullOrWhiteSpace(SearchQuery) ? null : SearchQuery,
                categoryId: SelectedCategory?.Id,
                page: CurrentPage,
                perPage: _settings.CataloguePageSize,
                bypassCache: bypassCache,
                ct: cts.Token);

            if (cts.IsCancellationRequested) return;

            _rawPageItems = result.Items;
            TotalResults = result.TotalCount;
            TotalPages = result.TotalPages;
            ErrorMessage = result.Error;

            RebuildGenresFromRaw();
            ApplyLocalFiltersAndSort();
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (_loadCts == cts) IsLoading = false;
        }
    }

    private async Task LoadCustomSourcesAsync()
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();

        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var items = await _customSources.SearchAllEnabledAsync(SearchQuery, cts.Token);
            if (cts.IsCancellationRequested) return;
            _rawPageItems = items;
            TotalResults = items.Count;
            CurrentPage = 1;
            TotalPages = 1;
            if (items.Count == 0 && _settings.GetCustomSources().Count == 0)
                ErrorMessage = "No custom JSON download sources configured yet. Add Hydra-compatible JSON sources in Settings → FitGirl & Sources.";
            RebuildGenresFromRaw();
            ApplyLocalFiltersAndSort();
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (_loadCts == cts) IsLoading = false;
        }
    }

    private async Task AutoMatchSteamGameOnFitGirlAsync(GameDetails? details)
    {
        _matchCts?.Cancel();
        SteamMatchedRepacks.Clear();
        OnPropertyChanged(nameof(HasSteamMatchedRepacks));

        if (details is null || !_settings.FitGirlAutoMatchSteamGames || string.IsNullOrWhiteSpace(details.Name))
            return;

        var cts = _matchCts = new CancellationTokenSource();
        IsMatchingSteamRepacks = true;
        try
        {
            var res = await _fitgirl.GetRepacksAsync(search: details.Name, categoryId: 5, page: 1, perPage: 4, ct: cts.Token);
            if (cts.IsCancellationRequested) return;
            foreach (var r in res.Items) SteamMatchedRepacks.Add(r);
            OnPropertyChanged(nameof(HasSteamMatchedRepacks));
        }
        catch { }
        finally
        {
            if (_matchCts == cts) IsMatchingSteamRepacks = false;
        }
    }

    private async Task SearchSteamMatchesForRepackQueryAsync(string? query)
    {
        _steamMatchCts?.Cancel();
        RepackModeSteamMatches.Clear();
        OnPropertyChanged(nameof(HasRepackModeSteamMatches));

        string trimmed = query?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(trimmed)) return;

        var cts = _steamMatchCts = new CancellationTokenSource();
        IsSearchingSteamMatches = true;
        try
        {
            var matches = await Steam.SearchStoreAsync(trimmed, cts.Token);
            if (cts.IsCancellationRequested) return;
            foreach (var m in matches.Take(4))
                RepackModeSteamMatches.Add(m);
            OnPropertyChanged(nameof(HasRepackModeSteamMatches));
        }
        catch (OperationCanceledException) { }
        catch { }
        finally
        {
            if (_steamMatchCts == cts) IsSearchingSteamMatches = false;
        }
    }

    private void RebuildGenresFromRaw()
    {
        var selectedNames = _allGenres.Where(g => g.IsSelected).Select(g => g.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = _rawPageItems
            .SelectMany(r => r.Genres)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _allGenres.Clear();
        foreach (string name in names)
        {
            var item = new GenreFilterItem(name, ApplyLocalFiltersAndSort)
            {
                IsSelected = selectedNames.Contains(name),
            };
            _allGenres.Add(item);
        }
        TotalGenreCount = _allGenres.Count;
        RebuildVisibleGenres();
    }

    private void RebuildVisibleGenres()
    {
        VisibleGenres.Clear();
        string q = GenreSearchFilter.Trim();
        foreach (var g in _allGenres)
        {
            if (string.IsNullOrEmpty(q) || g.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                VisibleGenres.Add(g);
        }
    }

    private void ApplyLocalFiltersAndSort()
    {
        IEnumerable<FitGirlRepack> seq = _rawPageItems;

        // Size filter
        seq = SelectedSizeFilter switch
        {
            "< 5 GB" => seq.Where(r => r.RepackSizeGb is > 0 and < 5),
            "5–20 GB" => seq.Where(r => r.RepackSizeGb is >= 5 and <= 20),
            "20–50 GB" => seq.Where(r => r.RepackSizeGb is > 20 and <= 50),
            "50+ GB" => seq.Where(r => r.RepackSizeGb is > 50),
            _ => seq,
        };

        // Genre checkboxes
        var pickedGenres = _allGenres.Where(g => g.IsSelected).Select(g => g.Name).ToList();
        if (pickedGenres.Count > 0)
        {
            seq = seq.Where(r => pickedGenres.All(pg => r.Genres.Contains(pg, StringComparer.OrdinalIgnoreCase)));
        }

        // Sort
        seq = SelectedSort switch
        {
            "Title (A–Z)" => seq.OrderBy(r => r.CleanTitle, StringComparer.OrdinalIgnoreCase),
            "Title (Z–A)" => seq.OrderByDescending(r => r.CleanTitle, StringComparer.OrdinalIgnoreCase),
            "Smallest Repack" => seq.OrderBy(r => r.RepackSizeGb ?? double.MaxValue),
            "Largest Repack" => seq.OrderByDescending(r => r.RepackSizeGb ?? -1),
            _ => seq,
        };

        Repacks.Clear();
        foreach (var item in seq) Repacks.Add(item);
        OnPropertyChanged(nameof(ShowEmptyState));
    }
}
