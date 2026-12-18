# LuaRepaks

A Hydra-inspired Windows desktop launcher and Steam manifest / FitGirl Repacks manager built on .NET 8 WPF, redesigned from LuaTools 1.3.4.

## Key Features

- **Hydra-Inspired Matte Obsidian UI**: Complete departure from the purple Steam theme, featuring a custom titlebar with navigation history and global search, a Hydra-style left sidebar with an always-accessible Quick Library (`GAMES`), cinematic Home Hero Banner + category filter pills (`Hot now`, `FitGirl Latest`, `Pink Paw Picks`, `New Releases`, `Recently Added`, `Surprise me`), and Focus Mode.
- **FitGirl Repacks Integration (`blazturk/fitgirl-repacks-api` + Built-in Native Engine)**:
  - Browse and search live FitGirl Repacks (Lossless Repacks, Pink Paw Award, Switch/Switch 2/PS3 Emulated, Hypervisor Bypass, Updates Digest) with category, size, and tag filters.
  - Direct URL fetcher and `blazturk/fitgirl-repacks-api` endpoint compatibility (`/magnet/<url>` and `/torrent/<url>`) in `Hybrid`, `Native`, or `ApiServer` modes.
  - One-click Magnet launch (system default client, custom torrent executable with CLI args, or copy-only), `.torrent` downloads through the unified `DownloadQueue`, Direct Filehost mirrors (FuckingFast, DataNodes, MultiUpload), and auto-matching FitGirl Repacks when inspecting any Steam game.
  - **Custom Hydra-Compatible JSON Sources**: Add, sync, enable/disable, and search external JSON repack feeds.
- **Full LuaTools Steam Functionality Preserved**:
  - Multi-source Steam manifest search & download (Ryuu, TwentyTwo Cloud, Sushi, Skyflare, Hubcap API key), FastFetch, DLC generator, drag-and-drop `.lua`/`.zip`/Steam links.
  - Virtualized Library with Hydra **Poster**, **Wide**, and **List** views, Saved FitGirl Repacks with local `.exe` launcher linking, Steamless DRM removal, Launch Options (`appinfo.vdf`), Lua Vault & Depot Downloader, Achievement/Playtime Editor, Denuvo Fixes, Unlocker Modes, and Steam Store Plugin injection.
- **Deep Customization & 9-Category Settings Center**:
  - 7 built-in non-purple themes (`Hydra Obsidian`, `Emerald Noir`, `Midnight OLED`, `Cyber Slate`, `Crimson Forge`, `Amber Terminal`, `Frost Graphite`), quick accent swatches, hex color overrides, and a **Custom Theme Studio** with JSON theme import/export.
  - Corner radius, UI density, typography scaling, sidebar width, window backdrop (`None`, `Mica`, `Acrylic`, `Tabbed`), concurrent download cap, bandwidth speed throttling, toast position/duration, DNS-over-HTTPS + custom proxy, storage cache diagnostics, and full settings JSON export/import.

## Building & Testing

```powershell
dotnet test LuaRepaks.sln
dotnet run --project src\LuaRepaks\LuaRepaks.csproj
```
