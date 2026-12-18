import type { MosaicTileId } from '../data/luarepaksData';

/**
 * Generates crisp 640x640 square editorial UI & brand artworks for every tile
 * in the 17-card staggered mosaic. Feeding these data URLs into `<DitherImage light />`
 * allows the live Three.js WebGL Bayer-dither mist & pointer-trail shader to react
 * directly to each tile's typography, metrics, buttons, and emerald branding.
 */

const BG = '#f3fbf6';
const CARD_TINT = '#e4f5ec';
const BORDER = '#cfe8da';
const PRIMARY = '#09944f';
const BRIGHT = '#14cc6e';
const SOFT = '#6ee7b7';
const PALE = '#a7f3d0';
const DARK = '#04150d';
const MUTED = '#4f6d5e';
const SANS = '"Google Sans Flex", "DM Sans", -apple-system, sans-serif';
const MONO = '"Google Sans Code", "JetBrains Mono", monospace';

function roundRect(
  ctx: CanvasRenderingContext2D,
  x: number,
  y: number,
  w: number,
  h: number,
  r: number,
) {
  ctx.beginPath();
  ctx.roundRect(x, y, w, h, r);
}

function drawPill(
  ctx: CanvasRenderingContext2D,
  x: number,
  y: number,
  text: string,
  fill: string,
  color: string,
  fontSize = 18,
  padX = 16,
  padY = 8,
  stroke?: string,
): number {
  ctx.font = `600 ${fontSize}px ${MONO}`;
  const tw = ctx.measureText(text).width;
  const w = tw + padX * 2;
  const h = fontSize + padY * 2;
  roundRect(ctx, x, y, w, h, h / 2);
  ctx.fillStyle = fill;
  ctx.fill();
  if (stroke) {
    ctx.strokeStyle = stroke;
    ctx.lineWidth = 2;
    ctx.stroke();
  }
  ctx.fillStyle = color;
  ctx.textBaseline = 'middle';
  ctx.fillText(text, x + padX, y + h / 2 + 1);
  return w;
}

function drawFacetedMark(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  // Subtle hatched micro-dither emerald polygons forming LuaRepaks crescent + isometric cube
  const cx = S * 0.5;
  const cy = S * 0.52;

  const drawFacet = (pts: Array<[number, number]>, color: string, hatchStep: number) => {
    ctx.save();
    ctx.beginPath();
    pts.forEach(([x, y], i) => (i === 0 ? ctx.moveTo(x, y) : ctx.lineTo(x, y)));
    ctx.closePath();
    ctx.fillStyle = color;
    ctx.fill();
    ctx.clip();

    // Cross-hatch dither texture mimicking the faceted whale tile
    ctx.fillStyle = 'rgba(243, 251, 246, 0.36)';
    for (let y = 0; y < S; y += hatchStep) {
      for (let x = 0; x < S; x += hatchStep) {
        if (((x / hatchStep) + (y / hatchStep)) % 2 === 0) {
          ctx.fillRect(x, y, Math.max(2, hatchStep * 0.45), Math.max(2, hatchStep * 0.45));
        }
      }
    }
    ctx.restore();
  };

  // Outer emerald crescent facets
  drawFacet(
    [
      [cx - 170, cy - 80],
      [cx - 12, cy - 190],
      [cx - 65, cy - 105],
      [cx - 135, cy - 50],
    ],
    '#34d399',
    6,
  );
  drawFacet(
    [
      [cx - 170, cy - 80],
      [cx - 135, cy - 50],
      [cx - 135, cy + 72],
      [cx - 170, cy + 98],
    ],
    '#10b965',
    5,
  );
  drawFacet(
    [
      [cx - 170, cy + 98],
      [cx - 135, cy + 72],
      [cx + 6, cy + 148],
      [cx + 6, cy + 188],
    ],
    '#078246',
    4,
  );
  drawFacet(
    [
      [cx + 6, cy + 148],
      [cx + 150, cy + 78],
      [cx + 170, cy + 102],
      [cx + 6, cy + 188],
    ],
    '#059669',
    5,
  );

  // Inner isometric 3D repack cube
  // Top face
  drawFacet(
    [
      [cx + 22, cy - 118],
      [cx + 132, cy - 54],
      [cx + 22, cy + 8],
      [cx - 86, cy - 54],
    ],
    '#6ee7b7',
    6,
  );
  // Left face
  drawFacet(
    [
      [cx - 86, cy - 54],
      [cx + 22, cy + 8],
      [cx + 22, cy + 116],
      [cx - 86, cy + 54],
    ],
    '#078246',
    4,
  );
  // Right face
  drawFacet(
    [
      [cx + 132, cy - 54],
      [cx + 22, cy + 8],
      [cx + 22, cy + 116],
      [cx + 132, cy + 54],
    ],
    '#10b965',
    5,
  );

  // Download arrow cutout on top face
  ctx.fillStyle = BG;
  ctx.beginPath();
  ctx.moveTo(cx + 10, cy - 92);
  ctx.lineTo(cx + 34, cy - 92);
  ctx.lineTo(cx + 34, cy - 52);
  ctx.lineTo(cx + 58, cy - 52);
  ctx.lineTo(cx + 22, cy - 22);
  ctx.lineTo(cx - 14, cy - 52);
  ctx.lineTo(cx + 10, cy - 52);
  ctx.closePath();
  ctx.fill();
}

