using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using LuaToolsGui.Models;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace LuaToolsGui.Services;

/// <summary>
/// Manages LuaRepaks's Hydra-inspired dark themes, custom user themes, live accent overrides,
/// corner radii, UI density, typography scale, and window backdrop styling.
/// </summary>
public class ThemeService
{
    private readonly SettingsService _settings;

    public static string CustomThemesDir => AppPaths.ThemesDir;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>Curated non-purple Hydra-inspired built-in presets.</summary>
    public static readonly IReadOnlyList<ThemeDefinition> BuiltInPresets =
    [
        new()
        {
            Id = "hydra-obsidian",
            Name = "Hydra Obsidian",
            Description = "Matte obsidian charcoal with crisp platinum-white accents (Hydra default).",
            IsBuiltIn = true,
            AppBackground = "#121214",
            SidebarBackground = "#0C0C0E",
            TitleBarBackground = "#0C0C0E",
            Surface = "#18181B",
            SurfaceHover = "#222227",
            SurfaceElevated = "#1D1D22",
            InputBackground = "#131316",
            BorderSubtle = "#26262C",
            BorderHover = "#3D3D47",
            TextPrimary = "#F4F4F5",
            TextSecondary = "#A1A1AA",
            TextMuted = "#71717A",
            Accent = "#F4F4F5",
            AccentHover = "#FFFFFF",
            AccentForeground = "#09090B",
            SecondaryAccent = "#10B981",
        },
        new()
        {
            Id = "emerald-noir",
            Name = "Emerald Noir",
            Description = "Deep carbon dark with razor-sharp emerald accents.",
            IsBuiltIn = true,
            AppBackground = "#0E1110",
            SidebarBackground = "#090B0A",
            TitleBarBackground = "#090B0A",
            Surface = "#141917",
            SurfaceHover = "#1C2421",
            SurfaceElevated = "#19201D",
            InputBackground = "#101412",
            BorderSubtle = "#222C28",
            BorderHover = "#33443D",
            TextPrimary = "#F2F7F5",
            TextSecondary = "#9CAEA7",
            TextMuted = "#687A73",
            Accent = "#10B981",
            AccentHover = "#34D399",
            AccentForeground = "#042016",
            SecondaryAccent = "#34D399",
        },
        new()
        {
            Id = "midnight-oled",
            Name = "Midnight OLED",
            Description = "True pitch-black OLED panels with crisp arctic cyan highlights.",
            IsBuiltIn = true,
            AppBackground = "#050507",
            SidebarBackground = "#000000",
            TitleBarBackground = "#000000",
            Surface = "#0E0F12",
            SurfaceHover = "#16181E",
            SurfaceElevated = "#13151B",
            InputBackground = "#090A0D",
            BorderSubtle = "#1E222A",
            BorderHover = "#313845",
            TextPrimary = "#F8FAFC",
            TextSecondary = "#94A3B8",
            TextMuted = "#64748B",
            Accent = "#06B6D4",
            AccentHover = "#22D3EE",
            AccentForeground = "#041A20",
            SecondaryAccent = "#38BDF8",
        },
        new()
        {
            Id = "cyber-slate",
            Name = "Cyber Slate",
            Description = "Cool aerospace gunmetal paired with electric ice blue.",
            IsBuiltIn = true,
            AppBackground = "#0F141D",
            SidebarBackground = "#0A0E14",
            TitleBarBackground = "#0A0E14",
            Surface = "#161D29",
            SurfaceHover = "#1E2737",
            SurfaceElevated = "#1B2331",
            InputBackground = "#111722",
            BorderSubtle = "#253145",
            BorderHover = "#384B68",
            TextPrimary = "#F1F5F9",
            TextSecondary = "#94A3B8",
            TextMuted = "#64748B",
            Accent = "#38BDF8",
            AccentHover = "#7DD3FC",
            AccentForeground = "#061926",
            SecondaryAccent = "#2DD4BF",
        },
        new()
        {
            Id = "crimson-forge",
            Name = "Crimson Forge",
            Description = "Smoked basalt charcoal forged with aggressive crimson accents.",
            IsBuiltIn = true,
            AppBackground = "#120F10",
            SidebarBackground = "#0B090A",
            TitleBarBackground = "#0B090A",
            Surface = "#1B1617",
            SurfaceHover = "#251E20",
            SurfaceElevated = "#201A1B",
            InputBackground = "#141011",
            BorderSubtle = "#2D2326",
            BorderHover = "#45353A",
            TextPrimary = "#FAF5F5",
            TextSecondary = "#B0A0A3",
            TextMuted = "#7A6A6E",
            Accent = "#EF4444",
            AccentHover = "#F87171",
            AccentForeground = "#FFFFFF",
            SecondaryAccent = "#F97316",
        },
        new()
        {
            Id = "amber-terminal",
            Name = "Amber Terminal",
            Description = "Warm studio charcoal with high-contrast gold & amber instrumentation.",
            IsBuiltIn = true,
            AppBackground = "#141210",
            SidebarBackground = "#0D0B0A",
            TitleBarBackground = "#0D0B0A",
            Surface = "#1C1916",
            SurfaceHover = "#26221E",
            SurfaceElevated = "#211E1A",
            InputBackground = "#151310",
            BorderSubtle = "#2E2923",
            BorderHover = "#463E35",
            TextPrimary = "#FAF8F5",
            TextSecondary = "#B0A79E",
            TextMuted = "#7C746C",
            Accent = "#F59E0B",
            AccentHover = "#FBBF24",
            AccentForeground = "#1A1002",
            SecondaryAccent = "#10B981",
        },
        new()
        {
            Id = "frost-graphite",
            Name = "Frost Graphite",
            Description = "Soft neutral graphite with clean cobalt-steel highlights.",
            IsBuiltIn = true,
            AppBackground = "#17191E",
            SidebarBackground = "#111317",
            TitleBarBackground = "#111317",
            Surface = "#1F2229",
            SurfaceHover = "#282C35",
            SurfaceElevated = "#242830",
            InputBackground = "#17191F",
            BorderSubtle = "#2E333E",
            BorderHover = "#434A59",
            TextPrimary = "#F3F4F6",
            TextSecondary = "#9CA3AF",
            TextMuted = "#6B7280",
            Accent = "#60A5FA",
            AccentHover = "#93C5FD",
            AccentForeground = "#081426",
            SecondaryAccent = "#34D399",
        },
    ];

