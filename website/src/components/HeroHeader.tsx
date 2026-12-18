import { useEffect, useRef } from 'react';
import gsap from 'gsap';
import { Copy } from './Copy';
import { OrbitIcon } from './DitherIcons';

interface HeroHeaderProps {
  onScrollDown: () => void;
}

export function HeroHeader({ onScrollDown }: HeroHeaderProps) {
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

        <Copy mode="slide" immediate delay={0.16} stagger={0.07}>
          <p className="lr-hero-copy">
            Hydra-inspired desktop launcher for Steam manifests and FitGirl Repacks.
          </p>
        </Copy>
      </div>
    </section>
  );
}