function drawStepTile(ctx: CanvasRenderingContext2D, S: number, num: string, title: string, sub: string) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = MUTED;
  ctx.font = `500 22px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('STEP', 48, 56);

  ctx.fillStyle = PRIMARY;
  ctx.font = `700 218px ${SANS}`;
  ctx.fillText(num, 38, 72);

  ctx.fillStyle = PRIMARY;
  ctx.font = `600 44px ${SANS}`;
  ctx.fillText(title, 48, 306);

  ctx.fillStyle = MUTED;
  ctx.font = `500 20px ${MONO}`;
  ctx.fillText(sub, 48, 370);
}

function drawSelectedRepack(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = MUTED;
  ctx.font = `500 18px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('SELECTED REPACK', 42, 42);

  drawPill(ctx, S - 196, 32, '• VERIFIED', PRIMARY, '#ffffff', 18, 16, 8);

  ctx.fillStyle = DARK;
  ctx.font = `700 42px ${SANS}`;
  ctx.fillText('elden-ring-v1.16', 42, 92);

  ctx.fillStyle = MUTED;
  ctx.font = `500 19px ${MONO}`;
  ctx.fillText('app-1245620  ·  48.2 GB lossless', 42, 148);

  ctx.fillStyle = MUTED;
  ctx.font = `500 17px ${MONO}`;
  ctx.fillText('REPACK METRICS', 42, 204);

  // Metric bar 1
  ctx.fillStyle = DARK;
  ctx.font = `700 25px ${MONO}`;
  ctx.fillText('fg', 42, 236);
  ctx.fillStyle = MUTED;
  ctx.font = `400 22px ${SANS}`;
  ctx.fillText('repack size', 88, 238);
  ctx.fillStyle = DARK;
  ctx.font = `600 23px ${MONO}`;
  ctx.textAlign = 'right';
  ctx.fillText('48.2 GB', S - 42, 238);
  ctx.textAlign = 'left';

  roundRect(ctx, 42, 276, S - 84, 16, 8);
  ctx.fillStyle = CARD_TINT;
  ctx.fill();
  roundRect(ctx, 42, 276, (S - 84) * 0.72, 16, 8);
  ctx.fillStyle = PRIMARY;
  ctx.fill();

  // Metric bar 2
  ctx.fillStyle = DARK;
  ctx.font = `700 25px ${MONO}`;
  ctx.fillText('raw', 42, 324);
  ctx.fillStyle = MUTED;
  ctx.font = `400 22px ${SANS}`;
  ctx.fillText('original build', 102, 326);
  ctx.fillStyle = DARK;
  ctx.font = `600 23px ${MONO}`;
  ctx.textAlign = 'right';
  ctx.fillText('68.4 GB', S - 42, 326);
  ctx.textAlign = 'left';

  roundRect(ctx, 42, 364, S - 84, 16, 8);
  ctx.fillStyle = CARD_TINT;
  ctx.fill();
  roundRect(ctx, 42, 364, (S - 84) * 0.94, 16, 8);
  ctx.fillStyle = SOFT;
  ctx.fill();

  ctx.fillStyle = MUTED;
  ctx.font = `500 17px ${MONO}`;
  ctx.fillText('AUTO-MATCH REASON', 42, 430);

  ctx.fillStyle = DARK;
  ctx.font = `450 22px ${SANS}`;
  ctx.fillText('Matched Steam AppID 1245620 with FitGirl', 42, 464);
  ctx.fillText('Lossless Repack + 4 direct filehost mirrors.', 42, 496);
  ctx.fillText('Magnet & .torrent ready in unified queue.', 42, 528);
}

