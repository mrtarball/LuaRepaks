using System.IO;
using System.Net;
using System.Net.Sockets;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using LuaToolsGui.Services.Torrents;
using MonoTorrent;
using MonoTorrent.Client;
using Xunit;

namespace LuaToolsGui.Tests;

public class BitTorrentClientTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"LuaRepaks_BtTest_{Guid.NewGuid():N}");

    public BitTorrentClientTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
        GC.SuppressFinalize(this);
    }

    // ── Classifier Tests ─────────────────────────────────────────────

    [Theory]
    [InlineData("Game/setup.exe", TorrentFileCategory.Required)]
    [InlineData("Game/fg-01.bin", TorrentFileCategory.Required)]
    [InlineData("Game/fg-02.bin", TorrentFileCategory.Required)]
    [InlineData("Game/Verify BIN files before installation.bat", TorrentFileCategory.Required)]
    [InlineData("Game/MD5/fitgirl-bins.md5", TorrentFileCategory.Required)]
    [InlineData("Game [4K Soundtrack Edition]/fg-01.bin", TorrentFileCategory.Required)]
    [InlineData("Game [4K Soundtrack Edition]/data.pak", TorrentFileCategory.Required)]
    [InlineData("NBA 2K25/fg-optional-french.bin", TorrentFileCategory.OptionalVoicePack)]
    [InlineData("Game HD Deluxe/fg-optional-brazilian.bin", TorrentFileCategory.OptionalVoicePack)]
    [InlineData("Game/fg-selective-english.bin", TorrentFileCategory.OptionalVoicePack)]
    [InlineData("Game/fg-selective-french.bin", TorrentFileCategory.OptionalVoicePack)]
    [InlineData("Game/fg-optional-russian.bin", TorrentFileCategory.OptionalVoicePack)]
    [InlineData("Game/fg-optional-japanese-voices.bin", TorrentFileCategory.OptionalVoicePack)]
    [InlineData("Game/fg-optional-4k-videos.bin", TorrentFileCategory.Optional4kVideos)]
    [InlineData("Game/fg-optional-2k-videos.bin", TorrentFileCategory.Optional4kVideos)]
    [InlineData("Game/fg-optional-hd-textures.bin", TorrentFileCategory.Optional4kVideos)]
    [InlineData("Game/fg-optional-credits.bin", TorrentFileCategory.Optional4kVideos)]
    [InlineData("Game/4K Videos/intro.mp4", TorrentFileCategory.Optional4kVideos)]
    [InlineData("Game/Optional/4K Videos/intro.mp4", TorrentFileCategory.Optional4kVideos)]
    [InlineData("Game/fg-optional-bonus-ost.bin", TorrentFileCategory.OptionalBonusOst)]
    [InlineData("Game/fg-optional-soundtrack-flac.bin", TorrentFileCategory.OptionalBonusOst)]
    [InlineData("Game/Bonus OST/01 Main Theme.flac", TorrentFileCategory.OptionalBonusOst)]
    [InlineData("Game/Digital Extras/Artbook.pdf", TorrentFileCategory.OptionalBonusOst)]
    [InlineData("Game/fg-optional-multiplayer.bin", TorrentFileCategory.OptionalOther)]
    [InlineData("Game/fg-optional-unused-content.bin", TorrentFileCategory.OptionalOther)]
    public void Classifier_IdentifiesFitGirlFilesAccurately(string relativePath, TorrentFileCategory expected)
    {
        Assert.Equal(expected, FitGirlTorrentFileClassifier.Classify(relativePath));
    }

    [Theory]
    [InlineData("fg-selective-english.bin", true)]
    [InlineData("fg-optional-eng-voice.bin", true)]
    [InlineData("fg-selective-french.bin", false)]
    [InlineData("fg-optional-bengali.bin", false)]
    public void Classifier_IsEnglishVoicePack_AvoidsSubstringFalsePositives(string path, bool expected)
    {
        Assert.Equal(expected, FitGirlTorrentFileClassifier.IsEnglishVoicePack(path));
    }

    [Fact]
    public void Classifier_CumulativeSkipPresets_DoNotReEnableOtherSkippedCategories()
    {
        var files = new[]
        {
            "fg-01.bin",
            "fg-selective-english.bin",
            "fg-optional-french.bin",
            "fg-optional-4k-videos.bin",
            "fg-optional-bonus-ost.bin",
        };

        var state = files.ToDictionary(f => f, _ => true);

        foreach (var f in files)
            state[f] = FitGirlTorrentFileClassifier.ShouldSelectForPreset(
                f, FitGirlTorrentFileClassifier.Classify(f), TorrentFileSelectionPreset.Skip4kVideos, state[f]);

        Assert.False(state["fg-optional-4k-videos.bin"]);
        Assert.True(state["fg-optional-french.bin"]);

        foreach (var f in files)
            state[f] = FitGirlTorrentFileClassifier.ShouldSelectForPreset(
                f, FitGirlTorrentFileClassifier.Classify(f), TorrentFileSelectionPreset.SkipVoicePacks, state[f]);

        Assert.False(state["fg-optional-4k-videos.bin"]); // stayed unchecked!
        Assert.False(state["fg-optional-french.bin"]);
        Assert.True(state["fg-selective-english.bin"]);  // English kept!
        Assert.True(state["fg-optional-bonus-ost.bin"]);

        foreach (var f in files)
            state[f] = FitGirlTorrentFileClassifier.ShouldSelectForPreset(
                f, FitGirlTorrentFileClassifier.Classify(f), TorrentFileSelectionPreset.SkipBonusOst, state[f]);

        Assert.True(state["fg-01.bin"]);
        Assert.True(state["fg-selective-english.bin"]);
        Assert.False(state["fg-optional-french.bin"]);
        Assert.False(state["fg-optional-4k-videos.bin"]);
        Assert.False(state["fg-optional-bonus-ost.bin"]);
    }

    // ── Live MonoTorrent Loopback Integration Tests ──────────────────

    [Fact]
    public async Task SelectiveDownload_SkipsOptionalVoice4kAndOst_AndCompletesCore()
    {
        var (seeder, seedPort, torrent, torrentFilePath) = await CreateLocalSeederAsync("FitGirlTestPack", new Dictionary<string, int>
        {
            ["setup.exe"] = 128 * 1024,
            ["fg-01.bin"] = 128 * 1024,
            ["fg-selective-english.bin"] = 128 * 1024,
            ["fg-optional-russian.bin"] = 128 * 1024,
            ["fg-optional-4k-videos.bin"] = 128 * 1024,
            ["fg-optional-bonus-ost.bin"] = 128 * 1024,
        });

        using var _ = seeder;
        using var client = CreateIsolatedClient(out string dlDir);
        await client.StartAsync(CancellationToken.None);

        try
        {
            var item = await client.AddTorrentFileAsync(torrentFilePath, saveDirectory: dlDir, promptFileSelectionOverride: true);

            Assert.Equal(TorrentDownloadState.AwaitingSelection, item.State);
            Assert.True(item.IsFilesExpanded);
            Assert.Equal(6, item.TotalFilesCount);

            await client.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.CoreAndEnglish);
            Assert.Equal(3, item.SelectedFilesCount);
            Assert.True(item.HasSkippedFiles);
            Assert.Equal(3 * 128 * 1024, item.SelectedBytes);
            Assert.Equal(3 * 128 * 1024, item.SkippedBytes);

            await client.ApplyFileSelectionAndStartAsync(item);
            Assert.False(item.IsFilesExpanded);
            await item.Manager!.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{seedPort}")));

            await WaitUntilAsync(() => item.State == TorrentDownloadState.Completed, TimeSpan.FromSeconds(15));

            Assert.Equal(100.0, item.ProgressPercent, precision: 1);
            Assert.Equal(item.SelectedBytes, item.DownloadedBytes);

            string packDir = Path.Combine(dlDir, torrent.Name);
            Assert.True(File.Exists(Path.Combine(packDir, "setup.exe")));
            Assert.True(File.Exists(Path.Combine(packDir, "fg-01.bin")));
            Assert.True(File.Exists(Path.Combine(packDir, "fg-selective-english.bin")));
            Assert.False(File.Exists(Path.Combine(packDir, "fg-optional-russian.bin")));
            Assert.False(File.Exists(Path.Combine(packDir, "fg-optional-4k-videos.bin")));
            Assert.False(File.Exists(Path.Combine(packDir, "fg-optional-bonus-ost.bin")));
        }
        finally
        {
            await client.StopAsync(CancellationToken.None);
            await seeder.StopAllAsync();
        }
    }

    [Fact]
    public async Task LivePeersPauseResumeAndSpeedCaps_WorkAsExpected()
    {
        var (seeder, seedPort, _, torrentFilePath) = await CreateLocalSeederAsync("SpeedPausePack", new Dictionary<string, int>
        {
            ["fg-01.bin"] = 2 * 1024 * 1024,
            ["fg-02.bin"] = 2 * 1024 * 1024,
        });

        using var _ = seeder;
        using var client = CreateIsolatedClient(out string dlDir);
        await client.StartAsync(CancellationToken.None);

        try
        {
            var item = await client.AddTorrentFileAsync(torrentFilePath, saveDirectory: dlDir, promptFileSelectionOverride: true);

            // Set per-torrent speed cap (64 KB/s down, 32 KB/s up) before starting, then let engine logic tick engage the limiter
            await client.SetSpeedLimitsAsync(item, 64, 32);
            Assert.Equal(64, item.DownloadSpeedLimitKBps);
            Assert.Equal(32, item.UploadSpeedLimitKBps);
            Assert.Equal(64 * 1024, item.Manager!.Settings.MaximumDownloadRate);
            Assert.Equal(32 * 1024, item.Manager.Settings.MaximumUploadRate);
            Assert.Contains("64 KB/s", item.SpeedCapSummaryLabel);

            await client.ApplyFileSelectionAndStartAsync(item);
            await Task.Delay(500);

            int maxObservedSeeds = 0;
            int maxObservedPeers = 0;
            item.PropertyChanged += (_, _) =>
            {
                if (item.ConnectedSeeds > maxObservedSeeds) maxObservedSeeds = item.ConnectedSeeds;
                if (item.ConnectedPeers > maxObservedPeers) maxObservedPeers = item.ConnectedPeers;
            };

            await item.Manager.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{seedPort}")));

            // Observe live peer/seeder counts while active
            await WaitUntilAsync(
                () => maxObservedSeeds >= 1 && maxObservedPeers >= 1,
                TimeSpan.FromSeconds(10),
                () => $"State={item.State}, MgrState={item.Manager.State}, Seeds={item.ConnectedSeeds}, Peers={item.ConnectedPeers}, MaxSeeds={maxObservedSeeds}, MaxPeers={maxObservedPeers}, Progress={item.ProgressPercent:0.0}%");
            Assert.Equal(TorrentDownloadState.Downloading, item.State);
            Assert.Contains("Seeds:", item.PeersSummaryLabel);
            Assert.Contains("Peers:", item.PeersSummaryLabel);

            // Pause mid-download
            await client.PauseAsync(item);
            Assert.Equal(TorrentDownloadState.Paused, item.State);
            Assert.Equal(0, item.DownloadRateBytesPerSec);
            Assert.Equal(0, item.ConnectedPeers);

            // Raise cap and Resume
            await client.SetSpeedLimitsAsync(item, 0, 0);
            Assert.Equal("No cap", item.SpeedCapSummaryLabel);
            await client.ResumeAsync(item);
            await item.Manager.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{seedPort}")));

            await WaitUntilAsync(() => item.State == TorrentDownloadState.Completed, TimeSpan.FromSeconds(15));
            Assert.Equal(100.0, item.ProgressPercent, precision: 1);
        }
        finally
        {
            await client.StopAsync(CancellationToken.None);
            await seeder.StopAllAsync();
        }
    }

    [Fact]
    public async Task MagnetLink_ResolvesMetadataAndSupportsSelectiveDownload()
    {
        var (seeder, seedPort, torrent, _) = await CreateLocalSeederAsync("MagnetPack", new Dictionary<string, int>
        {
            ["setup.exe"] = 128 * 1024,
            ["fg-optional-bonus-ost.bin"] = 128 * 1024,
        });

        using var _ = seeder;
        using var client = CreateIsolatedClient(out string dlDir);
        await client.StartAsync(CancellationToken.None);

        try
        {
            var magnet = new MagnetLink(torrent.InfoHashes, torrent.Name);
            var item = await client.AddMagnetAsync(magnet.ToV1String(), saveDirectory: dlDir, promptFileSelectionOverride: true);

            Assert.Equal(TorrentDownloadState.ResolvingMetadata, item.State);
            await item.Manager!.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{seedPort}")));

            await WaitUntilAsync(() => item.State == TorrentDownloadState.AwaitingSelection, TimeSpan.FromSeconds(15));
            Assert.Equal(2, item.Files.Count);

            await client.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.CoreOnly);
            Assert.Equal(1, item.SelectedFilesCount);

            await client.ApplyFileSelectionAndStartAsync(item);
            await item.Manager.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{seedPort}")));

            await WaitUntilAsync(() => item.State == TorrentDownloadState.Completed, TimeSpan.FromSeconds(15));
            string packDir = Path.Combine(dlDir, torrent.Name);
            Assert.True(File.Exists(Path.Combine(packDir, "setup.exe")));
            Assert.False(File.Exists(Path.Combine(packDir, "fg-optional-bonus-ost.bin")));
        }
        finally
        {
            await client.StopAsync(CancellationToken.None);
            await seeder.StopAllAsync();
        }
    }

    [Fact]
    public async Task PersistenceAcrossRestart_RestoresPausedStateSpeedCapsAndSkippedFiles()
    {
        var (seeder, _, torrent, torrentFilePath) = await CreateLocalSeederAsync("PersistPack", new Dictionary<string, int>
        {
            ["setup.exe"] = 64 * 1024,
            ["fg-optional-4k-videos.bin"] = 64 * 1024,
        });
        await seeder.StopAllAsync();
        seeder.Dispose();

        string settingsDir = Path.Combine(_root, "settings");
        string cacheDir = Path.Combine(_root, "bt_cache");
        string statePath = Path.Combine(_root, "torrents.json");
        string dlDir = Path.Combine(_root, "downloads");

        var settings = new SettingsService(settingsDir) { DownloadsDirectory = dlDir };
        var opts = new TorrentEngineOptions
        {
            CacheDirectory = cacheDir,
            StateFilePath = statePath,
            EnableDht = false,
            EnableLocalPeerDiscovery = false,
            EnablePortForwarding = false,
            ListenEndPointOverride = new IPEndPoint(IPAddress.Loopback, 0),
            AutoRestore = true,
            RefreshInterval = TimeSpan.FromMilliseconds(100),
        };

        using (var client1 = new TorrentClientService(settings, null, null, null, opts))
        {
            await client1.StartAsync(CancellationToken.None);
            var item = await client1.AddTorrentFileAsync(torrentFilePath, saveDirectory: dlDir, promptFileSelectionOverride: true);
            await client1.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.CoreOnly);
            await client1.SetSpeedLimitsAsync(item, 2048, 256);
            await client1.PauseAsync(item);
            await client1.StopAsync(CancellationToken.None);
        }

        Assert.True(File.Exists(statePath));

        using (var client2 = new TorrentClientService(settings, null, null, null, opts))
        {
            await client2.StartAsync(CancellationToken.None);
            try
            {
                Assert.Single(client2.Torrents);
                var restored = client2.Torrents[0];
                Assert.Equal(torrent.InfoHashes.V1OrV2.ToHex(), restored.InfoHash);
                Assert.Equal(2048, restored.DownloadSpeedLimitKBps);
                Assert.Equal(256, restored.UploadSpeedLimitKBps);
                Assert.Equal(1, restored.SelectedFilesCount);
                Assert.False(restored.Files.Single(f => f.RelativePath.Contains("4k")).IsSelected);
                Assert.True(restored.Files.Single(f => f.RelativePath.Contains("setup.exe")).IsSelected);
            }
            finally
            {
                await client2.StopAsync(CancellationToken.None);
            }
        }
    }

    [Fact]
    public async Task ReEnablingSkippedFileAfterCompletion_DownloadsNewlySelectedFile()
    {
        var (seeder, seedPort, torrent, torrentFilePath) = await CreateLocalSeederAsync("ReEnablePack", new Dictionary<string, int>
        {
            ["setup.exe"] = 128 * 1024,
            ["fg-optional-bonus-ost.bin"] = 128 * 1024,
        });

        using var _ = seeder;
        using var client = CreateIsolatedClient(out string dlDir);
        await client.StartAsync(CancellationToken.None);

        try
        {
            var item = await client.AddTorrentFileAsync(torrentFilePath, saveDirectory: dlDir, promptFileSelectionOverride: true);
            await client.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.CoreOnly);
            await client.ApplyFileSelectionAndStartAsync(item);
            await item.Manager!.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{seedPort}")));

            await WaitUntilAsync(() => item.State == TorrentDownloadState.Completed, TimeSpan.FromSeconds(15));
            string packDir = Path.Combine(dlDir, torrent.Name);
            Assert.False(File.Exists(Path.Combine(packDir, "fg-optional-bonus-ost.bin")));

            // User later decides they want the Bonus OST after all!
            var ostFile = item.Files.Single(f => f.RelativePath.Contains("bonus-ost"));
            await client.SetFileSelectedAsync(item, ostFile, true);
            await item.Manager.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{seedPort}")));

            await WaitUntilAsync(() => item.State == TorrentDownloadState.Completed && item.SelectedFilesCount == 2, TimeSpan.FromSeconds(15));
            Assert.True(File.Exists(Path.Combine(packDir, "fg-optional-bonus-ost.bin")));
        }
        finally
        {
            await client.StopAsync(CancellationToken.None);
            await seeder.StopAllAsync();
        }
    }

    [Fact]
    public async Task ManualStartSeeding_StaysSeedingAcrossRefreshTicks_WhenAutoSeedDisabled()
    {
        var (seeder, seedPort, _, torrentFilePath) = await CreateLocalSeederAsync("SeedOverridePack", new Dictionary<string, int>
        {
            ["setup.exe"] = 128 * 1024,
        });

        using var _ = seeder;
        using var client = CreateIsolatedClient(out string dlDir);
        await client.StartAsync(CancellationToken.None);

        try
        {
            var item = await client.AddTorrentFileAsync(torrentFilePath, saveDirectory: dlDir, promptFileSelectionOverride: false);
            await item.Manager!.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{seedPort}")));
            await WaitUntilAsync(() => item.State == TorrentDownloadState.Completed, TimeSpan.FromSeconds(15));

            // Manually start seeding even though TorrentSeedOnComplete is false by default
            await client.StartSeedingAsync(item);
            Assert.Equal(TorrentDownloadState.Seeding, item.State);

            // Wait across multiple refresh ticks (RefreshInterval = 100ms) and confirm it does NOT revert to Completed!
            await Task.Delay(550);
            Assert.Equal(TorrentDownloadState.Seeding, item.State);
            Assert.True(item.CanStopSeeding);

            await client.StopSeedingAsync(item);
            Assert.Equal(TorrentDownloadState.Completed, item.State);
            Assert.True(item.CanStartSeeding);
        }
        finally
        {
            await client.StopAsync(CancellationToken.None);
            await seeder.StopAllAsync();
        }
    }

    [Fact]
    public async Task PersistenceAcrossRestart_PreservesTorrentOrder()
    {
        var (seederA, _, torrentA, pathA) = await CreateLocalSeederAsync("AlphaOrderPack", new Dictionary<string, int>
        {
            ["fg-01.bin"] = 64 * 1024,
        });
        var (seederB, _, torrentB, pathB) = await CreateLocalSeederAsync("BetaOrderPack", new Dictionary<string, int>
        {
            ["fg-01.bin"] = 64 * 1024,
        });
        await seederA.StopAllAsync(); seederA.Dispose();
        await seederB.StopAllAsync(); seederB.Dispose();

        string settingsDir = Path.Combine(_root, "order_settings");
        string cacheDir = Path.Combine(_root, "order_cache");
        string statePath = Path.Combine(_root, "order_torrents.json");
        string dlDir = Path.Combine(_root, "order_dl");

        var settings = new SettingsService(settingsDir) { DownloadsDirectory = dlDir };
        var opts = new TorrentEngineOptions
        {
            CacheDirectory = cacheDir,
            StateFilePath = statePath,
            EnableDht = false,
            EnableLocalPeerDiscovery = false,
            EnablePortForwarding = false,
            ListenEndPointOverride = new IPEndPoint(IPAddress.Loopback, 0),
            AutoRestore = true,
            RefreshInterval = TimeSpan.FromMilliseconds(100),
        };

        using (var client1 = new TorrentClientService(settings, null, null, null, opts))
        {
            await client1.StartAsync(CancellationToken.None);
            var itemA = await client1.AddTorrentFileAsync(pathA, saveDirectory: dlDir, promptFileSelectionOverride: false);
            await client1.PauseAsync(itemA);
            var itemB = await client1.AddTorrentFileAsync(pathB, saveDirectory: dlDir, promptFileSelectionOverride: false);
            await client1.PauseAsync(itemB);

            // Newest-first order: Beta then Alpha
            Assert.Equal(torrentB.InfoHashes.V1OrV2.ToHex(), client1.Torrents[0].InfoHash);
            Assert.Equal(torrentA.InfoHashes.V1OrV2.ToHex(), client1.Torrents[1].InfoHash);

            await client1.StopAsync(CancellationToken.None);
        }

        using (var client2 = new TorrentClientService(settings, null, null, null, opts))
        {
            await client2.StartAsync(CancellationToken.None);
            try
            {
                Assert.Equal(2, client2.Torrents.Count);
                Assert.Equal(torrentB.InfoHashes.V1OrV2.ToHex(), client2.Torrents[0].InfoHash);
                Assert.Equal(torrentA.InfoHashes.V1OrV2.ToHex(), client2.Torrents[1].InfoHash);
            }
            finally
            {
                await client2.StopAsync(CancellationToken.None);
            }
        }
    }

    [Fact]
    public async Task UncheckingAllFilesWhileDownloading_PausesCleanlyAndBlocksEmptyResume()
    {
        var (seeder, _, _, torrentFilePath) = await CreateLocalSeederAsync("EmptyUncheckPack", new Dictionary<string, int>
        {
            ["fg-01.bin"] = 256 * 1024,
            ["fg-02.bin"] = 256 * 1024,
        });
        await seeder.StopAllAsync();
        seeder.Dispose();

        using var client = CreateIsolatedClient(out string dlDir);
        await client.StartAsync(CancellationToken.None);

        try
        {
            var item = await client.AddTorrentFileAsync(torrentFilePath, saveDirectory: dlDir, promptFileSelectionOverride: false);
            await WaitUntilAsync(() => item.State == TorrentDownloadState.Downloading, TimeSpan.FromSeconds(5));

            foreach (var f in item.Files)
                await client.SetFileSelectedAsync(item, f, false);

            Assert.Equal(0, item.SelectedFilesCount);
            Assert.Equal(TorrentDownloadState.Paused, item.State);

            // Resuming with 0 files selected should NOT start an empty torrent; it should expand file selector instead.
            item.IsFilesExpanded = false;
            await client.ResumeAsync(item);
            Assert.Equal(TorrentDownloadState.Paused, item.State);
            Assert.True(item.IsFilesExpanded);
        }
        finally
        {
            await client.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task DuplicateDetectionAndBatchPauseResume_WorkCleanly()
    {
        var (seederA, _, _, pathA) = await CreateLocalSeederAsync("BatchPackA", new Dictionary<string, int> { ["fg-01.bin"] = 128 * 1024 });
        var (seederB, _, _, pathB) = await CreateLocalSeederAsync("BatchPackB", new Dictionary<string, int> { ["fg-01.bin"] = 128 * 1024 });
        await seederA.StopAllAsync(); seederA.Dispose();
        await seederB.StopAllAsync(); seederB.Dispose();

        using var client = CreateIsolatedClient(out string dlDir);
        await client.StartAsync(CancellationToken.None);

        try
        {
            var (itemA, dup1) = await client.AddTorrentFileWithStatusAsync(pathA, saveDirectory: dlDir, promptFileSelectionOverride: false);
            var (itemADup, dup2) = await client.AddTorrentFileWithStatusAsync(pathA, saveDirectory: dlDir, promptFileSelectionOverride: false);
            Assert.False(dup1);
            Assert.True(dup2);
            Assert.Same(itemA, itemADup);

            var (itemB, dupB) = await client.AddTorrentFileWithStatusAsync(pathB, saveDirectory: dlDir, promptFileSelectionOverride: false);
            Assert.False(dupB);
            Assert.Equal(2, client.Torrents.Count);
            Assert.True(client.HasPausableTorrents);

            await client.PauseAllAsync();
            Assert.All(client.Torrents, t => Assert.Equal(TorrentDownloadState.Paused, t.State));
            Assert.False(client.HasPausableTorrents);
            Assert.True(client.HasResumableTorrents);

            await client.ResumeAllAsync();
            await WaitUntilAsync(
                () => client.Torrents.All(t => t.State == TorrentDownloadState.Downloading),
                TimeSpan.FromSeconds(5));
        }
        finally
        {
            await client.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task CategorySavingsDiskSpaceFolderChangeAndRepackTools_WorkAccurately()
    {
        var (seeder, seedPort, torrent, torrentFilePath) = await CreateLocalSeederAsync("FitGirlToolsPack", new Dictionary<string, int>
        {
            ["setup.exe"] = 128 * 1024,
            ["Verify BIN files before installation.bat"] = 64 * 1024,
            ["fg-01.bin"] = 128 * 1024,
            ["fg-selective-english.bin"] = 128 * 1024,
            ["fg-optional-french.bin"] = 256 * 1024,
            ["fg-optional-4k-videos.bin"] = 512 * 1024,
            ["fg-optional-bonus-ost.bin"] = 128 * 1024,
        });

        using var _ = seeder;
        using var client = CreateIsolatedClient(out string dlDir);
        await client.StartAsync(CancellationToken.None);

        try
        {
            var item = await client.AddTorrentFileAsync(torrentFilePath, saveDirectory: dlDir, promptFileSelectionOverride: true);

            Assert.True(item.HasSkippableVoicePacks);
            Assert.True(item.Has4kVideos);
            Assert.True(item.HasBonusOst);
            Assert.Equal(256 * 1024, item.SkippableVoicePackBytes);
            Assert.Equal(512 * 1024, item.Optional4kVideosBytes);
            Assert.Equal(128 * 1024, item.OptionalBonusOstBytes);
            Assert.Equal((256 + 512 + 128) * 1024, item.CoreAndEnglishSavingsBytes);
            Assert.Contains("-", item.CoreAndEnglishPresetLabel);
            Assert.True(item.AvailableFreeDiskBytes is > 0);
            Assert.False(item.HasLowDiskSpace);

            // Apply Core + English, then change save folder while still awaiting selection -> selection must persist!
            await client.ApplyFilePresetAsync(item, TorrentFileSelectionPreset.CoreAndEnglish);
            string altDir = Path.Combine(_root, "alt_dl_" + Guid.NewGuid().ToString("N")[..6]);
            await client.ChangeSaveDirectoryAsync(item, altDir);
            Assert.Equal(altDir, item.SaveDirectory);
            Assert.Equal(4, item.SelectedFilesCount);
            Assert.All(item.Files, f => Assert.StartsWith(altDir, f.FullPath, StringComparison.OrdinalIgnoreCase));

            await client.ApplyFileSelectionAndStartAsync(item);
            await item.Manager!.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{seedPort}")));
            await WaitUntilAsync(() => item.State == TorrentDownloadState.Completed, TimeSpan.FromSeconds(15));

            Assert.True(item.HasSetupExe);
            Assert.True(item.HasVerifyBat);
            Assert.True(File.Exists(item.SetupExePath));
            Assert.True(File.Exists(item.VerifyBatPath));
            Assert.False(File.Exists(Path.Combine(altDir, torrent.Name, "fg-optional-4k-videos.bin")));
        }
        finally
        {
            await client.StopAsync(CancellationToken.None);
            await seeder.StopAllAsync();
        }
    }

    [Fact]
    public void WpfUi_SymbolIconsUsedInDownloadsView_AllExist()
    {
        string[] usedSymbols =
        [
            "ArrowDownload24",
            "Play24",
            "Pause24",
            "CheckboxChecked24",
            "TopSpeed24",
            "FolderOpen24",
            "Folder24",
            "Dismiss24",
            "Copy24",
            "ArrowClockwise24",
            "ArrowUpload24",
            "Delete24",
            "Add24",
            "Wrench24",
            "Info24",
            "CheckmarkCircle24",
            "Warning24",
        ];

        foreach (string symbol in usedSymbols)
        {
            bool exists = Enum.TryParse<Wpf.Ui.Controls.SymbolRegular>(symbol, out var parsed)
                          && parsed != Wpf.Ui.Controls.SymbolRegular.Empty;
            Assert.True(exists, $"WPF-UI SymbolRegular '{symbol}' does not exist in Wpf.Ui 4.3.0!");
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────

    private TorrentClientService CreateIsolatedClient(out string downloadDir)
    {
        string settingsDir = Path.Combine(_root, "settings_" + Guid.NewGuid().ToString("N")[..6]);
        string cacheDir = Path.Combine(_root, "cache_" + Guid.NewGuid().ToString("N")[..6]);
        string statePath = Path.Combine(_root, $"torrents_{Guid.NewGuid():N}.json");
        downloadDir = Path.Combine(_root, "dl_" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(downloadDir);

        var settings = new SettingsService(settingsDir)
        {
            DownloadsDirectory = downloadDir,
            NotifyDownloadComplete = false,
        };
        var opts = new TorrentEngineOptions
        {
            CacheDirectory = cacheDir,
            StateFilePath = statePath,
            EnableDht = false,
            EnableLocalPeerDiscovery = false,
            EnablePortForwarding = false,
            ListenEndPointOverride = new IPEndPoint(IPAddress.Loopback, 0),
            AutoRestore = false,
            RefreshInterval = TimeSpan.FromMilliseconds(100),
        };
        return new TorrentClientService(settings, null, null, null, opts);
    }

    private async Task<(ClientEngine Seeder, int Port, Torrent Torrent, string TorrentFilePath)> CreateLocalSeederAsync(
        string packName,
        Dictionary<string, int> files)
    {
        string seedRoot = Path.Combine(_root, "seed_" + Guid.NewGuid().ToString("N")[..6]);
        string packDir = Path.Combine(seedRoot, packName);
        Directory.CreateDirectory(packDir);

        var rng = new Random(StringComparer.Ordinal.GetHashCode(packName));
        foreach (var (name, size) in files)
        {
            byte[] buf = new byte[size];
            rng.NextBytes(buf);
            await File.WriteAllBytesAsync(Path.Combine(packDir, name), buf);
        }

        var creator = new TorrentCreator();
        var dict = await creator.CreateAsync(new TorrentFileSource(packDir));
        byte[] encoded = dict.Encode();
        string torrentPath = Path.Combine(seedRoot, $"{packName}.torrent");
        await File.WriteAllBytesAsync(torrentPath, encoded);
        var torrent = Torrent.Load(encoded);

        int port = GetFreeLoopbackPort();
        var eb = new EngineSettingsBuilder
        {
            CacheDirectory = Path.Combine(seedRoot, "cache"),
            AutoSaveLoadDhtCache = false,
            AllowLocalPeerDiscovery = false,
            AllowPortForwarding = false,
            DhtEndPoint = null,
        };
        eb.ListenEndPoints.Clear();
        eb.ListenEndPoints.Add("ipv4", new IPEndPoint(IPAddress.Loopback, port));

        var seeder = new ClientEngine(eb.ToSettings());
        // Single-file torrents have torrent.Name == fileName (no outer packDir in the .torrent), so seed directly from packDir.
        string seedSaveDir = files.Count == 1 ? packDir : seedRoot;
        var mgr = await seeder.AddAsync(torrent, seedSaveDir);
        await mgr.StartAsync();

        await WaitUntilAsync(() => mgr.State == TorrentState.Seeding, TimeSpan.FromSeconds(10));
        return (seeder, port, torrent, torrentPath);
    }

    private static int GetFreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, TimeSpan timeout, Func<string>? diagnostic = null)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (predicate()) return;
            await Task.Delay(40);
        }
        string extra = diagnostic is not null ? $" ({diagnostic()})" : "";
        Assert.True(predicate(), $"Timed out after {timeout.TotalSeconds:0.#}s waiting for condition.{extra}");
    }
}
