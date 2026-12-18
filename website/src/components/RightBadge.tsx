import { useState } from 'react';
import { GITHUB_REPO_URL } from '../data/luarepaksData';
import { BadgeEmblemIcon, GitHubIcon } from './DitherIcons';

export function RightBadge() {
  const [mobileOpen, setMobileOpen] = useState(false);

  return (
    <>
      <button
        type="button"
        className={`lr-badge-mobile-chip ${mobileOpen ? 'is-open' : ''}`.trim()}
        aria-label={mobileOpen ? 'Hide LuaRepaks badge' : 'Show LuaRepaks badge'}
        onClick={() => setMobileOpen((v) => !v)}
      >
        <BadgeEmblemIcon />
      </button>

      <a
        id="lr-badge"
        href={GITHUB_REPO_URL}
        target="_blank"
        rel="noopener noreferrer"
        className={mobileOpen ? 'is-open' : ''}
        aria-label="LuaRepaks on GitHub"
      >
        <span className="lr-badge-emblem">
          <BadgeEmblemIcon />
        </span>
        <span className="lr-badge-gh">
          <GitHubIcon size={17} />
        </span>
        <span className="lr-badge-text">LUAREPAKS</span>
      </a>
    </>
  );
}