function drawManifestSources(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);
  const padR = 96; // Clear fixed right-edge LUAREPAKS badge on col 3

  ctx.fillStyle = MUTED;
  ctx.font = `500 20px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('MANIFEST SOURCES', 44, 48);

  // Segmented emerald progress bar
  const barW = S - 44 - padR;
  roundRect(ctx, 44, 96, barW, 18, 9);
  ctx.fillStyle = PALE;
  ctx.fill();
  roundRect(ctx, 44, 96, barW * 0.36, 18, 9);
  ctx.fillStyle = PRIMARY;
  ctx.fill();
  roundRect(ctx, 44 + barW * 0.38, 96, barW * 0.3, 18, 9);
  ctx.fillStyle = BRIGHT;
  ctx.fill();

  const rows: Array<[string, string, string]> = [
    ['Ryuu + Sushi', PRIMARY, '2'],
    ['TwentyTwo Cloud', BRIGHT, '1'],
    ['Skyflare + Hubcap', SOFT, '2'],
  ];

  rows.forEach(([label, col, count], idx) => {
    const y = 164 + idx * 96;
    roundRect(ctx, 44, y + 6, 30, 30, 7);
    ctx.fillStyle = col;
    ctx.fill();

    ctx.fillStyle = DARK;
    ctx.font = `600 34px ${SANS}`;
    ctx.fillText(label, 94, y + 2);

    ctx.textAlign = 'right';
    ctx.font = `700 38px ${SANS}`;
    ctx.fillText(count, S - padR, y);
    ctx.textAlign = 'left';
  });

  ctx.strokeStyle = BORDER;
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.moveTo(44, 482);
  ctx.lineTo(S - padR, 482);
  ctx.stroke();

  ctx.fillStyle = DARK;
  ctx.font = `700 42px ${SANS}`;
  ctx.fillText('Total', 44, 514);
  ctx.textAlign = 'right';
  ctx.fillText('5', S - padR, 514);
  ctx.textAlign = 'left';
}

function drawLibraryCounts(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = MUTED;
  ctx.font = `500 20px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('LIBRARY', 44, 48);

  roundRect(ctx, 44, 96, S - 88, 18, 9);
  ctx.fillStyle = PALE;
  ctx.fill();
  roundRect(ctx, 44, 96, (S - 88) * 0.68, 18, 9);
  ctx.fillStyle = PRIMARY;
  ctx.fill();

  const rows: Array<[string, string, string]> = [
    ['Steam Lua', PRIMARY, '142'],
    ['FitGirl Saved', BRIGHT, '38'],
    ['Backups', SOFT, '24'],
  ];

  rows.forEach(([label, col, val], idx) => {
    const y = 166 + idx * 94;
    roundRect(ctx, 44, y + 6, 30, 30, 7);
    ctx.fillStyle = col;
    ctx.fill();

    ctx.fillStyle = DARK;
    ctx.font = `600 38px ${SANS}`;
    ctx.fillText(label, 96, y);

    ctx.textAlign = 'right';
    ctx.font = `700 40px ${SANS}`;
    ctx.fillText(val, S - 44, y);
    ctx.textAlign = 'left';
  });

  ctx.strokeStyle = BORDER;
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.moveTo(44, 478);
  ctx.lineTo(S - 44, 478);
  ctx.stroke();

  ctx.fillStyle = DARK;
  ctx.font = `700 44px ${SANS}`;
  ctx.fillText('Total', 44, 512);
  ctx.textAlign = 'right';
  ctx.fillText('204', S - 44, 512);
  ctx.textAlign = 'left';
}

