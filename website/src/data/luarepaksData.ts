export interface NavItem {
  index: string;
  label: string;
  href: string;
}

export interface OpenSpecItem {
  id: string;
  title: string;
  tag: string;
  status: string;
  summary: string;
  bullets: string[];
  snippet: string;
  linkLabel: string;
  linkUrl: string;
  isDownload?: boolean;
}

export type MosaicTileId =
  | 'faceted-mark'
  | 'step-01'
  | 'step-02'
  | 'selected-repack'
  | 'manifest-sources'
  | 'library-counts'
  | 'step-03'
  | 'download-queue'
  | 'filter-source'
  | 'themes-metric'
  | 'drop-zone'
  | 'engine-mode'
  | 'desktop-mark'
  | 'catalog-grid'
  | 'post-install'
  | 'modules-list'
  | 'portable-build';

export interface MosaicSlot {
  col: 0 | 1 | 2 | 3;
  id: MosaicTileId;
  alt: string;
  origin: 'left' | 'right';
  plain?: boolean;
  light?: boolean;
}

export const GITHUB_REPO_URL = 'https://github.com/mrtarball/LuaRepaks/tree/main';
export const GITHUB_RELEASES_URL = 'https://github.com/mrtarball/LuaRepaks/releases';
export const GITHUB_LATEST_RELEASE_API =
  'https://api.github.com/repos/mrtarball/LuaRepaks/releases/latest';
export const GITHUB_LATEST_SETUP_URL =
  'https://github.com/mrtarball/LuaRepaks/releases/latest/download/LuaRepaks-Setup-v2.0.0-x64.exe';
export const GITHUB_LATEST_EXE_URL =
  'https://github.com/mrtarball/LuaRepaks/releases/latest/download/LuaRepaks.exe';
export const GITHUB_LATEST_ZIP_URL =
  'https://github.com/mrtarball/LuaRepaks/releases/latest/download/LuaRepaks-win-x64-Portable.zip';
export const LUATOOLS_WEB_URL = 'https://lua.tools';

export const NAV_ITEMS: NavItem[] = [
  { index: '01', label: 'Overview', href: '#top' },
  { index: '02', label: 'Repack Engine', href: '#intro' },
  { index: '03', label: 'About LuaRepaks', href: '#mosaic' },
  { index: '04', label: 'Feature Matrix', href: '#mosaic' },
  { index: '05', label: 'Open Specs', href: '#specs' },
  { index: '06', label: 'Portable Build', href: '#banner' },
  { index: '07', label: 'Desktop App', href: '#footer' },
];

export const FOOTER_LINKS: Array<{ label: string; href: string; action?: 'download' | 'license' }> = [
  { label: 'Overview', href: '#top' },
  { label: 'Repack Engine', href: '#intro' },
  { label: 'About LuaRepaks', href: '#mosaic' },
  { label: 'Feature Matrix', href: '#mosaic' },
  { label: 'Open Specs', href: '#specs' },
  { label: 'Get LuaRepaks', href: '#download', action: 'download' },
  { label: 'MIT License', href: '#license', action: 'license' },
];

/**
 * Exact 10-row x 4-column staggered coordinates & scale-origins matching the reference layout.
 * Total: 17 cards across 10 rows.
 */
