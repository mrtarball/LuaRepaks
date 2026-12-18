using System.IO;
using System.Windows.Media;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;
using Xunit;

namespace LuaToolsGui.Tests;

public class LuaRepaksFeatureTests
{
    private const string SampleFitGirlPostHtml = """
        <h3><span style="color: #339966;">#7016</span> <strong>Red Dead Redemption 2 <span style="color: #808080;">v1.0.1491.50</span></strong></h3>
        <p><a target="_blank" href="https://en.riotpixels.com/games/rdr2/"><img class="alignleft" width="150" src="https://i7.imageban.ru/out/2026/07/26/cover.jpg" /></a><br />
        Genres/Tags: <a href="https://fitgirl-repacks.site/tag/action/">Action</a>, <a href="https://fitgirl-repacks.site/tag/open-world/">Open World</a>, <a href="https://fitgirl-repacks.site/tag/rpg/">RPG</a><br />
        Companies: <strong>Rockstar Games</strong><br />
        Languages: <strong>ENG/MULTI13</strong><br />
        Original Size: <strong>119.5 GB</strong><br />
        Repack Size: <strong>from 66.3 GB</strong></p>
        <h3>Download Mirrors (Direct Links)</h3>
        <ul>
          <li><a href="https://datanodes.to/abc/rdr2.rar" target="_blank" rel="noopener">Filehoster: DataNodes</a></li>
          <li><a href="https://fuckingfast.co/xyz#rdr2.rar" target="_blank" rel="noopener">Filehoster: FuckingFast</a></li>
          <li><a href="https://multiup.io/download/123/rdr2.rar" target="_blank" rel="noopener">Filehoster: MultiUpload</a></li>
        </ul>
        <h3>Download Mirrors (Torrent)</h3>
        <ul>
          <li><a href="https://1337x.to/torrent/12345/rdr2/">1337x</a> | [<a href="magnet:?xt=urn:btih:AABBCCDD11223344&#038;dn=RDR2&#038;tr=udp%3A%2F%2Ftracker.opentrackr.org%3A1337">magnet</a>] [<a href="https://paste.fitgirl-repacks.site/?deadbeef#key" target="_blank" rel="noopener">.torrent file only</a>]</li>
          <li><a href="https://rutor.info/torrent/999/rdr2">RuTor</a> [<a href="magnet:?xt=urn:btih:11223344AABBCCDD&#038;dn=rutor_RDR2">magnet</a>]</li>
        </ul>
        <h3>Screenshots (Click to enlarge)</h3>
        <p><img src="https://s01.riotpixels.net/data/11/22/shot1.jpg.240p.jpg"><img src="https://s01.riotpixels.net/data/33/44/shot2.jpg.240p.jpg"></p>
        <h3>Repack Features</h3>
        <ul>
          <li>Based on Rockstar release</li>
          <li>100% Lossless &amp; MD5 Perfect</li>
        </ul>
        """;

