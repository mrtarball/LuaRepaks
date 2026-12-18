using System.Diagnostics;
using System.IO;
using System.Net.Http;

namespace LuaToolsGui.Services.Downloads;

/// <summary>
/// Shared response→file copy loop with optional bandwidth throttling driven by SettingsService.SpeedLimitKBps.
/// </summary>
internal static class HttpFileDownloader
{
    public static readonly string StagingFolder =
        Path.Combine(Path.GetTempPath(), "LuaToolsGui", "downloads");

    /// <summary>Optional provider returning max KB/s (0 = unlimited). Wired in App.OnStartup.</summary>
    public static Func<int>? SpeedLimitKBpsProvider { get; set; }

    public static async Task<DownloadedFile> SaveResponseAsync(
        HttpResponseMessage res, string fallbackName,
        IProgress<DownloadProgress>? progress, CancellationToken ct,
        string? destinationFolder = null)
    {
        string fileName = res.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? fallbackName;
        foreach (char c in Path.GetInvalidFileNameChars()) fileName = fileName.Replace(c, '_');

        string folder = string.IsNullOrWhiteSpace(destinationFolder) ? StagingFolder : destinationFolder;
        Directory.CreateDirectory(folder);
        string filePath = Path.Combine(folder, fileName);

        long? total = res.Content.Headers.ContentLength;
        await using var src = await res.Content.ReadAsStreamAsync(ct);
        await using var dst = File.Create(filePath);

        var buffer = new byte[81920];
        long written = 0;
        var sw = Stopwatch.StartNew();
        long windowBytes = 0;

        int read;
        while ((read = await src.ReadAsync(buffer, ct)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
            written += read;
            windowBytes += read;
            progress?.Report(new DownloadProgress(written, total));

            // Token-bucket bandwidth throttling when user set a speed limit in Settings.
            int limitKBps = SpeedLimitKBpsProvider?.Invoke() ?? 0;
            if (limitKBps > 0)
            {
                double expectedMs = (windowBytes / (limitKBps * 1024.0)) * 1000.0;
                double elapsedMs = sw.Elapsed.TotalMilliseconds;
                if (expectedMs > elapsedMs + 5)
                {
                    int delayMs = Math.Min((int)(expectedMs - elapsedMs), 2000);
                    if (delayMs > 0) await Task.Delay(delayMs, ct);
                }
                if (elapsedMs > 2000)
                {
                    sw.Restart();
                    windowBytes = 0;
                }
            }
        }

        progress?.Report(new DownloadProgress(written, total ?? written));
        return new DownloadedFile(filePath, fileName);
    }

    public static void SweepStale()
    {
        try
        {
            if (!Directory.Exists(StagingFolder)) return;
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (string path in Directory.EnumerateFiles(StagingFolder))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(path) < cutoff) File.Delete(path);
                }
                catch { }
            }
        }
        catch { }
    }
}
