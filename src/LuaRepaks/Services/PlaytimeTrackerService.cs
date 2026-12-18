using System.Diagnostics;
using System.IO;
using System.Windows;
using LuaToolsGui.Models;
using Microsoft.Extensions.Hosting;

namespace LuaToolsGui.Services;

/// <summary>
/// Scans user-chosen local directories for installed game executables and monitors running
/// tracked game processes in the background to accumulate playtime automatically.
/// </summary>
public class PlaytimeTrackerService : IHostedService, IDisposable
{
    private readonly SettingsService _settings;
    private readonly DiagnosticsLogService _diag;

    private PeriodicTimer? _timer;
    private Task? _loopTask;
    private CancellationTokenSource? _cts;
    private int _ticksSinceSave;

    /// <summary>Raised when tracked playtime increments or a local scan adds new games.</summary>
    public event Action? PlaytimeUpdated;

    private static readonly string[] IgnoredExePrefixes =
    [
        "unins", "setup", "install", "redist", "vcredist", "dxsetup", "dotnet",
        "ue4prereq", "ueprereq", "unitycrashhandler", "crashreport", "crashhandler",
        "easyanticheat", "battleye", "pbsvc", "vc_redist", "oalinst", "physx",
        "directx", "createdump", "cefsubprocess", "qtwebengineprocess", "webhelper",
        "7z", "rar", "winrar", "updater", "patcher"
    ];

    public PlaytimeTrackerService(SettingsService settings, DiagnosticsLogService diag)
    {
        _settings = settings;
        _diag = diag;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cts = new CancellationTokenSource();
        _timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        _loopTask = Task.Run(() => MonitorLoopAsync(_cts.Token), _cts.Token);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _cts?.Cancel();
        _timer?.Dispose();
        if (_loopTask is not null)
        {
            try { await _loopTask.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken); }
            catch { }
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _timer?.Dispose();
        _cts?.Dispose();
    }

    private async Task MonitorLoopAsync(CancellationToken ct)
    {
        while (_timer is not null && await _timer.WaitForNextTickAsync(ct))
        {
            try { TickProcessCheck(); }
            catch { /* process queries can throw on protected/elevated processes */ }
        }
    }