    public static readonly IReadOnlyList<AccentSwatch> AccentSwatches =
    [
        new("Platinum", "#F4F4F5", "#09090B"),
        new("Emerald",  "#10B981", "#042016"),
        new("Cyan",     "#06B6D4", "#041A20"),
        new("Sky",      "#38BDF8", "#061926"),
        new("Cobalt",   "#3B82F6", "#FFFFFF"),
        new("Amber",    "#F59E0B", "#1A1002"),
        new("Coral",    "#F97316", "#FFFFFF"),
        new("Crimson",  "#EF4444", "#FFFFFF"),
        new("Rose",     "#F43F5E", "#FFFFFF"),
        new("Lime",     "#84CC16", "#0D1A02"),
    ];

    public event Action? ThemeApplied;

    public ThemeService(SettingsService settings)
    {
        _settings = settings;
    }

    public List<ThemeDefinition> GetAllThemes()
    {
        var list = BuiltInPresets.Select(p => p.Clone(p.Id, p.Name)).ToList();
        foreach (var t in list) t.IsBuiltIn = true;

        if (Directory.Exists(CustomThemesDir))
        {
            foreach (string file in Directory.EnumerateFiles(CustomThemesDir, "*.json").OrderBy(f => f))
            {
                try
                {
                    var loaded = JsonSerializer.Deserialize<ThemeDefinition>(File.ReadAllText(file), JsonOpts);
                    if (loaded is not null && !string.IsNullOrWhiteSpace(loaded.Name))
                    {
                        loaded.IsBuiltIn = false;
                        if (string.IsNullOrWhiteSpace(loaded.Id))
                            loaded.Id = Path.GetFileNameWithoutExtension(file);
                        list.Add(loaded);
                    }
                }
                catch { /* skip corrupt custom theme file */ }
            }
        }
        return list;
    }

