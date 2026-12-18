import { useEffect, useRef, useState } from 'react';
import gsap from 'gsap';
import { ScrollTrigger } from 'gsap/ScrollTrigger';
import { MOSAIC_ROWS, type MosaicTileId } from '../data/luarepaksData';
import { DitherImage } from '../shaders/DitherImage';
import { Copy } from './Copy';
import { getMosaicTileDataUrl } from './MosaicTileArtwork';

gsap.registerPlugin(ScrollTrigger);

export function MosaicSection() {
  const sectionRef = useRef<HTMLElement | null>(null);
  const rowRefs = useRef<Array<HTMLDivElement | null>>([]);
  const bulletLeftRef = useRef<HTMLSpanElement | null>(null);
  const bulletRightRef = useRef<HTMLSpanElement | null>(null);
  const [tileUrls, setTileUrls] = useState<Partial<Record<MosaicTileId, string>>>({});

  // Render all 17 mosaic artworks once Google Fonts are loaded so Canvas typography is razor-sharp
  useEffect(() => {
    let cancelled = false;
    const renderAll = async () => {
      try {
        await document.fonts.ready;
      } catch {
        // Proceed with fallback fonts if needed
      }
      if (cancelled) return;
      const map: Partial<Record<MosaicTileId, string>> = {};
      for (const row of MOSAIC_ROWS) {
        for (const slot of row) {
          map[slot.id] = getMosaicTileDataUrl(slot.id);
        }
      }
      setTileUrls(map);
      requestAnimationFrame(() => ScrollTrigger.refresh());
    };
    renderAll();
    return () => {
      cancelled = true;
    };
  }, []);

  // Exact ScrollTrigger choreography matching Whale Mix (>=1001px):
  // - Eyebrow emerald squares scale 0 -> 1
  // - Each row's cards scale 0 -> 1 as row enters bottom of viewport
  // - Each row pins at top while scaling 1 -> 0 as next row scrolls over it
  useEffect(() => {
    const section = sectionRef.current;
    if (!section) return;

    const mm = gsap.matchMedia();

    const ctx = gsap.context(() => {
      const bullets = [bulletLeftRef.current, bulletRightRef.current].filter(Boolean);
      if (bullets.length > 0) {
        gsap.fromTo(
          bullets,
          { scale: 0 },
          {
            scale: 1,
            duration: 0.45,
            stagger: 0.12,
            ease: 'power3.out',
            scrollTrigger: {
              trigger: section,
              start: 'top 86%',
              once: true,
            },
          },
        );
      }
    }, section);

    mm.add('(min-width: 1001px)', () => {
      rowRefs.current.forEach((rowEl) => {
        if (!rowEl) return;
        const cards = Array.from(rowEl.querySelectorAll<HTMLElement>('.lr-mosaic-card'));
        if (cards.length === 0) return;

        gsap.set(cards, { scale: 0 });

        // Entrance: scale 0 -> 1 as row scrolls into view
        ScrollTrigger.create({
          trigger: rowEl,
          start: 'top bottom',
          end: 'bottom bottom-=10%',
          scrub: 1,
          onUpdate: (self) => {
            const s = Math.min(1, self.progress * 1.2);
            gsap.set(cards, { scale: s });
          },
        });

        // Exit: pin row at top and collapse 1 -> 0 as next row glides over it
        ScrollTrigger.create({
          trigger: rowEl,
          start: 'top top',
          end: 'bottom top',
          pin: true,
          pinSpacing: false,
          scrub: 1,
          onUpdate: (self) => {
            const s = Math.max(0, 1 - self.progress);
            gsap.set(cards, { scale: s });
          },
        });
      });
    });

    mm.add('(max-width: 1000px)', () => {
      rowRefs.current.forEach((rowEl) => {
        if (!rowEl) return;
        const cards = Array.from(rowEl.querySelectorAll<HTMLElement>('.lr-mosaic-card'));
        gsap.set(cards, { scale: 1 });
      });
    });

    return () => {
      ctx.revert();
      mm.revert();
    };
  }, []);

  return (
    <section id="mosaic" ref={sectionRef} className="lr-mosaic">
      <div className="container lr-mosaic-eyebrow">
        <div className="lr-eyebrow-item">
          <span ref={bulletLeftRef} className="lr-eyebrow-bullet" aria-hidden="true" />
          <Copy mode="flicker">
            <p className="mono sm">THE ENGINE</p>
          </Copy>
        </div>
        <div className="lr-eyebrow-item">
          <span ref={bulletRightRef} className="lr-eyebrow-bullet" aria-hidden="true" />
          <Copy mode="flicker">
            <p className="mono sm">V2.0.0 · NET8-WINDOWS</p>
          </Copy>
        </div>
      </div>

      <div className="lr-mosaic-grid">
        {MOSAIC_ROWS.map((rowSlots, rowIdx) => {
          const slotByCol = new Map(rowSlots.map((s) => [s.col, s]));
          return (
            <div
              key={`row-${rowIdx}`}
              ref={(el) => {
                rowRefs.current[rowIdx] = el;
              }}
              className="lr-mosaic-row"
            >
              {[0, 1, 2, 3].map((colIdx) => {
                const slot = slotByCol.get(colIdx as 0 | 1 | 2 | 3);
                if (!slot) {
                  return <div key={`empty-${rowIdx}-${colIdx}`} className="lr-mosaic-col" />;
                }
                const src = tileUrls[slot.id];
                return (
                  <div key={slot.id} className="lr-mosaic-col">
                    <div className="lr-mosaic-card" data-origin={slot.origin}>
                      {src && (
                        <DitherImage
                          src={src}
                          alt={slot.alt}
                          darkColor="#09944f"
                          lightColor="#f3fbf6"
                          pixelSize={1}
                          matrixSize={4}
                          light={slot.light}
                          plain={slot.plain}
                          biasNoiseScale={2.6}
                          biasNoiseSpeed={0.5}
                          biasStrength={1.2}
                        />
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
          );
        })}
      </div>
    </section>
  );
}
