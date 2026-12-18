using System.IO;

namespace LuaToolsGui.Services;

/// <summary>
/// Centralizes LuaRepaks storage locations and supports true USB Portable Data Mode:
/// when launched with <c>--portable</c> or when <c>portable.txt</c> / <c>portable.flag</c>
/// exists beside the executable, all settings, caches, covers, themes, and save backups live
/// in a local <c>data\</c> folder next to <c>LuaRepaks.exe</c>.
/// </summary>
public static class AppPaths
{
    private static bool _initialized;

    public static bool IsPortableMode { get; private set; }

    public static string ExecutableDir =>
        Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

    public static string PortableMarkerPath => Path.Combine(ExecutableDir, "portable.txt");

    public static string DataDir { get; private set; } = ResolveDefaultAppData();

    public static string CoversDir => Path.Combine(DataDir, "covers");
    public static string PostersDir => Path.Combine(DataDir, "posters");
    public static string CustomCoversDir => Path.Combine(DataDir, "custom_covers");
    public static string DetailsDir => Path.Combine(DataDir, "details");
    public static string ThemesDir => Path.Combine(DataDir, "themes");
    public static string DefaultSaveBackupsDir => Path.Combine(DataDir, "save_backups");
    public static string TorrentsCacheDir => Path.Combine(DataDir, "torrents_cache");
    public static string TorrentsStatePath => Path.Combine(DataDir, "torrents.json");

    public static void Initialize(string[]? args = null)
    {
        if (_initialized) return;
        _initialized = true;

        bool cliPortable = args?.Any(a => a.Equals("--portable", StringComparison.OrdinalIgnoreCase)) == true;
        bool markerExists = File.Exists(PortableMarkerPath) || File.Exists(Path.Combine(ExecutableDir, "portable.flag"));

        if (cliPortable || markerExists)
        {
            IsPortableMode = true;
            DataDir = Path.Combine(ExecutableDir, "data");
        }
        else
        {
            IsPortableMode = false;
            DataDir = ResolveDefaultAppData();
        }
    }

    /// <summary>Create or remove portable.txt beside LuaRepaks.exe (takes effect on next restart).</summary>
    public static (bool Ok, string Message) SetPortableMarker(bool enable)
    {
        try
        {
            if (enable)
            {
                File.WriteAllText(PortableMarkerPath,
                    "LuaRepaks USB Portable Mode enabled. Delete this file to return to %AppData% storage.\r\n");
                Directory.CreateDirectory(Path.Combine(ExecutableDir, "data"));
                return (true, $"Created {PortableMarkerPath}. Restart LuaRepaks to switch to local .\\data\\ storage.");
            }

            if (File.Exists(PortableMarkerPath)) File.Delete(PortableMarkerPath);
            string alt = Path.Combine(ExecutableDir, "portable.flag");
            if (File.Exists(alt)) File.Delete(alt);
            return (true, "Removed portable marker. Restart LuaRepaks to return to %AppData% storage.");
        }
        catch (Exception ex)
        {
            return (false, $"Could not update portable marker: {ex.Message}");
        }
    }

    private static string ResolveDefaultAppData() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LuaToolsGui");
}