    [Fact]
    public void FitGirlHtmlParser_ExtractsMetadataMagnetsTorrentAndDirectMirrors()
    {
        var repack = FitGirlHtmlParser.ParsePost(
            id: 84773,
            rawTitle: "Red Dead Redemption 2 &#8211; v1.0.1491.50 + Bonus Content",
            pageUrl: "https://fitgirl-repacks.site/red-dead-redemption-2/",
            slug: "red-dead-redemption-2",
            publishedAt: new DateTime(2026, 12, 1),
            htmlContent: SampleFitGirlPostHtml,
            categoryIds: [5, 45]);

        Assert.Equal("Red Dead Redemption 2 – v1.0.1491.50 + Bonus Content", repack.Title);
        Assert.Equal("Red Dead Redemption 2", repack.CleanTitle);
        Assert.Equal("7016", repack.RepackNumber);
        Assert.Equal("v1.0.1491.50", repack.Version);
        Assert.Equal("https://i7.imageban.ru/out/2026/07/26/cover.jpg", repack.CoverUrl);
        Assert.Equal(["Action", "Open World", "RPG"], repack.Genres);
        Assert.Equal("Rockstar Games", repack.Companies);
        Assert.Equal("ENG/MULTI13", repack.Languages);
        Assert.Equal("119.5 GB", repack.OriginalSize);
        Assert.Equal("from 66.3 GB", repack.RepackSize);
        Assert.Equal(119.5, repack.OriginalSizeGb);
        Assert.Equal(66.3, repack.RepackSizeGb);
        Assert.Equal("Pink Paw", repack.CategoryBadge);

        // Magnets properly HTML-decoded (&#038; -> &) with tracker labels
        Assert.Equal(2, repack.Magnets.Count);
        Assert.Equal("1337x", repack.Magnets[0].Host);
        Assert.Contains("&dn=RDR2&tr=", repack.Magnets[0].Url);
        Assert.DoesNotContain("&#038;", repack.Magnets[0].Url);
        Assert.Equal("RuTor", repack.Magnets[1].Host);

        // .torrent file only link extracted
        Assert.Single(repack.TorrentLinks);
        Assert.Equal("https://paste.fitgirl-repacks.site/?deadbeef#key", repack.PrimaryTorrent);

        // Direct mirrors extracted
        Assert.Equal(3, repack.DirectMirrors.Count);
        Assert.Contains(repack.DirectMirrors, m => m.Host == "FuckingFast");
        Assert.Contains(repack.DirectMirrors, m => m.Host == "DataNodes");
        Assert.Contains(repack.DirectMirrors, m => m.Host == "MultiUpload");

        // Screenshots & features extracted
        Assert.Equal(2, repack.Screenshots.Count);
        Assert.Equal(2, repack.Features.Count);
        Assert.Contains("100% Lossless & MD5 Perfect", repack.Features);
    }

    [Theory]
    [InlineData("45.2 GB", 45.2)]
    [InlineData("from 1.5 GB", 1.5)]
    [InlineData("512 MB", 0.5)]
    [InlineData("1.5 TB", 1536.0)]
    [InlineData("unknown", null)]
    public void FitGirlHtmlParser_ParseSizeGb_HandlesUnits(string input, double? expected)
    {
        double? actual = FitGirlHtmlParser.ParseSizeGb(input);
        if (expected is null) Assert.Null(actual);
        else Assert.Equal(expected.Value, actual!.Value, precision: 3);
    }

    [Fact]
    public void FitGirlService_NormalizesAndStripsUrls_ForBlazturkApiCompatibility()
    {
        string normalized = FitGirlService.NormalizePageUrl("fitgirl-repacks.site/red-dead-redemption-2/");
        Assert.Equal("https://fitgirl-repacks.site/red-dead-redemption-2/", normalized);
        Assert.Equal("fitgirl-repacks.site/red-dead-redemption-2/", FitGirlService.StripScheme(normalized));
        Assert.True(FitGirlService.IsFitGirlUrl("https://fitgirl-repacks.site/elden-ring/"));
        Assert.False(FitGirlService.IsFitGirlUrl("https://store.steampowered.com/app/1245620/"));
    }

    [Fact]
    public void CustomRepackSourceService_ParsesHydraCompatibleJsonFeed()
    {
        string json = """
        {
          "name": "Community Repacks",
          "downloads": [
            {
              "title": "Hollow Knight: Silksong - v1.0",
              "uris": [
                "magnet:?xt=urn:btih:1234567890ABCDEF",
                "https://mirror.example.com/silksong.torrent",
                "https://fuckingfast.co/silksong"
              ],
              "uploadDate": "2026-10-05",
              "fileSize": "4.2 GB"
            }
          ]
        }
        """;

        var parsed = CustomRepackSourceService.ParseHydraSourceJson(json, "Fallback", "https://example.com/feed.json");
        Assert.NotNull(parsed);
        Assert.Equal("Community Repacks", parsed!.Value.SourceName);
        Assert.Single(parsed.Value.Items);

        var item = parsed.Value.Items[0];
        Assert.Equal("Hollow Knight: Silksong", item.CleanTitle);
        Assert.Equal(4.2, item.RepackSizeGb);
        Assert.Single(item.Magnets);
        Assert.Single(item.TorrentLinks);
        Assert.Single(item.DirectMirrors);
        Assert.True(item.IsCustomSource);
    }

