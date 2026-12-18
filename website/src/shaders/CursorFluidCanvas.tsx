import { useEffect, useRef } from 'react';

/**
 * Full-viewport WebGL2 3-pass fluid/pixel cursor simulation matching the reference:
 * Pass 1 (Splat): Gaussian velocity injection on pointermove
 * Pass 2 (Decay): Exponential velocity decay + subtle neighbor spread
 * Pass 3 (Render): 8px quantized pixel grid with 4x4 ordered sub-pixel block pattern
 *                  rebranded to electric emerald green (#10b965).
 */
const VERT_SRC = `#version 300 es
precision highp float;
const vec2 POS[3] = vec2[](
  vec2(-1.0, -1.0),
  vec2( 3.0, -1.0),
  vec2(-1.0,  3.0)
);
out vec2 vUv;
void main() {
  vec2 p = POS[gl_VertexID];
  vUv = p * 0.5 + 0.5;
  gl_Position = vec4(p, 0.0, 1.0);
}
`;

const SPLAT_FRAG = `#version 300 es
precision highp float;
in vec2 vUv;
uniform sampler2D uVelocity;
uniform vec2 uPoint;
uniform vec2 uDelta;
uniform float uAspect;
uniform float uRadius;
uniform float uStrength;
out vec4 outColor;

void main() {
  vec2 prev = texture(uVelocity, vUv).rg;
  vec2 d = vUv - uPoint;
  d.x *= uAspect;
  float dist2 = dot(d, d);
  float gauss = exp(-dist2 / max(uRadius * uRadius, 1e-6));
  vec2 vel = prev + uDelta * gauss * uStrength;
  vel = clamp(vel, vec2(-2.5), vec2(2.5));
  outColor = vec4(vel, 0.0, 1.0);
}
`;

const DECAY_FRAG = `#version 300 es
precision highp float;
in vec2 vUv;
uniform sampler2D uVelocity;
uniform vec2 uTexel;
uniform float uDecay;
out vec4 outColor;

void main() {
  vec2 c = texture(uVelocity, vUv).rg;
  vec2 l = texture(uVelocity, vUv - vec2(uTexel.x, 0.0)).rg;
  vec2 r = texture(uVelocity, vUv + vec2(uTexel.x, 0.0)).rg;
  vec2 u = texture(uVelocity, vUv + vec2(0.0, uTexel.y)).rg;
  vec2 d = texture(uVelocity, vUv - vec2(0.0, uTexel.y)).rg;
  vec2 diffused = mix(c, (c + l + r + u + d) * 0.2, 0.14);
  vec2 decayed = diffused * uDecay;
  if (length(decayed) < 0.0012) decayed = vec2(0.0);
  outColor = vec4(decayed, 0.0, 1.0);
}
`;

const RENDER_FRAG = `#version 300 es
precision highp float;
in vec2 vUv;
uniform sampler2D uVelocity;
uniform vec2 uResolution;
uniform float uPixelSize;
uniform vec3 uColor;
out vec4 outColor;

// 4x4 sub-pixel ordered block-reveal procedural pattern (emerald rebrand of drawLLLogo)
float orderedBlockPattern(vec2 cellPos, float intensity) {
  int ix = int(mod(floor(cellPos.x), 4.0));
  int iy = int(mod(floor(cellPos.y), 4.0));
  int idx = iy * 4 + ix;
  float threshold = 0.0;
  if (idx == 0) threshold = 0.0 / 16.0;
  else if (idx == 1) threshold = 8.0 / 16.0;
  else if (idx == 2) threshold = 2.0 / 16.0;
  else if (idx == 3) threshold = 10.0 / 16.0;
  else if (idx == 4) threshold = 12.0 / 16.0;
  else if (idx == 5) threshold = 4.0 / 16.0;
  else if (idx == 6) threshold = 14.0 / 16.0;
  else if (idx == 7) threshold = 6.0 / 16.0;
  else if (idx == 8) threshold = 3.0 / 16.0;
  else if (idx == 9) threshold = 11.0 / 16.0;
  else if (idx == 10) threshold = 1.0 / 16.0;
  else if (idx == 11) threshold = 9.0 / 16.0;
  else if (idx == 12) threshold = 15.0 / 16.0;
  else if (idx == 13) threshold = 7.0 / 16.0;
  else if (idx == 14) threshold = 13.0 / 16.0;
  else threshold = 5.0 / 16.0;

  return step(threshold + 0.06, intensity);
}

void main() {
  vec2 px = gl_FragCoord.xy;
  vec2 cell = floor(px / uPixelSize);
  vec2 snappedUv = (cell + 0.5) * uPixelSize / uResolution;

  vec2 vel = texture(uVelocity, snappedUv).rg;
  float mag = clamp(length(vel) * 2.35, 0.0, 1.0);
  if (mag < 0.035) {
    discard;
  }

  float mask = orderedBlockPattern(cell, mag);
  float alpha = mask * smoothstep(0.035, 0.45, mag) * 0.82;
  if (alpha < 0.01) {
    discard;
  }

  outColor = vec4(uColor * alpha, alpha);
}
`;

