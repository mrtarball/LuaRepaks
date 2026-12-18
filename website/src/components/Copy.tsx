import { useEffect, useRef, type ReactNode } from 'react';
import gsap from 'gsap';
import { ScrollTrigger } from 'gsap/ScrollTrigger';
import { SplitText } from 'gsap/SplitText';

gsap.registerPlugin(ScrollTrigger, SplitText);

interface CopyProps {
  children: ReactNode;
  mode?: 'slide' | 'flicker';
  immediate?: boolean;
  delay?: number;
  stagger?: number;
  className?: string;
}

/**
 * GSAP SplitText animation wrapper mirroring Whale Mix's Copy component:
 * - mode="slide": wraps lines in vertical-only clip mask (`overflow-clip-margin: 0.14em` so
 *   descenders and wide letters are NEVER sliced) and slides `yPercent: 120 -> 0`
 * - mode="flicker": splits chars and fades `opacity: 0 -> 1` with random stagger
 * - Re-splits cleanly on horizontal viewport resize so line wrapping stays exact
 */
export function Copy({
  children,
  mode = 'slide',
  immediate = false,
  delay = 0,
  stagger = 0.09,
  className = '',
}: CopyProps) {
  const ref = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    const el = ref.current;
    if (!el) return;

    let split: SplitText | null = null;
    let ctx: gsap.Context | null = null;
    let cancelled = false;
    let hasRevealed = false;
    let lastWidth = window.innerWidth;
    let resizeTimer = 0;

    const buildSplit = (skipAnim: boolean) => {
      ctx?.revert();
      split?.revert();
      ctx = null;
      split = null;
      if (cancelled || !ref.current) return;

      ctx = gsap.context(() => {
        if (mode === 'flicker') {
          split = SplitText.create(el, { type: 'chars,words' });
          if (skipAnim) {
            gsap.set(split.chars, { opacity: 1 });
            return;
          }
          gsap.set(split.chars, { opacity: 0 });
          const tweenConfig: gsap.TweenVars = {
            opacity: 1,
            duration: 0.05,
            delay,
            stagger: { amount: 0.35, from: 'random' },
            ease: 'none',
            onComplete: () => {
              hasRevealed = true;
            },
          };
          if (!immediate) {
            tweenConfig.scrollTrigger = {
              trigger: el,
              start: 'top 95%',
              once: true,
            };
          }
          gsap.to(split.chars, tweenConfig);
        } else {
          split = SplitText.create(el, {
            type: 'lines',
            mask: 'lines',
            linesClass: 'lr-split-line',
          });
          // Ensure SplitText's mask wrappers never slice horizontal edges or descenders
          el.querySelectorAll<HTMLElement>('.lr-split-line-mask').forEach((m) => {
            m.style.overflowX = 'visible';
            m.style.overflowY = 'clip';
            m.style.overflowClipMargin = '0.14em';
          });
          if (skipAnim) {
            gsap.set(split.lines, { yPercent: 0 });
            return;
          }
          gsap.set(split.lines, { yPercent: 120 });
          const tweenConfig: gsap.TweenVars = {
            yPercent: 0,
            duration: 0.68,
            delay,
            stagger,
            ease: 'power3.out',
            onComplete: () => {
              hasRevealed = true;
            },
          };
          if (!immediate) {
            tweenConfig.scrollTrigger = {
              trigger: el,
              start: 'top 96%',
              once: true,
            };
          }
          gsap.to(split.lines, tweenConfig);
        }
      }, el);
    };

    const setup = async () => {
      try {
        await Promise.race([
          document.fonts.ready,
          new Promise((resolve) => setTimeout(resolve, 450)),
        ]);
      } catch {
        // Ignore font readiness errors
      }
      if (!cancelled) {
        buildSplit(false);
        ScrollTrigger.refresh();
      }
    };

    setup();

    const onResize = () => {
      if (Math.abs(window.innerWidth - lastWidth) < 2) return;
      lastWidth = window.innerWidth;
      window.clearTimeout(resizeTimer);
      resizeTimer = window.setTimeout(() => {
        if (!cancelled) {
          buildSplit(hasRevealed);
          ScrollTrigger.refresh();
        }
      }, 160);
    };

    window.addEventListener('resize', onResize, { passive: true });

    return () => {
      cancelled = true;
      window.clearTimeout(resizeTimer);
      window.removeEventListener('resize', onResize);
      ctx?.revert();
      split?.revert();
    };
  }, [mode, immediate, delay, stagger]);

  return (
    <div ref={ref} className={className}>
      {children}
    </div>
  );
}
