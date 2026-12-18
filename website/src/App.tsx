import { useCallback, useEffect, useRef, useState } from 'react';
import gsap from 'gsap';
import { ScrollTrigger } from 'gsap/ScrollTrigger';
import Lenis from 'lenis';
import { CursorFluidCanvas } from './shaders/CursorFluidCanvas';
import { FloatingMenu } from './components/FloatingMenu';
import { RightBadge } from './components/RightBadge';
import { HeroHeader } from './components/HeroHeader';
import { ProjectIntro } from './components/ProjectIntro';
import { MosaicSection } from './components/MosaicSection';
import { OpenSpecsSection } from './components/OpenSpecsSection';
import { StatementBanner } from './components/StatementBanner';
import { FooterSection } from './components/FooterSection';
import { DetailModal, type ModalState } from './components/DetailModal';

gsap.registerPlugin(ScrollTrigger);

export function App() {
  const lenisRef = useRef<Lenis | null>(null);
  const [modalState, setModalState] = useState<ModalState>({ kind: 'closed' });

  // Lenis smooth scroll wired directly into GSAP ScrollTrigger & ticker
  useEffect(() => {
    const lenis = new Lenis({
      duration: 1.15,
      easing: (t) => Math.min(1, 1.001 - Math.pow(2, -10 * t)),
      smoothWheel: true,
      touchMultiplier: 1.4,
    });
    lenisRef.current = lenis;

    lenis.on('scroll', ScrollTrigger.update);

    const onTick = (time: number) => {
      lenis.raf(time * 1000);
    };
    gsap.ticker.add(onTick);
    gsap.ticker.lagSmoothing(0);

    // Keep --vw CSS custom property accurate on resize
    const updateVw = () => {
      document.documentElement.style.setProperty('--vw', `${window.innerWidth * 0.01}px`);
    };
    updateVw();
    window.addEventListener('resize', updateVw);

    return () => {
      window.removeEventListener('resize', updateVw);
      gsap.ticker.remove(onTick);
      lenis.destroy();
      lenisRef.current = null;
    };
  }, []);

  const scrollToTarget = useCallback((href: string) => {
    const target = href === '#top' ? 0 : document.querySelector<HTMLElement>(href);
    if (lenisRef.current) {
      if (target === 0) {
        lenisRef.current.scrollTo(0, { duration: 1.1 });
      } else if (target) {
        lenisRef.current.scrollTo(target, { duration: 1.1 });
      }
    } else if (target === 0) {
      window.scrollTo({ top: 0, behavior: 'smooth' });
    } else if (target) {
      target.scrollIntoView({ behavior: 'smooth' });
    }
  }, []);

  return (
    <>
      <CursorFluidCanvas />

      <FloatingMenu
        onNavigate={scrollToTarget}
        onOpenDownload={() => setModalState({ kind: 'download' })}
      />

      <RightBadge />

      <main>
        <HeroHeader
          onScrollDown={() => scrollToTarget('#intro')}
          onOpenDownload={() => setModalState({ kind: 'download' })}
        />
        <ProjectIntro />
        <MosaicSection />
        <OpenSpecsSection
          onSelectSpec={(spec) => setModalState({ kind: 'spec', spec })}
        />
        <StatementBanner />
      </main>

      <FooterSection
        onNavigate={scrollToTarget}
        onOpenDownload={() => setModalState({ kind: 'download' })}
        onOpenLicense={() => setModalState({ kind: 'license' })}
      />

      <DetailModal
        state={modalState}
        onClose={() => setModalState({ kind: 'closed' })}
      />
    </>
  );
}

export default App;