    private void TickProcessCheck()
    {
        var entries = _settings.GetSavedRepacks().Where(e => e.HasLocalExe).ToList();
        if (entries.Count == 0) return;

        // Build lookup by lowercase exe filename (without extension) and full path
        var activeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                activeNames.Add(proc.ProcessName);
            }
            catch { }
            finally { proc.Dispose(); }
        }

        bool anyChanged = false;
        foreach (var entry in entries)
        {
            string exeName = Path.GetFileNameWithoutExtension(entry.LocalExecutablePath ?? "");
            if (string.IsNullOrWhiteSpace(exeName)) continue;
            if (!activeNames.Contains(exeName)) continue;

            entry.PlaytimeMinutes += 0.25; // 15 seconds = 0.25 min
            entry.LastPlayedAt = DateTime.UtcNow;
            anyChanged = true;
        }

        if (!anyChanged) return;

        _ticksSinceSave++;
        if (_ticksSinceSave >= 4) // persist every ~1 minute of active play
        {
            _ticksSinceSave = 0;
            var all = _settings.GetSavedRepacks();
            foreach (var updated in entries)
            {
                var target = all.FirstOrDefault(x => x.Id == updated.Id);
                if (target is not null)
                {
                    target.PlaytimeMinutes = updated.PlaytimeMinutes;
                    target.LastPlayedAt = updated.LastPlayedAt;
                }
            }
            _settings.SaveRepacks(all);
        }

        PlaytimeUpdated?.Invoke();
    }

    /// <summary>
    /// Launch a tracked local game executable, record LastPlayedAt, and honor HideToTrayOnGameLaunch.
    /// </summary>
    public (bool Ok, string Message) LaunchTrackedGame(SavedRepackEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.LocalExecutablePath) || !File.Exists(entry.LocalExecutablePath))
            return (false, "Executable path not found on disk.");

        try
        {
            Process.Start(new ProcessStartInfo(entry.LocalExecutablePath)
            {
                WorkingDirectory = Path.GetDirectoryName(entry.LocalExecutablePath) ?? "",
                UseShellExecute = true,
            });

            entry.LastPlayedAt = DateTime.UtcNow;
            _settings.AddOrUpdateSavedRepack(entry);
            _diag.Success("Launcher", $"Launched '{entry.Title}' ({Path.GetFileName(entry.LocalExecutablePath)}).");

            if (_settings.HideToTrayOnGameLaunch)
            {
                Application.Current?.Dispatcher.InvokeAsync(() =>
                {
                    var win = Application.Current.MainWindow;
                    if (win is not null) win.WindowState = WindowState.Minimized;
                });
            }

            PlaytimeUpdated?.Invoke();
            return (true, $"Launching {entry.Title}…");
        }
        catch (Exception ex)
        {
            _diag.Error("Launcher", $"Failed to launch '{entry.Title}': {ex.Message}");
            return (false, $"Could not launch: {ex.Message}");
        }
    }

    /// <summary>
    /// Scan user-configured folders (depth 1–2) for installed game executables, ignoring
    /// installers, uninstallers, redistributables, and crash handlers.
    /// </summary>
    public Task<List<SavedRepackEntry>> ScanFoldersForGamesAsync(
        IEnumerable<string> folders, bool addToLibrary = true, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var existing = _settings.GetSavedRepacks();
            var knownPaths = new HashSet<string>(
                existing.Where(e => !string.IsNullOrWhiteSpace(e.LocalExecutablePath))
                        .Select(e => Path.GetFullPath(e.LocalExecutablePath!)),
                StringComparer.OrdinalIgnoreCase);

            var discovered = new List<SavedRepackEntry>();

            foreach (string root in folders.Where(Directory.Exists))
            {
                ct.ThrowIfCancellationRequested();
                IEnumerable<string> gameFolders;
                try { gameFolders = Directory.EnumerateDirectories(root); }
                catch { continue; }

                foreach (string dir in gameFolders)
                {
                    ct.ThrowIfCancellationRequested();
                    string? bestExe = PickBestGameExecutable(dir);
                    if (bestExe is null) continue;

                    string fullExe = Path.GetFullPath(bestExe);
                    if (knownPaths.Contains(fullExe)) continue;
                    knownPaths.Add(fullExe);

                    string folderName = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    var entry = new SavedRepackEntry
                    {
                        Id = "local:" + fullExe.GetHashCode().ToString("X8"),
                        Title = folderName,
                        LocalExecutablePath = fullExe,
                        SourceName = "Local Game",
                        SavedAt = DateTime.UtcNow,
                    };
                    discovered.Add(entry);
                }
            }

            if (addToLibrary && discovered.Count > 0)
            {
                foreach (var entry in discovered)
                    _settings.AddOrUpdateSavedRepack(entry);
                _diag.Success("Scanner", $"Discovered {discovered.Count} local game(s) across configured folders.");
                PlaytimeUpdated?.Invoke();
            }
            else
            {
                _diag.Info("Scanner", $"Folder scan finished: {discovered.Count} new local game(s) found.");
            }

            return discovered;
        }, ct);
    }

    /// <summary>
    /// Pick the most likely playable game executable inside a game folder (checking root + common Binaries/Win64 subfolders).
    /// </summary>
    internal static string? PickBestGameExecutable(string gameDir)
    {
        var candidates = new List<FileInfo>();

        try
        {
            CollectExes(gameDir, candidates, depthRemaining: 2);
        }
        catch { return null; }

        var filtered = candidates
            .Where(f => !IsIgnoredExecutable(f.Name))
            .OrderByDescending(f => ScoreCandidate(f, Path.GetFileName(gameDir)))
            .ToList();

        return filtered.FirstOrDefault()?.FullName;
    }

    private static void CollectExes(string dir, List<FileInfo> acc, int depthRemaining)
    {
        try
        {
            foreach (string exe in Directory.EnumerateFiles(dir, "*.exe"))
                acc.Add(new FileInfo(exe));

            if (depthRemaining <= 0) return;

            foreach (string sub in Directory.EnumerateDirectories(dir))
            {
                string subName = Path.GetFileName(sub);
                if (subName.StartsWith("_CommonRedist", StringComparison.OrdinalIgnoreCase) ||
                    subName.Equals("Redist", StringComparison.OrdinalIgnoreCase) ||
                    subName.Equals("DirectX", StringComparison.OrdinalIgnoreCase) ||
                    subName.Equals("Support", StringComparison.OrdinalIgnoreCase))
                    continue;
                CollectExes(sub, acc, depthRemaining - 1);
            }
        }
        catch { /* skip inaccessible subdirs */ }
    }

    internal static bool IsIgnoredExecutable(string fileName)
    {
        string lower = fileName.ToLowerInvariant();
        if (!lower.EndsWith(".exe")) return true;
        foreach (string prefix in IgnoredExePrefixes)
        {
            if (lower.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                lower.Contains("unins", StringComparison.OrdinalIgnoreCase) ||
                lower.Contains("crash", StringComparison.OrdinalIgnoreCase) ||
                lower.Contains("redist", StringComparison.OrdinalIgnoreCase) ||
                lower.Contains("prereq", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static long ScoreCandidate(FileInfo fi, string folderName)
    {
        long score = fi.Length / 1024; // larger executables are usually the main game binary
        string name = Path.GetFileNameWithoutExtension(fi.Name);
        if (name.Contains("Win64-Shipping", StringComparison.OrdinalIgnoreCase)) score += 200_000;
        if (folderName.Contains(name, StringComparison.OrdinalIgnoreCase) ||
            name.Contains(folderName.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            score += 100_000;
        if (name.Contains("launcher", StringComparison.OrdinalIgnoreCase)) score -= 50_000;
        return score;
    }
}
