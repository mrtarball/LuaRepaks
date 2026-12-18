using System.Text.Json.Serialization;

namespace LuaToolsGui.Models;

/// <summary>
/// Full color &amp; layout palette for a LuaRepaks theme (built-in preset or user-created custom JSON theme).
/// </summary>
public class ThemeDefinition
{
    public string Id { get; set; } = "hydra-obsidian";
    public string Name { get; set; } = "Hydra Obsidian";
    public string Description { get; set; } = "Matte obsidian charcoal with crisp platinum-white Hydra accents.";
    public bool IsBuiltIn { get; set; }

    public string AppBackground { get; set; } = "#121214";
    public string SidebarBackground { get; set; } = "#0D0D0F";
    public string TitleBarBackground { get; set; } = "#0D0D0F";
    public string Surface { get; set; } = "#18181B";
    public string SurfaceHover { get; set; } = "#212126";
    public string SurfaceElevated { get; set; } = "#1C1C21";
    public string InputBackground { get; set; } = "#131316";
    public string BorderSubtle { get; set; } = "#26262C";
    public string BorderHover { get; set; } = "#3B3B45";

    public string TextPrimary { get; set; } = "#F4F4F5";
    public string TextSecondary { get; set; } = "#A1A1AA";
    public string TextMuted { get; set; } = "#71717A";

    public string Accent { get; set; } = "#F4F4F5";
    public string AccentHover { get; set; } = "#FFFFFF";
    public string AccentForeground { get; set; } = "#09090B";
    public string SecondaryAccent { get; set; } = "#10B981";

    public ThemeDefinition Clone(string? newId = null, string? newName = null) => new()
    {
        Id = newId ?? Id,
        Name = newName ?? Name,
        Description = Description,
        IsBuiltIn = false,
        AppBackground = AppBackground,
        SidebarBackground = SidebarBackground,
        TitleBarBackground = TitleBarBackground,
        Surface = Surface,
        SurfaceHover = SurfaceHover,
        SurfaceElevated = SurfaceElevated,
        InputBackground = InputBackground,
        BorderSubtle = BorderSubtle,
        BorderHover = BorderHover,
        TextPrimary = TextPrimary,
        TextSecondary = TextSecondary,
        TextMuted = TextMuted,
        Accent = Accent,
        AccentHover = AccentHover,
        AccentForeground = AccentForeground,
        SecondaryAccent = SecondaryAccent,
    };
}

public record AccentSwatch(string Name, string Hex, string ForegroundHex);

public class CustomRepackSource
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public int ItemCount { get; set; }
    public string? LastSynced { get; set; }
    public string? LastError { get; set; }
}

/// <summary>Per-game user metadata (Favorites, Status, Collections, Custom Art, Save Path, Playtime).</summary>
public class GameUserMeta
{
    public bool IsFavorite { get; set; }
    public string Status { get; set; } = "None"; // "None" | "Playing" | "Backlog" | "Completed" | "Dropped"
    public List<string> Collections { get; set; } = [];
    public string? CustomCoverPath { get; set; }
    public string? CustomSavePath { get; set; }
    public double PlaytimeMinutes { get; set; }
    public DateTime? LastPlayedAt { get; set; }

    [JsonIgnore]
    public string PlaytimeLabel => PlaytimeMinutes switch
    {
        <= 0 => "0 minutes",
        < 60 => $"{Math.Round(PlaytimeMinutes)} min",
        _ => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0} hrs", PlaytimeMinutes / 60.0),
    };
}

/// <summary>A FitGirl repack or locally scanned game saved into the user's Library.</summary>
public class SavedRepackEntry
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string PageUrl { get; set; } = "";
    public string? CoverUrl { get; set; }
    public string? CustomCoverPath { get; set; }
    public string? RepackSize { get; set; }
    public string? OriginalSize { get; set; }
    public string? Version { get; set; }
    public string? MagnetUrl { get; set; }
    public string? TorrentUrl { get; set; }
    public string SourceName { get; set; } = "FitGirl Repacks";
    public List<string> Genres { get; set; } = [];
    public DateTime SavedAt { get; set; } = DateTime.UtcNow;
    public string? LocalExecutablePath { get; set; }
    public string? CustomSavePath { get; set; }
    public bool IsFavorite { get; set; }
    public string Status { get; set; } = "None";
    public List<string> Collections { get; set; } = [];
    public double PlaytimeMinutes { get; set; }
    public DateTime? LastPlayedAt { get; set; }
    public string? AvailableUpdateLabel { get; set; }
    public string? AvailableUpdateUrl { get; set; }

    [JsonIgnore] public bool HasLocalExe => !string.IsNullOrWhiteSpace(LocalExecutablePath);
    [JsonIgnore] public bool HasUpdate => !string.IsNullOrWhiteSpace(AvailableUpdateLabel);
    [JsonIgnore] public string EffectiveCover => !string.IsNullOrWhiteSpace(CustomCoverPath) ? CustomCoverPath! : (CoverUrl ?? "");
    [JsonIgnore]
    public string PlaytimeLabel => PlaytimeMinutes switch
    {
        <= 0 => "0 minutes",
        < 60 => $"{Math.Round(PlaytimeMinutes)} min",
        _ => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0} hrs", PlaytimeMinutes / 60.0),
    };
}

/// <summary>One timestamped save-game backup archive managed by SaveBackupService.</summary>
public sealed record SaveBackupSnapshot(
    string GameKey,
    string GameTitle,
    string ZipPath,
    DateTime CreatedAt,
    long SizeBytes,
    string SourceFolder)
{
    public string CreatedLabel => CreatedAt.ToString("MMM d, yyyy · HH:mm");
    public string SizeLabel => Services.Downloads.ByteFormat.Size(SizeBytes);
}
