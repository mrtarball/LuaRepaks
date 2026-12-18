import { useEffect, useRef, useState } from 'react';
import gsap from 'gsap';
import { NAV_ITEMS } from '../data/luarepaksData';
import { ArrowRightIcon, PixelLuaLogo } from './DitherIcons';

interface FloatingMenuProps {
  onNavigate: (href: string) => void;
  onOpenDownload: () => void;
}

export function FloatingMenu({ onNavigate, onOpenDownload }: FloatingMenuProps) {
  const [open, setOpen] = useState(false);
  const [hidden, setHidden] = useState(false);
  const [activeHref, setActiveHref] = useState('#top');
  const menuRef = useRef<HTMLDivElement | null>(null);
  const panelRef = useRef<HTMLDivElement | null>(null);
  const itemsRef = useRef<Array<HTMLAnchorElement | null>>([]);
  const lastScrollY = useRef(0);

  // Track active section in viewport for subtle emerald square indicator inside menu
  useEffect(() => {
    const ids = ['top', 'intro', 'mosaic', 'specs', 'banner', 'footer'];
    const els = ids
      .map((id) => document.getElementById(id))
      .filter(Boolean) as HTMLElement[];
    if (els.length === 0) return;

    const io = new IntersectionObserver(
      (entries) => {
        const visible = entries
          .filter((e) => e.isIntersecting)
          .sort((a, b) => b.intersectionRatio - a.intersectionRatio);
        if (visible[0]?.target?.id) {
          setActiveHref(`#${visible[0].target.id}`);
        }
      },
      { threshold: [0.2, 0.5] },
    );
    els.forEach((el) => io.observe(el));
    return () => io.disconnect();
  }, []);

  // Hide on scroll down, reveal on scroll up (stay visible when open)
  useEffect(() => {
    const onScroll = () => {
      const y = window.scrollY;
      if (open) {
        setHidden(false);
        lastScrollY.current = y;
        return;
      }
      if (y > 140 && y > lastScrollY.current + 6) {
        setHidden(true);
      } else if (y < lastScrollY.current - 6 || y <= 80) {
        setHidden(false);
      }
      lastScrollY.current = y;
    };

    window.addEventListener('scroll', onScroll, { passive: true });
    return () => window.removeEventListener('scroll', onScroll);
  }, [open]);

  // Sync body class so mobile right-edge chip hides cleanly while drawer is expanded
  useEffect(() => {
    document.body.classList.toggle('lr-menu-open', open);
    return () => {
      document.body.classList.remove('lr-menu-open');
    };
  }, [open]);

  // GSAP clip-path drawer reveal matching reference (0.48s power3.out)
  useEffect(() => {
    const panel = panelRef.current;
    if (!panel) return;
    const rows = itemsRef.current.filter(Boolean) as HTMLElement[];

    gsap.killTweensOf([panel, ...rows]);

    if (open) {
      gsap.to(panel, {
        clipPath: 'inset(0 0 0% 0)',
        duration: 0.48,
        ease: 'power3.out',
      });
      gsap.fromTo(
        rows,
        { y: 12, opacity: 0 },
        {
          y: 0,
          opacity: 1,
          duration: 0.42,
          stagger: 0.04,
          delay: 0.1,
          ease: 'power3.out',
        },
      );
    } else {
      gsap.to(panel, {
        clipPath: 'inset(0 0 100% 0)',
        duration: 0.36,
        ease: 'power3.inOut',
      });
    }
  }, [open]);

  // Close on Escape or outside click
  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpen(false);
    };
    const onClickOutside = (e: MouseEvent) => {
      if (menuRef.current && !menuRef.current.contains(e.target as Node)) {
        setOpen(false);
      }
    };
    window.addEventListener('keydown', onKey);
    window.addEventListener('mousedown', onClickOutside);
    return () => {
      window.removeEventListener('keydown', onKey);
      window.removeEventListener('mousedown', onClickOutside);
    };
  }, [open]);

  const handleLinkClick = (e: React.MouseEvent, href: string) => {
    e.preventDefault();
    setOpen(false);
    onNavigate(href);
  };

  return (
    <header
      ref={menuRef}
      className={`lr-menu ${hidden && !open ? 'is-hidden' : ''}`.trim()}
    >
      <div className="lr-menu-bar">
        <div className="lr-menu-brand">
          <a
            href="#top"
            className="lr-menu-logo"
            aria-label="LuaRepaks Home"
            onClick={(e) => handleLinkClick(e, '#top')}
          >
            <PixelLuaLogo size={42} />
          </a>
          <div className="lr-menu-brand-stack">
            <a
              href="#top"
              className="lr-menu-brand-link"
              onClick={(e) => handleLinkClick(e, '#top')}
            >
              LuaRepaks
            </a>
            <button
              type="button"
              className="lr-menu-brand-link"
              style={{ textAlign: 'left' }}
              onClick={() => {
                setOpen(false);
                onOpenDownload();
              }}
            >
              Desktop App
            </button>
          </div>
        </div>

        <button
          type="button"
          className="lr-menu-toggle"
          aria-label={open ? 'Close menu' : 'Open menu'}
          aria-expanded={open}
          data-open={open ? 'true' : 'false'}
          onClick={() => setOpen((v) => !v)}
        >
          <span className="lr-menu-burger" aria-hidden="true">
            <span />
            <span />
          </span>
        </button>
      </div>

      <div
        ref={panelRef}
        className="lr-menu-panel"
        data-open={open ? 'true' : 'false'}
        aria-hidden={!open}
      >
        <nav className="lr-menu-nav" aria-label="Main navigation">
          {NAV_ITEMS.map((item, i) => (
            <a
              key={item.index}
              ref={(el) => {
                itemsRef.current[i] = el;
              }}
              href={item.href}
              className="lr-menu-item"
              onClick={(e) => handleLinkClick(e, item.href)}
            >
              <span className="lr-menu-index">{item.index}</span>
              <span className="lr-menu-label">
                {item.label.split(' ').map((word, wi) => (
                  <span key={`${item.index}-${wi}`} className="lr-word-mask">
                    <span
                      className="lr-word-inner"
                      style={{ ['--d' as string]: `${wi * 0.035}s` }}
                    >
                      {word}
                    </span>
                  </span>
                ))}
              </span>
              {activeHref === item.href && (
                <span className="lr-menu-active-dot" aria-hidden="true" />
              )}
            </a>
          ))}
        </nav>

        <button
          type="button"
          className="lr-menu-cta"
          style={{ textAlign: 'left' }}
          onClick={() => {
            setOpen(false);
            onOpenDownload();
          }}
        >
          <span className="lr-menu-cta-index">08</span>
          <span className="lr-menu-cta-copy">
            <span className="lr-menu-cta-title">Get LuaRepaks</span>
            <span className="lr-menu-cta-sub">Portable v2.0 · GitHub</span>
          </span>
          <span className="lr-menu-cta-arrow" aria-hidden="true">
            <ArrowRightIcon size={20} />
          </span>
        </button>
      </div>
    </header>
  );
}
