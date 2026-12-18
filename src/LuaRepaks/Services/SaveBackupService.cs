using System.IO;
using System.IO.Compression;
using System.Text.Json;
using LuaToolsGui.Models;

namespace LuaToolsGui.Services;

/// <summary>
/// One-click local save-game backup and restore manager.
/// Auto-detects standard Windows &amp; Steam userdata save folders, packages timestamped ZIP snapshots
/// with sidecar metadata, and restores them safely on demand.
/// </summary>
public class SaveBackupService
{
    private readonly SettingsService _settings;
    private readonly SteamService _steam;
    private readonly DiagnosticsLogService _diag;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private sealed record BackupMeta(string GameKey, string GameTitle, string SourceFolder, DateTime CreatedAt);

    public SaveBackupService(SettingsService settings, SteamService steam, DiagnosticsLogService diag)
    {
        _settings = settings;
        _steam = steam;
        _diag = diag;
    }

    public string BackupsRoot => _settings.SaveBackupsDirectory;

    private static string SanitizeSegment(string value)
    {
        string cleaned = string.Concat(value.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
        return string.IsNullOrWhiteSpace(cleaned) ? "game" : cleaned[..Math.Min(cleaned.Length, 64)];
    }

    /// <summary>
    /// Best-effort discovery of a game's local Windows save directory.
    /// Checks custom override first, then Steam userdata remote folder, then Documents/My Games,
    /// Saved Games, LocalAppData, and Roaming AppData.
    /// </summary>
    public string? DetectSaveFolder(string gameTitle, long? steamAppId = null, string? customOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(customOverride) && Directory.Exists(customOverride))
            return customOverride;

        // 1. Steam userdata/<uid>/<appid>/remote
        if (steamAppId.HasValue)
        {
            string? steamPath = _steam.EffectivePath;
            if (!string.IsNullOrWhiteSpace(steamPath))
            {
                string userData = Path.Combine(steamPath, "userdata");
                if (Directory.Exists(userData))
                {
                    try
                    {
                        foreach (string uidDir in Directory.EnumerateDirectories(userData))
                        {
                            string remote = Path.Combine(uidDir, steamAppId.Value.ToString(), "remote");
                            if (Directory.Exists(remote)) return remote;
                            string appDir = Path.Combine(uidDir, steamAppId.Value.ToString());
                            if (Directory.Exists(appDir)) return appDir;
                        }
                    }
                    catch { /* ignore access errors */ }
                }
            }
        }

        if (string.IsNullOrWhiteSpace(gameTitle)) return null;

        string clean = CleanFolderCandidate(gameTitle);
        string compact = clean.Replace(" ", "");

        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        string[] roots =
        [
            Path.Combine(docs, "My Games"),
            Path.Combine(userProfile, "Saved Games"),
            localAppData,
            appData,
            docs,
        ];

        string[] names = clean.Equals(compact, StringComparison.OrdinalIgnoreCase)
            ? [clean]
            : [clean, compact];

        foreach (string root in roots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (string name in names)
            {
                string exact = Path.Combine(root, name);
                if (Directory.Exists(exact)) return exact;
            }
        }

        return null;
    }

    private static string CleanFolderCandidate(string title)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string s = string.Concat(title.Where(c => !invalid.Contains(c))).Trim();
        // Strip common edition suffixes that rarely appear in save folder names
        foreach (string suffix in new[] { " Director's Cut", " Definitive Edition", " Complete Edition", " Remastered", " GOTY" })
        {
            if (s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                s = s[..^suffix.Length].Trim();
        }
        return s;
    }

