using System.Collections.ObjectModel;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using LuaToolsGui.Models;
using LuaToolsGui.Services.Downloads;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MonoTorrent;
using MonoTorrent.Client;

namespace LuaToolsGui.Services.Torrents;

public sealed class TorrentEngineOptions
{
    public string CacheDirectory { get; init; } = AppPaths.TorrentsCacheDir;
    public string StateFilePath { get; init; } = AppPaths.TorrentsStatePath;
    public bool EnableDht { get; init; } = true;
    public bool EnableLocalPeerDiscovery { get; init; } = true;
    public bool EnablePortForwarding { get; init; } = true;
    public int ListenPort { get; init; } = 0;
    public IPEndPoint? ListenEndPointOverride { get; init; }
    public bool AutoRestore { get; init; } = true;
    public TimeSpan RefreshInterval { get; init; } = TimeSpan.FromMilliseconds(750);
}

/// <summary>
/// Built-in MonoTorrent BitTorrent engine hosted in LuaRepaks.
/// Supports magnet links, .torrent files, live peer/seeder counts, pause/resume with FastResume,
/// per-torrent bandwidth caps, and selective file downloading (skipping optional voice packs,
/// 4K videos, or bonus OSTs).
/// </summary>
public sealed class TorrentClientService : IHostedService, IDisposable
{
    private readonly SettingsService _settings;
    private readonly ToastService? _toast;
    private readonly DiagnosticsLogService? _diag;
    private readonly ILogger<TorrentClientService>? _log;
    private readonly TorrentEngineOptions _options;

    private readonly SemaphoreSlim _initGate = new(1, 1);
    private readonly object _torrentsGate = new();
    private readonly List<TorrentDownloadItem> _items = [];
    private readonly object _persistGate = new();
    private readonly CancellationTokenSource _shutdown = new();

    private ClientEngine? _engine;
    private Task? _refreshTask;
    private bool _disposed;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public TorrentClientService(
        SettingsService settings,
        ToastService toast,
        DiagnosticsLogService diag,
        ILogger<TorrentClientService> log)
        : this(settings, toast, diag, log, new TorrentEngineOptions
        {
            CacheDirectory = AppPaths.TorrentsCacheDir,
            StateFilePath = AppPaths.TorrentsStatePath,
            EnableDht = settings.TorrentEnableDht,
            EnableLocalPeerDiscovery = settings.TorrentEnableLpd,
            EnablePortForwarding = settings.TorrentEnablePortForwarding,
            ListenPort = settings.TorrentListenPort,
            AutoRestore = true,
        })
    {
    }

    internal TorrentClientService(
        SettingsService settings,
        ToastService? toast,
        DiagnosticsLogService? diag,
        ILogger<TorrentClientService>? log,
        TorrentEngineOptions options)
    {
        _settings = settings;
        _toast = toast;
        _diag = diag;
        _log = log;
        _options = options;

        _settings.SettingChanged += OnSettingChanged;
    }

    public ObservableCollection<TorrentDownloadItem> Torrents { get; } = [];

    public event Action? StateChanged;
    public event Action? StatsUpdated;

    public int ActiveCount
    {
        get { lock (_torrentsGate) return _items.Count(t => t.IsActive); }
    }

    public bool HasPausableTorrents
    {
        get { lock (_torrentsGate) return _items.Any(t => t.CanPause); }
    }

    public bool HasResumableTorrents
    {
        get { lock (_torrentsGate) return _items.Any(t => t.CanResume && (!t.HasFiles || t.SelectedFilesCount > 0)); }
    }

    public long TotalDownloadRateBytesPerSec
    {
        get
        {
            lock (_torrentsGate)
                return _items.Where(t => t.State == TorrentDownloadState.Downloading)
                             .Sum(t => t.DownloadRateBytesPerSec);
        }
    }

    public long TotalUploadRateBytesPerSec
    {
        get
        {
            lock (_torrentsGate)
                return _items.Where(t => t.State is TorrentDownloadState.Downloading or TorrentDownloadState.Seeding)
                             .Sum(t => t.UploadRateBytesPerSec);
        }
    }

    private List<TorrentDownloadItem> GetItemsSnapshot()
    {
        lock (_torrentsGate) return [.. _items];
    }

    public static long? GetAvailableFreeSpaceBytes(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            string full = Path.GetFullPath(path);
            string? root = Path.GetPathRoot(full);
            if (string.IsNullOrWhiteSpace(root)) return null;
            var drive = new DriveInfo(root);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch
        {
            return null;
        }
    }

    public IPEndPoint? LocalListenEndPoint
    {
        get
        {
            if (_engine is null) return null;
            return _engine.Settings.ListenEndPoints.Values.FirstOrDefault();
        }
    }

    // ── Hosted Service Lifecycle ─────────────────────────────────────

    public async Task StartAsync(CancellationToken ct)
    {
        await EnsureEngineInitializedAsync(ct);

        if (_options.AutoRestore)
            await RestorePersistedTorrentsAsync(ct);

        _refreshTask ??= Task.Run(() => RefreshLoopAsync(_shutdown.Token), CancellationToken.None);
    }

