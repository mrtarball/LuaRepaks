<div align="center">
  <img src="website/public/images/app-icon.png" alt="LuaRepaks Icon" width="96" height="96" />
  <h1>LuaRepaks</h1>
  <p><strong>Enterprise-grade Windows desktop launcher, Steam manifest manager, and FitGirl Repacks client built on .NET 8 WPF.</strong></p>

  <p>
    <img src="https://img.shields.io/badge/Version-2.0.0-0F172A?style=for-the-badge" alt="Version 2.0.0" />
    <img src="https://img.shields.io/badge/.NET-8.0%20Windows-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 8.0" />
    <img src="https://img.shields.io/badge/Platform-Windows%20x64-0078D6?style=for-the-badge&logo=windows&logoColor=white" alt="Windows x64" />
    <img src="https://img.shields.io/badge/License-MIT-10B981?style=for-the-badge" alt="MIT License" />
  </p>

  <p>
    <a href="#overview">Overview</a> •
    <a href="#core-capabilities">Capabilities</a> •
    <a href="#technology-stack">Tech Stack</a> •
    <a href="#getting-started">Getting Started</a> •
    <a href="#repository-structure">Structure</a> •
    <a href="#license">License</a>
  </p>
</div>

---

<div align="center">
  <img width="1344" height="756" alt="image" src="https://github.com/user-attachments/assets/84c25cee-a785-4199-8c18-082a2ac96832" />



</div>

## Overview

**LuaRepaks** is a modern, Hydra-inspired Windows desktop application engineered on **.NET 8 WPF** and redesigned from the ground up from LuaTools 1.3.4. It unifies Steam manifest management, FitGirl Repacks discovery and acquisition, an embedded BitTorrent engine, and a deeply customizable matte-obsidian interface into a single, self-contained native client.

---

## Core Capabilities

| Domain | Capabilities |
| :--- | :--- |
| **Desktop Interface & UX** | Custom chrome titlebar with navigation history and global search, Hydra-style collapsible sidebar with Quick Library (`GAMES`), cinematic Home Hero Banner, category filter pills (`Hot now`, `FitGirl Latest`, `Pink Paw Picks`, `New Releases`, `Recently Added`, `Surprise me`), and Focus Mode. |
| **FitGirl Repacks Engine** | Live browsing and filtering across Lossless Repacks, Pink Paw Award, Switch / Switch 2 / PS3 Emulated, Hypervisor Bypass, and Updates Digest. Supports `Hybrid`, `Native`, and `ApiServer` modes with `blazturk/fitgirl-repacks-api` compatibility (`/magnet/<url>` and `/torrent/<url>`). |
| **Unified Acquisition** | Built-in **MonoTorrent** client, one-click Magnet launch (system default, custom CLI torrent client, or copy-only), `.torrent` queuing via `DownloadQueue`, Direct Filehost mirrors (FuckingFast, DataNodes, MultiUpload), and custom Hydra-compatible JSON feed management. |
| **Steam Ecosystem Tooling** | Multi-source Steam manifest search & download (Ryuu, TwentyTwo Cloud, Sushi, Skyflare, Hubcap API key), FastFetch, DLC generator, drag-and-drop `.lua`/`.zip`/Steam links, Steamless DRM removal, `appinfo.vdf` Launch Options, Lua Vault & Depot Downloader, Achievement/Playtime Editor, Denuvo Fixes, Unlocker Modes, and Steam Store Plugin injection. |
| **Library & Views** | Virtualized game library with **Poster**, **Wide**, and **List** layouts, auto-matching FitGirl Repacks on Steam titles, and saved repack entries with local `.exe` launcher linking. |
| **Theming & Configuration** | 7 built-in themes (`Hydra Obsidian`, `Emerald Noir`, `Midnight OLED`, `Cyber Slate`, `Crimson Forge`, `Amber Terminal`, `Frost Graphite`), **Custom Theme Studio** with JSON import/export, corner radius & typography scaling, Windows backdrop effects (`None`, `Mica`, `Acrylic`, `Tabbed`), bandwidth throttling, DNS-over-HTTPS, custom proxy, and 29 language packs. |

---

## Technology Stack

| Component | Technology / Package | Purpose |
| :--- | :--- | :--- |
| **Runtime & UI** | `.NET 8.0-windows` / WPF / `WPF-UI 4.3.0` | Native Windows desktop rendering with Mica/Acrylic backdrop support |
| **Architecture** | `CommunityToolkit.Mvvm 8.4.2` | Clean MVVM separation across ViewModels and Services |
| **Torrenting** | `MonoTorrent 3.0.2` | Embedded BitTorrent protocol engine and download queue |
| **Packaging & Updates** | `Velopack 1.2.0` | Release packaging and application update pipeline |
| **Virtualization & Docs** | `VirtualizingWrapPanel 2.5.1`, `Markdig.Wpf 0.5.0.1` | High-performance library grids and rich markdown rendering |
| **Web Companion** | React 19, TypeScript, Vite 6, Three.js, GSAP | Marketing and documentation web frontend (`website/`) |

---

## Getting Started

### Option 1: Windows Setup Wizard (Recommended)

1. Download **`LuaRepaks-Setup-v2.0.0-x64.exe`** from the [GitHub Releases](https://github.com/mrtarball/LuaRepaks/releases) page.
2. Run the Setup Wizard to install LuaRepaks as a native Windows app with automatic **.NET 8.0 Desktop Runtime** & **VC++ Redistributable** installation, Start Menu & Desktop shortcuts, optional **Launch on Windows Startup** (normal or minimized to tray), `luarepaks://` / `luatools://` protocol links, and a clean Windows uninstaller.

### Option 2: Portable Release (Zero-Install)

1. Download **`LuaRepaks-win-x64-Portable.zip`** (full bundle including all 29 language packs) or the standalone **`LuaRepaks.exe`** from the [GitHub Releases](https://github.com/mrtarball/LuaRepaks/releases) page.
2. Extract and run `LuaRepaks.exe` on Windows 10/11 (x64). No separate .NET runtime installation is required.

### Option 3: Building from Source

#### Prerequisites
- **Windows 10 / 11 (x64)**
- **[.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)**
- **Node.js 18+** *(optional, only required for `website/`)*

#### Run & Test

```powershell
# Run the unit test suite
dotnet test LuaRepaks.sln

# Launch the desktop application in development mode
dotnet run --project src\LuaRepaks\LuaRepaks.csproj
```

#### Build Windows Setup Wizard & Portable Artifacts

```powershell
# Outputs dist\LuaRepaks-Setup-v2.0.0-x64.exe (requires Inno Setup 6: winget install JRSoftware.InnoSetup)
.\build-installer.ps1

# Outputs dist\LuaRepaks.exe and dist\LuaRepaks-win-x64-Portable.zip
.\build-portable.ps1
```

---

## Repository Structure

```text
LuaRepaks/
├── src/
│   └── LuaRepaks/           # Main .NET 8 WPF application (Views, ViewModels, Services, Models, Resources)
├── tests/
│   └── LuaRepaks.Tests/     # Automated unit test suite
├── installer/               # Inno Setup 6 Windows Setup Wizard script & branded artwork
├── website/                 # React + TypeScript + Vite companion website
├── build-installer.ps1      # Windows Setup Wizard build script
├── build-portable.ps1       # Self-contained win-x64 portable build script
├── LuaRepaks.sln            # Visual Studio / dotnet solution file
└── LICENSE                  # MIT License
```

---

## License

Distributed under the **MIT License**. See [LICENSE](LICENSE) for full details.