function drawDownloadQueue(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = DARK;
  ctx.font = `700 46px ${SANS}`;
  ctx.textBaseline = 'top';
  ctx.fillText('Download queue', 40, 44);

  ctx.fillStyle = MUTED;
  ctx.font = `500 20px ${MONO}`;
  ctx.fillText('MonoTorrent 3.0.2 · 4 active · 12.4 MB/s', 40, 108);

  let x = 40;
  x += drawPill(ctx, x, 162, 'magnet://', DARK, '#ffffff', 20, 18, 10) + 12;
  x += drawPill(ctx, x, 162, '.torrent', '#ffffff', DARK, 20, 18, 10, BORDER) + 12;
  drawPill(ctx, x, 162, 'mirrors', '#ffffff', DARK, 20, 18, 10, BORDER);

  roundRect(ctx, 40, 228, S - 80, 240, 18);
  ctx.fillStyle = CARD_TINT;
  ctx.fill();

  ctx.fillStyle = DARK;
  ctx.font = `500 22px ${MONO}`;
  const lines = [
    '# Unified Queue',
    '',
    'Direct FuckingFast & DataNodes',
    'mirrors verified via DoH.',
    '',
    'Speed throttle: Unlimited',
  ];
  lines.forEach((line, i) => {
    ctx.fillText(line, 66, 256 + i * 33);
  });

  // Bottom action buttons
  roundRect(ctx, 40, 504, 260, 74, 14);
  ctx.fillStyle = '#ffffff';
  ctx.fill();
  ctx.strokeStyle = BORDER;
  ctx.lineWidth = 2;
  ctx.stroke();
  ctx.fillStyle = DARK;
  ctx.font = `600 24px ${SANS}`;
  ctx.textAlign = 'center';
  ctx.textBaseline = 'middle';
  ctx.fillText('Copy Magnet', 40 + 130, 542);

  roundRect(ctx, 320, 504, 280, 74, 14);
  ctx.fillStyle = PRIMARY;
  ctx.fill();
  ctx.fillStyle = '#ffffff';
  ctx.fillText('Queue all', 320 + 140, 542);
  ctx.textAlign = 'left';
}

function drawFilterSource(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = MUTED;
  ctx.font = `500 18px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('FILTER BY SOURCE', 42, 46);

  let x = 42;
  x += drawPill(ctx, x, 92, 'All 204', '#ffffff', DARK, 17, 14, 8, BORDER) + 10;
  x += drawPill(ctx, x, 92, 'FitGirl 38', '#ffffff', DARK, 17, 14, 8, BORDER) + 10;
  drawPill(ctx, x, 92, 'Custom JSON', DARK, '#ffffff', 17, 14, 8);

  // Highlighted left-accent card
  roundRect(ctx, 42, 166, S - 84, 412, 16);
  ctx.fillStyle = CARD_TINT;
  ctx.fill();
  ctx.fillStyle = PRIMARY;
  ctx.fillRect(42, 166, 12, 412);

  ctx.fillStyle = DARK;
  ctx.font = `700 44px ${SANS}`;
  ctx.fillText('cyberpunk-2077', 82, 206);

  ctx.fillStyle = MUTED;
  ctx.font = `500 22px ${MONO}`;
  ctx.fillText('v2.21 · Lossless Repack', 82, 266);

  ctx.fillStyle = MUTED;
  ctx.font = `450 23px ${SANS}`;
  ctx.fillText('Source', 82, 332);
  ctx.fillStyle = DARK;
  ctx.font = `700 30px ${MONO}`;
  ctx.fillText('FitGirl  ·  54.6 GB', 82, 368);

  ctx.fillStyle = MUTED;
  ctx.font = `450 23px ${SANS}`;
  ctx.fillText('mirror', 82, 434);
  ctx.fillStyle = PRIMARY;
  ctx.font = `700 28px ${MONO}`;
  ctx.fillText('fuckingfast', 82, 470);

  drawPill(ctx, 82, 514, '• MAGNET READY', PALE, DARK, 18, 16, 8);
}

function drawThemesMetric(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = MUTED;
  ctx.font = `500 18px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('LOCALIZATION & UI', 44, 44);

  ctx.fillStyle = PRIMARY;
  ctx.font = `700 190px ${SANS}`;
  ctx.textAlign = 'center';
  ctx.fillText('30', S / 2, 76);

  ctx.fillStyle = DARK;
  ctx.font = `700 28px ${SANS}`;
  ctx.fillText('Built-in UI languages and', S / 2, 294);
  ctx.fillText('7 non-purple dark themes.', S / 2, 334);
  ctx.textAlign = 'left';

  ctx.fillStyle = PRIMARY;
  ctx.font = `700 21px ${MONO}`;
  ctx.fillText('emerald-noir', 44, 412);
  ctx.fillStyle = MUTED;
  ctx.font = `450 22px ${SANS}`;
  ctx.fillText('Deep carbon dark with razor-sharp emerald.', 44, 444);

  ctx.fillStyle = PRIMARY;
  ctx.font = `700 21px ${MONO}`;
  ctx.fillText('hydra-obsidian', 44, 500);
  ctx.fillStyle = MUTED;
  ctx.font = `450 22px ${SANS}`;
  ctx.fillText('Matte obsidian charcoal + Theme Studio JSON.', 44, 532);
}

