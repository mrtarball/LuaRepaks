using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LuaToolsGui.Services;

namespace LuaToolsGui.ViewModels;

public sealed record CommandPaletteEntry(
    string Category,
    string Title,
    string Subtitle,
    string IconGlyph,
    Action Execute);

/// <summary>
/// Spotlight-style Ctrl+K Command Palette for instant keyboard navigation across pages,
/// your local/Steam game library, built-in &amp; custom themes, and launcher utilities.
/// </summary>
public partial class CommandPaletteViewModel : ObservableObject
{
    private readonly ThemeService _themes;
    private readonly ManageViewModel _manage;
    private readonly SettingsService _settings;

    private List<CommandPaletteEntry> _allEntries = [];

    public Action<string>? NavigateRequested { get; set; }
    public Action<long>? OpenGameDetailRequested { get; set; }
    public Action<Models.SavedRepackEntry>? OpenSavedGameRequested { get; set; }
    public Action? ToggleFocusModeRequested { get; set; }
    public Action? EnterBigPictureRequested { get; set; }
    public Action? ScanLocalFoldersRequested { get; set; }
    public Action? BackupAllSavesRequested { get; set; }
    public Action? OpenDiagnosticsRequested { get; set; }
    public Action? RestartSteamRequested { get; set; }

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private int _selectedIndex;

    public ObservableCollection<CommandPaletteEntry> Results { get; } = [];

    public CommandPaletteViewModel(ThemeService themes, ManageViewModel manage, SettingsService settings)
    {
        _themes = themes;
        _manage = manage;
        _settings = settings;
    }

    partial void OnQueryChanged(string value) => RebuildResults();

    public void Open()
    {
        RebuildCatalog();
        Query = "";
        RebuildResults();
        IsOpen = true;
    }

    [RelayCommand]
    public void Close() => IsOpen = false;

    public void MoveSelection(int delta)
    {
        if (Results.Count == 0) return;
        int next = SelectedIndex + delta;
        if (next < 0) next = Results.Count - 1;
        if (next >= Results.Count) next = 0;
        SelectedIndex = next;
    }

    [RelayCommand]
    public void ExecuteSelected()
    {
        if (Results.Count == 0) return;
        int idx = Math.Clamp(SelectedIndex, 0, Results.Count - 1);
        ExecuteEntry(Results[idx]);
    }

    [RelayCommand]
    public void ExecuteEntry(CommandPaletteEntry? entry)
    {
        if (entry is null) return;
        IsOpen = false;
        entry.Execute();
    }

    private void RebuildCatalog()
    {
        var items = new List<CommandPaletteEntry>
        {
            // Navigation
            new("Navigation", "Go to Home", "Featured games and quick actions", "🏠", () => NavigateRequested?.Invoke("Home")),
            new("Navigation", "Go to Library", "Browse posters, favorites, collections & local games", "📚", () => NavigateRequested?.Invoke("Library")),
            new("Navigation", "Go to Catalogue", "Browse store & game catalog", "🧭", () => NavigateRequested?.Invoke("Catalogue")),
            new("Navigation", "Go to Downloads", "View active queue and download history", "⬇", () => NavigateRequested?.Invoke("Downloads")),
            new("Navigation", "Go to Settings", "Appearance, color picker, portable mode & diagnostics", "⚙", () => NavigateRequested?.Invoke("Settings")),

            // Quick Actions
            new("Action", "Enter Big Picture Mode", "Fullscreen gamepad & couch navigation UI", "🎮", () => EnterBigPictureRequested?.Invoke()),
            new("Action", "Toggle Focus Mode", "Collapse or expand the left navigation sidebar", "◧", () => ToggleFocusModeRequested?.Invoke()),
            new("Action", "Scan Local Game Folders", "Auto-discover installed .exe games for playtime tracking", "🔍", () => ScanLocalFoldersRequested?.Invoke()),
            new("Action", "Backup All Detected Saves", "Create ZIP snapshots for all games with save folders", "💾", () => BackupAllSavesRequested?.Invoke()),
            new("Action", "Open Diagnostics & Network Log", "Inspect live application & API events in Settings", "📋", () => OpenDiagnosticsRequested?.Invoke()),
            new("Action", "Rescan Steam Library", "Refresh installed library entries", "🔄", () => _manage.RefreshCommand.Execute(null)),
            new("Action", "Restart Steam", "Restart the local Steam client", "⚡", () => RestartSteamRequested?.Invoke()),
        };

        // Library Steam games
        foreach (var tile in _manage.AllTilesSnapshot)
        {
            long id = tile.AppId;
            string name = tile.Name;
            string badge = tile.IsFavorite ? $"★ Favorite · AppID {id}" : $"Steam Library · AppID {id}";
            items.Add(new CommandPaletteEntry("Library", name, badge, "🎯", () => OpenGameDetailRequested?.Invoke(id)));
        }

        // Local / Saved games
        foreach (var saved in _settings.GetSavedRepacks())
        {
            var entry = saved;
            items.Add(new CommandPaletteEntry("Library", entry.Title, $"{entry.SourceName} · {entry.PlaytimeLabel}", "🕹", () => OpenSavedGameRequested?.Invoke(entry)));
        }

        // Themes
        foreach (var theme in _themes.GetAllThemes())
        {
            string themeId = theme.Id;
            items.Add(new CommandPaletteEntry("Theme", $"Switch Theme: {theme.Name}", theme.Description, "🎨", () =>
            {
                _settings.ThemePresetId = themeId;
                _settings.AccentColorOverride = null;
                _settings.SecondaryAccentOverride = null;
                _settings.BackgroundOverride = null;
                _settings.SidebarOverride = null;
                _settings.SurfaceOverride = null;
                _themes.ApplyCurrentTheme(System.Windows.Application.Current?.MainWindow);
            }));
        }

        _allEntries = items;
    }

    private void RebuildResults()
    {
        string q = Query.Trim();
        Results.Clear();

        IEnumerable<CommandPaletteEntry> matches;
        if (string.IsNullOrEmpty(q))
        {
            matches = _allEntries.Take(14);
        }
        else
        {
            matches = _allEntries
                .Select(e => (Entry: e, Score: ScoreMatch(e, q)))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .Take(16)
                .Select(x => x.Entry);
        }

        foreach (var m in matches) Results.Add(m);
        SelectedIndex = 0;
    }

    internal static int ScoreMatch(CommandPaletteEntry entry, string query)
    {
        if (entry.Title.Equals(query, StringComparison.OrdinalIgnoreCase)) return 1000;
        if (entry.Title.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 700;
        if (entry.Title.Contains(query, StringComparison.OrdinalIgnoreCase)) return 500;
        if (entry.Category.Contains(query, StringComparison.OrdinalIgnoreCase)) return 300;
        if (entry.Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase)) return 250;

        // Lightweight subsequence fuzzy match
        int qi = 0;
        string hay = entry.Title;
        for (int i = 0; i < hay.Length && qi < query.Length; i++)
        {
            if (char.ToLowerInvariant(hay[i]) == char.ToLowerInvariant(query[qi]))
                qi++;
        }
        return qi == query.Length ? 150 : 0;
    }
}