    [Fact]
    public void ThemeService_BuiltInPresets_LeavePurpleThemeBehind()
    {
        Assert.True(ThemeService.BuiltInPresets.Count >= 7);
        Assert.Equal("hydra-obsidian", ThemeService.BuiltInPresets[0].Id);
        Assert.Equal("#F4F4F5", ThemeService.BuiltInPresets[0].Accent);

        foreach (var preset in ThemeService.BuiltInPresets)
        {
            Assert.True(ThemeService.IsValidHex(preset.AppBackground));
            Assert.True(ThemeService.IsValidHex(preset.SidebarBackground));
            Assert.True(ThemeService.IsValidHex(preset.Surface));
            Assert.True(ThemeService.IsValidHex(preset.Accent));
            Assert.DoesNotContain("a78bfa", preset.Accent, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("7c3aed", preset.Accent, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal("#09090B", ThemeService.GetContrastingForeground("#F4F4F5"));
        Assert.Equal("#FFFFFF", ThemeService.GetContrastingForeground("#EF4444"));
    }

    [Theory]
    [InlineData("luarepaks://install/1245620", "install", 1245620L, false)]
    [InlineData("luarepaks://install/silent/1091500", "install", 1091500L, true)]
    [InlineData("luatools://manage/730", "manage", 730L, false)]
    [InlineData("luarepaks://fix/1174180", "fix", 1174180L, false)]
    [InlineData("https://example.com/123", null, null, false)]
    public void ProtocolService_SupportsBothLuaRepaksAndLegacyLuaToolsSchemes(
        string url, string? expectedAction, long? expectedAppId, bool expectedSilent)
    {
        var (action, appId, silent) = ProtocolService.Parse(url);
        Assert.Equal(expectedAction, action);
        Assert.Equal(expectedAppId, appId);
        Assert.Equal(expectedSilent, silent);
    }

    [Fact]
    public void ThemeService_HsvRoundTrip_ContrastAndShareableCodeWork()
    {
        // HSV <-> RGB round-trip
        Color emerald = Color.FromRgb(0x10, 0xB9, 0x81);
        var (h, s, v) = ThemeService.RgbToHsv(emerald);
        Color roundTripped = ThemeService.HsvToRgb(h, s, v);
        Assert.InRange(Math.Abs(emerald.R - roundTripped.R), 0, 1);
        Assert.InRange(Math.Abs(emerald.G - roundTripped.G), 0, 1);
        Assert.InRange(Math.Abs(emerald.B - roundTripped.B), 0, 1);

        // WCAG 2.1 contrast ratio sanity
        double whiteOnBlack = ThemeService.ComputeContrastRatio("#FFFFFF", "#000000");
        Assert.Equal(21.0, whiteOnBlack, precision: 1);
        double emeraldOnDark = ThemeService.ComputeContrastRatio("#10B981", "#18181B");
        Assert.True(emeraldOnDark >= 4.5);

        // Shareable code round-trip
        var sample = ThemeService.BuiltInPresets[1].Clone("", "Test Emerald Share");
        string code = ThemeService.EncodeShareableThemeCode(sample);
        Assert.StartsWith(ThemeService.ShareableThemePrefix, code);
        string decodedJson = System.Text.Encoding.UTF8.GetString(
            Convert.FromBase64String(code[ThemeService.ShareableThemePrefix.Length..]));
        Assert.Contains("Test Emerald Share", decodedJson);
        Assert.Contains("#10B981", decodedJson);
    }

    [Fact]
    public async Task SaveBackupService_CreatesListsRestoresAndDeletesSnapshots()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "LuaRepaks_SaveTest_" + Guid.NewGuid().ToString("N")[..8]);
        string saveDir = Path.Combine(tempRoot, "game_saves");
        string backupRoot = Path.Combine(tempRoot, "backups");
        Directory.CreateDirectory(saveDir);

        try
        {
            string slotFile = Path.Combine(saveDir, "slot1.sav");
            File.WriteAllText(slotFile, "ORIGINAL_SAVE_STATE_42");

            var settings = new SettingsService();
            var steam = new SteamService(settings);
            var diag = new DiagnosticsLogService();
            var svc = new SaveBackupService(settings, steam, diag);

            var (ok, _, snap) = await svc.CreateBackupAsync("steam:999999", "Test RPG", saveDir, backupRoot);
            Assert.True(ok);
            Assert.NotNull(snap);
            Assert.True(File.Exists(snap!.ZipPath));

            var listed = svc.ListBackups("steam:999999", backupRoot);
            Assert.Single(listed);
            Assert.Equal("Test RPG", listed[0].GameTitle);

            // Overwrite save file, then restore snapshot and confirm original contents return
            File.WriteAllText(slotFile, "CORRUPTED_SAVE");
            var (restored, _) = await svc.RestoreBackupAsync(listed[0]);
            Assert.True(restored);
            Assert.Equal("ORIGINAL_SAVE_STATE_42", File.ReadAllText(slotFile));

            // Delete snapshot cleanly
            Assert.True(svc.DeleteBackup(listed[0]));
            Assert.Empty(svc.ListBackups("steam:999999", backupRoot));
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public void PlaytimeTrackerService_PicksPlayableExeAndIgnoresUtilities()
    {
        Assert.True(PlaytimeTrackerService.IsIgnoredExecutable("unins000.exe"));
        Assert.True(PlaytimeTrackerService.IsIgnoredExecutable("setup.exe"));
        Assert.True(PlaytimeTrackerService.IsIgnoredExecutable("UnityCrashHandler64.exe"));
        Assert.True(PlaytimeTrackerService.IsIgnoredExecutable("vcredist_x64.exe"));
        Assert.False(PlaytimeTrackerService.IsIgnoredExecutable("Cyberpunk2077.exe"));

        string tempRoot = Path.Combine(Path.GetTempPath(), "LuaRepaks_ScanTest_" + Guid.NewGuid().ToString("N")[..8]);
        string gameDir = Path.Combine(tempRoot, "Hades II");
        Directory.CreateDirectory(gameDir);
        try
        {
            File.WriteAllBytes(Path.Combine(gameDir, "unins000.exe"), new byte[4096]);
            File.WriteAllBytes(Path.Combine(gameDir, "UnityCrashHandler64.exe"), new byte[4096]);
            File.WriteAllBytes(Path.Combine(gameDir, "Hades2.exe"), new byte[8192]);

            string? picked = PlaytimeTrackerService.PickBestGameExecutable(gameDir);
            Assert.NotNull(picked);
            Assert.Equal("Hades2.exe", Path.GetFileName(picked));
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public void CommandPalette_FuzzyScoringRanksMatchesPredictably()
    {
        var exact = new CommandPaletteEntry("Library", "Elden Ring", "Steam", "🎯", () => { });
        var subseq = new CommandPaletteEntry("Library", "Elder Scrolls", "Steam", "🎯", () => { });
        var unrelated = new CommandPaletteEntry("Action", "Restart Steam", "Action", "⚡", () => { });

        int sExact = CommandPaletteViewModel.ScoreMatch(exact, "Elden Ring");
        int sPrefix = CommandPaletteViewModel.ScoreMatch(exact, "Elden");
        int sFuzzy = CommandPaletteViewModel.ScoreMatch(exact, "erng");
        int sNone = CommandPaletteViewModel.ScoreMatch(unrelated, "elden");

        Assert.True(sExact > sPrefix);
        Assert.True(sPrefix > sFuzzy);
        Assert.True(sFuzzy > 0);
        Assert.Equal(0, sNone);
        Assert.True(CommandPaletteViewModel.ScoreMatch(subseq, "escr") > 0);
    }

    [Fact]
    public void DiagnosticsLogService_EnforcesRingBufferCapAndExports()
    {
        var diag = new DiagnosticsLogService();
        for (int i = 0; i < 550; i++)
            diag.Info("Test", $"Message #{i}");

        string exported = diag.ExportAllText();
        int lineCount = exported.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        Assert.Equal(500, lineCount);
        Assert.Contains("Message #549", exported);

        diag.Clear();
        Assert.Equal("", diag.ExportAllText());
    }

    [Fact]
    public void GameUserMeta_FormatsPlaytimeLabelsCleanly()
    {
        Assert.Equal("0 minutes", new GameUserMeta { PlaytimeMinutes = 0 }.PlaytimeLabel);
        Assert.Equal("42 min", new GameUserMeta { PlaytimeMinutes = 42 }.PlaytimeLabel);
        Assert.Equal("2.5 hrs", new GameUserMeta { PlaytimeMinutes = 150 }.PlaytimeLabel);
    }

    [Fact]
    public void ConsoleAudioService_SynthesizesValidNonSilentStereoWaveforms()
    {
        float[][] clips =
        [
            ConsoleAudioService.SynthesizeIntroChord(),
            ConsoleAudioService.SynthesizeNavTick(1.04f, 0.24f),
            ConsoleAudioService.SynthesizeShelfSwitch(ascending: true),
            ConsoleAudioService.SynthesizeConfirmChime(),
            ConsoleAudioService.SynthesizeCancelCue(),
            ConsoleAudioService.SynthesizeFavoriteCue(on: true),
            ConsoleAudioService.SynthesizeSurpriseArpeggio(),
            ConsoleAudioService.SynthesizeAmbientPadLoop(),
        ];

        foreach (var clip in clips)
        {
            Assert.True(clip.Length > 2000 && clip.Length % 2 == 0);
            float peak = 0f;
            foreach (float s in clip)
            {
                Assert.True(float.IsFinite(s));
                float a = MathF.Abs(s);
                if (a > peak) peak = a;
            }
            Assert.InRange(peak, 0.05f, 3.0f);
        }
    }

    [Fact]
    public void RoundedClipHelper_BuildsFrozenUniformAndPerCornerGeometries()
    {
        var uniform = RoundedClipHelper.CreateRoundedClipGeometry(0, 0, 200, 300, 10, 10, 10, 10);
        Assert.IsType<RectangleGeometry>(uniform);
        Assert.True(uniform.IsFrozen);
        Assert.Equal(200, uniform.Bounds.Width, precision: 2);
        Assert.Equal(300, uniform.Bounds.Height, precision: 2);

        var topOnly = RoundedClipHelper.CreateRoundedClipGeometry(0, 0, 240, 140, 10, 10, 0, 0);
        Assert.IsType<StreamGeometry>(topOnly);
        Assert.True(topOnly.IsFrozen);
        Assert.Equal(240, topOnly.Bounds.Width, precision: 1);
        Assert.Equal(140, topOnly.Bounds.Height, precision: 1);
    }

    [Fact]
    public void Converters_ReturnCachedFrozenBrushes()
    {
        var hexConv = new HexToBrushConverter();
        var b1 = Assert.IsType<SolidColorBrush>(hexConv.Convert("#10B981", typeof(Brush), null, System.Globalization.CultureInfo.InvariantCulture));
        var b2 = Assert.IsType<SolidColorBrush>(hexConv.Convert("#10b981", typeof(Brush), null, System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(b1.IsFrozen);
        Assert.Same(b1, b2);

        var statusConv = new StatusToBrushConverter();
        var avail = Assert.IsType<SolidColorBrush>(statusConv.Convert("available", typeof(Brush), null, System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(avail.IsFrozen);
    }

    [Fact]
    public void ComputeStPluginFingerprint_StableUntilFilesChange()
    {
        string dir = Path.Combine(Path.GetTempPath(), "luarepaks-fp-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            string f1 = Path.Combine(dir, "1245620.lua");
            File.WriteAllText(f1, "addappid(1245620)");

            string fp1 = ManageViewModel.ComputeStPluginFingerprint(dir);
            string fp2 = ManageViewModel.ComputeStPluginFingerprint(dir);
            Assert.Equal(fp1, fp2);

            string f2 = Path.Combine(dir, "730.lua");
            File.WriteAllText(f2, "addappid(730)");
            string fp3 = ManageViewModel.ComputeStPluginFingerprint(dir);
            Assert.NotEqual(fp1, fp3);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }
}
