import { useEffect, useRef } from 'react';

/**
 * Full-bleed interactive WebGL GLSL hero canvas:
 * Triple-nested domain-warped liquid emerald silk & topographic elevation contours
 * with real-time analytical specular lighting, mouse gravity/swirl warping,
 * click-triggered shockwave ripples, and signature Bayer 4x4 halftone crests.
 */

const VERT_SRC = `
attribute vec2 aPos;
varying vec2 vUv;
void main() {
  vUv = aPos * 0.5 + 0.5;
  gl_Position = vec4(aPos, 0.0, 1.0);
}
`;

const FRAG_SRC = `
precision highp float;

varying vec2 vUv;

uniform vec2 uResolution;
uniform float uTime;
uniform vec2 uMouse;
uniform vec2 uMouseVel;
uniform float uMouseActive;
uniform vec4 uRipples[4]; // xy = uv pos, z = age in seconds, w = active (0/1)

float hash(vec2 p) {
  p = fract(p * vec2(123.34, 456.21));
  p += dot(p, p + 45.32);
  return fract(p.x * p.y);
}

float noise(vec2 p) {
  vec2 i = floor(p);
  vec2 f = fract(p);
  f = f * f * (3.0 - 2.0 * f);
  float a = hash(i);
  float b = hash(i + vec2(1.0, 0.0));
  float c = hash(i + vec2(0.0, 1.0));
  float d = hash(i + vec2(1.0, 1.0));
  return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

// Rotated 5-octave FBM to prevent axis-aligned grid artifacts
const mat2 ROT = mat2(0.80, -0.60, 0.60, 0.80);

float fbm(vec2 p) {
  float v = 0.0;
  float a = 0.52;
  for (int i = 0; i < 5; i++) {
    v += a * noise(p);
    p = ROT * p * 2.03 + vec2(17.1, 31.7);
    a *= 0.49;
  }
  return v;
}

float bayer2(vec2 a) {
  a = floor(a);
  return fract(a.x * 0.5 + a.y * a.y * 0.75);
}

float bayer4(vec2 a) {
  return bayer2(0.5 * a) * 0.25 + bayer2(a);
}

// Height field evaluator for both shading and analytical surface normals
vec3 evalField(vec2 p, float t, vec2 aspectVec, out float rippleEnergy) {
  vec2 warped = p;
  rippleEnergy = 0.0;

  // Interactive cursor gravity well + fluid swirl
  vec2 mp = (uMouse - 0.5) * aspectVec * 2.15;
  vec2 toMouse = warped - mp;
  float mDist = length(toMouse);
  float mInfluence = exp(-mDist * mDist * 2.1) * uMouseActive;
  // Gentle radial swell + directional drag from cursor velocity
  warped -= toMouse * (0.24 * mInfluence);
  warped -= uMouseVel * (1.35 * exp(-mDist * mDist * 3.0));

  // Click shockwave rings physically displacing the liquid silk
  for (int i = 0; i < 4; i++) {
    vec4 rp = uRipples[i];
    if (rp.w > 0.5) {
      vec2 rCenter = (rp.xy - 0.5) * aspectVec * 2.15;
      vec2 diff = warped - rCenter;
      float d = length(diff);
      float radius = rp.z * 1.45;
      float band = d - radius;
      float env = exp(-band * band * 26.0) * exp(-rp.z * 1.15);
      float wave = sin(band * 24.0) * env;
      warped += normalize(diff + 1e-4) * wave * 0.24;
      rippleEnergy += abs(wave) * 1.4;
    }
  }

  // Triple-nested domain-warped FBM (silky sculptural liquid folds)
  vec2 q = vec2(
    fbm(warped + vec2(0.0, 0.0) + t * 0.11),
    fbm(warped + vec2(5.2, 1.3) - t * 0.09)
  );

  vec2 r = vec2(
    fbm(warped + 2.85 * q + vec2(1.7, 9.2) + t * 0.14),
    fbm(warped + 2.85 * q + vec2(8.3, 2.8) - t * 0.12)
  );

  float f = fbm(warped + 2.35 * r + vec2(t * 0.06, -t * 0.04));
  return vec3(f, length(q), length(r));
}

void main() {
  float aspect = uResolution.x / max(uResolution.y, 1.0);
  vec2 aspectVec = vec2(aspect, 1.0);
  vec2 p = (vUv - 0.5) * aspectVec * 2.15;
  float t = uTime;

  float rippleE = 0.0;
  vec3 c = evalField(p, t, aspectVec, rippleE);
  float h = c.x;

  // Finite-difference surface normal for satin/silk 3D specular folds
  float eps = 0.012;
  float dummy = 0.0;
  float hx = evalField(p + vec2(eps, 0.0), t, aspectVec, dummy).x;
  float hy = evalField(p + vec2(0.0, eps), t, aspectVec, dummy).x;
  vec3 normal = normalize(vec3((h - hx) * 7.5, (h - hy) * 7.5, 1.0));

  // Studio key light + moving cursor spotlight + rim light
  vec3 keyDir = normalize(vec3(0.55, 0.65, 0.72));
  vec3 rimDir = normalize(vec3(-0.75, -0.35, 0.55));
  vec3 viewDir = vec3(0.0, 0.0, 1.0);

  float diffKey = max(dot(normal, keyDir), 0.0);
  float specKey = pow(max(dot(reflect(-keyDir, normal), viewDir), 0.0), 22.0);
  float rim = pow(1.0 - max(dot(normal, viewDir), 0.0), 2.4) * max(dot(normal, rimDir) * 0.5 + 0.5, 0.0);

  // Subtle moving spotlight from pointer
  vec2 mp = (uMouse - 0.5) * aspectVec * 2.15;
  vec3 mouseLightDir = normalize(vec3(mp - p, 0.65));
  float mouseSpot = exp(-dot(p - mp, p - mp) * 1.4) * uMouseActive;
  float mouseSpec = pow(max(dot(reflect(-mouseLightDir, normal), viewDir), 0.0), 14.0) * mouseSpot;

  // Lush editorial emerald color ramp (deep velvet obsidian -> vibrant signature emerald -> electric jade)
  vec3 colAbyss   = vec3(0.010, 0.055, 0.032); // #020e08
  vec3 colDeep    = vec3(0.018, 0.215, 0.115); // #05371d
  vec3 colEmerald = vec3(0.035, 0.580, 0.310); // #09944f
  vec3 colJade    = vec3(0.110, 0.840, 0.480); // #1cd67a
  vec3 colMint    = vec3(0.840, 0.990, 0.915); // #d6fce9

  float fold = clamp(h * 1.18 + c.y * 0.18 - 0.24, 0.0, 1.0);
  vec3 col = mix(colAbyss, colDeep, smoothstep(0.08, 0.45, fold));
  col = mix(col, colEmerald, smoothstep(0.36, 0.72, fold + diffKey * 0.22));
  col = mix(col, colJade, smoothstep(0.66, 0.95, fold + specKey * 0.48 + rim * 0.32));

  // Crisp precision topographic elevation contour lines tracing the liquid folds
  float contourFreq = 11.0;
  float contourPhase = h * contourFreq + c.z * 0.45;
  float distToLine = abs(fract(contourPhase) - 0.5);
  float lineWidth = 0.022 + rippleE * 0.04;
  float contour = 1.0 - smoothstep(lineWidth * 0.45, lineWidth * 1.8, distToLine);
  // Modulate contour visibility so lines breathe organically across highlights & cursor proximity
  float contourVis = smoothstep(0.28, 0.85, fold) * (0.28 + 0.55 * mouseSpot + 0.85 * clamp(rippleE, 0.0, 1.0));
  col = mix(col, colMint, contour * contourVis * 0.72);

  // Signature Bayer 4x4 micro-halftone shimmer exclusively on bright liquid crests & shockwaves
  float crest = smoothstep(0.52, 0.98, specKey * 1.15 + mouseSpec * 1.2 + rippleE * 0.75 + smoothstep(0.76, 0.96, fold) * 0.45);
  float bayer = bayer4(floor(gl_FragCoord.xy / 3.0));
  float halftone = step(bayer, crest * 0.92) * smoothstep(0.08, 0.35, crest);
  col = mix(col, colMint, halftone * 0.42);

  // Specular satin sheen
  col += colMint * (specKey * 0.22 + mouseSpec * 0.26 + rippleE * 0.14);

  // Subtle architectural edge vignette so hero feels grounded and cinematic
  vec2 vigUv = vUv - 0.5;
  float vig = 1.0 - dot(vigUv, vigUv) * 0.85;
  col *= clamp(vig, 0.58, 1.0);

  // Ultra-fine film grain for zero banding
  float grain = (hash(gl_FragCoord.xy + fract(uTime) * 100.0) - 0.5) * 0.022;
  col = clamp(col + grain, 0.0, 1.0);

  gl_FragColor = vec4(col, 1.0);
}
`;