function drawDropZone(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = MUTED;
  ctx.font = `500 19px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('DROP ZONE', 44, 52);

  ctx.fillStyle = DARK;
  ctx.font = `700 38px ${MONO}`;
  ctx.fillText('manifest_pack.lua', 44, 96);

  ctx.fillStyle = MUTED;
  ctx.font = `450 24px ${SANS}`;
  ctx.fillText('.lua · .zip · Steam store URL', 44, 154);

  roundRect(ctx, 44, 244, S - 88, 138, 22);
  ctx.fillStyle = '#ffffff';
  ctx.fill();
  ctx.strokeStyle = PRIMARY;
  ctx.lineWidth = 4;
  ctx.stroke();

  // Folder icon
  ctx.strokeStyle = PRIMARY;
  ctx.lineWidth = 4;
  roundRect(ctx, 98, 290, 52, 42, 6);
  ctx.stroke();

  ctx.fillStyle = PRIMARY;
  ctx.font = `700 36px ${SANS}`;
  ctx.textBaseline = 'middle';
  ctx.fillText('Open .lua / URL', 174, 314);

  ctx.textBaseline = 'top';
  ctx.textAlign = 'center';
  ctx.fillStyle = MUTED;
  ctx.font = `450 22px ${SANS}`;
  ctx.fillText('Parses AppIDs, depot keys & FitGirl URLs.', S / 2, 456);
  ctx.fillText('Drop anywhere on the launcher window.', S / 2, 490);
  ctx.textAlign = 'left';
}

function drawEngineMode(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = MUTED;
  ctx.font = `500 19px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('FITGIRL ENGINE', 44, 48);

  ctx.fillStyle = PRIMARY;
  ctx.font = `700 74px ${MONO}`;
  ctx.textAlign = 'center';
  ctx.fillText('nat <> api', S / 2, 132);

  ctx.fillStyle = DARK;
  ctx.font = `500 25px ${SANS}`;
  ctx.fillText('Hybrid fuses native parser + API.', S / 2, 236);
  ctx.textAlign = 'left';

  drawPill(ctx, 92, 304, '• HYBRID', PRIMARY, '#ffffff', 22, 26, 14);
  ctx.fillStyle = MUTED;
  ctx.font = `500 22px ${SANS}`;
  ctx.textBaseline = 'middle';
  ctx.fillText('or', 298, 330);
  drawPill(ctx, 344, 304, '• NATIVE', CARD_TINT, DARK, 22, 24, 14, BORDER);

  ctx.textAlign = 'center';
  ctx.textBaseline = 'top';
  ctx.fillStyle = DARK;
  ctx.font = `500 23px ${SANS}`;
  ctx.fillText('Works offline-first with direct HTML', S / 2, 412);
  ctx.fillText('or blazturk/fitgirl-repacks-api server.', S / 2, 448);

  ctx.fillStyle = MUTED;
  ctx.font = `500 21px ${MONO}`;
  ctx.fillText('fitgirlEngine(Hybrid, Native)', S / 2, 524);
  ctx.textAlign = 'left';
}

