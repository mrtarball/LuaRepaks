using System.IO;
using LuaToolsGui.Services.Downloads;

namespace LuaToolsGui.Services;

public sealed record CacheFolderStats(string Name, string Path, long Bytes, int FileCount)
{
    public string SizeLabel => ByteFormat.Size(Bytes);
}

/// <summary>Computes live disk usage and safe cache cleanup for Settings -> Storage.</summary>
public static class StorageDiagnosticsService
{
    public static string CoversDir => AppPaths.CoversDir;
    public static string PostersDir => AppPaths.PostersDir;
    public static string DetailsDir => AppPaths.DetailsDir;
    public static string StagingDir => HttpFileDownloader.StagingFolder;

    public static CacheFolderStats InspectFolder(string name, string path)
    {
        if (!Directory.Exists(path))
            return new CacheFolderStats(name, path, 0, 0);

        long bytes = 0;
        int count = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try
                {
                    bytes += new FileInfo(file).Length;
                    count++;
                }
                catch { }
            }
        }
        catch { }

        return new CacheFolderStats(name, path, bytes, count);
    }

    public static int ClearFolder(string path)
    {
        if (!Directory.Exists(path)) return 0;
        int deleted = 0;
        foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            try
            {
                File.Delete(file);
                deleted++;
            }
            catch { }
        }
        return deleted;
    }
}