function compile(gl: WebGLRenderingContext, type: number, src: string): WebGLShader | null {
  const s = gl.createShader(type);
  if (!s) return null;
  gl.shaderSource(s, src);
  gl.compileShader(s);
  if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) {
    gl.deleteShader(s);
    return null;
  }
  return s;
}

interface Ripple {
  x: number;
  y: number;
  start: number;
  active: number;
}

export function HeroLiquidCanvas() {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;

    const gl = canvas.getContext('webgl', {
      alpha: false,
      antialias: false,
      depth: false,
      stencil: false,
      powerPreference: 'high-performance',
    });
    if (!gl) return;

    const vs = compile(gl, gl.VERTEX_SHADER, VERT_SRC);
    const fs = compile(gl, gl.FRAGMENT_SHADER, FRAG_SRC);
    if (!vs || !fs) return;

    const prog = gl.createProgram();
    if (!prog) return;
    gl.attachShader(prog, vs);
    gl.attachShader(prog, fs);
    gl.linkProgram(prog);
    gl.deleteShader(vs);
    gl.deleteShader(fs);
    if (!gl.getProgramParameter(prog, gl.LINK_STATUS)) {
      gl.deleteProgram(prog);
      return;
    }

    const buf = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, buf);
    gl.bufferData(
      gl.ARRAY_BUFFER,
      new Float32Array([-1, -1, 1, -1, -1, 1, -1, 1, 1, -1, 1, 1]),
      gl.STATIC_DRAW,
    );

    const aPos = gl.getAttribLocation(prog, 'aPos');
    gl.enableVertexAttribArray(aPos);
    gl.vertexAttribPointer(aPos, 2, gl.FLOAT, false, 0, 0);

    const uResolution = gl.getUniformLocation(prog, 'uResolution');
    const uTime = gl.getUniformLocation(prog, 'uTime');
    const uMouse = gl.getUniformLocation(prog, 'uMouse');
    const uMouseVel = gl.getUniformLocation(prog, 'uMouseVel');
    const uMouseActive = gl.getUniformLocation(prog, 'uMouseActive');
    const uRipples = gl.getUniformLocation(prog, 'uRipples');

    const resize = () => {
      const parent = canvas.parentElement;
      const cw = parent ? parent.clientWidth : window.innerWidth;
      const ch = parent ? parent.clientHeight : window.innerHeight;
      const dpr = Math.min(window.devicePixelRatio || 1, 1.5);
      canvas.width = Math.max(320, Math.round(cw * dpr));
      canvas.height = Math.max(320, Math.round(ch * dpr));
      gl.viewport(0, 0, canvas.width, canvas.height);
    };
    resize();

    let isVisible = true;
    const io = new IntersectionObserver(
      (entries) => {
        isVisible = entries[0]?.isIntersecting ?? true;
      },
      { rootMargin: '140px 0px' },
    );
    io.observe(canvas);

    const ro = new ResizeObserver(resize);
    if (canvas.parentElement) ro.observe(canvas.parentElement);

    // Smooth interactive mouse tracking + velocity impulse
    let targetX = 0.55;
    let targetY = 0.48;
    let currX = 0.55;
    let currY = 0.48;
    let velX = 0;
    let velY = 0;
    let mouseActive = 0.35;
    let targetActive = 0.35;

    const ripples: Ripple[] = [
      { x: 0.5, y: 0.5, start: -10, active: 0 },
      { x: 0.5, y: 0.5, start: -10, active: 0 },
      { x: 0.5, y: 0.5, start: -10, active: 0 },
      { x: 0.5, y: 0.5, start: -10, active: 0 },
    ];
    let nextRipple = 0;
    const rippleData = new Float32Array(16);

    const spawnRipple = (clientX: number, clientY: number) => {
      const rect = canvas.getBoundingClientRect();
      if (rect.width <= 0 || rect.height <= 0) return;
      const nx = (clientX - rect.left) / rect.width;
      const ny = 1 - (clientY - rect.top) / rect.height;
      if (nx < 0 || nx > 1 || ny < 0 || ny > 1) return;
      ripples[nextRipple] = {
        x: nx,
        y: ny,
        start: (performance.now() - startTime) * 0.001,
        active: 1,
      };
      nextRipple = (nextRipple + 1) % 4;
    };

    const onPointerMove = (e: PointerEvent) => {
      const rect = canvas.getBoundingClientRect();
      if (rect.width <= 0 || rect.height <= 0) return;
      const nx = (e.clientX - rect.left) / rect.width;
      const ny = 1 - (e.clientY - rect.top) / rect.height;
      if (nx >= 0 && nx <= 1 && ny >= 0 && ny <= 1) {
        velX = Math.max(-0.18, Math.min(0.18, velX + (nx - targetX) * 0.85));
        velY = Math.max(-0.18, Math.min(0.18, velY + (ny - targetY) * 0.85));
        targetX = nx;
        targetY = ny;
        targetActive = 1.0;
      }
    };

    const onPointerDown = (e: PointerEvent) => {
      // Trigger shockwave when clicking hero surface (ignoring buttons/links inside hero)
      const target = e.target as HTMLElement | null;
      if (target && target.closest('a, button, .lr-menu, .lr-modal')) return;
      spawnRipple(e.clientX, e.clientY);
    };

    window.addEventListener('pointermove', onPointerMove, { passive: true });
    window.addEventListener('pointerdown', onPointerDown, { passive: true });

    const startTime = performance.now();
    // Trigger one graceful initial pulse from upper-center so the page greets you alive!
    ripples[0] = { x: 0.56, y: 0.52, start: 0.15, active: 1 };
    nextRipple = 1;

    let rafId = 0;

    const render = (now: number) => {
      rafId = requestAnimationFrame(render);
      if (!isVisible) return;

      const t = (now - startTime) * 0.001;

      currX += (targetX - currX) * 0.07;
      currY += (targetY - currY) * 0.07;
      velX *= 0.9;
      velY *= 0.9;
      mouseActive += (targetActive - mouseActive) * 0.04;

      for (let i = 0; i < 4; i++) {
        const rp = ripples[i];
        const age = t - rp.start;
        const alive = rp.active > 0.5 && age >= 0 && age < 4.5 ? 1 : 0;
        rippleData[i * 4] = rp.x;
        rippleData[i * 4 + 1] = rp.y;
        rippleData[i * 4 + 2] = Math.max(0, age);
        rippleData[i * 4 + 3] = alive;
      }

      gl.useProgram(prog);
      gl.uniform2f(uResolution, canvas.width, canvas.height);
      gl.uniform1f(uTime, t);
      gl.uniform2f(uMouse, currX, currY);
      gl.uniform2f(uMouseVel, velX, velY);
      gl.uniform1f(uMouseActive, mouseActive);
      gl.uniform4fv(uRipples, rippleData);

      gl.drawArrays(gl.TRIANGLES, 0, 6);
    };

    rafId = requestAnimationFrame(render);

    return () => {
      cancelAnimationFrame(rafId);
      io.disconnect();
      ro.disconnect();
      window.removeEventListener('pointermove', onPointerMove);
      window.removeEventListener('pointerdown', onPointerDown);
      gl.deleteBuffer(buf);
      gl.deleteProgram(prog);
    };
  }, []);

  return <canvas ref={canvasRef} className="lr-hero-liquid" aria-hidden="true" />;
}
