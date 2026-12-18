import { useId, useMemo } from 'react';

/**
 * Generates a deterministic dense 0.25x0.25 procedural SVG stipple path
 * replicating the signature dithered grain masks (.di-icon) from the reference.
 */
function buildStippleGrainPath(seed: number, step = 0.52): string {
  const parts: string[] = [];
  let s = seed;
  const rand = () => {
    s = (s * 1664525 + 1013904223) >>> 0;
    return s / 4294967296;
  };
  for (let y = 0; y < 24; y += step) {
    for (let x = 0; x < 24; x += step) {
      const checker = (Math.floor(x / step) + Math.floor(y / step)) % 2 === 0;
      if (checker || rand() > 0.42) {
        const px = x.toFixed(2);
        const py = y.toFixed(2);
        parts.push(`M${px} ${py}h.26v.26h-.26z`);
      }
    }
  }
  return parts.join('');
}

/**
 * Hero OrbitIcon: tilted -25deg 3D-occluded planetary sphere, ring, and orbiting satellite
 * rendered with both subtle 0.16 base silhouette and stipple-masked crisp layer.
 */
export function OrbitIcon() {
  const uid = useId().replace(/:/g, '');
  const grainPath = useMemo(() => buildStippleGrainPath(4217, 0.56), []);

  return (
    <svg viewBox="0 0 24 24" className="di-icon" fill="none" aria-hidden="true">
      <defs>
        <mask id={`${uid}-grain`}>
          <rect width="24" height="24" fill="black" />
          <path d={grainPath} fill="white" />
        </mask>
        <clipPath id={`${uid}-rear`}>
          <rect x="-24" y="-24" width="72" height="36" />
        </clipPath>
        <clipPath id={`${uid}-front`}>
          <rect x="-24" y="12" width="72" height="36" />
        </clipPath>
        <mask id={`${uid}-core-occlude`}>
          <rect x="-24" y="-24" width="72" height="72" fill="white" />
          <circle cx="12" cy="12" r="5.35" fill="black" />
        </mask>
      </defs>

      {/* Rear half of tilted orbit ring occluded behind sphere */}
      <g className="di-orbit-ring" transform="rotate(-25 12 12)" clipPath={`url(#${uid}-rear)`} mask={`url(#${uid}-core-occlude)`}>
        <ellipse cx="12" cy="12" rx="10.4" ry="3.7" stroke="currentColor" strokeWidth="1.25" opacity="0.22" />
        <ellipse cx="12" cy="12" rx="10.4" ry="3.7" stroke="currentColor" strokeWidth="1.25" mask={`url(#${uid}-grain)`} />
      </g>

      {/* Center stippled sphere */}
      <circle cx="12" cy="12" r="4.9" fill="currentColor" opacity="0.18" />
      <circle cx="12" cy="12" r="4.9" fill="currentColor" mask={`url(#${uid}-grain)`} />
      <circle cx="12" cy="12" r="4.9" stroke="currentColor" strokeWidth="0.7" opacity="0.75" />

      {/* Front half of tilted orbit ring + orbiting satellite */}
      <g className="di-orbit-ring" transform="rotate(-25 12 12)" clipPath={`url(#${uid}-front)`}>
        <ellipse cx="12" cy="12" rx="10.4" ry="3.7" stroke="currentColor" strokeWidth="1.4" opacity="0.22" />
        <ellipse cx="12" cy="12" rx="10.4" ry="3.7" stroke="currentColor" strokeWidth="1.4" mask={`url(#${uid}-grain)`} />
      </g>

      {/* Satellite dot on upper-right rim */}
      <g className="di-orbit-sat" transform="rotate(-25 12 12)">
        <circle cx="20.4" cy="10.4" r="1.65" fill="currentColor" />
      </g>
    </svg>
  );
}

/**
 * Stipple-dithered ExternalLinkIcon for the Open Specs list rows.
 */
export function ExternalLinkIcon() {
  const uid = useId().replace(/:/g, '');
  const grainPath = useMemo(() => buildStippleGrainPath(9103, 0.72), []);

  const iconPaths = (
    <>
      <path
        d="M14 4h6v6M10 14 20 4M18 13v6a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h6"
        stroke="currentColor"
        strokeWidth="1.6"
        strokeLinecap="square"
        strokeLinejoin="miter"
      />
    </>
  );

  return (
    <svg viewBox="0 0 24 24" className="di-icon" fill="none" aria-hidden="true">
      <defs>
        <mask id={`${uid}-grain`}>
          <rect width="24" height="24" fill="black" />
          <path d={grainPath} fill="white" />
        </mask>
      </defs>
      <g opacity="0.24">{iconPaths}</g>
      <g mask={`url(#${uid}-grain)`}>{iconPaths}</g>
    </svg>
  );
}