function drawDesktopMark(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  // Draw crisp 16x16 pixel LuaRepaks emerald emblem centered
  const grid = [
    '......GGG.......',
    '....GGLLG.......',
    '...GLLG...G.....',
    '..GLLG..GLLG....',
    '.GLLG..GLWWLG...',
    '.GLG..GLGDDGLG..',
    '.GLG..GLLDDLLG..',
    '.GLG..GMLWWLMG..',
    '.GLG..GMMWWMMG..',
    '.GLG..GMGWWGMG..',
    '.GLLG..GMMMMG...',
    '..GLLG..GGGG....',
    '...GLLLGGGGGG...',
    '....GGLLLLLLG...',
    '......GGGGGG....',
    '................',
  ];
  const palette: Record<string, string> = {
    D: DARK,
    G: PRIMARY,
    M: BRIGHT,
    L: '#34d399',
    W: '#d1fae5',
  };
  const cell = 12;
  const startX = (S - 16 * cell) / 2;
  const startY = 124;
  grid.forEach((row, y) => {
    [...row].forEach((ch, x) => {
      const col = palette[ch];
      if (col) {
        ctx.fillStyle = col;
        ctx.fillRect(startX + x * cell, startY + y * cell, cell, cell);
      }
    });
  });

  ctx.textAlign = 'center';
  ctx.textBaseline = 'top';
  ctx.fillStyle = DARK;
  ctx.font = `700 48px ${SANS}`;
  ctx.fillText('LuaRepaks', S / 2, 360);

  ctx.fillStyle = PRIMARY;
  ctx.font = `600 32px ${SANS}`;
  ctx.fillText('Desktop App', S / 2, 428);

  ctx.fillStyle = MUTED;
  ctx.font = `450 21px ${SANS}`;
  ctx.fillText('Built on .NET 8 WPF · Win-x64 Portable.', S / 2, 496);
  ctx.textAlign = 'left';
}

function drawCatalogGrid(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = MUTED;
  ctx.font = `500 20px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('CATALOG FILTERS', 48, 60);

  const cards: Array<[string, string, boolean]> = [
    ['Hot Now', '24', true],
    ['FitGirl', '86', false],
    ['Pink Paw', '19', false],
    ['Updates', '12', false],
  ];

  cards.forEach(([label, count, active], i) => {
    const col = i % 2;
    const row = Math.floor(i / 2);
    const x = 48 + col * 282;
    const y = 148 + row * 210;
    const w = 262;
    const h = 186;

    roundRect(ctx, x, y, w, h, 24);
    ctx.fillStyle = active ? DARK : '#ffffff';
    ctx.fill();
    if (!active) {
      ctx.strokeStyle = BORDER;
      ctx.lineWidth = 3;
      ctx.stroke();
    }

    ctx.fillStyle = active ? '#ffffff' : DARK;
    ctx.font = `600 32px ${SANS}`;
    ctx.fillText(label, x + 28, y + 30);

    ctx.font = `700 58px ${SANS}`;
    ctx.fillText(count, x + 28, y + 92);
  });
}

function drawPostInstall(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = MUTED;
  ctx.font = `500 20px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('POST-INSTALL TOOLKIT', 44, 52);

  ctx.fillStyle = DARK;
  ctx.font = `500 34px ${SANS}`;
  const lines = [
    'Steamless strips SteamStub',
    'DRM cleanly from local .exe',
    'binaries. Denuvo fixes and',
    'CloudRedirect sync without',
    'touching Steam core files.',
  ];
  lines.forEach((l, i) => ctx.fillText(l, 44, 114 + i * 48));

  ctx.fillStyle = MUTED;
  ctx.font = `500 24px ${MONO}`;
  ctx.fillText('pipeline:', 44, 412);
  ctx.fillStyle = PRIMARY;
  ctx.font = `700 24px ${MONO}`;
  ctx.fillText('unlocker + save-zip', 186, 412);

  drawPill(ctx, 44, 476, '• STEAMLESS CLI', PALE, DARK, 22, 22, 12);
}

