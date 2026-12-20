import { useEffect, useRef } from 'react';
import gsap from 'gsap';
import { ScrollTrigger } from 'gsap/ScrollTrigger';
import { GITHUB_LATEST_SETUP_URL, GITHUB_REPO_URL } from '../data/luarepaksData';
import { HeroLiquidCanvas } from '../shaders/HeroLiquidCanvas';
import { Copy } from './Copy';
import { DownloadIcon, OrbitIcon } from './DitherIcons';

gsap.registerPlugin(ScrollTrigger);

interface HeroHeaderProps {
  onScrollDown: () => void;
  onOpenDownload: () => void;
}

export function HeroHeader({ onScrollDown, onOpenDownload }: HeroHeaderProps) {
  const sectionRef = useRef<HTMLElement | null>(null);
  const wordmarkRef = useRef<HTMLHeadingElement | null>(null);
  const orbitRef = useRef<HTMLButtonElement | null>(null);
  const controlsRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    const section = sectionRef.current;
    if (!section) return;

    const ctx = gsap.context(() => {
      if (wordmarkRef.current) {
        const chars = wordmarkRef.current.querySelectorAll('.lr-poster-char');
        gsap.fromTo(
          chars,
          { yPercent: 118, opacity: 0 },
          {
            yPercent: 0,
            opacity: 1,
            duration: 0.85,
            stagger: 0.032,
            delay: 0.06,
            ease: 'power4.out',
          },
        );

        // Scrubbed vertical parallax as user scrolls out of landing hero
        gsap.to(wordmarkRef.current, {
          yPercent: -22,
          ease: 'none',
          scrollTrigger: {
            trigger: section,
            start: 'top top',
            end: 'bottom top',
            scrub: true,
          },
        });
      }

      if (orbitRef.current) {
        gsap.fromTo(
          orbitRef.current,
          { scale: 0, opacity: 0 },
          { scale: 1, opacity: 1, duration: 0.65, delay: 0.3, ease: 'power3.out' },
        );
      }

      if (controlsRef.current) {
        gsap.fromTo(
          controlsRef.current,
          { y: 16, opacity: 0 },
          { y: 0, opacity: 1, duration: 0.65, delay: 0.36, ease: 'power3.out' },
        );
      }
    }, section);

    return () => ctx.revert();
  }, []);

  const brandChars = [...'LuaRepaks'];

  return (
    <section id="top" ref={sectionRef} className="lr-page-header">
      {/* Live Full-Bleed GLSL Liquid Emerald Silk, Topographic Contours & Click Shockwaves */}
      <HeroLiquidCanvas />

      {/* Top-Right Minimal Swiss Stamp */}
      <div className="lr-hero-topbar">
        <Copy mode="flicker" immediate delay={0.14}>
          <div className="lr-hero-stamp">
            <p className="mono sm">V2.0.0 — WIN X64</p>
            <p className="mono sm lr-hero-stamp-hint">CLICK TO PULSE</p>
          </div>
        </Copy>
      </div>

      {/* Center Monumental Edge-to-Edge Poster Wordmark */}
      <div className="lr-hero-poster">
        <Copy mode="flicker" immediate delay={0.08}>
          <p className="mono sm lr-hero-index">00 / DESKTOP LAUNCHER</p>
        </Copy>

        <h1 ref={wordmarkRef} className="lr-poster-title" aria-label="LuaRepaks">
          {brandChars.map((ch, idx) => (
            <span key={`hc-${idx}`} className="lr-poster-char-mask">
              <span className="lr-poster-char">{ch}</span>
            </span>
          ))}
        </h1>
      </div>

      {/* Bottom Asymmetric Editorial Anchor */}
      <div className="lr-hero-bottom">
        <div className="lr-hero-bottom-left">
          <button
            ref={orbitRef}
            type="button"
            className="di-trigger lr-scroll-btn"
            aria-label="Scroll to content"
            onClick={onScrollDown}
          >
            <OrbitIcon />
          </button>

          <div ref={controlsRef} className="lr-hero-controls">
            <a
              href={GITHUB_LATEST_SETUP_URL}
              download="LuaRepaks-Setup-v2.0.0-x64.exe"
              className="lr-hero-dl-btn"
            >
              <DownloadIcon />
              <span>Download Setup</span>
            </a>

            <div className="lr-hero-inline-links">
              <button
                type="button"
                className="lr-hero-text-link"
                onClick={onOpenDownload}
              >
                Releases
              </button>
              <span className="lr-hero-link-sep" aria-hidden="true">/</span>
              <a
                href={GITHUB_REPO_URL}
                target="_blank"
                rel="noopener noreferrer"
                className="lr-hero-text-link"
              >
                GitHub ↗
              </a>
            </div>
          </div>
        </div>

        <div className="lr-hero-bottom-right">
          <Copy mode="slide" immediate delay={0.28} stagger={0.08}>
            <p className="lr-hero-manifesto">
              Steam manifests &amp; FitGirl repacks.
              <br />
              One native Windows launcher.
            </p>
          </Copy>
        </div>
      </div>
    </section>
  );
}
