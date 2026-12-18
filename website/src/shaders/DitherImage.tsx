import { useEffect, useRef, useState } from 'react';
import { ditherEngine } from './DitherEngine';

export interface DitherImageProps {
  src: string;
  alt: string;
  darkColor?: string;
  lightColor?: string;
  pixelSize?: number;
  matrixSize?: number;
  light?: boolean;
  plain?: boolean;
  alphaCutout?: boolean;
  lumaLift?: number;
  gamma?: number;
  biasNoiseScale?: number;
  biasNoiseSpeed?: number;
  biasStrength?: number;
  trackWindowPointer?: boolean;
  className?: string;
}

export function DitherImage({
  src,
  alt,
  darkColor = '#09944f',
  lightColor = '#f3fbf6',
  pixelSize = 2,
  matrixSize = 4,
  light = false,
  plain = false,
  alphaCutout = false,
  lumaLift = 0,
  gamma = 1,
  biasNoiseScale,
  biasNoiseSpeed,
  biasStrength,
  trackWindowPointer = false,
  className = '',
}: DitherImageProps) {
  const wrapRef = useRef<HTMLDivElement | null>(null);
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const surfaceIdRef = useRef<number>(-1);
  const [shaderReady, setShaderReady] = useState(false);

  useEffect(() => {
    if (plain) return;
    const wrap = wrapRef.current;
    const canvas = canvasRef.current;
    if (!wrap || !canvas) return;

    let cancelled = false;
    const img = new Image();
    img.crossOrigin = 'anonymous';
    img.decoding = 'async';

    img.onload = () => {
      if (cancelled) return;
      const id = ditherEngine.register({
        targetCanvas: canvas,
        imageSource: img,
        darkColor,
        lightColor,
        pixelSize: light ? 1 : pixelSize,
        matrixSize,
        lightOverlay: light,
        alphaCutout,
        lumaLift,
        gamma,
        biasNoiseScale,
        biasNoiseSpeed,
        biasStrength,
      });
      surfaceIdRef.current = id;
      setShaderReady(id >= 0);
    };
    img.src = src;

    const io = new IntersectionObserver(
      (entries) => {
        const entry = entries[0];
        if (surfaceIdRef.current >= 0 && entry) {
          ditherEngine.setVisible(surfaceIdRef.current, entry.isIntersecting);
        }
      },
      { rootMargin: '180px 0px' },
    );
    io.observe(wrap);

    const ro = new ResizeObserver(() => {
      if (surfaceIdRef.current >= 0) {
        ditherEngine.resizeSurface(surfaceIdRef.current);
      }
    });
    ro.observe(wrap);

    const onPointerMove = (e: PointerEvent) => {
      if (surfaceIdRef.current < 0) return;
      const rect = wrap.getBoundingClientRect();
      if (rect.width <= 0 || rect.height <= 0) return;
      const nx = (e.clientX - rect.left) / rect.width;
      const ny = 1 - (e.clientY - rect.top) / rect.height;
      if (nx >= 0 && nx <= 1 && ny >= 0 && ny <= 1) {
        ditherEngine.pointerMove(surfaceIdRef.current, nx, ny);
      }
    };

    const pointerTarget: EventTarget = trackWindowPointer ? window : wrap;
    pointerTarget.addEventListener('pointermove', onPointerMove as EventListener, {
      passive: true,
    });

    return () => {
      cancelled = true;
      io.disconnect();
      ro.disconnect();
      pointerTarget.removeEventListener('pointermove', onPointerMove as EventListener);
      if (surfaceIdRef.current >= 0) {
        ditherEngine.unregister(surfaceIdRef.current);
        surfaceIdRef.current = -1;
      }
    };
  }, [
    src,
    darkColor,
    lightColor,
    pixelSize,
    matrixSize,
    light,
    plain,
    alphaCutout,
    lumaLift,
    gamma,
    biasNoiseScale,
    biasNoiseSpeed,
    biasStrength,
    trackWindowPointer,
  ]);

  const hideImg = !plain && !light && shaderReady;

  return (
    <div
      ref={wrapRef}
      className={`lr-dither-wrap ${light ? 'is-light' : ''} ${className}`.trim()}
    >
      <img
        src={src}
        alt={alt}
        className={`lr-dither-img ${hideImg ? 'is-hidden-by-shader' : ''}`}
        draggable={false}
      />
      {!plain && <canvas ref={canvasRef} className="lr-dither-canvas" aria-hidden="true" />}
    </div>
  );
}
