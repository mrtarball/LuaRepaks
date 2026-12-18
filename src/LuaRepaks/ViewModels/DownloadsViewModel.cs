using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using LuaToolsGui.Services.Downloads;
using LuaToolsGui.Services.Torrents;
using Microsoft.Win32;

namespace LuaToolsGui.ViewModels;

/// <summary>
/// The Downloads page: hosts both the built-in MonoTorrent BitTorrent client (FitGirl magnets/.torrents
/// with live peers/seeders, pause/resume, per-torrent speed caps, and selective file downloading) and
/// the unified <see cref="DownloadQueue"/> (manifests, DLC, Denuvo fixes, depots, tools).
/// </summary>
public partial class DownloadsViewModel : ObservableObject
{
    private readonly DownloadQueue _queue;
    private readonly TorrentClientService _torrents;
    private readonly FitGirlService _fitgirl;
    private readonly SettingsService _settings;
    private readonly ManifestJobFactory _jobs;
    private readonly SteamAutoCrackService _sac;
    private readonly ToastService _toast;

    public DownloadsViewModel(
        DownloadQueue queue,
        TorrentClientService torrents,
        FitGirlService fitgirl,
        SettingsService settings,
        ManifestJobFactory jobs,
        SteamAutoCrackService sac,
        ToastService toast)
    {
        _queue = queue;
        _torrents = torrents;
        _fitgirl = fitgirl;
        _settings = settings;
        _jobs = jobs;
        _sac = sac;
        _toast = toast;

        _torrentSaveFolderInput = settings.DownloadsDirectory;
        _promptFileSelectionBeforeStart = settings.TorrentPromptFileSelection;

        _queue.Items.CollectionChanged += (_, _) => RaiseCounts();
        _queue.History.CollectionChanged += (_, _) => RaiseCounts();
        _queue.StateChanged += RaiseCounts;

        _torrents.Torrents.CollectionChanged += (_, _) => RaiseTorrentCounts();
        _torrents.StateChanged += RaiseTorrentCounts;
        _torrents.StatsUpdated += RaiseAggregateStats;

        _settings.SettingChanged += prop =>
        {
            if (prop is nameof(SettingsService.DownloadsDirectory) or "*")
                TorrentSaveFolderInput = _settings.DownloadsDirectory;
            if (prop is nameof(SettingsService.TorrentPromptFileSelection) or "*")
                PromptFileSelectionBeforeStart = _settings.TorrentPromptFileSelection;
            if (prop is nameof(SettingsService.SpeedLimitKBps) or "*")
            {
                OnPropertyChanged(nameof(HasGlobalSpeedLimit));
                OnPropertyChanged(nameof(GlobalSpeedLimitLabel));
            }
        };
    }

    public DownloadQueue Queue => _queue;
    public ObservableCollection<TorrentDownloadItem> Torrents => _torrents.Torrents;

    public Action<DownloadItem>? RevealItem { get; set; }

    public bool HasItems => _queue.Items.Count > 0;
    public bool HasHistory => _queue.History.Count > 0;
    public bool HasTorrents => _torrents.Torrents.Count > 0;
    public bool HasPausableTorrents => _torrents.HasPausableTorrents;
    public bool HasResumableTorrents => _torrents.HasResumableTorrents;
    public bool HasCompletedTorrents => _torrents.Torrents.Any(t => t.State is TorrentDownloadState.Completed or TorrentDownloadState.Stopped);
    public bool HasGlobalSpeedLimit => _settings.SpeedLimitKBps > 0;
    public string GlobalSpeedLimitLabel => _settings.SpeedLimitKBps <= 0
        ? ""
        : _settings.SpeedLimitKBps >= 1024
            ? $"Global Cap: {_settings.SpeedLimitKBps / 1024.0:0.#} MB/s"
            : $"Global Cap: {_settings.SpeedLimitKBps} KB/s";
    public bool IsEmpty => !HasItems && !HasTorrents;