/**
 * Crisp-edge pixel-art LuaRepaks emerald emblem (replaces the pixel-art whale mark).
 * Draws a hexagonal crescent embracing an isometric emerald repack box with download arrow.
 */
export function PixelLuaLogo({ size = 42 }: { size?: number }) {
  // 16x16 pixel art grid
  // D = deep obsidian #04150d, G = primary emerald #078246, M = bright emerald #10b965,
  // L = mint glow #34d399, W = pale mint #a7f3d0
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
    D: '#04150d',
    G: '#09944f',
    M: '#14cc6e',
    L: '#34d399',
    W: '#d1fae5',
  };

  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 16 16"
      shapeRendering="crispEdges"
      aria-hidden="true"
    >
      {grid.map((row, y) =>
        [...row].map((cell, x) => {
          const fill = palette[cell];
          if (!fill) return null;
          return <rect key={`${x}-${y}`} x={x} y={y} width="1" height="1" fill={fill} />;
        }),
      )}
    </svg>
  );
}

/**
 * Geometric emerald badge mark for the fixed right-edge GitHub badge (replaces MBARI triangle).
 */
export function BadgeEmblemIcon() {
  return (
    <svg viewBox="0 0 24 24" width="22" height="22" fill="none" aria-hidden="true">
      <polygon
        points="2,3 22,3 12,21"
        stroke="#04150d"
        strokeWidth="2.1"
        fill="none"
      />
      <polygon points="7,6.5 17,6.5 12,15.5" fill="#09944f" />
      <rect x="11" y="7.5" width="2" height="4.5" fill="#ffffff" />
    </svg>
  );
}

export function GitHubIcon({ size = 17 }: { size?: number }) {
  return (
    <svg viewBox="0 0 16 16" width={size} height={size} fill="currentColor" aria-hidden="true">
      <path d="M8 0C3.58 0 0 3.58 0 8c0 3.54 2.29 6.53 5.47 7.59.4.07.55-.17.55-.38 0-.19-.01-.82-.01-1.49-2.01.37-2.53-.49-2.69-.94-.09-.23-.48-.94-.82-1.13-.28-.15-.68-.52-.01-.53.63-.01 1.08.58 1.23.82.72 1.21 1.87.87 2.33.66.07-.52.28-.87.51-1.07-1.78-.2-3.64-.89-3.64-3.95 0-.87.31-1.59.82-2.15-.08-.2-.36-1.02.08-2.12 0 0 .67-.21 2.2.82.64-.18 1.32-.27 2-.27s1.36.09 2 .27c1.53-1.04 2.2-.82 2.2-.82.44 1.1.16 1.92.08 2.12.51.56.82 1.27.82 2.15 0 3.07-1.87 3.75-3.65 3.95.29.25.54.73.54 1.48 0 1.07-.01 1.93-.01 2.2 0 .21.15.46.55.38A8.01 8.01 0 0 0 16 8c0-4.42-3.58-8-8-8Z" />
    </svg>
  );
}

export function ArrowRightIcon({ size = 22 }: { size?: number }) {
  return (
    <svg viewBox="0 0 24 24" width={size} height={size} fill="none" stroke="currentColor" strokeWidth="1.75" aria-hidden="true">
      <line x1="4" y1="12" x2="19" y2="12" />
      <polyline points="13 6 19 12 13 18" />
    </svg>
  );
}

export function DownloadIcon() {
  return (
    <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.75" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" />
      <polyline points="7 10 12 15 17 10" />
      <line x1="12" y1="15" x2="12" y2="3" />
    </svg>
  );
}

export function GlobeIcon() {
  return (
    <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.75" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <circle cx="12" cy="12" r="10" />
      <line x1="2" y1="12" x2="22" y2="12" />
      <path d="M12 2a15.3 15.3 0 0 1 4 10 15.3 15.3 0 0 1-4 10 15.3 15.3 0 0 1-4-10 15.3 15.3 0 0 1 4-10z" />
    </svg>
  );
}

export function TerminalIcon() {
  return (
    <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.75" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <polyline points="4 17 10 11 4 5" />
      <line x1="12" y1="19" x2="20" y2="19" />
    </svg>
  );
}
