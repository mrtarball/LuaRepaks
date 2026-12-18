import { useEffect, useRef } from 'react';
import gsap from 'gsap';
import { GITHUB_LATEST_EXE_URL, GITHUB_REPO_URL } from '../data/luarepaksData';
import { Copy } from './Copy';
import { DownloadIcon, GitHubIcon, OrbitIcon } from './DitherIcons';

interface HeroHeaderProps {
  onScrollDown: () => void;
  onOpenDownload: () => void;
}

export function HeroHeader({ onScrollDown, onOpenDownload }: HeroHeaderProps) {
  const btnRef = useRef<HTMLButtonElement | null>(null);

  useEffect(() => {
    const btn = btnRef.current;
    if (!btn) return;
    const tween = gsap.fromTo(
      btn,
      { scale: 0, opacity: 0 },
      {
        scale: 1,
        opacity: 1,
        duration: 0.6,
        delay: 0.18,
        ease: 'power3.out',
      },
    );
    return () => {
      tween.kill();
    };
  }, []);

  return (
    <section id="top" className="lr-page-header">
      <div className="lr-hero-top">
        <Copy mode="slide" immediate delay={0.04} stagger={0.1}>
          <h1 className="lr-hero-heading">
            About
            <span className="lr-hero-subtitle">LuaRepaks</span>
          </h1>
        </Copy>
      </div>

      <div className="lr-hero-meta">
        <button
          ref={btnRef}
          type="button"
          className="di-trigger lr-scroll-btn"
          aria-label="Scroll to content"
          onClick={onScrollDown}
        >
          <OrbitIcon />
        </button>

        <div className="lr-hero-copy-col">
          <Copy mode="slide" immediate delay={0.16} stagger={0.07}>
            <p className="lr-hero-copy">
              Hydra-inspired desktop launcher for Steam manifests and FitGirl Repacks.
            </p>
          </Copy>

          <div className="lr-hero-actions">
            <a
              href={GITHUB_LATEST_EXE_URL}
              download="LuaRepaks.exe"
              className="lr-hero-dl-btn"
            >
              <DownloadIcon />
              <span>Download LuaRepaks.exe</span>
            </a>
            <button
              type="button"
              className="lr-hero-ghost-btn"
              onClick={onOpenDownload}
            >
              Release Options
            </button>
            <a
              href={GITHUB_REPO_URL}
              target="_blank"
              rel="noopener noreferrer"
              className="lr-hero-ghost-btn"
            >
              <GitHubIcon size={16} />
              <span>GitHub</span>
            </a>
          </div>
        </div>
      </div>
    </section>
  );
}