export const MOSAIC_ROWS: MosaicSlot[][] = [
  [
    { col: 0, id: 'faceted-mark', alt: 'Dither-faceted LuaRepaks emerald emblem', origin: 'right', plain: true },
    { col: 2, id: 'step-01', alt: 'Step 01 — Search Catalog', origin: 'left', light: true },
  ],
  [
    { col: 1, id: 'step-02', alt: 'Step 02 — Resolve Sources', origin: 'left', light: true },
  ],
  [
    { col: 0, id: 'selected-repack', alt: 'Selected FitGirl repack inspector card', origin: 'right', light: true },
    { col: 3, id: 'manifest-sources', alt: 'Multi-source Steam manifest providers', origin: 'left', light: true },
  ],
  [
    { col: 1, id: 'library-counts', alt: 'Unified Library counts across manifests and repacks', origin: 'left', light: true },
    { col: 2, id: 'step-03', alt: 'Step 03 — Launch & Play', origin: 'right', light: true },
  ],
  [
    { col: 0, id: 'download-queue', alt: 'Unified MonoTorrent & filehost download queue', origin: 'left', light: true },
    { col: 3, id: 'filter-source', alt: 'Source filter card for FitGirl and custom JSON feeds', origin: 'left', light: true },
  ],
  [
    { col: 2, id: 'themes-metric', alt: '30 languages and 7 non-purple themes metric card', origin: 'left', light: true },
  ],
  [
    { col: 1, id: 'drop-zone', alt: 'Drag-and-drop .lua, .zip, and Steam URL zone', origin: 'left', light: true },
    { col: 3, id: 'engine-mode', alt: 'Hybrid vs Native FitGirl engine selector card', origin: 'left', light: true },
  ],
  [
    { col: 0, id: 'desktop-mark', alt: 'LuaRepaks desktop app emblem card', origin: 'right', light: true },
    { col: 2, id: 'catalog-grid', alt: 'Quick catalog filter grid — Hot Now, FitGirl, Pink Paw', origin: 'left', light: true },
  ],
  [
    { col: 1, id: 'post-install', alt: 'Steamless DRM removal and CloudRedirect note', origin: 'left', light: true },
  ],
  [
    { col: 0, id: 'modules-list', alt: 'Core LuaRepaks runtime modules and files', origin: 'right', light: true },
    { col: 3, id: 'portable-build', alt: 'Portable Windows x64 build summary card', origin: 'left', light: true },
  ],
];