    public ThemeDefinition ResolveEffectiveTheme()
    {
        var all = GetAllThemes();
        var baseTheme = all.FirstOrDefault(t => string.Equals(t.Id, _settings.ThemePresetId, StringComparison.OrdinalIgnoreCase))
                        ?? BuiltInPresets[0];

        var effective = baseTheme.Clone(baseTheme.Id, baseTheme.Name);
        effective.IsBuiltIn = baseTheme.IsBuiltIn;

        if (IsValidHex(_settings.AccentColorOverride))
        {
            effective.Accent = _settings.AccentColorOverride!;
            effective.AccentHover = LightenHex(effective.Accent, 0.12);
            effective.AccentForeground = GetContrastingForeground(effective.Accent);
        }
        if (IsValidHex(_settings.SecondaryAccentOverride))
            effective.SecondaryAccent = _settings.SecondaryAccentOverride!;
        if (IsValidHex(_settings.BackgroundOverride))
            effective.AppBackground = _settings.BackgroundOverride!;
        if (IsValidHex(_settings.SidebarOverride))
        {
            effective.SidebarBackground = _settings.SidebarOverride!;
            effective.TitleBarBackground = _settings.SidebarOverride!;
        }
        if (IsValidHex(_settings.SurfaceOverride))
        {
            effective.Surface = _settings.SurfaceOverride!;
            effective.SurfaceHover = LightenHex(effective.Surface, 0.06);
            effective.SurfaceElevated = LightenHex(effective.Surface, 0.04);
        }

        return effective;
    }