    public async Task StopAsync(CancellationToken ct)
    {
        _shutdown.Cancel();

        if (_refreshTask is not null)
        {
            try { await _refreshTask.WaitAsync(TimeSpan.FromSeconds(2), ct); }
            catch { }
        }

        if (_engine is not null)
        {
            var snapshot = GetItemsSnapshot();

            // Flush latest byte counters before saving final state snapshot.
            foreach (var item in snapshot)
            {
                if (item.Manager is { } mgr)
                {
                    item.UploadedBytes = item.BaseUploadedBytes + mgr.Monitor.DataBytesSent;
                }
            }

            // Persist user's pre-shutdown states (Downloading stays Downloading so next launch can resume cleanly,
            // and FastResume snapshots are written cleanly for every started torrent).
            PersistStateSnapshot();

            foreach (var item in snapshot)
            {
                if (item.Manager is { HasMetadata: true } mgr)
                    await SaveFastResumeSafeAsync(mgr);
            }

            try { await _engine.StopAllAsync(TimeSpan.FromSeconds(4)); }
            catch (Exception ex) { _log?.LogDebug(ex, "Stopping MonoTorrent engine timed out"); }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _settings.SettingChanged -= OnSettingChanged;
        try { _shutdown.Cancel(); } catch { }
        try { _engine?.Dispose(); } catch { }
        _initGate.Dispose();
        _shutdown.Dispose();
    }

    public async Task EnsureEngineInitializedAsync(CancellationToken ct = default)
    {
        if (_engine is not null) return;
        await _initGate.WaitAsync(ct);
        try
        {
            if (_engine is not null) return;

            Directory.CreateDirectory(_options.CacheDirectory);
            var engineSettings = BuildEngineSettings();
            _engine = new ClientEngine(engineSettings);
            _refreshTask ??= Task.Run(() => RefreshLoopAsync(_shutdown.Token), CancellationToken.None);
            _diag?.Info("BitTorrent", $"MonoTorrent ClientEngine initialized (Cache: {_options.CacheDirectory}).");
        }
        finally
        {
            _initGate.Release();
        }
    }

    // ── Public Torrent Operations ────────────────────────────────────

    public async Task<TorrentDownloadItem> AddMagnetAsync(
        string magnetUri,
        string? title = null,
        string? coverUrl = null,
        string? pageUrl = null,
        string? sourceName = null,
        string? saveDirectory = null,
        bool? promptFileSelectionOverride = null,
        CancellationToken ct = default)
    {
        var (item, _) = await AddMagnetWithStatusAsync(
            magnetUri, title, coverUrl, pageUrl, sourceName, saveDirectory, promptFileSelectionOverride, ct);
        return item;
    }

    public async Task<(TorrentDownloadItem Item, bool AlreadyExisted)> AddMagnetWithStatusAsync(
        string magnetUri,
        string? title = null,
        string? coverUrl = null,
        string? pageUrl = null,
        string? sourceName = null,
        string? saveDirectory = null,
        bool? promptFileSelectionOverride = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(magnetUri))
            throw new ArgumentException("Magnet link cannot be empty.", nameof(magnetUri));

        await EnsureEngineInitializedAsync(ct);

        string normalized = WebUtility.HtmlDecode(magnetUri).Trim();
        if (!MagnetLink.TryParse(normalized, out var magnet))
            throw new ArgumentException("Invalid magnet link URI.", nameof(magnetUri));

        string infoHashHex = magnet.InfoHashes.V1OrV2.ToHex();
        var existing = FindByInfoHash(infoHashHex);
        if (existing is not null)
        {
            await RunOnUiAsync(() =>
            {
                if (!string.IsNullOrWhiteSpace(coverUrl) && string.IsNullOrWhiteSpace(existing.CoverUrl))
                    existing.CoverUrl = coverUrl;
                if (existing.IsAwaitingSelection)
                    existing.IsFilesExpanded = true;
            });
            return (existing, true);
        }

        string destDir = string.IsNullOrWhiteSpace(saveDirectory) ? _settings.DownloadsDirectory : saveDirectory.Trim();
        Directory.CreateDirectory(destDir);

        string cachedMetaPath = Path.Combine(_options.CacheDirectory, "metadata", $"{infoHashHex}.torrent");
        if (File.Exists(cachedMetaPath) && Torrent.TryLoad(cachedMetaPath, out var cachedTorrent))
        {
            return await AddLoadedTorrentInternalAsync(
                cachedTorrent,
                normalized,
                cachedMetaPath,
                title ?? magnet.Name ?? cachedTorrent.Name,
                coverUrl,
                pageUrl,
                sourceName ?? "FitGirl Repacks",
                destDir,
                promptFileSelectionOverride,
                restoredState: null,
                restoredEntry: null,
                deselectedPaths: null,
                dlCapKBps: 0,
                ulCapKBps: _settings.TorrentDefaultUploadLimitKBps,
                ct);
        }

        string effectiveTitle = !string.IsNullOrWhiteSpace(title)
            ? title.Trim()
            : (!string.IsNullOrWhiteSpace(magnet.Name) ? magnet.Name : $"Magnet {infoHashHex[..8]}");

        int ulCap = _settings.TorrentDefaultUploadLimitKBps;
        var torrentSettings = BuildTorrentSettings(0, ulCap);
        var manager = await _engine!.AddAsync(magnet, destDir, torrentSettings);

        var item = new TorrentDownloadItem(
            Guid.NewGuid().ToString("N"),
            infoHashHex,
            effectiveTitle,
            sourceName ?? "FitGirl Repacks",
            destDir,
            magnetUri: normalized,
            coverUrl: coverUrl,
            pageUrl: pageUrl)
        {
            Manager = manager,
            State = TorrentDownloadState.ResolvingMetadata,
            TotalBytes = magnet.Size ?? 0,
            SelectedBytes = magnet.Size ?? 0,
            UploadSpeedLimitKBps = ulCap,
            UploadSpeedCapInput = ulCap.ToString(),
            PromptSelectionOnMetadata = promptFileSelectionOverride ?? _settings.TorrentPromptFileSelection,
        };

        await AddItemToCollectionsAsync(item, insertAtTop: true);
        PersistStateSnapshot();

        _ = WaitForMetadataThenConfigureAsync(item, manager);
        return (item, false);
    }

    public async Task<TorrentDownloadItem> AddTorrentFileAsync(
        string torrentFilePath,
        string? title = null,
        string? coverUrl = null,
        string? pageUrl = null,
        string? sourceName = null,
        string? saveDirectory = null,
        bool? promptFileSelectionOverride = null,
        CancellationToken ct = default)
    {
        var (item, _) = await AddTorrentFileWithStatusAsync(
            torrentFilePath, title, coverUrl, pageUrl, sourceName, saveDirectory, promptFileSelectionOverride, ct);
        return item;
    }

    public async Task<(TorrentDownloadItem Item, bool AlreadyExisted)> AddTorrentFileWithStatusAsync(
        string torrentFilePath,
        string? title = null,
        string? coverUrl = null,
        string? pageUrl = null,
        string? sourceName = null,
        string? saveDirectory = null,
        bool? promptFileSelectionOverride = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(torrentFilePath) || !File.Exists(torrentFilePath))
            throw new FileNotFoundException("Torrent file not found.", torrentFilePath);

