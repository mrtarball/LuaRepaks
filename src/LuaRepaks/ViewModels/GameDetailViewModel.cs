using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using Microsoft.Win32;

namespace LuaToolsGui.ViewModels;

/// <summary>
/// Full-page Hydra-style Game Detail Hub for both Steam library entries and locally scanned games.
/// Displays hero backdrop, 600x900 vertical poster, Steam metadata, playtime, favorites, status tags,
/// custom collections, custom artwork controls, launch actions, and local save-game backup/restore.
/// </summary>
public partial class GameDetailViewModel : ObservableObject
{
    private readonly SteamService _steam;
    private readonly SteamAppInfoCache _appInfo;
    private readonly CoverCache _covers;
    private readonly SettingsService _settings;
    private readonly SaveBackupService _saveBackups;
    private readonly PlaytimeTrackerService _playtime;
    private readonly ToastService _toast;
    private readonly LuaInstaller _installer;

    public DownloadViewModel LuaDownload { get; }

    public Action? BackRequested { get; set; }
    public Action<long>? OpenInCatalogueRequested { get; set; }
    public event Action? MetadataChanged;
    public event Action? GameOpened;

    private string _gameKey = "";
    private long? _steamAppId;
    private SavedRepackEntry? _savedEntry;
    private CancellationTokenSource? _openCts;
    private Task? _luaLoadTask;