function drawModulesList(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);

  ctx.fillStyle = MUTED;
  ctx.font = `500 20px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('MODULES', 42, 46);

  const items = [
    'appinfo.vdf',
    'LuaVault.db',
    'MonoTorrent.dll',
    'Steamless.CLI.exe',
    'CloudRedirect.dll',
    'SaveBackup.zip',
  ];

  items.forEach((name, idx) => {
    const y = 104 + idx * 80;
    if (idx % 2 === 0) {
      roundRect(ctx, 42, y, S - 84, 66, 12);
      ctx.fillStyle = CARD_TINT;
      ctx.fill();
    }
    ctx.fillStyle = DARK;
    ctx.font = `600 30px ${MONO}`;
    ctx.textBaseline = 'middle';
    ctx.fillText(name, 66, y + 34);
  });
}

function drawPortableBuild(ctx: CanvasRenderingContext2D, S: number) {
  ctx.fillStyle = BG;
  ctx.fillRect(0, 0, S, S);
  const padR = 96;

  ctx.fillStyle = MUTED;
  ctx.font = `500 20px ${MONO}`;
  ctx.textBaseline = 'top';
  ctx.fillText('PORTABLE RELEASE', 42, 52);

  ctx.fillStyle = DARK;
  ctx.font = `700 36px ${MONO}`;
  ctx.fillText('LuaRepaks-x64.zip', 42, 102);

  ctx.fillStyle = MUTED;
  ctx.font = `500 23px ${SANS}`;
  ctx.fillText('71.4 MB · .NET 8 Self-Contained', 42, 162);

  const stats: Array<[string, string, string]> = [
    ['portable exe', PRIMARY, '1'],
    ['dark themes', BRIGHT, '7'],
    ['settings tabs', SOFT, '9'],
  ];

  stats.forEach(([label, col, val], i) => {
    const y = 248 + i * 74;
    roundRect(ctx, 42, y + 4, 28, 28, 6);
    ctx.fillStyle = col;
    ctx.fill();
    ctx.fillStyle = DARK;
    ctx.font = `600 32px ${SANS}`;
    ctx.fillText(label, 88, y);
    ctx.textAlign = 'right';
    ctx.font = `700 34px ${SANS}`;
    ctx.fillText(val, S - padR, y);
    ctx.textAlign = 'left';
  });

  ctx.fillStyle = PRIMARY;
  ctx.font = `600 24px ${SANS}`;
  ctx.fillText('Portable build, v2.0.0 win-x64', 42, 528);
}

const cache = new Map<MosaicTileId, string>();

export function getMosaicTileDataUrl(id: MosaicTileId): string {
  const existing = cache.get(id);
  if (existing) return existing;

  const S = 640;
  const canvas = document.createElement('canvas');
  canvas.width = S;
  canvas.height = S;
  const ctx = canvas.getContext('2d');
  if (!ctx) return '';

  switch (id) {
    case 'faceted-mark':
      drawFacetedMark(ctx, S);
      break;
    case 'step-01':
      drawStepTile(ctx, S, '01', 'Search Catalog', 'FITGIRL + STEAM STORE');
      break;
    case 'step-02':
      drawStepTile(ctx, S, '02', 'Resolve Sources', '5 MANIFEST PROVIDERS');
      break;
    case 'selected-repack':
      drawSelectedRepack(ctx, S);
      break;
    case 'manifest-sources':
      drawManifestSources(ctx, S);
      break;
    case 'library-counts':
      drawLibraryCounts(ctx, S);
      break;
    case 'step-03':
      drawStepTile(ctx, S, '03', 'Launch & Play', 'UNIFIED TORRENT QUEUE');
      break;
    case 'download-queue':
      drawDownloadQueue(ctx, S);
      break;
    case 'filter-source':
      drawFilterSource(ctx, S);
      break;
    case 'themes-metric':
      drawThemesMetric(ctx, S);
      break;
    case 'drop-zone':
      drawDropZone(ctx, S);
      break;
    case 'engine-mode':
      drawEngineMode(ctx, S);
      break;
    case 'desktop-mark':
      drawDesktopMark(ctx, S);
      break;
    case 'catalog-grid':
      drawCatalogGrid(ctx, S);
      break;
    case 'post-install':
      drawPostInstall(ctx, S);
      break;
    case 'modules-list':
      drawModulesList(ctx, S);
      break;
    case 'portable-build':
      drawPortableBuild(ctx, S);
      break;
  }

  const url = canvas.toDataURL('image/png');
  cache.set(id, url);
  return url;
}
