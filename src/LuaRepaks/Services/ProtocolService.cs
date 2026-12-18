using System.IO;
using Microsoft.Win32;

namespace LuaToolsGui.Services;

public static class ProtocolService
{
    private const string LegacyProtocolName = "luatools";
    private const string PrimaryProtocolName = "luarepaks";

    private static string PendingFile => Path.Combine(AppPaths.DataDir, "protocol_url.tmp");

    public static void Register()
    {
        RegisterScheme(PrimaryProtocolName, "URL:LuaRepaks Protocol");
        RegisterScheme(LegacyProtocolName, "URL:LuaTools Protocol");
    }

    private static void RegisterScheme(string scheme, string description)
    {
        try
        {
            string exePath = Environment.ProcessPath ?? "";
            using var key = Registry.CurrentUser.CreateSubKey(
                $@"Software\Classes\{scheme}\shell\open\command");
            key.SetValue("", $"\"{exePath}\" \"%1\"");

            using var protoKey = Registry.CurrentUser.CreateSubKey(
                $@"Software\Classes\{scheme}");
            protoKey.SetValue("", description);
            protoKey.SetValue("URL Protocol", "");
        }
        catch { }
    }

    public static bool IsSupportedProtocolUrl(string? arg) =>
        arg is not null && (
            arg.StartsWith("luarepaks://", StringComparison.OrdinalIgnoreCase) ||
            arg.StartsWith("luatools://", StringComparison.OrdinalIgnoreCase));

    public static (string? Action, long? AppId, bool Silent) Parse(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return (null, null, false);
        Uri uri;
        try { uri = new Uri(url); }
        catch { return (null, null, false); }

        if (!uri.Scheme.Equals(LegacyProtocolName, StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals(PrimaryProtocolName, StringComparison.OrdinalIgnoreCase))
            return (null, null, false);

        string action = uri.Authority.ToLowerInvariant();
        if (action is not ("game" or "install" or "manage" or "fix"))
            return (null, null, false);

        string id = uri.AbsolutePath.TrimStart('/');

        bool silent = false;
        if (action == "install" && id.StartsWith("silent/", StringComparison.OrdinalIgnoreCase))
        {
            silent = true;
            id = id["silent/".Length..];
        }

        if (!long.TryParse(id, out long appId)) return (null, null, false);

        return (action, appId, silent);
    }

    public static void WritePending(string url)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PendingFile)!);
            File.WriteAllText(PendingFile, url);
        }
        catch { }
    }

    public static string? TryReadPending()
    {
        try
        {
            if (File.Exists(PendingFile))
            {
                string url = File.ReadAllText(PendingFile).Trim();
                File.Delete(PendingFile);
                return string.IsNullOrEmpty(url) ? null : url;
            }
        }
        catch { }
        return null;
    }
}