    [ObservableProperty] private bool _isAddTorrentOpen;
    [ObservableProperty] private string _torrentUriOrPathInput = "";
    [ObservableProperty] private string _torrentSaveFolderInput;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSubmitAddTorrent))]
    private bool _isAddingTorrent;
    public bool CanSubmitAddTorrent => !IsAddingTorrent;
    [ObservableProperty] private bool _promptFileSelectionBeforeStart;

    partial void OnPromptFileSelectionBeforeStartChanged(bool value)
    {
        if (_settings.TorrentPromptFileSelection != value)
            _settings.TorrentPromptFileSelection = value;
    }

    public string AggregateStatsLabel
    {
        get
        {
            int active = _torrents.ActiveCount;
            if (active == 0 && _torrents.Torrents.Count == 0) return "";
            long dl = _torrents.TotalDownloadRateBytesPerSec;
            long ul = _torrents.TotalUploadRateBytesPerSec;
            string dlText = dl > 0 ? ByteFormat.Rate(dl) : "0 B/s";
            string ulText = ul > 0 ? ByteFormat.Rate(ul) : "0 B/s";
            return $"{active} active · ↓ {dlText} · ↑ {ulText}";
        }
    }

    private void RaiseCounts()
    {
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void RaiseTorrentCounts()
    {
        OnPropertyChanged(nameof(HasTorrents));
        OnPropertyChanged(nameof(HasPausableTorrents));
        OnPropertyChanged(nameof(HasResumableTorrents));
        OnPropertyChanged(nameof(HasCompletedTorrents));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(AggregateStatsLabel));
    }

    private void RaiseAggregateStats() =>
        OnPropertyChanged(nameof(AggregateStatsLabel));

    // ── Built-in BitTorrent Commands ─────────────────────────────────

    [RelayCommand]
    private void ToggleAddTorrentPanel()
    {
        IsAddTorrentOpen = !IsAddTorrentOpen;
        if (IsAddTorrentOpen && string.IsNullOrWhiteSpace(TorrentSaveFolderInput))
            TorrentSaveFolderInput = _settings.DownloadsDirectory;
    }

    [RelayCommand]
    private void BrowseTorrentSaveFolder()
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Select Torrent Download Folder",
            InitialDirectory = Directory.Exists(TorrentSaveFolderInput) ? TorrentSaveFolderInput : _settings.DownloadsDirectory,
        };
        if (dlg.ShowDialog() == true)
            TorrentSaveFolderInput = dlg.FolderName;
    }

    [RelayCommand]
    private async Task BrowseTorrentFileAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open .torrent File",
            Filter = "Torrent files (*.torrent)|*.torrent|All files (*.*)|*.*",
        };
        if (dlg.ShowDialog() != true) return;

        if (await AddTorrentSourceAsync(dlg.FileName))
            IsAddTorrentOpen = false;
    }

    [RelayCommand]
    private async Task AddTorrentAsync()
    {
        string raw = TorrentUriOrPathInput.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;
        if (await AddTorrentSourceAsync(raw))
        {
            TorrentUriOrPathInput = "";
            IsAddTorrentOpen = false;
        }
    }

    public async Task HandleDroppedFilesAsync(string[] paths)
    {
        foreach (string p in paths)
        {
            if (p.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(p))
                await AddTorrentSourceAsync(p);
        }
    }

    public async Task HandleDroppedTextAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (string line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase) ||
                ((trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                  trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) &&
                 trimmed.Contains(".torrent", StringComparison.OrdinalIgnoreCase)))
            {
                await AddTorrentSourceAsync(trimmed);
            }
        }
    }

    private async Task<bool> AddTorrentSourceAsync(string source)
    {
        IsAddingTorrent = true;
        try
        {
            string saveDir = string.IsNullOrWhiteSpace(TorrentSaveFolderInput)
                ? _settings.DownloadsDirectory
                : TorrentSaveFolderInput.Trim();

            if (source.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase))
            {
                var (item, alreadyExisted) = await _torrents.AddMagnetWithStatusAsync(source, saveDirectory: saveDir);
                _toast.Show(alreadyExisted ? "Already in Downloads" : "Magnet Added", item.Title);
                return true;
            }

            if (File.Exists(source))
            {
                var (item, alreadyExisted) = await _torrents.AddTorrentFileWithStatusAsync(source, saveDirectory: saveDir);
                _toast.Show(alreadyExisted ? "Already in Downloads" : "Torrent Added", item.Title);
                return true;
            }

            if (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var (bytes, _, isHtml, err) = await _fitgirl.DownloadTorrentBytesAsync(source);
                if (bytes is not null)
                {
                    var (item, alreadyExisted) = await _torrents.AddTorrentBytesWithStatusAsync(bytes, saveDirectory: saveDir);
                    _toast.Show(alreadyExisted ? "Already in Downloads" : "Torrent Added", item.Title);
                    return true;
                }
                _toast.Show("Invalid Torrent URL", isHtml
                    ? "That URL points to a web page rather than a .torrent file."
                    : (err ?? "Could not fetch .torrent file."), error: true);
                return false;
            }

            _toast.Show("Invalid Input", "Paste a magnet:? link, HTTP .torrent URL, or local .torrent file path.", error: true);
            return false;
        }
        catch (Exception ex)
        {
            _toast.Show("Torrent Error", ex.Message, error: true);
            return false;
        }
        finally
        {
            IsAddingTorrent = false;
        }
    }

    [RelayCommand]
    private async Task StartSelectedTorrentAsync(TorrentDownloadItem item)
    {
        if (item is null) return;
        await _torrents.ApplyFileSelectionAndStartAsync(item);
    }

    [RelayCommand]
    private async Task PauseTorrentAsync(TorrentDownloadItem item)
    {
        if (item is null) return;
        await _torrents.PauseAsync(item);
    }

    [RelayCommand]
    private async Task ResumeTorrentAsync(TorrentDownloadItem item)
    {
        if (item is null) return;
        await _torrents.ResumeAsync(item);
    }

    [RelayCommand]
    private void ToggleTorrentFiles(TorrentDownloadItem item)
    {
        if (item is null) return;
        item.IsFilesExpanded = !item.IsFilesExpanded;
        if (item.IsFilesExpanded)
            item.RefreshDiskSpace();
    }

    [RelayCommand]
    private void ToggleTorrentDetails(TorrentDownloadItem item)
    {
        if (item is null) return;
        item.IsDetailsExpanded = !item.IsDetailsExpanded;
        if (item.IsDetailsExpanded)
            item.RefreshDiskSpace();
    }

    [RelayCommand]
    private void ClearFileSearchFilter(TorrentDownloadItem item)
    {
        if (item is null) return;
        item.FileSearchFilter = "";
    }

    [RelayCommand]
    private async Task PauseAllTorrentsAsync() => await _torrents.PauseAllAsync();

    [RelayCommand]
    private async Task ResumeAllTorrentsAsync() => await _torrents.ResumeAllAsync();

    [RelayCommand]
    private async Task ChangeTorrentSaveFolderAsync(TorrentDownloadItem item)
    {
        if (item is null || !item.CanChangeFolder) return;
        var dlg = new OpenFolderDialog
        {
            Title = $"Select Download Folder for {item.Title}",
            InitialDirectory = Directory.Exists(item.SaveDirectory) ? item.SaveDirectory : _settings.DownloadsDirectory,
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            await _torrents.ChangeSaveDirectoryAsync(item, dlg.FolderName);
            _toast.Show("Save Folder Updated", dlg.FolderName);
        }
        catch (Exception ex)
        {
            _toast.Show("Move Folder Failed", ex.Message, error: true);
        }
    }

    [RelayCommand]
    private void CopyTorrentInfoHash(TorrentDownloadItem item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.InfoHash)) return;
        if (SteamService.CopyToClipboard(item.InfoHash))
            _toast.Show("InfoHash Copied", item.ShortInfoHash);
    }

    [RelayCommand]
    private void RunTorrentSetup(TorrentDownloadItem item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.SetupExePath) || !File.Exists(item.SetupExePath))
        {
            _toast.Show("Setup Not Found", "Could not locate setup.exe in this download folder.", error: true);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(item.SetupExePath)
            {
                WorkingDirectory = Path.GetDirectoryName(item.SetupExePath) ?? item.EffectiveOutputFolder,
                UseShellExecute = true,
            });
            _toast.Show("Launching FitGirl Setup", item.Title);
        }
        catch (Exception ex)
        {
            _toast.Show("Launch Setup Failed", ex.Message, error: true);
        }
    }

    [RelayCommand]
    private void RunTorrentVerify(TorrentDownloadItem item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.VerifyBatPath) || !File.Exists(item.VerifyBatPath))
        {
            _toast.Show("Verifier Not Found", "Could not locate FitGirl BIN verification script in this folder.", error: true);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(item.VerifyBatPath)
            {
                WorkingDirectory = Path.GetDirectoryName(item.VerifyBatPath) ?? item.EffectiveOutputFolder,
                UseShellExecute = true,
            });
            _toast.Show("Verifying BIN Files", item.Title);
        }
        catch (Exception ex)
        {
            _toast.Show("Verify Launch Failed", ex.Message, error: true);
        }
    }

    [RelayCommand]
    private void ToggleTorrentSpeedCap(TorrentDownloadItem item)
    {
        if (item is null) return;
        item.IsSpeedCapOpen = !item.IsSpeedCapOpen;
        if (item.IsSpeedCapOpen)
        {
            item.DownloadSpeedCapInput = item.DownloadSpeedLimitKBps.ToString();
            item.UploadSpeedCapInput = item.UploadSpeedLimitKBps.ToString();
        }
    }

    [RelayCommand]
    private async Task ApplyTorrentSpeedCapAsync(TorrentDownloadItem item)
    {
        if (item is null) return;
        int dl = int.TryParse(item.DownloadSpeedCapInput?.Trim(), out int dVal) ? Math.Max(0, dVal) : 0;
        int ul = int.TryParse(item.UploadSpeedCapInput?.Trim(), out int uVal) ? Math.Max(0, uVal) : 0;
        await _torrents.SetSpeedLimitsAsync(item, dl, ul);
        item.IsSpeedCapOpen = false;
    }

    [RelayCommand]
    private async Task ClearTorrentSpeedCapAsync(TorrentDownloadItem item)
    {
        if (item is null) return;
        await _torrents.SetSpeedLimitsAsync(item, 0, 0);
        item.IsSpeedCapOpen = false;
    }

    [RelayCommand]
    private Task CapTorrentUnlimitedAsync(TorrentDownloadItem item) =>
        _torrents.SetSpeedLimitsAsync(item, 0, item.UploadSpeedLimitKBps);

    [RelayCommand]
    private Task CapTorrent1MBAsync(TorrentDownloadItem item) =>
        _torrents.SetSpeedLimitsAsync(item, 1024, item.UploadSpeedLimitKBps);

    [RelayCommand]
    private Task CapTorrent5MBAsync(TorrentDownloadItem item) =>
        _torrents.SetSpeedLimitsAsync(item, 5120, item.UploadSpeedLimitKBps);

    [RelayCommand]
    private Task CapTorrent10MBAsync(TorrentDownloadItem item) =>
        _torrents.SetSpeedLimitsAsync(item, 10240, item.UploadSpeedLimitKBps);

    [RelayCommand]
    private Task CapTorrent25MBAsync(TorrentDownloadItem item) =>
        _torrents.SetSpeedLimitsAsync(item, 25600, item.UploadSpeedLimitKBps);

    [RelayCommand]
    private Task ApplyPresetAllAsync(TorrentDownloadItem item) =>
        _torrents.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.All);

    [RelayCommand]
    private Task ApplyPresetCoreEnglishAsync(TorrentDownloadItem item) =>
        _torrents.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.CoreAndEnglish);

    [RelayCommand]
    private Task ApplyPresetSkipVoiceAsync(TorrentDownloadItem item) =>
        _torrents.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.SkipVoicePacks);

    [RelayCommand]
    private Task ApplyPresetSkip4kAsync(TorrentDownloadItem item) =>
        _torrents.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.Skip4kVideos);

    [RelayCommand]
    private Task ApplyPresetSkipBonusAsync(TorrentDownloadItem item) =>
        _torrents.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.SkipBonusOst);

    [RelayCommand]
    private Task ApplyPresetCoreOnlyAsync(TorrentDownloadItem item) =>
        _torrents.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.CoreOnly);

    [RelayCommand]
    private void OpenTorrentFolder(TorrentDownloadItem item)
    {
        if (item is null) return;
        string path = item.RevealTargetPath;
        if (!SteamService.ShowInExplorer(path))
            _toast.Show("Open Folder", string.Format(Resources.Strings.Err_PathMissing, path), error: true);
    }

    [RelayCommand]
    private void CopyTorrentMagnet(TorrentDownloadItem item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.MagnetUri)) return;
        if (SteamService.CopyToClipboard(item.MagnetUri))
            _toast.Show("Magnet Copied", item.Title);
    }

    [RelayCommand]
    private async Task ForceRecheckTorrentAsync(TorrentDownloadItem item)
    {
        if (item is null) return;
        await _torrents.ForceRecheckAsync(item);
    }

    [RelayCommand]
    private async Task StartSeedingTorrentAsync(TorrentDownloadItem item)
    {
        if (item is null) return;
        await _torrents.StartSeedingAsync(item);
    }

    [RelayCommand]
    private async Task StopSeedingTorrentAsync(TorrentDownloadItem item)
    {
        if (item is null) return;
        await _torrents.StopSeedingAsync(item);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RemoveOrCancelTorrentAsync(TorrentDownloadItem item)
    {
        if (item is null) return;

        bool hasWrittenData = item.DownloadedBytes > 0 && item.State != TorrentDownloadState.Completed;
        if (!hasWrittenData)
        {
            await _torrents.RemoveAsync(item, deleteDownloadedFiles: false);
            return;
        }

        var choice = MessageBox.Show(
            $"Stop \"{item.Title}\" and delete the {ByteFormat.Size(item.DownloadedBytes)} already downloaded to:\n{item.EffectiveOutputFolder}?\n\nYes = Remove and delete files\nNo = Remove from list (keep files)\nCancel = Keep downloading",
            "Cancel BitTorrent Download",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (choice == MessageBoxResult.Cancel) return;
        await _torrents.RemoveAsync(item, deleteDownloadedFiles: choice == MessageBoxResult.Yes);
    }

    [RelayCommand]
    private Task RemoveTorrentKeepFilesAsync(TorrentDownloadItem item) =>
        _torrents.RemoveAsync(item, deleteDownloadedFiles: false);

    [RelayCommand]
    private async Task DeleteTorrentAndFilesAsync(TorrentDownloadItem item)
    {
        if (item is null) return;
        var choice = MessageBox.Show(
            $"Remove \"{item.Title}\" and permanently delete its downloaded files from:\n{item.EffectiveOutputFolder}?",
            "Delete Torrent & Files",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (choice == MessageBoxResult.Yes)
            await _torrents.RemoveAsync(item, deleteDownloadedFiles: true);
    }

    [RelayCommand]
    private Task ClearCompletedTorrentsAsync() => _torrents.ClearCompletedAsync();

    // ── Commands ─────────────────────────────────────────────────────

    /// <summary>
    /// Fetch SteamAutoCrack (and the .NET runtime it needs) and open it.
    /// </summary>
    /// <remarks>
    /// Goes through the queue rather than running inline: the first run pulls roughly 100 MB, which needs
    /// a progress row and a Cancel button rather than a frozen-looking window. The job's DedupeKey means
    /// repeated clicks join the running item instead of stacking up.
    /// </remarks>
    [RelayCommand]
    private async Task LaunchSteamAutoCrack()
    {
        // Already installed and runnable → open it now. Going through the queue here would flash a
        // progress row for a launch that transfers nothing AND leave a permanent history entry beside
        // the user's real game downloads, which is the whole reason this fast path exists.
        if (await _sac.TryLaunchIfReadyAsync())
        {
            _ = CheckSteamAutoCrackUpdateAsync();
            return;
        }

        // First run, or the runtime is missing: real work, so it earns a queue row.
        _queue.Enqueue(_jobs.CreateSteamAutoCrackJob());
    }

    /// <summary>Throttled background update probe. Only queues anything if a newer build actually exists.</summary>
    private async Task CheckSteamAutoCrackUpdateAsync()
    {
        // Fire-and-forget off a UI command: an unobserved fault here must never reach the user.
        try
        {
            if (_queue.FindActive("tool:steamautocrack") is not null) return; // one already in flight
            if (await _sac.IsUpdateAvailableAsync())
                _queue.Enqueue(_jobs.CreateSteamAutoCrackJob(launchWhenDone: false));
        }
        catch { /* background nicety; never surfaces */ }
    }

    /// <summary>
    /// Cancel an item. A depot download that has already written to disk asks what to do with the files
    /// first — cancelling leaves them behind otherwise, and they are not small.
    /// </summary>
    /// <remarks>
    /// Only depot downloads prompt: they are the only kind that writes a folder rather than a staged file
    /// the queue already cleans up. And only when the downloader actually used that folder, which
    /// <see cref="DepotDownloaderService.HasDownloadedContent"/> establishes from its own marker — the
    /// output directory is user-chosen and may contain unrelated files.
    /// </remarks>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Cancel(DownloadItem item)
    {
        string? outDir = item.Job.OutputPath;
        if (item.Job.Kind is not DownloadKind.Depot
            || !DepotDownloaderService.HasDownloadedContent(outDir))
        {
            _queue.Cancel(item);
            return;
        }

        // Yes = stop and delete (the default), No = stop and keep, Cancel = keep downloading.
        // Escape lands on Cancel, so the accidental keypress is the harmless one even though the
        // destructive option is what Enter selects.
        var choice = MessageBox.Show(
            string.Format(Resources.Strings.Depot_Cancel_Body, ByteFormat.Size(item.BytesRead), outDir),
            Resources.Strings.Depot_Cancel_Title,
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Yes);

        if (choice == MessageBoxResult.Cancel) return; // leave the download running

        _queue.Cancel(item);
        if (choice != MessageBoxResult.Yes) return;

        // The kill is asynchronous and the downloader holds handles on everything it pre-allocated, so
        // deleting before the item settles would just fail on a locked file.
        await item.Completion;
        if (!DepotDownloaderService.TryDeleteCreatedFiles(outDir, item.CreatedFiles))
            _toast.Show(Resources.Strings.Depot_Cancel_Title,
                string.Format(Resources.Strings.Depot_Cancel_DeleteFailed, outDir), error: true);
    }

    [RelayCommand]
    private void Retry(DownloadItem item) => _queue.Retry(item);

    /// <summary>Depot downloads only — see <see cref="DownloadItem.CanPause"/>.</summary>
    [RelayCommand]
    private void Pause(DownloadItem item) => _queue.Pause(item);

    [RelayCommand]
    private void Resume(DownloadItem item) => _queue.Resume(item);

    [RelayCommand]
    private void Remove(DownloadItem item) => _queue.Remove(item);

    // ── Row actions (right-click) ────────────────────────────────────
    // Two commands per action because RelayCommand is typed and the queue and the history list bind
    // different row types. Both funnel into the same pair of helpers so the behaviour can't diverge.

    [RelayCommand]
    private void CopyAppId(DownloadItem item) => CopyId(item.AppId);

    [RelayCommand]
    private void CopyHistoryAppId(DownloadHistoryEntry entry) => CopyId(entry.AppId);

    [RelayCommand]
    private void ShowInFolder(DownloadItem item) => Show(item.RevealPath);

    [RelayCommand]
    private void ShowHistoryInFolder(DownloadHistoryEntry entry) => Show(entry.Record.RevealPath);

    private void CopyId(long appId)
    {
        if (!SteamService.CopyToClipboard(appId.ToString()))
            _toast.Show(Resources.Strings.Common_CopyAppId, Resources.Strings.Err_ClipboardBusy, error: true);
    }

    /// <summary>
    /// Open the install location. The path is recorded when the job finishes, so by the time a row can be
    /// right-clicked it is either real or absent — but the user can still have deleted it since.
    /// </summary>
    private void Show(string? path)
    {
        if (!SteamService.ShowInExplorer(path))
            _toast.Show(Resources.Strings.Common_ShowInFolder,
                string.Format(Resources.Strings.Err_PathMissing, path ?? ""), error: true);
    }

    [RelayCommand]
    private void MoveUp(DownloadItem item) => _queue.Move(item, -1);

    [RelayCommand]
    private void MoveDown(DownloadItem item) => _queue.Move(item, +1);

    [RelayCommand]
    private void ClearHistory()
    {
        // Deliberately NOT async: MessageBox.Show already blocks and returns a result, and an async
        // command would become an AsyncRelayCommand, which disables itself while running.
        var choice = MessageBox.Show(
            string.Format(Resources.Strings.Downloads_ClearHistory_Confirm, _queue.History.Count),
            Resources.Strings.Downloads_Action_ClearHistory,
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No); // Enter must not wipe the list

        if (choice == MessageBoxResult.Yes) _queue.ClearHistory();
    }

    /// <summary>
    /// Remove one history row. No confirmation: it deletes a record, not a download, and prompting per
    /// row would be tedious. The bulk Clear history above does confirm, because it cannot be undone.
    /// </summary>
    [RelayCommand]
    private void RemoveHistoryEntry(DownloadHistoryEntry entry) => _queue.RemoveHistory(entry);

    /// <summary>Jump to the page that can resolve this item (e.g. the pending overwrite confirmation).</summary>
    [RelayCommand]
    private void Review(DownloadItem item)
    {
        item.Job.OnReveal?.Invoke();
        RevealItem?.Invoke(item);
    }
}