    public async Task<(bool Ok, string Message, SaveBackupSnapshot? Snapshot)> CreateBackupAsync(
        string gameKey, string gameTitle, string sourceFolder, string? backupsRootOverride = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sourceFolder) || !Directory.Exists(sourceFolder))
            return (false, "Save folder does not exist. Choose a valid save directory first.", null);

        try
        {
            string root = string.IsNullOrWhiteSpace(backupsRootOverride) ? BackupsRoot : backupsRootOverride!;
            string gameDir = Path.Combine(root, SanitizeSegment(gameKey));
            Directory.CreateDirectory(gameDir);

            DateTime now = DateTime.Now;
            string baseName = $"backup_{now:yyyyMMdd_HHmmss}";
            string zipPath = Path.Combine(gameDir, baseName + ".zip");
            int suffix = 1;
            while (File.Exists(zipPath))
                zipPath = Path.Combine(gameDir, $"{baseName}_{suffix++}.zip");

            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                ZipFile.CreateFromDirectory(sourceFolder, zipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
                var meta = new BackupMeta(gameKey, gameTitle, sourceFolder, now);
                File.WriteAllText(zipPath + ".meta.json", JsonSerializer.Serialize(meta, JsonOpts));
            }, ct);

            long size = new FileInfo(zipPath).Length;
            var snap = new SaveBackupSnapshot(gameKey, gameTitle, zipPath, now, size, sourceFolder);
            _diag.Success("Saves", $"Backed up '{gameTitle}' ({snap.SizeLabel}) from {sourceFolder}.");
            return (true, $"Backup saved ({snap.SizeLabel}).", snap);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _diag.Error("Saves", $"Backup failed for '{gameTitle}': {ex.Message}");
            return (false, $"Backup failed: {ex.Message}", null);
        }
    }

    public List<SaveBackupSnapshot> ListBackups(string? gameKey = null, string? backupsRootOverride = null)
    {
        var results = new List<SaveBackupSnapshot>();
        string root = string.IsNullOrWhiteSpace(backupsRootOverride) ? BackupsRoot : backupsRootOverride!;
        if (!Directory.Exists(root)) return results;

        IEnumerable<string> dirs = string.IsNullOrWhiteSpace(gameKey)
            ? Directory.EnumerateDirectories(root)
            : [Path.Combine(root, SanitizeSegment(gameKey))];

        foreach (string dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            foreach (string zip in Directory.EnumerateFiles(dir, "*.zip"))
            {
                try
                {
                    var fi = new FileInfo(zip);
                    string metaPath = zip + ".meta.json";
                    BackupMeta? meta = File.Exists(metaPath)
                        ? JsonSerializer.Deserialize<BackupMeta>(File.ReadAllText(metaPath), JsonOpts)
                        : null;

                    results.Add(new SaveBackupSnapshot(
                        meta?.GameKey ?? Path.GetFileName(dir),
                        meta?.GameTitle ?? Path.GetFileName(dir),
                        zip,
                        meta?.CreatedAt ?? fi.CreationTime,
                        fi.Length,
                        meta?.SourceFolder ?? ""));
                }
                catch { /* skip corrupt entry */ }
            }
        }

        return results.OrderByDescending(s => s.CreatedAt).ToList();
    }

    public async Task<(bool Ok, string Message)> RestoreBackupAsync(
        SaveBackupSnapshot snapshot, string? targetFolderOverride = null, CancellationToken ct = default)
    {
        if (!File.Exists(snapshot.ZipPath))
            return (false, "Backup archive no longer exists on disk.");

        string target = string.IsNullOrWhiteSpace(targetFolderOverride) ? snapshot.SourceFolder : targetFolderOverride!;
        if (string.IsNullOrWhiteSpace(target))
            return (false, "No restore destination folder is configured for this snapshot.");

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                Directory.CreateDirectory(target);
                ZipFile.ExtractToDirectory(snapshot.ZipPath, target, overwriteFiles: true);
            }, ct);

            _diag.Success("Saves", $"Restored '{snapshot.GameTitle}' snapshot ({snapshot.CreatedLabel}) to {target}.");
            return (true, $"Restored saves to {target}.");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _diag.Error("Saves", $"Restore failed for '{snapshot.GameTitle}': {ex.Message}");
            return (false, $"Restore failed: {ex.Message}");
        }
    }

    public bool DeleteBackup(SaveBackupSnapshot snapshot)
    {
        try
        {
            if (File.Exists(snapshot.ZipPath)) File.Delete(snapshot.ZipPath);
            string meta = snapshot.ZipPath + ".meta.json";
            if (File.Exists(meta)) File.Delete(meta);
            _diag.Info("Saves", $"Deleted save snapshot for '{snapshot.GameTitle}' ({snapshot.CreatedLabel}).");
            return true;
        }
        catch (Exception ex)
        {
            _diag.Warn("Saves", $"Could not delete snapshot: {ex.Message}");
            return false;
        }
    }

    public async Task<(int BackedUp, int Skipped)> BackupAllKnownGamesAsync(
        IEnumerable<(string GameKey, string Title, long? SteamAppId, string? CustomSavePath)> games,
        CancellationToken ct = default)
    {
        int ok = 0, skipped = 0;
        foreach (var (key, title, appId, customPath) in games)
        {
            ct.ThrowIfCancellationRequested();
            string? folder = DetectSaveFolder(title, appId, customPath);
            if (folder is null)
            {
                skipped++;
                continue;
            }
            var (success, _, _) = await CreateBackupAsync(key, title, folder, ct: ct);
            if (success) ok++; else skipped++;
        }
        return (ok, skipped);
    }
}
