import { useEffect, useRef } from 'react';
import gsap from 'gsap';
import { ScrollTrigger } from 'gsap/ScrollTrigger';
import {
  FOOTER_LINKS,
  GITHUB_LATEST_EXE_URL,
  GITHUB_REPO_URL,
  LUATOOLS_WEB_URL,
} from '../data/luarepaksData';
import { DitherImage } from '../shaders/DitherImage';
import { DownloadIcon, GitHubIcon, GlobeIcon } from './DitherIcons';

gsap.registerPlugin(ScrollTrigger);

interface FooterSectionProps {
  onNavigate: (href: string) => void;
  onOpenDownload: () => void;
  onOpenLicense: () => void;
}

export function FooterSection({
  onNavigate,
  onOpenDownload,
  onOpenLicense,
}: FooterSectionProps) {
  const footerRef = useRef<HTMLElement | null>(null);
  const leftHandSlideRef = useRef<HTMLDivElement | null>(null);
  const rightHandSlideRef = useRef<HTMLDivElement | null>(null);
  const leftHandParallaxRef = useRef<HTMLDivElement | null>(null);
  const rightHandParallaxRef = useRef<HTMLDivElement | null>(null);
  const wordmarkRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    const footer = footerRef.current;
    if (!footer) return;

    const ctx = gsap.context(() => {
      // Hands slide in horizontally from ±125% -> 0% on ScrollTrigger ("top 75%")
      if (leftHandSlideRef.current) {
        gsap.fromTo(
          leftHandSlideRef.current,
          { xPercent: -125 },
          {
            xPercent: 0,
            duration: 0.85,
            ease: 'power3.out',
            scrollTrigger: {
              trigger: footer,
              start: 'top 75%',
              once: true,
            },
          },
        );
      }

      if (rightHandSlideRef.current) {
        gsap.fromTo(
          rightHandSlideRef.current,
          { xPercent: 125 },
          {
            xPercent: 0,
            duration: 0.85,
            ease: 'power3.out',
            scrollTrigger: {
              trigger: footer,
              start: 'top 75%',
              once: true,
            },
          },
        );
      }

      // Wordmark split characters animate up from center stagger (0.35s)
      if (wordmarkRef.current) {
        const chars = wordmarkRef.current.querySelectorAll('.lr-wordmark-char');
        gsap.fromTo(
          chars,
          { yPercent: 115 },
          {
            yPercent: 0,
            duration: 0.78,
            stagger: { amount: 0.35, from: 'center' },
            ease: 'power3.out',
            scrollTrigger: {
              trigger: footer,
              start: 'top 70%',
              once: true,
            },
          },
        );
      }
    }, footer);

    // Lerped (0.05) mouse parallax in gsap.ticker matching Whale Mix
    let targetX = 0;
    let targetY = 0;
    let currX = 0;
    let currY = 0;

    const onPointerMove = (e: PointerEvent) => {
      const nx = (e.clientX / Math.max(1, window.innerWidth) - 0.5) * 2;
      const ny = (e.clientY / Math.max(1, window.innerHeight) - 0.5) * 2;
      targetX = nx * 28;
      targetY = ny * 20;
    };

    const tick = () => {
      currX += (targetX - currX) * 0.05;
      currY += (targetY - currY) * 0.05;
      if (leftHandParallaxRef.current) {
        leftHandParallaxRef.current.style.transform = `translate3d(${currX.toFixed(2)}px, ${(-currY).toFixed(2)}px, 0) scale(1.24)`;
      }
      if (rightHandParallaxRef.current) {
        rightHandParallaxRef.current.style.transform = `translate3d(${(-currX).toFixed(2)}px, ${(-currY).toFixed(2)}px, 0) scale(1.24)`;
      }
    };

    window.addEventListener('pointermove', onPointerMove, { passive: true });
    gsap.ticker.add(tick);

    return () => {
      ctx.revert();
      window.removeEventListener('pointermove', onPointerMove);
      gsap.ticker.remove(tick);
    };
  }, []);

  const leftChars = [...'Lua'];
  const rightChars = [...'Repaks'];

  return (
    <footer id="footer" ref={footerRef} className="lr-footer">
      {/* Background Reaching Hands with Bayer-Dither Shader + Lerped Mouse Parallax */}
      <div className="lr-footer-hands" aria-hidden="true">
        <div className="lr-footer-hand-wrap is-left">
          <div ref={leftHandSlideRef} className="lr-footer-hand-inner">
            <div ref={leftHandParallaxRef} className="lr-footer-hand-inner">
              <DitherImage
                src="/images/hand-left.png"
                alt=""
                darkColor="#f3fbf6"
                lightColor="#09944f"
                pixelSize={2}
                matrixSize={4}
                alphaCutout
                trackWindowPointer
                biasNoiseScale={3.0}
                biasNoiseSpeed={0.5}
                biasStrength={1.0}
              />
            </div>
          </div>
        </div>

        <div className="lr-footer-hand-wrap is-right">
          <div ref={rightHandSlideRef} className="lr-footer-hand-inner">
            <div ref={rightHandParallaxRef} className="lr-footer-hand-inner">
              <DitherImage
                src="/images/hand-right.png"
                alt=""
                darkColor="#f3fbf6"
                lightColor="#09944f"
                pixelSize={2}
                matrixSize={4}
                alphaCutout
                trackWindowPointer
                biasNoiseScale={3.0}
                biasNoiseSpeed={0.5}
                biasStrength={1.0}
              />
            </div>
          </div>
        </div>
      </div>

      {/* Top Row: Footer Navigation & Project Description */}
      <div className="container lr-footer-content">
        <nav className="lr-footer-nav" aria-label="Footer">
          {FOOTER_LINKS.map((link) => (
            <a
              key={link.label}
              href={link.href}
              className="lr-footer-link"
              onClick={(e) => {
                e.preventDefault();
                if (link.action === 'download') {
                  onOpenDownload();
                } else if (link.action === 'license') {
                  onOpenLicense();
                } else {
                  onNavigate(link.href);
                }
              }}
            >
              {link.label}
            </a>
          ))}
        </nav>

        <div className="lr-footer-aside">
          <p className="lr-footer-blurb">
            An open-source Windows desktop launcher for Steam manifests and FitGirl Repacks. Built on .NET 8 WPF with a matte obsidian UI, unified MonoTorrent queue, and 7 non-purple themes. Redesigned from LuaTools 1.3.4.
          </p>

          <div className="lr-footer-socials">
            <a
              href={GITHUB_REPO_URL}
              target="_blank"
              rel="noopener noreferrer"
              className="lr-footer-social"
            >
              <GitHubIcon size={19} />
              <span>GitHub</span>
            </a>

            <a
              href={GITHUB_LATEST_EXE_URL}
              download="LuaRepaks.exe"
              className="lr-footer-social"
            >
              <DownloadIcon />
              <span>Download .exe</span>
            </a>

            <button
              type="button"
              className="lr-footer-social"
              onClick={onOpenDownload}
            >
              <DownloadIcon />
              <span>Portable v2.0</span>
            </button>

            <a
              href={LUATOOLS_WEB_URL}
              target="_blank"
              rel="noopener noreferrer"
              className="lr-footer-social"
            >
              <GlobeIcon />
              <span>lua.tools</span>
            </a>
          </div>
        </div>
      </div>

      {/* Bottom Massive Split Wordmark */}
      <div className="container lr-footer-wordmark-wrap">
        <div ref={wordmarkRef} className="lr-footer-wordmark" aria-label="LuaRepaks">
          <span className="lr-wordmark-part">
            {leftChars.map((ch, idx) => (
              <span key={`l-${idx}`} className="lr-wordmark-char">
                {ch}
              </span>
            ))}
          </span>
          <span className="lr-wordmark-part">
            {rightChars.map((ch, idx) => (
              <span key={`r-${idx}`} className="lr-wordmark-char">
                {ch}
              </span>
            ))}
          </span>
        </div>
      </div>
    </footer>
  );
}