        byte[] bytes = await File.ReadAllBytesAsync(torrentFilePath, ct);
        return await AddTorrentBytesWithStatusAsync(
            bytes,
            torrentFilePath,
            title,
            coverUrl,
            pageUrl,
            sourceName,
            saveDirectory,
            promptFileSelectionOverride,
            ct);
    }

    public async Task<TorrentDownloadItem> AddTorrentBytesAsync(
        byte[] torrentBytes,
        string? sourceTorrentPath = null,
        string? title = null,
        string? coverUrl = null,
        string? pageUrl = null,
        string? sourceName = null,
        string? saveDirectory = null,
        bool? promptFileSelectionOverride = null,
        CancellationToken ct = default)
    {
        var (item, _) = await AddTorrentBytesWithStatusAsync(
            torrentBytes, sourceTorrentPath, title, coverUrl, pageUrl, sourceName, saveDirectory, promptFileSelectionOverride, ct);
        return item;
    }

    public async Task<(TorrentDownloadItem Item, bool AlreadyExisted)> AddTorrentBytesWithStatusAsync(
        byte[] torrentBytes,
        string? sourceTorrentPath = null,
        string? title = null,
        string? coverUrl = null,
        string? pageUrl = null,
        string? sourceName = null,
        string? saveDirectory = null,
        bool? promptFileSelectionOverride = null,
        CancellationToken ct = default)
    {
        await EnsureEngineInitializedAsync(ct);

        if (!Torrent.TryLoad(torrentBytes.AsSpan(), out var torrent))
            throw new InvalidDataException("The provided data is not a valid .torrent file.");

        string infoHashHex = torrent.InfoHashes.V1OrV2.ToHex();
        string cachedMetaDir = Path.Combine(_options.CacheDirectory, "metadata");
        Directory.CreateDirectory(cachedMetaDir);
        string cachedMetaPath = Path.Combine(cachedMetaDir, $"{infoHashHex}.torrent");
        if (!File.Exists(cachedMetaPath))
        {
            try { await File.WriteAllBytesAsync(cachedMetaPath, torrentBytes, ct); } catch { }
        }

        string destDir = string.IsNullOrWhiteSpace(saveDirectory) ? _settings.DownloadsDirectory : saveDirectory.Trim();
        Directory.CreateDirectory(destDir);

        string? magnetUri = BuildMagnetUriFromTorrent(torrent);
        return await AddLoadedTorrentInternalAsync(
            torrent,
            magnetUri,
            sourceTorrentPath ?? cachedMetaPath,
            title ?? torrent.Name,
            coverUrl,
            pageUrl,
            sourceName ?? "FitGirl Repacks",
            destDir,
            promptFileSelectionOverride,
            restoredState: null,
            restoredEntry: null,
            deselectedPaths: null,
            dlCapKBps: 0,
            ulCapKBps: _settings.TorrentDefaultUploadLimitKBps,
            ct);
    }

    public async Task ApplyFileSelectionAndStartAsync(TorrentDownloadItem item)
    {
        if (item.Manager is not { HasMetadata: true } mgr) return;

        if (item.SelectedFilesCount <= 0)
        {
            _toast?.Show(item.Title, "Select at least one file to download.", error: true);
            return;
        }

        await SyncAllFilePrioritiesAsync(item, mgr);
        item.UserPaused = false;
        item.ErrorMessage = null;

        if (AreAllSelectedFilesComplete(mgr))
        {
            await HandleSelectedFilesCompletedAsync(item, mgr);
            return;
        }

        await RunOnUiAsync(() =>
        {
            item.State = mgr.State == TorrentState.Hashing
                ? TorrentDownloadState.CheckingFiles
                : TorrentDownloadState.Downloading;
            item.IsFilesExpanded = false;
            StateChanged?.Invoke();
        });

        await mgr.StartAsync();
        PersistStateSnapshot();
    }

    public async Task ApplyFilePresetAsync(TorrentDownloadItem item, TorrentFileSelectionPreset preset)
    {
        if (!item.HasFiles) return;

        await RunOnUiAsync(() =>
        {
            foreach (var file in item.Files)
            {
                bool select = FitGirlTorrentFileClassifier.ShouldSelectForPreset(
                    file.RelativePath,
                    file.Category,
                    preset,
                    file.IsSelected);
                file.SetSelectedSilent(select);
            }
            item.RefreshFileCounts();
        });

        if (item.Manager is { HasMetadata: true } mgr)
        {
            await SyncAllFilePrioritiesAsync(item, mgr);
            await ReevaluateCompletionAfterFileChangeAsync(item, mgr);
        }
        PersistStateSnapshot();
    }

    public async Task SetFileSelectedAsync(TorrentDownloadItem item, TorrentFileItem fileItem, bool selected)
    {
        await RunOnUiAsync(() =>
        {
            fileItem.SetSelectedSilent(selected);
            item.RefreshFileCounts();
        });

        if (item.Manager is { HasMetadata: true } mgr && fileItem.Index >= 0 && fileItem.Index < mgr.Files.Count)
        {
            var mtFile = mgr.Files[fileItem.Index];
            await mgr.SetFilePriorityAsync(mtFile, selected ? Priority.Normal : Priority.DoNotDownload);
            await ReevaluateCompletionAfterFileChangeAsync(item, mgr);
        }

        PersistStateSnapshot();
    }

    public async Task PauseAsync(TorrentDownloadItem item)
    {
        if (!item.CanPause || item.Manager is not { } mgr) return;

        item.UserPaused = true;
        item.ManualSeeding = false;
        try
        {
            await mgr.PauseAsync();
            if (mgr.HasMetadata)
                await SaveFastResumeSafeAsync(mgr);
        }
        catch (Exception ex)
        {
            _log?.LogDebug(ex, "PauseAsync error for {Title}", item.Title);
        }

        await RunOnUiAsync(() =>
        {
            item.State = TorrentDownloadState.Paused;
            item.DownloadRateBytesPerSec = 0;
            item.UploadRateBytesPerSec = 0;
            item.ConnectedSeeds = 0;
            item.ConnectedLeechs = 0;
            item.ConnectedPeers = 0;
            item.Eta = null;
            StateChanged?.Invoke();
        });

        PersistStateSnapshot();
    }

    public async Task PauseAllAsync()
    {
        var pausable = GetItemsSnapshot().Where(t => t.CanPause).ToList();
        foreach (var item in pausable)
            await PauseAsync(item);
    }

    public async Task ResumeAllAsync()
    {
        var resumable = GetItemsSnapshot()
            .Where(t => t.CanResume && (!t.HasFiles || t.SelectedFilesCount > 0))
            .ToList();
        foreach (var item in resumable)
            await ResumeAsync(item);
    }

    public async Task ResumeAsync(TorrentDownloadItem item)
    {
        if (item.State == TorrentDownloadState.AwaitingSelection)
        {
            await ApplyFileSelectionAndStartAsync(item);
            return;
        }

        if (!item.CanResume) return;

        if (item.Manager is { HasMetadata: true } && item.SelectedFilesCount <= 0)
        {
            await RunOnUiAsync(() => item.IsFilesExpanded = true);
            _toast?.Show(item.Title, "Select at least one file to download.", error: true);
            return;
        }

        item.UserPaused = false;
        item.ErrorMessage = null;

        if (item.Manager is { } mgr)
        {
            if (mgr.HasMetadata)
            {
                await SyncAllFilePrioritiesAsync(item, mgr);
                if (AreAllSelectedFilesComplete(mgr))
                {
                    await HandleSelectedFilesCompletedAsync(item, mgr);
                    return;
                }
            }

            await mgr.UpdateSettingsAsync(BuildTorrentSettings(item.DownloadSpeedLimitKBps, item.UploadSpeedLimitKBps));
            await mgr.StartAsync();

            await RunOnUiAsync(() =>
            {
                item.State = !mgr.HasMetadata
                    ? TorrentDownloadState.ResolvingMetadata
                    : mgr.State == TorrentState.Hashing
                        ? TorrentDownloadState.CheckingFiles
                        : TorrentDownloadState.Downloading;
                StateChanged?.Invoke();
            });

            if (!mgr.HasMetadata && !item.MetadataLoopActive)
                _ = WaitForMetadataThenConfigureAsync(item, mgr);
        }

        PersistStateSnapshot();
    }

    public async Task SetSpeedLimitsAsync(TorrentDownloadItem item, int downloadLimitKBps, int uploadLimitKBps)
    {
        int dl = Math.Clamp(downloadLimitKBps, 0, 2_000_000);
        int ul = Math.Clamp(uploadLimitKBps, 0, 2_000_000);

        await RunOnUiAsync(() =>
        {
            item.DownloadSpeedLimitKBps = dl;
            item.UploadSpeedLimitKBps = ul;
            item.DownloadSpeedCapInput = dl.ToString();
            item.UploadSpeedCapInput = ul.ToString();
        });

        if (item.Manager is { } mgr)
        {
            await mgr.UpdateSettingsAsync(BuildTorrentSettings(dl, ul));
        }

        PersistStateSnapshot();
    }

    public async Task ForceRecheckAsync(TorrentDownloadItem item)
    {
        if (item.Manager is not { HasMetadata: true } mgr) return;

        bool shouldStart = !item.UserPaused && item.State != TorrentDownloadState.Paused;
        await RunOnUiAsync(() =>
        {
            item.State = TorrentDownloadState.CheckingFiles;
            StateChanged?.Invoke();
        });

        await mgr.HashCheckAsync(shouldStart);
        await UpdateManagerMetricsAsync(item, mgr);
        PersistStateSnapshot();
    }

    public async Task StopSeedingAsync(TorrentDownloadItem item)
    {
        if (item.Manager is not { } mgr || item.State != TorrentDownloadState.Seeding) return;

        item.ManualSeeding = false;
        await SaveFastResumeSafeAsync(mgr);
        await mgr.StopAsync(TimeSpan.FromSeconds(2));

        await RunOnUiAsync(() =>
        {
            item.State = TorrentDownloadState.Completed;
            item.DownloadRateBytesPerSec = 0;
            item.UploadRateBytesPerSec = 0;
            item.ConnectedSeeds = 0;
            item.ConnectedLeechs = 0;
            item.ConnectedPeers = 0;
            item.Eta = null;
            item.RefreshDetectedRepackTools();
            StateChanged?.Invoke();
        });

        PersistStateSnapshot();
    }

    public async Task StartSeedingAsync(TorrentDownloadItem item)
    {
        if (item.Manager is not { HasMetadata: true } mgr || item.State != TorrentDownloadState.Completed) return;

        item.UserPaused = false;
        item.ManualSeeding = true;
        await mgr.StartAsync();
        await RunOnUiAsync(() =>
        {
            item.State = TorrentDownloadState.Seeding;
            item.RefreshDetectedRepackTools();
            StateChanged?.Invoke();
        });
        PersistStateSnapshot();
    }

    public async Task ChangeSaveDirectoryAsync(TorrentDownloadItem item, string newDirectory)
    {
        if (string.IsNullOrWhiteSpace(newDirectory)) return;
        string normalized = newDirectory.Trim();
        if (string.Equals(item.SaveDirectory, normalized, StringComparison.OrdinalIgnoreCase)) return;

        Directory.CreateDirectory(normalized);
        if (item.Manager is { HasMetadata: true } mgr && item.DownloadedBytes > 0)
        {
            await mgr.MoveFilesAsync(normalized, overWriteExisting: false);
            for (int i = 0; i < item.Files.Count && i < mgr.Files.Count; i++)
                item.Files[i].FullPath = mgr.Files[i].FullPath;
        }
        else if (item.Manager is { } existingMgr && _engine is not null)
        {
            bool wasPaused = item.UserPaused || item.State == TorrentDownloadState.AwaitingSelection;
            await existingMgr.StopAsync(TimeSpan.FromSeconds(1));
            await _engine.RemoveAsync(existingMgr, RemoveMode.KeepAllData);

            var ts = BuildTorrentSettings(item.DownloadSpeedLimitKBps, item.UploadSpeedLimitKBps);
            TorrentManager replacement = existingMgr.Torrent is not null
                ? await _engine.AddAsync(existingMgr.Torrent, normalized, ts)
                : await _engine.AddAsync(existingMgr.MagnetLink, normalized, ts);

            item.Manager = replacement;
            if (replacement.HasMetadata)
            {
                for (int i = 0; i < item.Files.Count && i < replacement.Files.Count; i++)
                    item.Files[i].FullPath = replacement.Files[i].FullPath;
                await SyncAllFilePrioritiesAsync(item, replacement);
            }

            if (!wasPaused)
                await replacement.StartAsync();
        }

        await RunOnUiAsync(() => item.SaveDirectory = normalized);
        PersistStateSnapshot();
    }

    public async Task RemoveAsync(TorrentDownloadItem item, bool deleteDownloadedFiles = false)
    {
        item.IsRemoved = true;
        string? outputFolderToClean = deleteDownloadedFiles ? item.EffectiveOutputFolder : null;
        bool isSingleFileTorrent = item.Manager?.Torrent?.Files.Count == 1;
        string? singleFileFullPath = isSingleFileTorrent && item.Manager?.Files.Count == 1
            ? item.Manager.Files[0].FullPath
            : null;

        if (item.Manager is { } mgr && _engine is not null)
        {
            try
            {
                await mgr.StopAsync(TimeSpan.FromSeconds(2));
            }
            catch { }

            try
            {
                var mode = deleteDownloadedFiles ? RemoveMode.CacheDataAndDownloadedData : RemoveMode.CacheDataOnly;
                await _engine.RemoveAsync(mgr, mode);
            }
            catch (Exception ex)
            {
                _log?.LogDebug(ex, "RemoveAsync failed for {Title}", item.Title);
            }
        }

        if (deleteDownloadedFiles)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(singleFileFullPath) && File.Exists(singleFileFullPath))
                    File.Delete(singleFileFullPath);
                else if (!string.IsNullOrWhiteSpace(outputFolderToClean)
                    && !string.Equals(outputFolderToClean, item.SaveDirectory, StringComparison.OrdinalIgnoreCase)
                    && Directory.Exists(outputFolderToClean))
                {
                    Directory.Delete(outputFolderToClean, recursive: true);
                }
            }
            catch (Exception ex)
            {
                _log?.LogDebug(ex, "Cleanup of downloaded torrent files failed for {Path}", outputFolderToClean);
            }
        }

        await RemoveItemFromCollectionsAsync(item);

        PersistStateSnapshot();
    }

    public async Task ClearCompletedAsync()
    {
        var done = GetItemsSnapshot()
            .Where(t => t.State is TorrentDownloadState.Completed or TorrentDownloadState.Stopped)
            .ToList();
        foreach (var item in done)
            await RemoveAsync(item, deleteDownloadedFiles: false);
    }

    public TorrentDownloadItem? FindByInfoHash(string infoHashHex)
    {
        lock (_torrentsGate)
        {
            return _items.FirstOrDefault(t => string.Equals(t.InfoHash, infoHashHex, StringComparison.OrdinalIgnoreCase));
        }
    }

    private async Task AddItemToCollectionsAsync(TorrentDownloadItem item, bool insertAtTop)
    {
        lock (_torrentsGate)
        {
            if (insertAtTop) _items.Insert(0, item);
            else _items.Add(item);
        }

        await RunOnUiAsync(() =>
        {
            if (insertAtTop) Torrents.Insert(0, item);
            else Torrents.Add(item);
            StateChanged?.Invoke();
        });
    }

    private async Task RemoveItemFromCollectionsAsync(TorrentDownloadItem item)
    {
        lock (_torrentsGate)
        {
            _items.Remove(item);
        }

        await RunOnUiAsync(() =>
        {
            Torrents.Remove(item);
            StateChanged?.Invoke();
        });
    }

    // ── Internals ────────────────────────────────────────────────────

    private async Task<(TorrentDownloadItem Item, bool AlreadyExisted)> AddLoadedTorrentInternalAsync(
        Torrent torrent,
        string? magnetUri,
        string? torrentFilePath,
        string title,
        string? coverUrl,
        string? pageUrl,
        string sourceName,
        string saveDirectory,
        bool? promptFileSelectionOverride,
        TorrentDownloadState? restoredState,
        TorrentPersistedEntry? restoredEntry,
        HashSet<string>? deselectedPaths,
        int dlCapKBps,
        int ulCapKBps,
        CancellationToken ct)
    {
        string infoHashHex = torrent.InfoHashes.V1OrV2.ToHex();
        var existing = FindByInfoHash(infoHashHex);
        if (existing is not null)
        {
            await RunOnUiAsync(() =>
            {
                if (!string.IsNullOrWhiteSpace(coverUrl) && string.IsNullOrWhiteSpace(existing.CoverUrl))
                    existing.CoverUrl = coverUrl;
                if (existing.IsAwaitingSelection)
                    existing.IsFilesExpanded = true;
            });
            return (existing, true);
        }

        var torrentSettings = BuildTorrentSettings(dlCapKBps, ulCapKBps);
        var manager = await _engine!.AddAsync(torrent, saveDirectory, torrentSettings);

        string fastResumePath = _engine.Settings.GetFastResumePath(torrent.InfoHashes);
        if (File.Exists(fastResumePath) && FastResume.TryLoad(fastResumePath, out var fr))
        {
            try { await manager.LoadFastResumeAsync(fr); }
            catch { }
        }

        var item = new TorrentDownloadItem(
            !string.IsNullOrWhiteSpace(restoredEntry?.Id) ? restoredEntry!.Id : Guid.NewGuid().ToString("N"),
            infoHashHex,
            string.IsNullOrWhiteSpace(title) ? torrent.Name : title.Trim(),
            sourceName,
            saveDirectory,
            magnetUri: magnetUri,
            torrentFilePath: torrentFilePath,
            coverUrl: coverUrl,
            pageUrl: pageUrl)
        {
            Manager = manager,
            DownloadSpeedLimitKBps = dlCapKBps,
            UploadSpeedLimitKBps = ulCapKBps,
            DownloadSpeedCapInput = dlCapKBps.ToString(),
            UploadSpeedCapInput = ulCapKBps.ToString(),
            PieceSizeLabel = ByteFormat.Size(torrent.PieceLength),
        };

        if (restoredEntry is not null)
        {
            item.AddedAtUtc = restoredEntry.AddedAtUtc;
            item.CompletedAtUtc = restoredEntry.CompletedAtUtc;
            item.BaseUploadedBytes = restoredEntry.UploadedBytes;
            item.UploadedBytes = restoredEntry.UploadedBytes;
            item.ManualSeeding = restoredEntry.ManualSeeding;
        }

        PopulateFiles(item, manager, deselectedPaths, applyAutoSkip: deselectedPaths is null && _settings.TorrentAutoSkipOptional);
        await SyncAllFilePrioritiesAsync(item, manager);

        bool isRestoring = restoredState.HasValue;
        bool shouldPrompt = !isRestoring
            && (promptFileSelectionOverride ?? _settings.TorrentPromptFileSelection)
            && item.Files.Count > 1;

        if (isRestoring)
        {
            switch (restoredState!.Value)
            {
                case TorrentDownloadState.Completed:
                    item.State = TorrentDownloadState.Completed;
                    item.ProgressPercent = 100;
                    item.DownloadedBytes = item.SelectedBytes;
                    item.RefreshDetectedRepackTools();
                    break;
                case TorrentDownloadState.Seeding:
                    item.State = TorrentDownloadState.Seeding;
                    item.ProgressPercent = 100;
                    item.DownloadedBytes = item.SelectedBytes;
                    item.RefreshDetectedRepackTools();
                    await manager.StartAsync();
                    break;
                case TorrentDownloadState.AwaitingSelection:
                    item.State = TorrentDownloadState.AwaitingSelection;
                    item.IsFilesExpanded = true;
                    break;
                case TorrentDownloadState.Paused:
                case TorrentDownloadState.Stopped:
                    item.UserPaused = true;
                    item.State = restoredState.Value;
                    break;
                default:
                    if (item.SelectedFilesCount <= 0)
                    {
                        item.UserPaused = true;
                        item.State = TorrentDownloadState.Paused;
                    }
                    else
                    {
                        item.State = TorrentDownloadState.Downloading;
                        await manager.StartAsync();
                    }
                    break;
            }
        }
        else if (shouldPrompt)
        {
            item.State = TorrentDownloadState.AwaitingSelection;
            item.IsFilesExpanded = true;
        }
        else
        {
            item.State = TorrentDownloadState.Downloading;
            await manager.StartAsync();
        }

        await UpdateManagerMetricsAsync(item, manager);

        await AddItemToCollectionsAsync(item, insertAtTop: !isRestoring);
        if (!isRestoring)
            PersistStateSnapshot();

        return (item, false);
    }

    private async Task WaitForMetadataThenConfigureAsync(TorrentDownloadItem item, TorrentManager manager)
    {
        if (item.MetadataLoopActive || item.IsRemoved) return;
        item.MetadataLoopActive = true;
        try
        {
            await manager.StartAsync();
            await manager.WaitForMetadataAsync(_shutdown.Token);

            if (_shutdown.IsCancellationRequested || item.IsRemoved) return;

            bool shouldPrompt = item.PromptSelectionOnMetadata && manager.Files.Count > 1 && !item.UserPaused;
            if (shouldPrompt)
            {
                try { await manager.PauseAsync(); } catch { }
            }

            string? newName = manager.Torrent?.Name;
            int? pieceLength = manager.Torrent?.PieceLength;
            await RunOnUiAsync(() =>
            {
                if (item.IsRemoved) return;
                if (!string.IsNullOrWhiteSpace(newName) &&
                    item.Title.StartsWith("Magnet ", StringComparison.Ordinal))
                {
                    item.Title = newName;
                }
                if (pieceLength is > 0)
                    item.PieceSizeLabel = ByteFormat.Size(pieceLength.Value);

                PopulateFiles(
                    item,
                    manager,
                    item.PendingDeselectedFiles.Count > 0 ? item.PendingDeselectedFiles : null,
                    applyAutoSkip: item.PendingDeselectedFiles.Count == 0 && _settings.TorrentAutoSkipOptional);
            });

            if (item.IsRemoved) return;
            await SyncAllFilePrioritiesAsync(item, manager);

            await RunOnUiAsync(() =>
            {
                if (item.IsRemoved) return;
                if (item.UserPaused)
                {
                    item.State = TorrentDownloadState.Paused;
                }
                else if (shouldPrompt)
                {
                    item.State = TorrentDownloadState.AwaitingSelection;
                    item.IsFilesExpanded = true;
                }
                else
                {
                    item.State = manager.State == TorrentState.Hashing
                        ? TorrentDownloadState.CheckingFiles
                        : TorrentDownloadState.Downloading;
                }
                StateChanged?.Invoke();
            });

            if (!item.IsRemoved)
                PersistStateSnapshot();
        }
        catch (OperationCanceledException)
        {
            // App shutting down or torrent removed.
        }
        catch (Exception ex)
        {
            if (item.IsRemoved) return;
            _log?.LogDebug(ex, "WaitForMetadata failed for {Title}", item.Title);
            await RunOnUiAsync(() =>
            {
                item.ErrorMessage = ex.Message;
                item.State = TorrentDownloadState.Error;
                StateChanged?.Invoke();
            });
            PersistStateSnapshot();
        }
        finally
        {
            item.MetadataLoopActive = false;
        }
    }

    private void PopulateFiles(
        TorrentDownloadItem item,
        TorrentManager manager,
        HashSet<string>? deselectedPaths,
        bool applyAutoSkip)
    {
        var built = new List<TorrentFileItem>(manager.Files.Count);
        for (int i = 0; i < manager.Files.Count; i++)
        {
            var f = manager.Files[i];
            string rel = f.Path.Replace('\\', '/');
            var category = FitGirlTorrentFileClassifier.Classify(rel);

            bool selected = deselectedPaths is not null
                ? !deselectedPaths.Contains(rel)
                : !applyAutoSkip || FitGirlTorrentFileClassifier.ShouldSelectForPreset(
                    rel, category, TorrentFileSelectionPreset.CoreAndEnglish);

            var fileItem = new TorrentFileItem(
                i,
                rel,
                f.Length,
                f.FullPath,
                selected,
                onSelectionChanged: (fi, isSel) => _ = SetFileSelectedAsync(item, fi, isSel));

            fileItem.UpdateProgress(f.BitField.PercentComplete);
            built.Add(fileItem);
        }

        void Assign()
        {
            item.Files.Clear();
            foreach (var fi in built) item.Files.Add(fi);
            item.RefreshFileCounts();
        }

        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
            d.Invoke(Assign);
        else
            Assign();
    }

    private static async Task SyncAllFilePrioritiesAsync(TorrentDownloadItem item, TorrentManager manager)
    {
        if (!manager.HasMetadata) return;
        for (int i = 0; i < item.Files.Count && i < manager.Files.Count; i++)
        {
            var fi = item.Files[i];
            var mtFile = manager.Files[i];
            var target = fi.IsSelected ? Priority.Normal : Priority.DoNotDownload;
            if (mtFile.Priority != target)
                await manager.SetFilePriorityAsync(mtFile, target);
        }
    }

    private async Task RefreshLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_options.RefreshInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                var snapshot = GetItemsSnapshot();
                foreach (var item in snapshot)
                {
                    if (item.Manager is not { } mgr) continue;
                    if (item.State is TorrentDownloadState.Completed or TorrentDownloadState.AwaitingSelection)
                        continue;
                    if (item.State is TorrentDownloadState.Paused or TorrentDownloadState.Stopped && item.UserPaused)
                        continue;

                    try
                    {
                        await UpdateManagerMetricsAsync(item, mgr);
                    }
                    catch (Exception ex)
                    {
                        _log?.LogDebug(ex, "Metrics refresh failed for {Title}", item.Title);
                    }
                }

                await RunOnUiAsync(() => StatsUpdated?.Invoke());
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task UpdateManagerMetricsAsync(TorrentDownloadItem item, TorrentManager mgr)
    {
        if (mgr.Error is { } err)
        {
            string msg = err.Exception?.Message ?? err.Reason.ToString();
            await RunOnUiAsync(() =>
            {
                item.ErrorMessage = msg;
                item.State = TorrentDownloadState.Error;
                item.DownloadRateBytesPerSec = 0;
                item.UploadRateBytesPerSec = 0;
                StateChanged?.Invoke();
            });
            return;
        }

        int seeds = mgr.Peers.Seeds;
        int leechs = mgr.Peers.Leechs;
        int openConn = mgr.OpenConnections;
        int avail = mgr.Peers.Available;

        if (mgr.State is TorrentState.Downloading or TorrentState.Seeding or TorrentState.Metadata or TorrentState.Starting)
        {
            try
            {
                var connected = await mgr.GetPeersAsync();
                seeds = Math.Max(seeds, connected.Count(p => p.IsSeeder));
                leechs = Math.Max(leechs, connected.Count(p => !p.IsSeeder));
                openConn = Math.Max(openConn, connected.Count);
            }
            catch { }
        }

        var (totalTrackers, workingTrackers, trackerSummary) = ReadTrackerSummary(mgr);

        long dlRate = mgr.Monitor.DownloadRate;
        long ulRate = mgr.Monitor.UploadRate;
        long uploaded = item.BaseUploadedBytes + mgr.Monitor.DataBytesSent;

        if (!mgr.HasMetadata)
        {
            await RunOnUiAsync(() =>
            {
                item.ConnectedSeeds = seeds;
                item.ConnectedLeechs = leechs;
                item.ConnectedPeers = openConn;
                item.AvailablePeers = avail;
                item.ActiveTrackersCount = totalTrackers;
                item.WorkingTrackersCount = workingTrackers;
                item.TrackerStatusSummary = trackerSummary;
                item.DownloadRateBytesPerSec = dlRate;
                item.UploadRateBytesPerSec = ulRate;
                if (!item.UserPaused && mgr.State == TorrentState.Metadata)
                    item.State = TorrentDownloadState.ResolvingMetadata;
            });
            return;
        }

        bool allSelected = item.Files.All(f => f.IsSelected);
        bool anySelected = item.Files.Any(f => f.IsSelected);
        bool allSelectedComplete = AreAllSelectedFilesComplete(mgr);

        double progress = allSelected ? mgr.Progress : mgr.PartialProgress;
        if (allSelectedComplete) progress = 100.0;

        long selectedBytes = item.Files.Where(f => f.IsSelected).Sum(f => f.SizeBytes);
        long downloadedBytes = 0;

        await RunOnUiAsync(() =>
        {
            for (int i = 0; i < item.Files.Count && i < mgr.Files.Count; i++)
                item.Files[i].UpdateProgress(mgr.Files[i].BitField.PercentComplete);

            if (allSelectedComplete)
            {
                downloadedBytes = selectedBytes;
            }
            else if (allSelected)
            {
                downloadedBytes = selectedBytes > 0
                    ? Math.Clamp((long)Math.Round(selectedBytes * (progress / 100.0)), 0, selectedBytes)
                    : 0;
            }
            else
            {
                downloadedBytes = item.Files.Where(f => f.IsSelected).Sum(f => f.DownloadedBytes);
            }

            item.SelectedBytes = selectedBytes;
            item.DownloadedBytes = downloadedBytes;
            item.UploadedBytes = uploaded;
            item.ProgressPercent = Math.Clamp(progress, 0, 100);
            item.DownloadRateBytesPerSec = dlRate;
            item.UploadRateBytesPerSec = ulRate;
            item.ConnectedSeeds = seeds;
            item.ConnectedLeechs = leechs;
            item.ConnectedPeers = openConn;
            item.AvailablePeers = avail;
            item.ActiveTrackersCount = totalTrackers;
            item.WorkingTrackersCount = workingTrackers;
            item.TrackerStatusSummary = trackerSummary;
            item.Eta = dlRate > 0 && selectedBytes > downloadedBytes
                ? TimeSpan.FromSeconds((selectedBytes - downloadedBytes) / (double)dlRate)
                : null;
        });

        bool shouldKeepSeeding = _settings.TorrentSeedOnComplete || item.ManualSeeding;

        if (anySelected && allSelectedComplete && !item.UserPaused &&
            item.State is not TorrentDownloadState.AwaitingSelection)
        {
            if (item.State == TorrentDownloadState.Seeding && shouldKeepSeeding)
                return;

            await HandleSelectedFilesCompletedAsync(item, mgr);
        }
        else if (!item.UserPaused && item.State is not TorrentDownloadState.AwaitingSelection)
        {
            if (mgr.State == TorrentState.Seeding && !shouldKeepSeeding)
            {
                await HandleSelectedFilesCompletedAsync(item, mgr);
                return;
            }

            var mapped = mgr.State switch
            {
                TorrentState.Hashing => TorrentDownloadState.CheckingFiles,
                TorrentState.Paused or TorrentState.HashingPaused => TorrentDownloadState.Paused,
                TorrentState.Stopped when item.State is TorrentDownloadState.Stopped or TorrentDownloadState.Error => TorrentDownloadState.Stopped,
                TorrentState.Seeding => TorrentDownloadState.Seeding,
                _ => TorrentDownloadState.Downloading,
            };

            if (item.State != mapped)
            {
                await RunOnUiAsync(() =>
                {
                    item.State = mapped;
                    StateChanged?.Invoke();
                });
            }
        }
    }

    private static (int Total, int Working, string Summary) ReadTrackerSummary(TorrentManager mgr)
    {
        try
        {
            var tiers = mgr.TrackerManager.Tiers;
            if (tiers is null || tiers.Count == 0)
                return (0, 0, "DHT / PEX only");

            int total = 0;
            int working = 0;
            foreach (var tier in tiers)
            {
                foreach (var tracker in tier.Trackers)
                {
                    total++;
                    if (string.Equals(tracker.Status.ToString(), "Ok", StringComparison.OrdinalIgnoreCase))
                        working++;
                }
            }

            if (total == 0) return (0, 0, "DHT / PEX only");
            return (total, working, $"{working}/{total} working · DHT/PEX");
        }
        catch
        {
            return (0, 0, "DHT / PEX");
        }
    }

    private async Task ReevaluateCompletionAfterFileChangeAsync(TorrentDownloadItem item, TorrentManager mgr)
    {
        if (!mgr.HasMetadata) return;

        bool anySelected = item.Files.Any(f => f.IsSelected);
        bool allSelectedComplete = AreAllSelectedFilesComplete(mgr);

        if (!anySelected && item.State is TorrentDownloadState.Downloading or TorrentDownloadState.CheckingFiles or TorrentDownloadState.Seeding)
        {
            item.UserPaused = true;
            item.ManualSeeding = false;
            try { await mgr.PauseAsync(); } catch { }
            await RunOnUiAsync(() =>
            {
                item.State = TorrentDownloadState.Paused;
                item.DownloadRateBytesPerSec = 0;
                item.UploadRateBytesPerSec = 0;
                item.ConnectedSeeds = 0;
                item.ConnectedLeechs = 0;
                item.ConnectedPeers = 0;
                item.Eta = null;
                StateChanged?.Invoke();
            });
            return;
        }

        if (item.State is TorrentDownloadState.Completed or TorrentDownloadState.Seeding && anySelected && !allSelectedComplete)
        {
            // User re-enabled a previously skipped optional file on a completed/seeding torrent!
            item.UserPaused = false;
            item.ManualSeeding = false;
            item.CompletedAtUtc = null;
            await mgr.StartAsync();
            await RunOnUiAsync(() =>
            {
                item.State = TorrentDownloadState.Downloading;
                StateChanged?.Invoke();
            });
        }
        else if (item.State == TorrentDownloadState.Downloading && anySelected && allSelectedComplete)
        {
            await HandleSelectedFilesCompletedAsync(item, mgr);
        }
        else
        {
            await UpdateManagerMetricsAsync(item, mgr);
        }
    }

    private async Task HandleSelectedFilesCompletedAsync(TorrentDownloadItem item, TorrentManager mgr)
    {
        bool wasAlreadyDone = item.State is TorrentDownloadState.Completed or TorrentDownloadState.Seeding;
        bool shouldSeed = _settings.TorrentSeedOnComplete || item.ManualSeeding;

        if (!shouldSeed)
        {
            await SaveFastResumeSafeAsync(mgr);
            try { await mgr.StopAsync(TimeSpan.FromSeconds(2)); } catch { }
        }

        await RunOnUiAsync(() =>
        {
            item.ProgressPercent = 100.0;
            item.DownloadedBytes = item.SelectedBytes;
            item.Eta = null;
            item.CompletedAtUtc ??= DateTime.UtcNow;

            if (shouldSeed)
            {
                item.State = TorrentDownloadState.Seeding;
            }
            else
            {
                item.State = TorrentDownloadState.Completed;
                item.DownloadRateBytesPerSec = 0;
                item.UploadRateBytesPerSec = 0;
                item.ConnectedSeeds = 0;
                item.ConnectedLeechs = 0;
                item.ConnectedPeers = 0;
            }

            item.RefreshDiskSpace();
            item.RefreshDetectedRepackTools();
            StateChanged?.Invoke();
        });

        PersistStateSnapshot();

        if (!wasAlreadyDone && _settings.NotifyDownloadComplete)
        {
            _toast?.Show("Download Complete", $"{item.Title} finished downloading.");
        }
    }

    private static bool AreAllSelectedFilesComplete(TorrentManager mgr)
    {
        if (!mgr.HasMetadata || mgr.Files.Count == 0) return false;
        bool anyWanted = false;
        foreach (var file in mgr.Files)
        {
            if (file.Priority == Priority.DoNotDownload) continue;
            anyWanted = true;
            if (!file.BitField.AllTrue) return false;
        }
        return anyWanted;
    }

    private async Task RestorePersistedTorrentsAsync(CancellationToken ct)
    {
        List<TorrentPersistedEntry> entries;
        try
        {
            if (!File.Exists(_options.StateFilePath)) return;
            entries = JsonSerializer.Deserialize<List<TorrentPersistedEntry>>(
                await File.ReadAllTextAsync(_options.StateFilePath, ct), JsonOpts) ?? [];
        }
        catch (Exception ex)
        {
            _log?.LogDebug(ex, "Could not read persisted torrents.json");
            return;
        }

        foreach (var entry in entries)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                var parsedState = Enum.TryParse<TorrentDownloadState>(entry.State, out var st)
                    ? st
                    : TorrentDownloadState.Paused;

                string cachedMetaPath = Path.Combine(_options.CacheDirectory, "metadata", $"{entry.InfoHash}.torrent");
                string? metaFile = File.Exists(entry.TorrentFilePath) ? entry.TorrentFilePath
                    : (File.Exists(cachedMetaPath) ? cachedMetaPath : null);

                string destDir = string.IsNullOrWhiteSpace(entry.SaveDirectory) ? _settings.DownloadsDirectory : entry.SaveDirectory;
                Directory.CreateDirectory(destDir);

                if (metaFile is not null && Torrent.TryLoad(metaFile, out var torrent))
                {
                    await AddLoadedTorrentInternalAsync(
                        torrent,
                        entry.MagnetUri,
                        metaFile,
                        entry.Title,
                        entry.CoverUrl,
                        entry.PageUrl,
                        entry.SourceName,
                        destDir,
                        promptFileSelectionOverride: false,
                        restoredState: parsedState,
                        restoredEntry: entry,
                        deselectedPaths: entry.DeselectedFiles.ToHashSet(StringComparer.OrdinalIgnoreCase),
                        dlCapKBps: entry.DownloadSpeedLimitKBps,
                        ulCapKBps: entry.UploadSpeedLimitKBps,
                        ct);
                }
                else if (!string.IsNullOrWhiteSpace(entry.MagnetUri) && MagnetLink.TryParse(entry.MagnetUri, out var magnet))
                {
                    var ts = BuildTorrentSettings(entry.DownloadSpeedLimitKBps, entry.UploadSpeedLimitKBps);
                    var mgr = await _engine!.AddAsync(magnet, destDir, ts);
                    var item = new TorrentDownloadItem(
                        entry.Id,
                        entry.InfoHash,
                        entry.Title,
                        entry.SourceName,
                        destDir,
                        magnetUri: entry.MagnetUri,
                        coverUrl: entry.CoverUrl,
                        pageUrl: entry.PageUrl)
                    {
                        Manager = mgr,
                        DownloadSpeedLimitKBps = entry.DownloadSpeedLimitKBps,
                        UploadSpeedLimitKBps = entry.UploadSpeedLimitKBps,
                        DownloadSpeedCapInput = entry.DownloadSpeedLimitKBps.ToString(),
                        UploadSpeedCapInput = entry.UploadSpeedLimitKBps.ToString(),
                        TotalBytes = entry.TotalBytes,
                        SelectedBytes = entry.SelectedBytes,
                        BaseUploadedBytes = entry.UploadedBytes,
                        UploadedBytes = entry.UploadedBytes,
                        ManualSeeding = entry.ManualSeeding,
                        AddedAtUtc = entry.AddedAtUtc,
                        CompletedAtUtc = entry.CompletedAtUtc,
                    };
                    foreach (string df in entry.DeselectedFiles)
                        item.PendingDeselectedFiles.Add(df);

                    if (parsedState == TorrentDownloadState.Paused)
                    {
                        item.UserPaused = true;
                        item.State = TorrentDownloadState.Paused;
                    }
                    else
                    {
                        item.State = TorrentDownloadState.ResolvingMetadata;
                        _ = WaitForMetadataThenConfigureAsync(item, mgr);
                    }

                    await AddItemToCollectionsAsync(item, insertAtTop: false);
                }
            }
            catch (Exception ex)
            {
                _log?.LogDebug(ex, "Skipping corrupt persisted torrent entry {Title}", entry.Title);
            }
        }

        await RunOnUiAsync(() => StateChanged?.Invoke());
    }

    internal void PersistStateSnapshot()
    {
        lock (_persistGate)
        {
            try
            {
                var items = GetItemsSnapshot();
                var snapshot = items.Select(t => new TorrentPersistedEntry
                {
                    Id = t.Id,
                    InfoHash = t.InfoHash,
                    Title = t.Title,
                    SourceName = t.SourceName,
                    CoverUrl = t.CoverUrl,
                    PageUrl = t.PageUrl,
                    MagnetUri = t.MagnetUri,
                    TorrentFilePath = t.TorrentFilePath,
                    SaveDirectory = t.SaveDirectory,
                    DownloadSpeedLimitKBps = t.DownloadSpeedLimitKBps,
                    UploadSpeedLimitKBps = t.UploadSpeedLimitKBps,
                    DeselectedFiles = t.HasFiles
                        ? t.Files.Where(f => !f.IsSelected).Select(f => f.RelativePath).ToList()
                        : t.PendingDeselectedFiles.ToList(),
                    State = t.State.ToString(),
                    TotalBytes = t.TotalBytes,
                    SelectedBytes = t.SelectedBytes,
                    DownloadedBytes = t.DownloadedBytes,
                    UploadedBytes = t.UploadedBytes,
                    ManualSeeding = t.ManualSeeding,
                    AddedAtUtc = t.AddedAtUtc,
                    CompletedAtUtc = t.CompletedAtUtc,
                }).ToList();

                string? dir = Path.GetDirectoryName(_options.StateFilePath);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);

                if (snapshot.Count == 0)
                {
                    if (File.Exists(_options.StateFilePath)) File.Delete(_options.StateFilePath);
                    return;
                }

                string tmp = _options.StateFilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(snapshot, JsonOpts));
                File.Move(tmp, _options.StateFilePath, overwrite: true);
            }
            catch (Exception ex)
            {
                _log?.LogDebug(ex, "Failed persisting torrents.json");
            }
        }
    }

    private EngineSettings BuildEngineSettings()
    {
        var b = new EngineSettingsBuilder
        {
            CacheDirectory = _options.CacheDirectory,
            AutoSaveLoadDhtCache = _options.EnableDht,
            AutoSaveLoadFastResume = true,
            AutoSaveLoadMagnetLinkMetadata = true,
            FastResumeMode = FastResumeMode.BestEffort,
            AllowLocalPeerDiscovery = _options.EnableLocalPeerDiscovery,
            AllowPortForwarding = _options.EnablePortForwarding,
            DhtEndPoint = _options.EnableDht ? new IPEndPoint(IPAddress.Any, _options.ListenPort) : null,
            DiskCacheBytes = 16 * 1024 * 1024,
            MaximumConnections = 150,
            MaximumDownloadRate = ToBytesPerSecond(_settings.SpeedLimitKBps),
            MaximumUploadRate = ToBytesPerSecond(_settings.TorrentDefaultUploadLimitKBps),
        };

        b.ListenEndPoints.Clear();
        if (_options.ListenEndPointOverride is { } ep)
        {
            b.ListenEndPoints.Add("ipv4", ep);
        }
        else
        {
            b.ListenEndPoints.Add("ipv4", new IPEndPoint(IPAddress.Any, _options.ListenPort));
            b.ListenEndPoints.Add("ipv6", new IPEndPoint(IPAddress.IPv6Any, _options.ListenPort));
        }

        return b.ToSettings();
    }

    private TorrentSettings BuildTorrentSettings(int downloadLimitKBps, int uploadLimitKBps)
    {
        return new TorrentSettingsBuilder
        {
            AllowDht = _options.EnableDht,
            AllowPeerExchange = true,
            CreateContainingDirectory = true,
            MaximumConnections = _settings.TorrentMaxConnectionsPerTorrent,
            MaximumDownloadRate = ToBytesPerSecond(downloadLimitKBps),
            MaximumUploadRate = ToBytesPerSecond(uploadLimitKBps),
        }.ToSettings();
    }

    private static int ToBytesPerSecond(int kbps) =>
        kbps <= 0 ? 0 : Math.Clamp(kbps, 1, 2_000_000) * 1024;

    private async Task SaveFastResumeSafeAsync(TorrentManager manager)
    {
        try
        {
            if (!manager.HasMetadata) return;
            var fr = await manager.SaveFastResumeAsync();
            string path = _engine!.Settings.GetFastResumePath(manager.InfoHashes);
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            await using var fs = File.Create(path);
            fr.Encode(fs);
        }
        catch { }
    }

    private void OnSettingChanged(string prop)
    {
        if (_engine is null) return;
        if (prop is nameof(SettingsService.SpeedLimitKBps)
            or nameof(SettingsService.TorrentDefaultUploadLimitKBps)
            or nameof(SettingsService.TorrentEnableLpd)
            or nameof(SettingsService.TorrentEnablePortForwarding)
            or "*")
        {
            var updated = new EngineSettingsBuilder(_engine.Settings)
            {
                MaximumDownloadRate = ToBytesPerSecond(_settings.SpeedLimitKBps),
                MaximumUploadRate = ToBytesPerSecond(_settings.TorrentDefaultUploadLimitKBps),
                AllowLocalPeerDiscovery = _settings.TorrentEnableLpd,
                AllowPortForwarding = _settings.TorrentEnablePortForwarding,
            }.ToSettings();
            _ = _engine.UpdateSettingsAsync(updated);
        }

        if (prop is nameof(SettingsService.TorrentMaxConnectionsPerTorrent) or "*")
        {
            foreach (var item in GetItemsSnapshot())
            {
                if (item.Manager is { } mgr)
                {
                    var ts = BuildTorrentSettings(item.DownloadSpeedLimitKBps, item.UploadSpeedLimitKBps);
                    _ = mgr.UpdateSettingsAsync(ts);
                }
            }
        }
    }

    private static string? BuildMagnetUriFromTorrent(Torrent torrent)
    {
        try
        {
            var trackers = torrent.AnnounceUrls.SelectMany(t => t).Where(u => !string.IsNullOrWhiteSpace(u)).ToList();
            var webSeeds = torrent.HttpSeeds.Select(u => u.ToString()).ToList();
            var magnet = new MagnetLink(torrent.InfoHashes, torrent.Name, trackers, webSeeds, torrent.Size);
            return magnet.ToV1String();
        }
        catch
        {
            return null;
        }
    }

    private static Task RunOnUiAsync(Action action)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }
        return d.InvokeAsync(action).Task;
    }
}