export const OPEN_SPECS: OpenSpecItem[] = [
  {
    id: 'release',
    title: 'LuaRepaks desktop launcher v2.0.0',
    tag: 'Release',
    status: 'Open source',
    summary:
      'Redesigned from LuaTools 1.3.4 on .NET 8 WPF with a matte obsidian Hydra-inspired shell, global Ctrl+K command palette, navigation history, Focus Mode, and gamepad audio cues.',
    bullets: [
      'Target runtime: net8.0-windows (WPF + WPF-UI 4.3.0 + CommunityToolkit.Mvvm)',
      '30 localized UI languages bundled via Strings.*.resx',
      'Self-updating via Velopack with automatic GitHub mirror fallback',
    ],
    snippet: 'dotnet test LuaRepaks.sln\ndotnet run --project src\\LuaRepaks\\LuaRepaks.csproj',
    linkLabel: 'View Repository',
    linkUrl: GITHUB_REPO_URL,
  },
  {
    id: 'fitgirl-engine',
    title: 'FitGirl Repacks Hybrid + Native engine',
    tag: 'Engine',
    status: 'Built-in',
    summary:
      'Browse and search Lossless Repacks, Pink Paw Award picks, Switch/PS3 Emulated titles, Hypervisor Bypass, and Updates Digest with instant size, genre, and tag filtering.',
    bullets: [
      'Three engine modes: Hybrid, Native HTML parser, or external ApiServer',
      'Full blazturk/fitgirl-repacks-api compatibility (/magnet/<url> & /torrent/<url>)',
      'Auto-matches FitGirl Repacks when inspecting any Steam AppID',
    ],
    snippet: 'Mode: Hybrid | Native | ApiServer\nEndpoints: /magnet/<url>  •  /torrent/<url>',
    linkLabel: 'Inspect Architecture',
    linkUrl: GITHUB_REPO_URL,
  },
  {
    id: 'download-queue',
    title: 'MonoTorrent 3.0.2 & direct filehost mirrors',
    tag: 'Queue',
    status: 'Unified',
    summary:
      'One-click Magnet launch (built-in MonoTorrent client, custom torrent executable with CLI arguments, or clipboard copy), .torrent queuing, and direct filehost mirrors.',
    bullets: [
      'Direct mirrors supported: FuckingFast, DataNodes, and MultiUpload',
      'Per-transfer bandwidth speed throttling & concurrent download caps',
      'DNS-over-HTTPS (DoH) resolver + custom HTTP/SOCKS proxy routing',
    ],
    snippet: 'Queue Engine: MonoTorrent 3.0.2\nMirrors: FuckingFast • DataNodes • MultiUpload',
    linkLabel: 'Explore Queue Specs',
    linkUrl: GITHUB_REPO_URL,
  },
  {
    id: 'steam-manifests',
    title: 'Multi-source Steam manifest resolver',
    tag: 'Manifests',
    status: '5 sources',
    summary:
      'Preserves full LuaTools Steam manifest workflows across five providers with FastFetch, DLC generator, drag-and-drop .lua/.zip/Steam links, and DepotDownloaderMod integration.',
    bullets: [
      'Providers: Ryuu, TwentyTwo Cloud, Sushi, Skyflare, and Hubcap API key',
      'Lua Vault local archive + DepotDownloaderMod raw depot fetcher',
      'Virtualized Library in Poster, Wide, and List views with local .exe linking',
    ],
    snippet: 'Providers: Ryuu | TwentyTwo Cloud | Sushi | Skyflare | Hubcap\nFormats: .lua • .zip • steam:// • store URLs',
    linkLabel: 'Open LuaTools Hub',
    linkUrl: LUATOOLS_WEB_URL,
  },
  {
    id: 'hydra-feeds',
    title: 'Custom Hydra-compatible JSON feeds',
    tag: 'Feeds',
    status: 'Supported',
    summary:
      'Attach external Hydra-compatible JSON repack catalogs alongside built-in FitGirl browsing. Toggle, sync, cache, and cross-search every source from the global search bar.',
    bullets: [
      'Per-source enable/disable toggle with item counts and sync diagnostics',
      'Unified search merges Steam store results, FitGirl entries, and JSON feeds',
      'Zero external database dependencies — stored cleanly in local JSON config',
    ],
    snippet: 'CustomRepackSource {\n  "name": "Community Feed",\n  "enabled": true,\n  "url": "https://.../sources.json"\n}',
    linkLabel: 'View Feed Spec',
    linkUrl: GITHUB_REPO_URL,
  },
  {
    id: 'post-install-tools',
    title: 'Steamless DRM removal & CloudRedirect',
    tag: 'Tools',
    status: 'Integrated',
    summary:
      'Full Manage view toolkit: strip SteamStub DRM with Steamless CLI, manage appinfo.vdf launch options, apply Denuvo Fixes, edit achievements/playtime, and snapshot game saves.',
    bullets: [
      'Steamless (atom0s) CLI integration downloaded on demand via GithubProxy',
      'CloudRedirect DLL injection, Unlocker Modes, and Steam Store Plugin (LTSP)',
      'Timestamped ZIP SaveBackupService + PlaytimeTrackerService',
    ],
    snippet: 'Tools: Steamless • CloudRedirect • SteamAutoCrack\nSaves: SaveBackupSnapshot (*.zip)',
    linkLabel: 'View Tools Source',
    linkUrl: GITHUB_REPO_URL,
  },
  {
    id: 'theme-studio',
    title: '7 non-purple themes & Custom Theme Studio',
    tag: 'Themes',
    status: 'Included',
    summary:
      'Complete departure from purple Steam skins. Ship with 7 curated dark themes including Emerald Noir and Hydra Obsidian, plus a 9-category Settings Center and JSON Theme Studio.',
    bullets: [
      'Built-in presets: Hydra Obsidian, Emerald Noir, Midnight OLED, Cyber Slate, Crimson Forge, Amber Terminal, Frost Graphite',
      'Live accent hex overrides, corner radius, density, typography scale, and sidebar width',
      'Windows 11 backdrop options: None, Mica, Acrylic, and Tabbed',
    ],
    snippet: 'Preset: Emerald Noir (#0E1110 / #10B981 / #34D399)\nExport: Custom Theme JSON import & export',
    linkLabel: 'Browse Themes',
    linkUrl: GITHUB_REPO_URL,
  },
  {
    id: 'portable-build',
    title: 'Portable Windows x64 self-contained build',
    tag: 'Desktop',
    status: 'Ready',
    summary:
      'Built via build-portable.ps1 into a single self-contained win-x64 executable and portable ZIP archive (~71.4 MB) with zero installer clutter and instant launch.',
    bullets: [
      'Artifacts: LuaRepaks.exe (77.1 MB) & LuaRepaks-win-x64-Portable.zip (71.4 MB)',
      'No separate .NET 8 runtime required for end users',
      'Full settings JSON export/import and storage cache diagnostics built in',
    ],
    snippet: '.\\build-portable.ps1\n# Output -> dist\\LuaRepaks-win-x64-Portable.zip',
    linkLabel: 'Download LuaRepaks.exe',
    linkUrl: GITHUB_LATEST_EXE_URL,
    isDownload: true,
  },
];