    public ThemeDefinition SaveCustomTheme(ThemeDefinition theme)
    {
        Directory.CreateDirectory(CustomThemesDir);
        theme.IsBuiltIn = false;
        if (string.IsNullOrWhiteSpace(theme.Id) || BuiltInPresets.Any(p => p.Id == theme.Id))
        {
            string slug = SanitizeId(theme.Name);
            theme.Id = $"custom-{slug}-{Guid.NewGuid().ToString("N")[..4]}";
        }
        string path = Path.Combine(CustomThemesDir, $"{theme.Id}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(theme, JsonOpts));
        return theme;
    }

    public bool DeleteCustomTheme(string id)
    {
        if (BuiltInPresets.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)))
            return false;
        string path = Path.Combine(CustomThemesDir, $"{id}.json");
        try
        {
            if (File.Exists(path)) File.Delete(path);
            if (string.Equals(_settings.ThemePresetId, id, StringComparison.OrdinalIgnoreCase))
                _settings.ThemePresetId = "hydra-obsidian";
            ApplyCurrentTheme();
            return true;
        }
        catch { return false; }
    }

    public ThemeDefinition? ImportCustomTheme(string json)
    {
        try
        {
            var theme = JsonSerializer.Deserialize<ThemeDefinition>(json, JsonOpts);
            if (theme is null || string.IsNullOrWhiteSpace(theme.Name)) return null;
            if (!IsValidHex(theme.AppBackground) || !IsValidHex(theme.Accent)) return null;
            theme.Id = ""; // assign a safe unique custom id
            return SaveCustomTheme(theme);
        }
        catch { return null; }
    }

    /// <summary>Push all dynamic brushes, corner radii, typography scale, density, and WPF-UI accents live.</summary>
    public void ApplyCurrentTheme(Window? targetWindow = null)
    {
        var theme = ResolveEffectiveTheme();

        var app = Application.Current;
        if (app is null) return;

        void ApplyOnUi()
        {
            var res = app.Resources;

            Color bg = ParseColor(theme.AppBackground, "#121214");
            Color sidebar = ParseColor(theme.SidebarBackground, "#0C0C0E");
            Color titleBar = ParseColor(theme.TitleBarBackground, "#0C0C0E");
            Color surface = ParseColor(theme.Surface, "#18181B");
            Color surfaceHover = ParseColor(theme.SurfaceHover, "#222227");
            Color surfaceElevated = ParseColor(theme.SurfaceElevated, "#1D1D22");
            Color inputBg = ParseColor(theme.InputBackground, "#131316");
            Color borderSubtle = ParseColor(theme.BorderSubtle, "#26262C");
            Color borderHover = ParseColor(theme.BorderHover, "#3D3D47");
            Color textPrimary = ParseColor(theme.TextPrimary, "#F4F4F5");
            Color textSecondary = ParseColor(theme.TextSecondary, "#A1A1AA");
            Color textMuted = ParseColor(theme.TextMuted, "#71717A");
            Color accent = ParseColor(theme.Accent, "#F4F4F5");
            Color accentHover = ParseColor(theme.AccentHover, "#FFFFFF");
            Color accentFg = ParseColor(theme.AccentForeground, "#09090B");
            Color secondary = ParseColor(theme.SecondaryAccent, "#10B981");

            // Core LuaRepaks dynamic tokens
            SetBrush(res, "AppBgBrush", bg);
            SetBrush(res, "SidebarBgBrush", sidebar);
            SetBrush(res, "TitleBarBgBrush", titleBar);
            SetBrush(res, "SurfaceBrush", surface);
            SetBrush(res, "SurfaceHoverBrush", surfaceHover);
            SetBrush(res, "SurfaceElevatedBrush", surfaceElevated);
            SetBrush(res, "InputBgBrush", inputBg);
            SetBrush(res, "BorderSubtleBrush", borderSubtle);
            SetBrush(res, "BorderHoverBrush", borderHover);
            SetBrush(res, "TextPrimaryBrush", textPrimary);
            SetBrush(res, "TextSecondaryBrush", textSecondary);
            SetBrush(res, "TextMutedBrush", textMuted);
            SetBrush(res, "AccentBrush", accent);
            SetBrush(res, "AccentHoverBrush", accentHover);
            SetBrush(res, "AccentForegroundBrush", accentFg);
            SetBrush(res, "SecondaryAccentBrush", secondary);

            // Derived alpha tint & border brushes for badges/pills/chips
            SetBrush(res, "AccentTintBrush", Color.FromArgb(0x22, accent.R, accent.G, accent.B));
            SetBrush(res, "AccentTintStrongBrush", Color.FromArgb(0x38, accent.R, accent.G, accent.B));
            SetBrush(res, "AccentBorderBrush", Color.FromArgb(0x55, accent.R, accent.G, accent.B));
            SetBrush(res, "SecondaryTintBrush", Color.FromArgb(0x22, secondary.R, secondary.G, secondary.B));
            SetBrush(res, "SecondaryBorderBrush", Color.FromArgb(0x55, secondary.R, secondary.G, secondary.B));

            // Keep WPF-UI's own resource keys aligned so native controls (ToggleSwitch, ProgressBar, TextBox,
            // ComboBox, Button Appearance=Primary) inherit the exact Hydra palette with zero purple bleed.
            SetBrush(res, "ApplicationBackgroundBrush", bg);
            SetBrush(res, "CardBackgroundFillColorDefaultBrush", surface);
            SetBrush(res, "CardStrokeColorDefaultBrush", borderSubtle);
            SetBrush(res, "ControlFillColorDefaultBrush", surface);
            SetBrush(res, "ControlFillColorSecondaryBrush", surfaceHover);
            SetBrush(res, "ControlFillColorInputActiveBrush", inputBg);
            SetBrush(res, "ControlStrokeColorDefaultBrush", borderSubtle);
            SetBrush(res, "TextFillColorPrimaryBrush", textPrimary);
            SetBrush(res, "TextFillColorSecondaryBrush", textSecondary);
            SetBrush(res, "TextFillColorTertiaryBrush", textMuted);

            // Sync WPF-UI accent manager (uses secondary accent when primary is near-white so ToggleSwitch/ProgressBar glow nicely,
            // while primary Hydra buttons use AccentBrush + AccentForegroundBrush directly)
            Color wpfUiAccent = IsLightColor(accent) ? secondary : accent;
            try
            {
                ApplicationAccentColorManager.Apply(wpfUiAccent, ApplicationTheme.Dark);
            }
            catch { /* safe in headless/test runs */ }

            // Override primary accent brushes AFTER ApplicationAccentColorManager so buttons match chosen Accent cleanly
            SetBrush(res, "AccentFillColorDefaultBrush", accent);
            SetBrush(res, "AccentFillColorSecondaryBrush", accentHover);
            SetBrush(res, "AccentFillColorTertiaryBrush", Color.FromArgb(0xCC, accent.R, accent.G, accent.B));
            SetBrush(res, "TextOnAccentFillColorPrimaryBrush", accentFg);
            SetBrush(res, "TextOnAccentFillColorSecondaryBrush", accentFg);

            // Corner radii
            int r = _settings.CardCornerRadius;
            res["CardCornerRadius"] = new CornerRadius(r);
            res["CardTopCornerRadius"] = new CornerRadius(r, r, 0, 0);
            res["SmallCornerRadius"] = new CornerRadius(Math.Max(2, r - 2));
            res["PillCornerRadius"] = new CornerRadius(Math.Max(4, r));

            // Typography scaling
            double scale = _settings.FontScalePercent / 100.0;
            res["FontSizeXs"] = Math.Round(10.5 * scale, 1);
            res["FontSizeSm"] = Math.Round(12.0 * scale, 1);
            res["FontSizeBase"] = Math.Round(13.0 * scale, 1);
            res["FontSizeMd"] = Math.Round(14.5 * scale, 1);
            res["FontSizeLg"] = Math.Round(17.0 * scale, 1);
            res["FontSizeXl"] = Math.Round(22.0 * scale, 1);

            // UI Density paddings
            (double padH, double padV, double cardGap) = _settings.UiDensity switch
            {
                "Compact" => (10, 8, 8),
                "Spacious" => (18, 14, 14),
                _ => (14, 11, 10),
            };
            res["CardPadding"] = new Thickness(padH, padV, padH, padV);
            res["SectionGap"] = new Thickness(0, cardGap, 0, 0);

            // Apply backdrop to open FluentWindows
            var backdrop = ParseBackdrop(_settings.WindowBackdrop);
            foreach (Window w in app.Windows)
            {
                if (w is FluentWindow fw)
                {
                    fw.WindowBackdropType = backdrop;
                    fw.Background = backdrop == WindowBackdropType.None
                        ? new SolidColorBrush(bg)
                        : Brushes.Transparent;
                }
            }
            if (targetWindow is FluentWindow tfw)
            {
                tfw.WindowBackdropType = backdrop;
                tfw.Background = backdrop == WindowBackdropType.None
                    ? new SolidColorBrush(bg)
                    : Brushes.Transparent;
            }

            ThemeApplied?.Invoke();
        }

        if (app.Dispatcher.CheckAccess()) ApplyOnUi();
        else app.Dispatcher.Invoke(ApplyOnUi);
    }

    public static WindowBackdropType ParseBackdrop(string mode) => mode switch
    {
        "Mica" => WindowBackdropType.Mica,
        "Acrylic" => WindowBackdropType.Acrylic,
        "Tabbed" => WindowBackdropType.Tabbed,
        _ => WindowBackdropType.None,
    };

    public static bool IsValidHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return false;
        string s = hex.Trim();
        if (!s.StartsWith('#')) return false;
        return (s.Length is 7 or 9) && s[1..].All(Uri.IsHexDigit);
    }

    public static Color ParseColor(string? hex, string fallback)
    {
        try
        {
            if (IsValidHex(hex))
                return (Color)ColorConverter.ConvertFromString(hex!.Trim());
        }
        catch { }
        return (Color)ColorConverter.ConvertFromString(fallback);
    }

    public static bool IsLightColor(Color c)
    {
        double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        return luminance > 0.62;
    }

    public static string GetContrastingForeground(string hex) =>
        IsLightColor(ParseColor(hex, "#F4F4F5")) ? "#09090B" : "#FFFFFF";

    public static string LightenHex(string hex, double amount)
    {
        var c = ParseColor(hex, "#18181B");
        byte r = (byte)Math.Clamp(c.R + (255 - c.R) * amount, 0, 255);
        byte g = (byte)Math.Clamp(c.G + (255 - c.G) * amount, 0, 255);
        byte b = (byte)Math.Clamp(c.B + (255 - c.B) * amount, 0, 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    public const string ShareableThemePrefix = "LUAREPAKS-THEME:";

    /// <summary>Encode a ThemeDefinition into a compact 1-line shareable code.</summary>
    public static string EncodeShareableThemeCode(ThemeDefinition theme)
    {
        string json = JsonSerializer.Serialize(theme, new JsonSerializerOptions { WriteIndented = false });
        string b64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
        return ShareableThemePrefix + b64;
    }

    /// <summary>Decode and import a LUAREPAKS-THEME:... string (or raw theme JSON).</summary>
    public ThemeDefinition? ImportShareableThemeCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string trimmed = raw.Trim();
        if (trimmed.StartsWith(ShareableThemePrefix, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                string b64 = trimmed[ShareableThemePrefix.Length..].Trim();
                string json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                return ImportCustomTheme(json);
            }
            catch { return null; }
        }
        return ImportCustomTheme(trimmed);
    }

    /// <summary>WCAG 2.1 contrast ratio between two hex colors (1.0 to 21.0).</summary>
    public static double ComputeContrastRatio(string hex1, string hex2)
    {
        double l1 = RelativeLuminance(ParseColor(hex1, "#F4F4F5"));
        double l2 = RelativeLuminance(ParseColor(hex2, "#18181B"));
        double lighter = Math.Max(l1, l2);
        double darker = Math.Min(l1, l2);
        return Math.Round((lighter + 0.05) / (darker + 0.05), 2);
    }

    private static double RelativeLuminance(Color c)
    {
        static double Linearize(byte channel)
        {
            double s = channel / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linearize(c.R) + 0.7152 * Linearize(c.G) + 0.0722 * Linearize(c.B);
    }

    public static (double H, double S, double V) RgbToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        double h = 0;
        if (delta > 1e-6)
        {
            if (max == r) h = 60.0 * (((g - b) / delta) % 6.0);
            else if (max == g) h = 60.0 * (((b - r) / delta) + 2.0);
            else h = 60.0 * (((r - g) / delta) + 4.0);
            if (h < 0) h += 360.0;
        }
        double s = max <= 1e-6 ? 0 : delta / max;
        return (h, s, max);
    }

    public static Color HsvToRgb(double h, double s, double v)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);

        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        double m = v - c;

        (double r, double g, double b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };

        return Color.FromRgb(
            (byte)Math.Round(Math.Clamp((r + m) * 255.0, 0, 255)),
            (byte)Math.Round(Math.Clamp((g + m) * 255.0, 0, 255)),
            (byte)Math.Round(Math.Clamp((b + m) * 255.0, 0, 255)));
    }

    private static void SetBrush(ResourceDictionary res, string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        res[key] = brush;
    }

    private static string SanitizeId(string name)
    {
        var chars = name.ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
            .ToArray();
        string s = new string(chars).Trim('-');
        while (s.Contains("--")) s = s.Replace("--", "-");
        return string.IsNullOrEmpty(s) ? "theme" : s[..Math.Min(s.Length, 24)];
    }
}
