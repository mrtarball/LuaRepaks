using System.IO;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using LuaToolsGui.Services.Downloads;
using LuaToolsGui.Services.Torrents;
using LuaToolsGui.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LuaToolsGui.Tests;

public class SearchAndGameDetailLuaTests : IDisposable
{
    private readonly string _tmp = Path.Combine(Path.GetTempPath(), $"luarepaks_searchlua_{Guid.NewGuid():N}");
    private readonly string _steamDir;
    private readonly string _dataDir;
    private readonly string _detailsDir;
    private readonly SettingsService _settings;
    private readonly CacheService _cache;
    private readonly SteamService _steam;
    private readonly SteamAppInfoCache _appInfo;
    private readonly CoverCache _covers;
    private readonly LuaVault _vault;
    private readonly LuaInstaller _installer;
    private readonly AuthService _auth;
    private readonly LuaToolsApiClient _api;
    private readonly HubcapService _hubcap;
    private readonly HardwareAppIdService _hardware;
    private readonly DownloadQueue _queue;
    private readonly ManifestJobFactory _jobs;

    public SearchAndGameDetailLuaTests()
    {
        _steamDir = Path.Combine(_tmp, "Steam");
        _dataDir = Path.Combine(_tmp, "Data");
        _detailsDir = Path.Combine(_dataDir, "details");
        Directory.CreateDirectory(Path.Combine(_steamDir, "config", "stplug-in"));
        Directory.CreateDirectory(Path.Combine(_steamDir, "depotcache"));
        Directory.CreateDirectory(Path.Combine(_steamDir, "appcache", "librarycache"));
        Directory.CreateDirectory(_detailsDir);
        Directory.CreateDirectory(Path.Combine(_dataDir, "covers"));

        _settings = new SettingsService(_dataDir);
        _settings.SteamPathOverride = _steamDir;
        _cache = new CacheService(_dataDir);
        _steam = new SteamService(_settings);
        _appInfo = new SteamAppInfoCache(_cache, NullLogger<SteamAppInfoCache>.Instance, _detailsDir);
        _covers = new CoverCache(_dataDir);
        _vault = new LuaVault(() => _steam.StPlugInDir, Path.Combine(_dataDir, "vault"));
        _installer = new LuaInstaller(_steam, _settings, _cache, _vault);
        _auth = new AuthService();
        _api = new LuaToolsApiClient(_auth, _appInfo, _covers);
        _hubcap = new HubcapService();
        var gh = new GithubProxy();
        _hardware = new HardwareAppIdService(gh, _cache);
        _queue = new DownloadQueue(_cache, NullLogger<DownloadQueue>.Instance, _settings);

        var toast = new ToastService();
        var library = new SteamLibraryService(_steam);
        var depotInfo = new SteamDepotInfo();
        var depotTool = new DepotDownloaderService(gh, _steam, _auth, _cache, NullLogger<DepotDownloaderService>.Instance);
        var sac = new SteamAutoCrackService(gh, _cache, NullLogger<SteamAutoCrackService>.Instance);
        var fixIndex = new AppliedFixIndexService(library, NullLogger<AppliedFixIndexService>.Instance);
        _jobs = new ManifestJobFactory(_api, _hubcap, _settings, _installer, library, _covers, toast, depotTool, depotInfo, sac, fixIndex);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tmp, recursive: true); } catch { }
        GC.SuppressFinalize(this);
    }

    private DownloadViewModel CreateDownloadVm()
    {
        var appList = new SteamAppListCache();
        var drop = new DropInstallViewModel(_installer, appList, _appInfo, new SteamDepotInfo());
        return new DownloadViewModel(
            _api, _hubcap, _settings, _auth, new ToastService(),
            _installer, appList, _appInfo, new SteamDepotInfo(), _hardware,
            drop, _queue, _jobs);
    }

    private GameDetailViewModel CreateGameDetailVm()
    {
        var diag = new DiagnosticsLogService();
        var saves = new SaveBackupService(_settings, _steam, diag);
        var playtime = new PlaytimeTrackerService(_settings, diag);
        return new GameDetailViewModel(
            _steam, _appInfo, _covers, _settings, saves, playtime,
            new ToastService(), _installer, CreateDownloadVm());
    }

    private CatalogueViewModel CreateCatalogueVm()
    {
        var fitgirl = new FitGirlService(_settings);
        var customSources = new CustomRepackSourceService(_settings);
        var torrents = new TorrentClientService(_settings, new ToastService(), new DiagnosticsLogService(), NullLogger<TorrentClientService>.Instance);
        return new CatalogueViewModel(
            fitgirl, customSources, _settings, _queue, torrents, new ToastService(), CreateDownloadVm());
    }

    private MainViewModel CreateMainVm()
    {
        var diag = new DiagnosticsLogService();
        var toast = new ToastService();
        var saves = new SaveBackupService(_settings, _steam, diag);
        var playtime = new PlaytimeTrackerService(_settings, diag);
        var gh = new GithubProxy();
        var library = new SteamLibraryService(_steam);
        var steamless = new SteamlessService(gh, library, new SteamDepotInfo(), _cache);
        var fitgirl = new FitGirlService(_settings);
        var torrents = new TorrentClientService(_settings, toast, diag, NullLogger<TorrentClientService>.Instance);
        var manage = new ManageViewModel(
            _steam, new SteamAppListCache(), _appInfo, _covers, toast,
            _settings, steamless, fitgirl, torrents, playtime, saves);
        var unlocker = new UnlockerService(_steam, _settings, _cache, gh);
        var injector = new CefInjectorService(_steam, NullLogger<CefInjectorService>.Instance);
        var plugin = new PluginInstallerService(_steam, gh, injector);
        var onboarding = new OnboardingViewModel(_auth, _cache, _settings, unlocker, _steam, plugin, toast);
        var palette = new CommandPaletteViewModel(new ThemeService(_settings), manage, _settings);

        return new MainViewModel(
            _auth, _steam, onboarding, palette, _settings, _queue, torrents,
            manage, _covers, _appInfo, _api, _hardware);
    }

    private void SeedCachedSteamApp(long appId, string name, string type = "game", long? baseAppId = null)
    {
        string fullGameProp = baseAppId is { } b ? $", \"fullgame\": {{ \"appid\": \"{b}\" }}" : "";
        string json = $$"""
            {
              "steam_appid": {{appId}},
              "name": "{{name}}",
              "type": "{{type}}",
              "short_description": "Test description for {{name}}",
              "developers": ["Test Studio"],
              "publishers": ["Test Studio"],
              "genres": [{"description": "Action"}],
              "release_date": {"date": "25 Feb, 2022"}
              {{fullGameProp}}
            }
            """;
        File.WriteAllText(Path.Combine(_detailsDir, $"{appId}.json"), json);
        // Seed placeholder art files so LoadSteamArtworkAndMetadataAsync resolves locally without HTTP.
        File.WriteAllBytes(Path.Combine(_dataDir, "covers", $"{appId}.jpg"), [0x00]);
        File.WriteAllBytes(Path.Combine(_steamDir, "appcache", "librarycache", $"{appId}_library_600x900.jpg"), [0x00]);
    }

    [Fact]
    public async Task GameDetail_UninstalledSteamGame_DefaultsToLuaTabAndAllowsFetch()
    {
        const long appId = 1245620;
        SeedCachedSteamApp(appId, "ELDEN RING");

        var vm = CreateGameDetailVm();
        await vm.OpenSteamGameAsync(appId, "ELDEN RING");

        Assert.True(vm.IsSteamGame);
        Assert.False(vm.IsLocalGame);
        Assert.False(vm.IsLuaInstalled);
        Assert.True(vm.IsLuaTab);
        Assert.Equal("Lua", vm.ActiveTab);
        Assert.Equal("Fetch via Lua", vm.PrimaryActionLabel);
        Assert.True(vm.ShowSecondaryOpenInSteamButton);
        Assert.False(vm.ShowSecondaryFetchLuaButton);
        Assert.False(vm.ShowLuaInstalledBadge);

        Assert.NotNull(vm.LuaDownload.Details);
        Assert.Equal(appId, vm.LuaDownload.Details!.AppId);
        Assert.Equal("ELDEN RING", vm.LuaDownload.Details.Name);
        Assert.True(vm.LuaDownload.FetchCommand.CanExecute(null));
    }

    [Fact]
    public async Task GameDetail_InstalledSteamGame_DefaultsToOverviewAndExposesLuaUpdate()
    {
        const long appId = 367520;
        SeedCachedSteamApp(appId, "Hollow Knight");
        File.WriteAllText(Path.Combine(_steam.StPlugInDir!, $"{appId}.lua"), "addappid(367520)");

        var vm = CreateGameDetailVm();
        await vm.OpenSteamGameAsync(appId, "Hollow Knight");

        Assert.True(vm.IsSteamGame);
        Assert.True(vm.IsLuaInstalled);
        Assert.True(vm.IsOverviewTab);
        Assert.Equal("Overview", vm.ActiveTab);
        Assert.Equal("Open in Steam", vm.PrimaryActionLabel);
        Assert.True(vm.ShowSecondaryFetchLuaButton);
        Assert.False(vm.ShowSecondaryOpenInSteamButton);
        Assert.True(vm.ShowLuaInstalledBadge);
        Assert.NotNull(vm.LuaDownload.Details);
    }

    [Fact]
    public async Task GameDetail_SteamDlc_SetsIsSteamDlcAndBaseAppId()
    {
        const long dlcId = 2778580;
        const long baseId = 1245620;
        SeedCachedSteamApp(dlcId, "Shadow of the Erdtree", type: "dlc", baseAppId: baseId);

        var vm = CreateGameDetailVm();
        await vm.OpenSteamGameAsync(dlcId, "Shadow of the Erdtree");

        Assert.True(vm.IsSteamDlc);
        Assert.NotNull(vm.LuaDownload.Details);
        Assert.True(vm.LuaDownload.Details!.IsDlc);
        Assert.Equal(baseId.ToString(), vm.LuaDownload.Details.BaseAppId);
    }

    [Fact]
    public async Task GameDetail_InstallingLuaUpdatesInstalledStateLive()
    {
        const long appId = 2379780;
        SeedCachedSteamApp(appId, "Balatro");

        var vm = CreateGameDetailVm();
        await vm.OpenSteamGameAsync(appId, "Balatro");
        Assert.False(vm.IsLuaInstalled);
        Assert.Equal("Fetch via Lua", vm.PrimaryActionLabel);

        string stagedLua = Path.Combine(_tmp, $"{appId}.lua");
        File.WriteAllText(stagedLua, $"addappid({appId})");
        var res = _installer.InstallLua(stagedLua, appId);
        Assert.True(res.LuaInstalled);

        Assert.True(vm.IsLuaInstalled);
        Assert.Equal("Open in Steam", vm.PrimaryActionLabel);
        Assert.True(vm.ShowLuaInstalledBadge);
    }

    [Fact]
    public async Task GameDetail_ExplicitOpenLuaTab_OpensLuaTabEvenWhenAlreadyInstalled()
    {
        const long appId = 367520;
        SeedCachedSteamApp(appId, "Hollow Knight");
        File.WriteAllText(Path.Combine(_steam.StPlugInDir!, $"{appId}.lua"), "addappid(367520)");

        var vm = CreateGameDetailVm();
        await vm.OpenSteamGameAsync(appId, "Hollow Knight", openLuaTab: true);

        Assert.True(vm.IsLuaInstalled);
        Assert.True(vm.IsLuaTab);
        Assert.Equal("Lua", vm.ActiveTab);
    }

    [Fact]
    public async Task GameDetail_RefreshLuaState_SyncsInstalledFileAndFastFetchSetting()
    {
        const long appId = 367520;
        SeedCachedSteamApp(appId, "Hollow Knight");
        string luaPath = Path.Combine(_steam.StPlugInDir!, $"{appId}.lua");
        File.WriteAllText(luaPath, "addappid(367520)");

        var vm = CreateGameDetailVm();
        await vm.OpenSteamGameAsync(appId, "Hollow Knight");
        Assert.True(vm.IsLuaInstalled);

        File.Delete(luaPath);
        _settings.FastFetch = !_settings.FastFetch;
        vm.RefreshLuaState();

        Assert.False(vm.IsLuaInstalled);
        Assert.Equal("Fetch via Lua", vm.PrimaryActionLabel);
        Assert.Equal(_settings.FastFetch, vm.LuaDownload.FastFetch);
    }

    [Fact]
    public async Task GameDetail_OpenSavedGame_DisablesSteamAndLuaState()
    {
        const long appId = 1245620;
        SeedCachedSteamApp(appId, "ELDEN RING");

        var vm = CreateGameDetailVm();
        await vm.OpenSteamGameAsync(appId, "ELDEN RING");
        Assert.True(vm.IsSteamGame);

        await vm.OpenSavedGameAsync(new SavedRepackEntry
        {
            Id = "fg-1",
            Title = "Custom Repack",
            SourceName = "FitGirl Repacks",
        });

        Assert.False(vm.IsSteamGame);
        Assert.True(vm.IsLocalGame);
        Assert.False(vm.IsLuaInstalled);
        Assert.False(vm.IsSteamDlc);
        Assert.True(vm.IsOverviewTab);
    }

    [Theory]
    [InlineData("https://store.steampowered.com/app/1245620/ELDEN_RING/", 1245620L)]
    [InlineData("https://steamdb.info/app/1091500/charts/", 1091500L)]
    [InlineData("https://steamcommunity.com/app/367520", 367520L)]
    [InlineData("steam://store/500", 500L)]
    [InlineData("1245620", 1245620L)]
    [InlineData("500", 500L)]
    [InlineData("elden ring", null)]
    [InlineData("999999999999", null)]
    public void MainViewModel_TryExtractSearchAppId_HandlesUrlsIdsAndText(string query, long? expected) =>
        Assert.Equal(expected, MainViewModel.TryExtractSearchAppId(query));

    [Fact]
    public void MainViewModel_AutocompleteCommands_RouteDetailAndFetchLuaCleanly()
    {
        var main = CreateMainVm();
        long? detailId = null;
        string? detailTitle = null;
        long? fetchId = null;
        string? fetchTitle = null;
        main.OpenSteamGameDetailRequested = (id, title) => { detailId = id; detailTitle = title; };
        main.FetchSteamLuaRequested = (id, title) => { fetchId = id; fetchTitle = title; };

        var steamItem = new GlobalAutocompleteItem("Steam Store", "Balatro", "AppID 2379780", 2379780, null);
        var savedItem = new GlobalAutocompleteItem("In Library", "Local Game", "FitGirl", null, new SavedRepackEntry { Id = "1", Title = "Local Game" });

        Assert.True(steamItem.HasSteamAppId);
        Assert.False(savedItem.HasSteamAppId);

        main.IsAutocompleteOpen = true;
        main.SelectAutocompleteItemCommand.Execute(steamItem);
        Assert.False(main.IsAutocompleteOpen);
        Assert.Equal(2379780L, detailId);
        Assert.Equal("Balatro", detailTitle);
        Assert.Null(fetchId);

        main.IsAutocompleteOpen = true;
        main.FetchLuaAutocompleteItemCommand.Execute(steamItem);
        Assert.False(main.IsAutocompleteOpen);
        Assert.Equal(2379780L, fetchId);
        Assert.Equal("Balatro", fetchTitle);

        // Saved repacks without SteamAppId ignore FetchLua
        fetchId = null;
        main.FetchLuaAutocompleteItemCommand.Execute(savedItem);
        Assert.Null(fetchId);

        // Typing then submitting immediately cancels pending autocomplete instead of reopening it later
        main.GlobalSearchText = "elden";
        string? submitted = null;
        main.GlobalSearchRequested = q => submitted = q;
        main.SubmitGlobalSearchCommand.Execute(null);
        Assert.Equal("elden", submitted);
        Assert.False(main.IsAutocompleteOpen);
    }

    [Fact]
    public async Task Catalogue_SearchFromGlobalAsync_PopulatesSteamSearchAndHandlesSteamLinks()
    {
        var catalogue = CreateCatalogueVm();
        Assert.Equal("FitGirl", catalogue.SourceMode);

        // General title query in FitGirl mode must also populate Steam.SearchText so Steam & Lua stays ready.
        await catalogue.SearchFromGlobalAsync("Cyberpunk 2077");
        Assert.Equal("Cyberpunk 2077", catalogue.SearchQuery);
        Assert.Equal("Cyberpunk 2077", catalogue.Steam.SearchText);

        // Steam community / SteamDB / store link switches directly to Steam mode and seeds AppID.
        await catalogue.SearchFromGlobalAsync("https://steamcommunity.com/app/1091500");
        Assert.Equal("Steam", catalogue.SourceMode);
        Assert.Equal("1091500", catalogue.Steam.SearchText);

        // OpenSteamMatch switches to Steam mode and loads cached details for the match.
        const long matchId = 2379780;
        SeedCachedSteamApp(matchId, "Balatro");
        catalogue.SourceMode = "FitGirl";
        catalogue.OpenSteamMatchCommand.Execute(new SteamSearchResult { AppId = matchId, Name = "Balatro" });

        Assert.Equal("Steam", catalogue.SourceMode);
        Assert.NotNull(catalogue.Steam.Details);
        Assert.Equal(matchId, catalogue.Steam.Details!.AppId);
        Assert.Equal("Balatro", catalogue.Steam.Details.Name);
    }
}