    public GameDetailViewModel(
        SteamService steam,
        SteamAppInfoCache appInfo,
        CoverCache covers,
        SettingsService settings,
        SaveBackupService saveBackups,
        PlaytimeTrackerService playtime,
        ToastService toast,
        LuaInstaller installer,
        DownloadViewModel luaDownload)
    {
        _steam = steam;
        _appInfo = appInfo;
        _covers = covers;
        _settings = settings;
        _saveBackups = saveBackups;
        _playtime = playtime;
        _toast = toast;
        _installer = installer;
        LuaDownload = luaDownload;

        LuaDownload.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DownloadViewModel.Details))
                OnPropertyChanged(nameof(IsSteamDlc));
        };

        _installer.Installed += installedAppId =>
        {
            if (_steamAppId == installedAppId)
            {
                if (Application.Current is { Dispatcher: { } d })
                    d.InvokeAsync(() => IsLuaInstalled = true);
                else
                    IsLuaInstalled = true;
            }
        };
    }

    // ── Header & Art ─────────────────────────────────────────────────
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private ImageSource? _posterImage;
    [ObservableProperty] private ImageSource? _heroImage;
    [ObservableProperty] private string _releaseDateLabel = "";
    [ObservableProperty] private string _metacriticLabel = "";
    [ObservableProperty] private bool _hasMetacritic;
    [ObservableProperty] private string _playtimeLabel = "0 minutes";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSecondaryFetchLuaButton))]
    [NotifyPropertyChangedFor(nameof(ShowSecondaryOpenInSteamButton))]
    [NotifyPropertyChangedFor(nameof(ShowLuaInstalledBadge))]
    [NotifyPropertyChangedFor(nameof(IsSteamDlc))]
    private bool _isSteamGame;

    [ObservableProperty] private bool _isLocalGame;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSecondaryFetchLuaButton))]
    [NotifyPropertyChangedFor(nameof(ShowSecondaryOpenInSteamButton))]
    [NotifyPropertyChangedFor(nameof(ShowLuaInstalledBadge))]
    private bool _isLuaInstalled;

    partial void OnIsLuaInstalledChanged(bool value)
    {
        if (IsSteamGame)
            PrimaryActionLabel = value ? "Open in Steam" : "Fetch via Lua";
    }

    public bool ShowSecondaryFetchLuaButton => IsSteamGame && IsLuaInstalled;
    public bool ShowSecondaryOpenInSteamButton => IsSteamGame && !IsLuaInstalled;
    public bool ShowLuaInstalledBadge => IsSteamGame && IsLuaInstalled;
    public bool IsSteamDlc => IsSteamGame && LuaDownload.Details?.IsDlc == true;

    [ObservableProperty] private bool _isLoadingLuaDetails;
    [ObservableProperty] private string _primaryActionLabel = "Open in Steam";

    // ── Metadata & Overview ──────────────────────────────────────────
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _developers = "";
    [ObservableProperty] private string _publishers = "";
    [ObservableProperty] private string _executablePath = "";
    public ObservableCollection<string> Genres { get; } = [];

    // ── User Organization (Favorite / Status / Collections) ──────────
    [ObservableProperty] private bool _isFavorite;

    public IReadOnlyList<string> StatusOptions { get; } = ["None", "Playing", "Backlog", "Completed", "Dropped"];
    [ObservableProperty] private string _selectedStatus = "None";

    public ObservableCollection<string> GameCollections { get; } = [];
    public ObservableCollection<string> AvailableCollections { get; } = [];
    [ObservableProperty] private string? _collectionToAdd;

    // ── Tabs ("Overview" | "Lua" | "Saves") ──────────────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverviewTab))]
    [NotifyPropertyChangedFor(nameof(IsLuaTab))]
    [NotifyPropertyChangedFor(nameof(IsSavesTab))]
    private string _activeTab = "Overview";

    public bool IsOverviewTab => ActiveTab == "Overview";
    public bool IsLuaTab => ActiveTab == "Lua";
    public bool IsSavesTab => ActiveTab == "Saves";

    // ── Save Backups Tab ─────────────────────────────────────────────
    [ObservableProperty] private string _saveFolderPath = "";
    [ObservableProperty] private bool _isBusyBackingUp;
    public ObservableCollection<SaveBackupSnapshot> Backups { get; } = [];
    public bool HasBackups => Backups.Count > 0;

    private bool _suppressMetaCommit;

    partial void OnSelectedStatusChanged(string value)
    {
        if (_suppressMetaCommit || string.IsNullOrWhiteSpace(_gameKey)) return;
        if (_steamAppId.HasValue)
        {
            _settings.UpdateGameMeta(_gameKey, m => m.Status = value);
        }
        else if (_savedEntry is not null)
        {
            _savedEntry.Status = value;
            _settings.AddOrUpdateSavedRepack(_savedEntry);
        }
        MetadataChanged?.Invoke();
    }

    public void RefreshLuaState()
    {
        LuaDownload.SyncFastFetch();
        if (_steamAppId is { } id)
            IsLuaInstalled = _installer.ReadInstalledLua(id) is not null;
    }

    public async Task OpenSteamGameAsync(
        long appId,
        string? fallbackTitle = null,
        bool openLuaTab = false,
        bool autoFetchLua = false)
    {
        _openCts?.Cancel();
        _openCts?.Dispose();
        var cts = _openCts = new CancellationTokenSource();
        var ct = cts.Token;

        _steamAppId = appId;
        _savedEntry = null;
        _gameKey = $"steam:{appId}";
        IsSteamGame = true;
        IsLocalGame = false;
        IsLuaInstalled = _installer.ReadInstalledLua(appId) is not null;
        ActiveTab = (openLuaTab || !IsLuaInstalled) ? "Lua" : "Overview";
        PrimaryActionLabel = IsLuaInstalled ? "Open in Steam" : "Fetch via Lua";
        ExecutablePath = "";

        var cached = _appInfo.GetCached(appId);
        Title = cached?.Name ?? fallbackTitle ?? $"App {appId}";
        Subtitle = $"Steam AppID {appId}";
        GameOpened?.Invoke();

        LoadUserMetadata();
        LoadSaveBackups();

        IsLoadingLuaDetails = true;
        var luaTask = LuaDownload.LoadForAppAsync(appId, fallbackTitle, ct);
        _luaLoadTask = luaTask;
        try
        {
            await luaTask;
        }
        finally
        {
            if (_openCts == cts)
                IsLoadingLuaDetails = false;
        }

        if (ct.IsCancellationRequested) return;
        OnPropertyChanged(nameof(IsSteamDlc));

        var artTask = LoadSteamArtworkAndMetadataAsync(appId, ct);
        if (autoFetchLua && LuaDownload.FetchCommand.CanExecute(null))
            await LuaDownload.FetchCommand.ExecuteAsync(null);
        await artTask;
    }

    public async Task OpenSavedGameAsync(SavedRepackEntry entry)
    {
        _openCts?.Cancel();
        _openCts?.Dispose();
        _openCts = null;
        _luaLoadTask = null;

        _steamAppId = null;
        _savedEntry = entry;
        _gameKey = entry.Id;
        IsSteamGame = false;
        IsLocalGame = true;
        IsLuaInstalled = false;
        IsLoadingLuaDetails = false;
        ActiveTab = "Overview";
        Title = entry.Title;
        Subtitle = string.IsNullOrWhiteSpace(entry.SourceName) ? "Local Game" : entry.SourceName;
        ExecutablePath = entry.LocalExecutablePath ?? "";
        PrimaryActionLabel = entry.HasLocalExe ? "Play Now" : "Link Executable…";
        GameOpened?.Invoke();

        Description = entry.HasLocalExe
            ? $"Tracked local game executable:\n{entry.LocalExecutablePath}"
            : "Link a local game executable (.exe) to launch directly and track playtime automatically.";
        Developers = entry.SourceName;
        Publishers = "";
        ReleaseDateLabel = $"Added {entry.SavedAt:MMM d, yyyy}";
        MetacriticLabel = "";
        HasMetacritic = false;

        Genres.Clear();
        foreach (string g in entry.Genres) Genres.Add(g);

        LoadUserMetadata();
        LoadSaveBackups();

        PosterImage = null;
        HeroImage = null;
        string? custom = CoverCache.GetCustomCoverPath(_gameKey) ?? entry.CustomCoverPath;
        if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom))
        {
            var bmp = await Task.Run(() => LoadFrozen(custom, 480));
            PosterImage = bmp;
            HeroImage = bmp;
        }
        else if (!string.IsNullOrWhiteSpace(entry.CoverUrl))
        {
            try
            {
                var uri = new BitmapImage(new Uri(entry.CoverUrl, UriKind.Absolute));
                PosterImage = uri;
                HeroImage = uri;
            }
            catch { }
        }
    }

    private void LoadUserMetadata()
    {
        _suppressMetaCommit = true;
        try
        {
            AvailableCollections.Clear();
            foreach (string c in _settings.GetCustomCollections())
                AvailableCollections.Add(c);
            CollectionToAdd = AvailableCollections.FirstOrDefault();

            GameCollections.Clear();
            if (_steamAppId.HasValue)
            {
                var meta = _settings.GetGameMeta(_gameKey);
                IsFavorite = meta.IsFavorite;
                SelectedStatus = string.IsNullOrWhiteSpace(meta.Status) ? "None" : meta.Status;
                PlaytimeLabel = meta.PlaytimeLabel;
                foreach (string c in meta.Collections) GameCollections.Add(c);
            }
            else if (_savedEntry is not null)
            {
                IsFavorite = _savedEntry.IsFavorite;
                SelectedStatus = string.IsNullOrWhiteSpace(_savedEntry.Status) ? "None" : _savedEntry.Status;
                PlaytimeLabel = _savedEntry.PlaytimeLabel;
                foreach (string c in _savedEntry.Collections) GameCollections.Add(c);
            }
        }
        finally
        {
            _suppressMetaCommit = false;
        }
    }

    private async Task LoadSteamArtworkAndMetadataAsync(long appId, CancellationToken ct = default)
    {
        PosterImage = null;
        HeroImage = null;
        string? steamPath = _steam.EffectivePath;

        // 1. Resolve poster + wide hero image in parallel
        var posterTask = _covers.EnsurePosterAsync(appId, steamPath);
        var headerTask = LuaTileViewModel.ResolveCoverFileAsync(appId, _appInfo, _covers);

        string? posterPath = await posterTask;
        string? headerPath = await headerTask;
        if (ct.IsCancellationRequested) return;

        if (posterPath is not null)
            PosterImage = await Task.Run(() => LoadFrozen(posterPath, 420), ct);
        if (headerPath is not null)
        {
            var headerBmp = await Task.Run(() => LoadFrozen(headerPath, 720), ct);
            if (ct.IsCancellationRequested) return;
            HeroImage = headerBmp;
            PosterImage ??= headerBmp;
        }

        // 2. Ensure full Steam metadata is loaded
        if (_appInfo.GetOverview(appId) is null)
            await _appInfo.EnsureFullDetailsAsync(appId, ct);
        if (ct.IsCancellationRequested) return;

        var info = _appInfo.GetCached(appId);
        if (!string.IsNullOrWhiteSpace(info?.Name)) Title = info!.Name;

        var overview = _appInfo.GetOverview(appId);
        var filter = _appInfo.GetFilterData(appId);

        Description = overview?.ShortDescription ?? "No store description available yet.";
        Developers = overview?.DeveloperLabel ?? "";
        Publishers = overview?.HasDistinctPublisher == true ? overview.PublisherLabel : "";
        ReleaseDateLabel = !string.IsNullOrWhiteSpace(filter?.ReleaseDateText)
            ? $"Released {filter!.ReleaseDateText}"
            : "";

        if (filter?.Metacritic is { } score and > 0)
        {
            MetacriticLabel = $"Metacritic {score}";
            HasMetacritic = true;
        }
        else
        {
            MetacriticLabel = "";
            HasMetacritic = false;
        }

        Genres.Clear();
        if (overview is not null)
            foreach (string g in overview.Genres) Genres.Add(g);
    }

    private void LoadSaveBackups()
    {
        string? customSave = _steamAppId.HasValue
            ? _settings.GetGameMeta(_gameKey).CustomSavePath
            : _savedEntry?.CustomSavePath;

        SaveFolderPath = _saveBackups.DetectSaveFolder(Title, _steamAppId, customSave) ?? (customSave ?? "");

        Backups.Clear();
        foreach (var snap in _saveBackups.ListBackups(_gameKey))
            Backups.Add(snap);
        OnPropertyChanged(nameof(HasBackups));
    }

    // ── Commands ─────────────────────────────────────────────────────
    [RelayCommand] private void GoBack() => BackRequested?.Invoke();
    [RelayCommand] private void SetTab(string tab) => ActiveTab = tab;

    [RelayCommand]
    private async Task PrimaryActionAsync()
    {
        if (_steamAppId is { } id)
        {
            if (!IsLuaInstalled)
            {
                await FetchViaLuaAsync();
                return;
            }
            SteamService.OpenUrl($"steam://nav/games/details/{id}");
            return;
        }

        if (_savedEntry is null) return;
        if (_savedEntry.HasLocalExe && File.Exists(_savedEntry.LocalExecutablePath))
        {
            var (ok, msg) = _playtime.LaunchTrackedGame(_savedEntry);
            _toast.Show(ok ? "Launching Game" : "Launch Failed", msg, error: !ok);
            return;
        }

        LinkLocalExecutable();
    }

    [RelayCommand]
    private async Task FetchViaLuaAsync()
    {
        if (!_steamAppId.HasValue) return;
        ActiveTab = "Lua";
        if (_luaLoadTask is not null && !LuaDownload.HasDetails)
        {
            try { await _luaLoadTask; }
            catch { }
        }
        if (LuaDownload.FetchCommand.CanExecute(null))
            await LuaDownload.FetchCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private void OpenInSteam()
    {
        if (_steamAppId is { } id)
            SteamService.OpenUrl($"steam://nav/games/details/{id}");
    }

    [RelayCommand]
    private void OpenInCatalogue()
    {
        if (_steamAppId is { } id)
            OpenInCatalogueRequested?.Invoke(id);
    }

    [RelayCommand]
    private void LinkLocalExecutable()
    {
        if (_savedEntry is null) return;
        var dlg = new OpenFileDialog
        {
            Title = $"Select game executable for {_savedEntry.Title}",
            Filter = "Executables (*.exe)|*.exe|All files (*.*)|*.*",
        };
        if (dlg.ShowDialog() != true) return;

        _savedEntry.LocalExecutablePath = dlg.FileName;
        _settings.AddOrUpdateSavedRepack(_savedEntry);
        ExecutablePath = dlg.FileName;
        PrimaryActionLabel = "Play Now";
        Description = $"Tracked local game executable:\n{dlg.FileName}";
        MetadataChanged?.Invoke();
        _toast.Show("Executable Linked", $"{_savedEntry.Title} → {Path.GetFileName(dlg.FileName)}");
    }

    [RelayCommand]
    private void OpenStorePage()
    {
        if (_steamAppId is { } id)
            SteamService.OpenUrl($"steam://store/{id}");
    }

    [RelayCommand]
    private void OpenGameFolder()
    {
        if (!string.IsNullOrWhiteSpace(ExecutablePath) && File.Exists(ExecutablePath))
            SteamService.RevealInExplorer(ExecutablePath);
        else if (!string.IsNullOrWhiteSpace(SaveFolderPath) && Directory.Exists(SaveFolderPath))
            SteamService.ShowInExplorer(SaveFolderPath);
    }

    [RelayCommand]
    private void ToggleFavorite()
    {
        IsFavorite = !IsFavorite;
        if (_steamAppId.HasValue)
        {
            _settings.UpdateGameMeta(_gameKey, m => m.IsFavorite = IsFavorite);
        }
        else if (_savedEntry is not null)
        {
            _savedEntry.IsFavorite = IsFavorite;
            _settings.AddOrUpdateSavedRepack(_savedEntry);
        }
        MetadataChanged?.Invoke();
    }

    [RelayCommand]
    private void AddToCollection()
    {
        string? name = CollectionToAdd?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        if (GameCollections.Contains(name, StringComparer.OrdinalIgnoreCase)) return;

        GameCollections.Add(name);
        PersistCollections();
    }

    [RelayCommand]
    private void RemoveFromCollection(string name)
    {
        var match = GameCollections.FirstOrDefault(c => c.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (match is null) return;
        GameCollections.Remove(match);
        PersistCollections();
    }

    private void PersistCollections()
    {
        var list = GameCollections.ToList();
        if (_steamAppId.HasValue)
            _settings.UpdateGameMeta(_gameKey, m => m.Collections = list);
        else if (_savedEntry is not null)
        {
            _savedEntry.Collections = list;
            _settings.AddOrUpdateSavedRepack(_savedEntry);
        }
        MetadataChanged?.Invoke();
    }

    [RelayCommand]
    private async Task ChangeCustomCoverAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = $"Choose custom poster artwork for {Title}",
            Filter = "Images (*.jpg;*.jpeg;*.png;*.webp;*.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp",
        };
        if (dlg.ShowDialog() != true) return;

        string? saved = CoverCache.SaveCustomCover(_gameKey, dlg.FileName);
        if (saved is null)
        {
            _toast.Show("Cover Update Failed", "Could not store the selected artwork.", error: true);
            return;
        }

        if (_steamAppId.HasValue)
            _settings.UpdateGameMeta(_gameKey, m => m.CustomCoverPath = saved);
        else if (_savedEntry is not null)
        {
            _savedEntry.CustomCoverPath = saved;
            _settings.AddOrUpdateSavedRepack(_savedEntry);
        }

        var bmp = await Task.Run(() => LoadFrozen(saved, 480));
        if (bmp is not null) PosterImage = bmp;
        MetadataChanged?.Invoke();
        _toast.Show("Custom Cover Updated", Title);
    }

    [RelayCommand]
    private async Task ResetCustomCoverAsync()
    {
        CoverCache.ClearCustomCover(_gameKey);
        if (_steamAppId is { } id)
        {
            _settings.UpdateGameMeta(_gameKey, m => m.CustomCoverPath = null);
            await LoadSteamArtworkAndMetadataAsync(id);
        }
        else if (_savedEntry is not null)
        {
            _savedEntry.CustomCoverPath = null;
            _settings.AddOrUpdateSavedRepack(_savedEntry);
            await OpenSavedGameAsync(_savedEntry);
        }
        MetadataChanged?.Invoke();
        _toast.Show("Cover Reset", $"Restored default cover for {Title}.");
    }

    [RelayCommand]
    private void BrowseSaveFolder()
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = $"Select save-game folder for {Title}",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(SaveFolderPath) ? SaveFolderPath : "",
        };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrWhiteSpace(dlg.SelectedPath))
            return;

        SaveFolderPath = dlg.SelectedPath;
        if (_steamAppId.HasValue)
            _settings.UpdateGameMeta(_gameKey, m => m.CustomSavePath = SaveFolderPath);
        else if (_savedEntry is not null)
        {
            _savedEntry.CustomSavePath = SaveFolderPath;
            _settings.AddOrUpdateSavedRepack(_savedEntry);
        }
    }

    [RelayCommand]
    private async Task BackupSavesNowAsync()
    {
        if (string.IsNullOrWhiteSpace(SaveFolderPath) || !Directory.Exists(SaveFolderPath))
        {
            BrowseSaveFolder();
            if (string.IsNullOrWhiteSpace(SaveFolderPath) || !Directory.Exists(SaveFolderPath))
                return;
        }

        IsBusyBackingUp = true;
        try
        {
            var (ok, msg, _) = await _saveBackups.CreateBackupAsync(_gameKey, Title, SaveFolderPath);
            LoadSaveBackups();
            _toast.Show(ok ? "Save Backup Created" : "Save Backup Failed", msg, error: !ok);
        }
        finally
        {
            IsBusyBackingUp = false;
        }
    }

    [RelayCommand]
    private async Task RestoreSnapshotAsync(SaveBackupSnapshot snapshot)
    {
        string target = !string.IsNullOrWhiteSpace(SaveFolderPath) ? SaveFolderPath : snapshot.SourceFolder;
        var confirm = MessageBox.Show(
            $"Restore save snapshot from {snapshot.CreatedLabel} into:\n{target}\n\nExisting files in that folder will be overwritten.",
            "Restore Save Backup",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.OK) return;

        var (ok, msg) = await _saveBackups.RestoreBackupAsync(snapshot, target);
        _toast.Show(ok ? "Save Restored" : "Restore Failed", msg, error: !ok);
    }

    [RelayCommand]
    private void DeleteSnapshot(SaveBackupSnapshot snapshot)
    {
        if (_saveBackups.DeleteBackup(snapshot))
        {
            Backups.Remove(snapshot);
            OnPropertyChanged(nameof(HasBackups));
        }
    }

    [RelayCommand]
    private void OpenBackupsFolder()
    {
        Directory.CreateDirectory(_saveBackups.BackupsRoot);
        SteamService.ShowInExplorer(_saveBackups.BackupsRoot);
    }

    private static ImageSource? LoadFrozen(string path, int decodeWidth)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }
}
