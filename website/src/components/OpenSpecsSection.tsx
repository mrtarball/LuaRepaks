import { useEffect, useRef } from 'react';
import gsap from 'gsap';
import { ScrollTrigger } from 'gsap/ScrollTrigger';
import { OPEN_SPECS, type OpenSpecItem } from '../data/luarepaksData';
import { Copy } from './Copy';
import { ExternalLinkIcon } from './DitherIcons';

gsap.registerPlugin(ScrollTrigger);

interface OpenSpecsSectionProps {
  onSelectSpec: (spec: OpenSpecItem) => void;
}

export function OpenSpecsSection({ onSelectSpec }: OpenSpecsSectionProps) {
  const sectionRef = useRef<HTMLElement | null>(null);
  const listRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    const list = listRef.current;
    if (!list) return;

    const ctx = gsap.context(() => {
      const titles = list.querySelectorAll('.lr-open-row-title');
      const tags = list.querySelectorAll('.lr-open-tag');
      const arrows = list.querySelectorAll('.lr-open-arrow');

      gsap.fromTo(
        titles,
        { y: 18, opacity: 0 },
        {
          y: 0,
          opacity: 1,
          duration: 0.55,
          stagger: 0.055,
          ease: 'power3.out',
          scrollTrigger: {
            trigger: list,
            start: 'top 84%',
            once: true,
          },
        },
      );

      gsap.fromTo(
        tags,
        { scale: 0, opacity: 0 },
        {
          scale: 1,
          opacity: 1,
          duration: 0.5,
          stagger: 0.055,
          ease: 'power3.out',
          scrollTrigger: {
            trigger: list,
            start: 'top 84%',
            once: true,
          },
        },
      );

      gsap.fromTo(
        arrows,
        { scale: 0, opacity: 0 },
        {
          scale: 1,
          opacity: 1,
          duration: 0.5,
          stagger: 0.055,
          delay: 0.06,
          ease: 'power3.out',
          scrollTrigger: {
            trigger: list,
            start: 'top 84%',
            once: true,
          },
        },
      );
    }, list);

    return () => ctx.revert();
  }, []);

  return (
    <section id="specs" ref={sectionRef} className="lr-open-specs">
      <div className="container">
        <div className="lr-open-header">
          <div className="lr-open-meta">
            <Copy mode="flicker">
              <p className="mono sm">SYSTEM SPECS /</p>
            </Copy>
            <Copy mode="flicker">
              <p className="mono sm">(08)</p>
            </Copy>
          </div>

          <Copy mode="slide" stagger={0.12}>
            <h2 className="lr-open-title">
              Open
              <br />
              Specs
            </h2>
          </Copy>
        </div>

        <div ref={listRef} className="lr-open-list">
          {OPEN_SPECS.map((item) => (
            <button
              key={item.id}
              type="button"
              className="lr-open-row di-trigger"
              onClick={() => onSelectSpec(item)}
            >
              <span className="lr-open-row-title">{item.title}</span>

              <span className="lr-open-row-right">
                <span className="lr-open-tag">
                  <span className="lr-open-dot" aria-hidden="true" />
                  <span>{item.tag}</span>
                </span>
                <span className="lr-open-status">{item.status}</span>
                <span className="lr-open-arrow" aria-hidden="true">
                  <ExternalLinkIcon />
                </span>
              </span>
            </button>
          ))}
        </div>
      </div>
    </section>
  );
}