function compileShader(gl: WebGL2RenderingContext, type: number, src: string): WebGLShader | null {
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

function createProgram(gl: WebGL2RenderingContext, vert: string, frag: string): WebGLProgram | null {
  const vs = compileShader(gl, gl.VERTEX_SHADER, vert);
  const fs = compileShader(gl, gl.FRAGMENT_SHADER, frag);
  if (!vs || !fs) return null;
  const p = gl.createProgram();
  if (!p) return null;
  gl.attachShader(p, vs);
  gl.attachShader(p, fs);
  gl.linkProgram(p);
  gl.deleteShader(vs);
  gl.deleteShader(fs);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) {
    gl.deleteProgram(p);
    return null;
  }
  return p;
}

interface FboTarget {
  fbo: WebGLFramebuffer;
  tex: WebGLTexture;
}

export function CursorFluidCanvas() {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    if (window.matchMedia('(hover: none)').matches || window.matchMedia('(pointer: coarse)').matches) {
      return;
    }

    const gl = canvas.getContext('webgl2', {
      alpha: true,
      antialias: false,
      depth: false,
      stencil: false,
      premultipliedAlpha: true,
      powerPreference: 'high-performance',
    });
    if (!gl) return;

    const extFloat = gl.getExtension('EXT_color_buffer_float');
    if (!extFloat) return;

    const splatProg = createProgram(gl, VERT_SRC, SPLAT_FRAG);
    const decayProg = createProgram(gl, VERT_SRC, DECAY_FRAG);
    const renderProg = createProgram(gl, VERT_SRC, RENDER_FRAG);
    if (!splatProg || !decayProg || !renderProg) return;

    const vao = gl.createVertexArray();
    gl.bindVertexArray(vao);

    let simW = 256;
    let simH = 256;
    let fboA: FboTarget | null = null;
    let fboB: FboTarget | null = null;

    const createFbo = (w: number, h: number): FboTarget | null => {
      const tex = gl.createTexture();
      const fbo = gl.createFramebuffer();
      if (!tex || !fbo) return null;
      gl.bindTexture(gl.TEXTURE_2D, tex);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RG16F, w, h, 0, gl.RG, gl.HALF_FLOAT, null);
      gl.bindFramebuffer(gl.FRAMEBUFFER, fbo);
      gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, tex, 0);
      gl.clearColor(0, 0, 0, 0);
      gl.clear(gl.COLOR_BUFFER_BIT);
      gl.bindFramebuffer(gl.FRAMEBUFFER, null);
      return { fbo, tex };
    };

    const destroyFbo = (target: FboTarget | null) => {
      if (!target) return;
      gl.deleteFramebuffer(target.fbo);
      gl.deleteTexture(target.tex);
    };

    const resize = () => {
      const dpr = Math.min(window.devicePixelRatio || 1, 2);
      const w = Math.max(1, Math.floor(window.innerWidth * dpr));
      const h = Math.max(1, Math.floor(window.innerHeight * dpr));
      canvas.width = w;
      canvas.height = h;
      simW = Math.max(128, Math.floor(window.innerWidth * 0.5));
      simH = Math.max(128, Math.floor(window.innerHeight * 0.5));
      destroyFbo(fboA);
      destroyFbo(fboB);
      fboA = createFbo(simW, simH);
      fboB = createFbo(simW, simH);
    };

    resize();

    const locSplat = {
      vel: gl.getUniformLocation(splatProg, 'uVelocity'),
      pt: gl.getUniformLocation(splatProg, 'uPoint'),
      delta: gl.getUniformLocation(splatProg, 'uDelta'),
      aspect: gl.getUniformLocation(splatProg, 'uAspect'),
      radius: gl.getUniformLocation(splatProg, 'uRadius'),
      strength: gl.getUniformLocation(splatProg, 'uStrength'),
    };
    const locDecay = {
      vel: gl.getUniformLocation(decayProg, 'uVelocity'),
      texel: gl.getUniformLocation(decayProg, 'uTexel'),
      decay: gl.getUniformLocation(decayProg, 'uDecay'),
    };
    const locRender = {
      vel: gl.getUniformLocation(renderProg, 'uVelocity'),
      res: gl.getUniformLocation(renderProg, 'uResolution'),
      pxSize: gl.getUniformLocation(renderProg, 'uPixelSize'),
      color: gl.getUniformLocation(renderProg, 'uColor'),
    };

    let prevX = -1;
    let prevY = -1;
    let activeFrames = 0;
    const pendingSplats: Array<{ x: number; y: number; dx: number; dy: number }> = [];

    const onPointerMove = (e: PointerEvent) => {
      const x = e.clientX / Math.max(1, window.innerWidth);
      const y = 1 - e.clientY / Math.max(1, window.innerHeight);
      if (prevX >= 0) {
        const dx = (x - prevX) * 28;
        const dy = (y - prevY) * 28;
        if (Math.hypot(dx, dy) > 0.0005) {
          pendingSplats.push({ x, y, dx, dy });
          activeFrames = 90;
        }
      }
      prevX = x;
      prevY = y;
    };

    window.addEventListener('pointermove', onPointerMove, { passive: true });
    window.addEventListener('resize', resize);

    let rafId = 0;
    let lastTime = performance.now();

    const swap = () => {
      const tmp = fboA;
      fboA = fboB;
      fboB = tmp;
    };

    const tick = (now: number) => {
      rafId = requestAnimationFrame(tick);
      const dt = Math.min(0.05, Math.max(0.001, (now - lastTime) / 1000));
      lastTime = now;

      if (!fboA || !fboB) return;
      if (activeFrames <= 0 && pendingSplats.length === 0) return;

      gl.bindVertexArray(vao);
      gl.disable(gl.BLEND);

      // Pass 1: Splat all queued mouse impulses
      if (pendingSplats.length > 0) {
        gl.useProgram(splatProg);
        gl.viewport(0, 0, simW, simH);
        const aspect = window.innerWidth / Math.max(1, window.innerHeight);
        for (let i = 0; i < pendingSplats.length; i++) {
          const s = pendingSplats[i];
          gl.bindFramebuffer(gl.FRAMEBUFFER, fboB.fbo);
          gl.activeTexture(gl.TEXTURE0);
          gl.bindTexture(gl.TEXTURE_2D, fboA.tex);
          gl.uniform1i(locSplat.vel, 0);
          gl.uniform2f(locSplat.pt, s.x, s.y);
          gl.uniform2f(locSplat.delta, s.dx, s.dy);
          gl.uniform1f(locSplat.aspect, aspect);
          gl.uniform1f(locSplat.radius, 0.042);
          gl.uniform1f(locSplat.strength, 0.045);
          gl.drawArrays(gl.TRIANGLES, 0, 3);
          swap();
        }
        pendingSplats.length = 0;
      }

      // Pass 2: Decay
      gl.useProgram(decayProg);
      gl.viewport(0, 0, simW, simH);
      gl.bindFramebuffer(gl.FRAMEBUFFER, fboB.fbo);
      gl.activeTexture(gl.TEXTURE0);
      gl.bindTexture(gl.TEXTURE_2D, fboA.tex);
      gl.uniform1i(locDecay.vel, 0);
      gl.uniform2f(locDecay.texel, 1 / simW, 1 / simH);
      const decayFactor = 1.0 - Math.min(0.5, dt / 0.25);
      gl.uniform1f(locDecay.decay, decayFactor);
      gl.drawArrays(gl.TRIANGLES, 0, 3);
      swap();

      // Pass 3: Render 8px quantized emerald blocks
      gl.bindFramebuffer(gl.FRAMEBUFFER, null);
      gl.viewport(0, 0, canvas.width, canvas.height);
      gl.clearColor(0, 0, 0, 0);
      gl.clear(gl.COLOR_BUFFER_BIT);
      gl.useProgram(renderProg);
      gl.activeTexture(gl.TEXTURE0);
      gl.bindTexture(gl.TEXTURE_2D, fboA.tex);
      gl.uniform1i(locRender.vel, 0);
      gl.uniform2f(locRender.res, canvas.width, canvas.height);
      const dpr = Math.min(window.devicePixelRatio || 1, 2);
      gl.uniform1f(locRender.pxSize, 8 * dpr);
      // Electric phosphor emerald (#14cc6e -> [20/255, 204/255, 110/255])
      gl.uniform3f(locRender.color, 20 / 255, 204 / 255, 110 / 255);
      gl.drawArrays(gl.TRIANGLES, 0, 3);

      activeFrames = Math.max(0, activeFrames - 1);
      if (activeFrames === 0) {
        gl.clearColor(0, 0, 0, 0);
        gl.clear(gl.COLOR_BUFFER_BIT);
      }
    };

    rafId = requestAnimationFrame(tick);

    return () => {
      cancelAnimationFrame(rafId);
      window.removeEventListener('pointermove', onPointerMove);
      window.removeEventListener('resize', resize);
      destroyFbo(fboA);
      destroyFbo(fboB);
      gl.deleteVertexArray(vao);
      gl.deleteProgram(splatProg);
      gl.deleteProgram(decayProg);
      gl.deleteProgram(renderProg);
    };
  }, []);

  return <canvas ref={canvasRef} className="lr-cursor-canvas" aria-hidden="true" />;
}
