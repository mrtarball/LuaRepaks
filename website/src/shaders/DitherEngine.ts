import * as THREE from 'three';

/**
 * Shared singleton Three.js WebGL engine for all Bayer Ordered Dither + Perlin Cloud Bias
 * + Interactive 120-frame Pointer-Trail FBO surfaces on the page.
 *
 * Uses ONE shared WebGL context and blits each active surface onto its local downsampled
 * pixelated 2D canvas, completely avoiding browser 16-WebGL-context eviction while preserving
 * 100% shader fidelity across all 17 mosaic tiles, the statement banner, and both footer hands.
 */

const COMMON_VERT = /* glsl */ `
varying vec2 vUv;
void main() {
  vUv = uv;
  gl_Position = vec4(position.xy, 0.0, 1.0);
}
`;

const TRAIL_FRAG = /* glsl */ `
precision highp float;
varying vec2 vUv;
uniform sampler2D uPrevTrail;
uniform vec2 uCurrMouse;
uniform vec2 uPrevMouse;
uniform float uHasMove;
uniform float uAspect;
uniform float uTrailRadius;
uniform float uTrailDecay;

float distToSegment(vec2 p, vec2 a, vec2 b) {
  vec2 pa = p - a;
  vec2 ba = b - a;
  float h = clamp(dot(pa, ba) / max(dot(ba, ba), 1e-6), 0.0, 1.0);
  return length(pa - ba * h);
}

void main() {
  float prev = texture2D(uPrevTrail, vUv).r * uTrailDecay;
  float stamp = 0.0;
  if (uHasMove > 0.5) {
    vec2 p = vec2(vUv.x * uAspect, vUv.y);
    vec2 a = vec2(uPrevMouse.x * uAspect, uPrevMouse.y);
    vec2 b = vec2(uCurrMouse.x * uAspect, uCurrMouse.y);
    float d = distToSegment(p, a, b);
    stamp = smoothstep(uTrailRadius, 0.0, d);
  }
  float nextVal = clamp(max(prev, stamp), 0.0, 1.0);
  gl_FragColor = vec4(nextVal, nextVal, nextVal, 1.0);
}
`;

const DITHER_FRAG = /* glsl */ `
precision highp float;
varying vec2 vUv;

uniform sampler2D uTexture;
uniform sampler2D uTrail;
uniform vec2 uResolution;
uniform vec2 uImageSize;
uniform vec3 uDarkColor;
uniform vec3 uLightColor;
uniform float uTime;
uniform float uPixelSize;
uniform float uPixelSizeMultiplier;
uniform float uMatrixSize;
uniform float uBiasNoiseScale;
uniform float uBiasNoiseSpeed;
uniform float uBiasNoiseWeight;
uniform float uBiasPulseSpeed;
uniform float uBiasPulseWeight;
uniform float uBiasStrength;
uniform float uTrailIntensity;
uniform float uAlphaCutout;
uniform float uInvertLuma;
uniform float uLightOverlay;
uniform float uLumaLift;
uniform float uGamma;

// Classic 3D Perlin noise (Ashima / Gustavson)
vec4 permute(vec4 x) { return mod(((x * 34.0) + 1.0) * x, 289.0); }
vec4 taylorInvSqrt(vec4 r) { return 1.79284291400159 - 0.85373472095314 * r; }
vec3 fade(vec3 t) { return t * t * t * (t * (t * 6.0 - 15.0) + 10.0); }

float cnoise(vec3 P) {
  vec3 Pi0 = floor(P);
  vec3 Pi1 = Pi0 + vec3(1.0);
  Pi0 = mod(Pi0, 289.0);
  Pi1 = mod(Pi1, 289.0);
  vec3 Pf0 = fract(P);
  vec3 Pf1 = Pf0 - vec3(1.0);
  vec4 ix = vec4(Pi0.x, Pi1.x, Pi0.x, Pi1.x);
  vec4 iy = vec4(Pi0.yy, Pi1.yy);
  vec4 iz0 = Pi0.zzzz;
  vec4 iz1 = Pi1.zzzz;

  vec4 ixy = permute(permute(ix) + iy);
  vec4 ixy0 = permute(ixy + iz0);
  vec4 ixy1 = permute(ixy + iz1);

  vec4 gx0 = ixy0 / 7.0;
  vec4 gy0 = fract(floor(gx0) / 7.0) - 0.5;
  gx0 = fract(gx0);
  vec4 gz0 = vec4(0.5) - abs(gx0) - abs(gy0);
  vec4 sz0 = step(gz0, vec4(0.0));
  gx0 -= sz0 * (step(0.0, gx0) - 0.5);
  gy0 -= sz0 * (step(0.0, gy0) - 0.5);

  vec4 gx1 = ixy1 / 7.0;
  vec4 gy1 = fract(floor(gx1) / 7.0) - 0.5;
  gx1 = fract(gx1);
  vec4 gz1 = vec4(0.5) - abs(gx1) - abs(gy1);
  vec4 sz1 = step(gz1, vec4(0.0));
  gx1 -= sz1 * (step(0.0, gx1) - 0.5);
  gy1 -= sz1 * (step(0.0, gy1) - 0.5);

  vec3 g000 = vec3(gx0.x, gy0.x, gz0.x);
  vec3 g100 = vec3(gx0.y, gy0.y, gz0.y);
  vec3 g010 = vec3(gx0.z, gy0.z, gz0.z);
  vec3 g110 = vec3(gx0.w, gy0.w, gz0.w);
  vec3 g001 = vec3(gx1.x, gy1.x, gz1.x);
  vec3 g101 = vec3(gx1.y, gy1.y, gz1.y);
  vec3 g011 = vec3(gx1.z, gy1.z, gz1.z);
  vec3 g111 = vec3(gx1.w, gy1.w, gz1.w);

  vec4 norm0 = taylorInvSqrt(vec4(dot(g000, g000), dot(g010, g010), dot(g100, g100), dot(g110, g110)));
  g000 *= norm0.x; g010 *= norm0.y; g100 *= norm0.z; g110 *= norm0.w;
  vec4 norm1 = taylorInvSqrt(vec4(dot(g001, g001), dot(g011, g011), dot(g101, g101), dot(g111, g111)));
  g001 *= norm1.x; g011 *= norm1.y; g101 *= norm1.z; g111 *= norm1.w;

  float n000 = dot(g000, Pf0);
  float n100 = dot(g100, vec3(Pf1.x, Pf0.yz));
  float n010 = dot(g010, vec3(Pf0.x, Pf1.y, Pf0.z));
  float n110 = dot(g110, vec3(Pf1.xy, Pf0.z));
  float n001 = dot(g001, vec3(Pf0.xy, Pf1.z));
  float n101 = dot(g101, vec3(Pf1.x, Pf0.y, Pf1.z));
  float n011 = dot(g011, vec3(Pf0.x, Pf1.yz));
  float n111 = dot(g111, Pf1);

  vec3 fade_xyz = fade(Pf0);
  vec4 n_z = mix(vec4(n000, n100, n010, n110), vec4(n001, n101, n011, n111), fade_xyz.z);
  vec2 n_yz = mix(n_z.xy, n_z.zw, fade_xyz.y);
  return 2.2 * mix(n_yz.x, n_yz.y, fade_xyz.x);
}

float bayer2(vec2 a) {
  a = floor(a);
  return fract(a.x * 0.5 + a.y * a.y * 0.75);
}

float bayer4(vec2 a) {
  return bayer2(0.5 * a) * 0.25 + bayer2(a);
}

float bayer8(vec2 a) {
  return bayer4(0.5 * a) * 0.25 + bayer2(a);
}

vec2 coverUv(vec2 uv, vec2 res, vec2 img) {
  float screenRatio = res.x / max(res.y, 1.0);
  float imgRatio = img.x / max(img.y, 1.0);
  vec2 scale = vec2(1.0);
  if (screenRatio > imgRatio) {
    scale.y = imgRatio / screenRatio;
  } else {
    scale.x = screenRatio / imgRatio;
  }
  return (uv - 0.5) * scale + 0.5;
}

void main() {
  float trail = clamp(texture2D(uTrail, vUv).r * uTrailIntensity, 0.0, 1.0);
  float effectiveStep = mix(1.0, uPixelSizeMultiplier, trail);
  vec2 cellCoord = floor(gl_FragCoord.xy / effectiveStep);
  vec2 sampleUv = (cellCoord + 0.5) * effectiveStep / uResolution;
  vec2 imgUv = coverUv(sampleUv, uResolution, uImageSize);

  vec4 texel = texture2D(uTexture, imgUv);
  float luma = dot(texel.rgb, vec3(0.299, 0.587, 0.114));

  // Cutout mode for transparent footer hands: sculptural 3D highlights in bright dots on emerald
  if (uAlphaCutout > 0.5) {
    if (texel.a < 0.08) {
      gl_FragColor = vec4(0.0);
      return;
    }
    float handNoise = cnoise(vec3(vUv * uBiasNoiseScale, uTime * uBiasNoiseSpeed));
    float handVal = clamp(smoothstep(0.12, 0.84, luma) + handNoise * 0.12 + trail * 0.18, 0.0, 1.0);
    float handThresh = (trail >= 0.5 || uMatrixSize > 6.0) ? bayer8(cellCoord) : bayer4(cellCoord);
    float dotOn = step(handThresh, handVal);
    gl_FragColor = vec4(uDarkColor, dotOn * texel.a);
    return;
  }

  // Animated 3D Perlin noise cloud bias + subtle sine pulse
  float noise = cnoise(vec3(vUv * uBiasNoiseScale, uTime * uBiasNoiseSpeed));
  float pulse = sin(uTime * uBiasPulseSpeed) * uBiasPulseWeight;
  float bias = (noise * uBiasNoiseWeight + pulse) * uBiasStrength;

  // For light mosaic mist overlay, blend soft drifting emerald clouds over subtle source luminance
  float value = luma;
  if (uLightOverlay > 0.5) {
    value = clamp(0.68 + noise * 0.38 + (luma - 0.5) * 0.45 - trail * 0.25, 0.0, 1.0);
  } else {
    float shaped = pow(clamp(value, 0.0, 1.0), uGamma);
    value = clamp(shaped * (1.0 + uLumaLift) + uLumaLift + bias * 0.18 - trail * 0.16, 0.0, 1.0);
  }

  if (uInvertLuma > 0.5) {
    value = 1.0 - value;
  }

  // Ordered Bayer threshold; escalates to 8x8 under pointer trail >= 0.5
  float threshold;
  if (trail >= 0.5 || uMatrixSize > 6.0) {
    threshold = bayer8(cellCoord);
  } else if (uMatrixSize > 3.0) {
    threshold = bayer4(cellCoord);
  } else {
    threshold = bayer2(cellCoord);
  }

  float isLight = step(threshold, value);
  vec3 col = mix(uDarkColor, uLightColor, isLight);
  gl_FragColor = vec4(col, 1.0);
}
`;

export interface DitherSurfaceOptions {
  targetCanvas: HTMLCanvasElement;
  imageSource: HTMLImageElement | HTMLCanvasElement;
  darkColor: string;
  lightColor: string;
  pixelSize: number;
  matrixSize: number;
  lightOverlay?: boolean;
  alphaCutout?: boolean;
  biasNoiseScale?: number;
  biasNoiseSpeed?: number;
  biasStrength?: number;
  lumaLift?: number;
  gamma?: number;
}

interface ManagedSurface {
  id: number;
  opts: DitherSurfaceOptions;
  ctx2d: CanvasRenderingContext2D;
  texture: THREE.Texture;
  ditherMat: THREE.ShaderMaterial;
  trailMat: THREE.ShaderMaterial;
  trailA: THREE.WebGLRenderTarget;
  trailB: THREE.WebGLRenderTarget;
  width: number;
  height: number;
  visible: boolean;
  pointerCurr: THREE.Vector2;
  pointerPrev: THREE.Vector2;
  hasMove: boolean;
  trailFrames: number;
}

class DitherEngineSingleton {
  private renderer: THREE.WebGLRenderer | null = null;
  private scene: THREE.Scene | null = null;
  private camera: THREE.OrthographicCamera | null = null;
  private quad: THREE.Mesh | null = null;
  private surfaces = new Map<number, ManagedSurface>();
  private nextId = 1;
  private rafId = 0;
  private startTime = performance.now();

  private ensureInit() {
    if (this.renderer) return;
    const canvas = document.createElement('canvas');
    this.renderer = new THREE.WebGLRenderer({
      canvas,
      alpha: true,
      antialias: false,
      depth: false,
      stencil: false,
      preserveDrawingBuffer: true,
      powerPreference: 'high-performance',
    });
    this.renderer.setPixelRatio(1);
    this.scene = new THREE.Scene();
    this.camera = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);
    const geom = new THREE.PlaneGeometry(2, 2);
    this.quad = new THREE.Mesh(geom);
    this.scene.add(this.quad);
  }

  register(opts: DitherSurfaceOptions): number {
    this.ensureInit();
    const ctx2d = opts.targetCanvas.getContext('2d');
    if (!ctx2d) return -1;

    const texture = new THREE.Texture(opts.imageSource);
    texture.minFilter = THREE.LinearFilter;
    texture.magFilter = THREE.LinearFilter;
    texture.generateMipmaps = false;
    texture.wrapS = THREE.ClampToEdgeWrapping;
    texture.wrapT = THREE.ClampToEdgeWrapping;
    texture.needsUpdate = true;

    const trailOpts: THREE.RenderTargetOptions = {
      minFilter: THREE.LinearFilter,
      magFilter: THREE.LinearFilter,
      format: THREE.RGBAFormat,
      type: THREE.UnsignedByteType,
      depthBuffer: false,
      stencilBuffer: false,
    };
    const trailA = new THREE.WebGLRenderTarget(96, 96, trailOpts);
    const trailB = new THREE.WebGLRenderTarget(96, 96, trailOpts);

    const trailMat = new THREE.ShaderMaterial({
      vertexShader: COMMON_VERT,
      fragmentShader: TRAIL_FRAG,
      uniforms: {
        uPrevTrail: { value: trailA.texture },
        uCurrMouse: { value: new THREE.Vector2(-1, -1) },
        uPrevMouse: { value: new THREE.Vector2(-1, -1) },
        uHasMove: { value: 0 },
        uAspect: { value: 1 },
        uTrailRadius: { value: 0.16 },
        uTrailDecay: { value: 0.88 },
      },
    });

    const imgW =
      opts.imageSource instanceof HTMLImageElement
        ? opts.imageSource.naturalWidth || 512
        : opts.imageSource.width || 512;
    const imgH =
      opts.imageSource instanceof HTMLImageElement
        ? opts.imageSource.naturalHeight || 512
        : opts.imageSource.height || 512;

    const ditherMat = new THREE.ShaderMaterial({
      vertexShader: COMMON_VERT,
      fragmentShader: DITHER_FRAG,
      transparent: true,
      uniforms: {
        uTexture: { value: texture },
        uTrail: { value: trailA.texture },
        uResolution: { value: new THREE.Vector2(320, 320) },
        uImageSize: { value: new THREE.Vector2(imgW, imgH) },
        uDarkColor: { value: new THREE.Color(opts.darkColor) },
        uLightColor: { value: new THREE.Color(opts.lightColor) },
        uTime: { value: 0 },
        uPixelSize: { value: opts.pixelSize },
        uPixelSizeMultiplier: { value: 2.2 },
        uMatrixSize: { value: opts.matrixSize },
        uBiasNoiseScale: { value: opts.biasNoiseScale ?? 2.8 },
        uBiasNoiseSpeed: { value: opts.biasNoiseSpeed ?? 0.55 },
        uBiasNoiseWeight: { value: 0.5 },
        uBiasPulseSpeed: { value: 0.5 },
        uBiasPulseWeight: { value: 0.05 },
        uBiasStrength: { value: opts.biasStrength ?? 1.25 },
        uTrailIntensity: { value: 3.5 },
        uAlphaCutout: { value: opts.alphaCutout ? 1 : 0 },
        uInvertLuma: { value: 0 },
        uLightOverlay: { value: opts.lightOverlay ? 1 : 0 },
        uLumaLift: { value: opts.lumaLift ?? 0 },
        uGamma: { value: opts.gamma ?? 1.0 },
      },
    });

    const id = this.nextId++;
    const surface: ManagedSurface = {
      id,
      opts,
      ctx2d,
      texture,
      ditherMat,
      trailMat,
      trailA,
      trailB,
      width: 128,
      height: 128,
      visible: true,
      pointerCurr: new THREE.Vector2(-1, -1),
      pointerPrev: new THREE.Vector2(-1, -1),
      hasMove: false,
      trailFrames: 0,
    };

    this.surfaces.set(id, surface);
    this.resizeSurface(id);
    this.startLoop();
    return id;
  }

  resizeSurface(id: number) {
    const s = this.surfaces.get(id);
    if (!s) return;
    // Use clientWidth/clientHeight (layout dimensions, unaffected by GSAP transform: scale)
    const cw = s.opts.targetCanvas.clientWidth || s.opts.targetCanvas.parentElement?.clientWidth || 320;
    const ch = s.opts.targetCanvas.clientHeight || s.opts.targetCanvas.parentElement?.clientHeight || 320;
    const px = Math.max(1, s.opts.pixelSize);
    const maxDim = s.opts.lightOverlay ? 280 : 680;
    let w = Math.max(96, Math.round(cw / px));
    let h = Math.max(96, Math.round(ch / px));
    const scale = Math.min(1, maxDim / Math.max(w, h));
    w = Math.max(96, Math.round(w * scale));
    h = Math.max(96, Math.round(h * scale));

    if (s.width !== w || s.height !== h) {
      s.width = w;
      s.height = h;
      s.opts.targetCanvas.width = w;
      s.opts.targetCanvas.height = h;
      s.ditherMat.uniforms.uResolution.value.set(w, h);
      s.trailMat.uniforms.uAspect.value = w / Math.max(1, h);
    }
  }

  setVisible(id: number, visible: boolean) {
    const s = this.surfaces.get(id);
    if (s) s.visible = visible;
  }

  pointerMove(id: number, nx: number, ny: number) {
    const s = this.surfaces.get(id);
    if (!s) return;
    if (s.pointerCurr.x < 0) {
      s.pointerPrev.set(nx, ny);
    } else {
      s.pointerPrev.copy(s.pointerCurr);
    }
    s.pointerCurr.set(nx, ny);
    s.hasMove = true;
    s.trailFrames = 120;
  }

  unregister(id: number) {
    const s = this.surfaces.get(id);
    if (!s) return;
    s.texture.dispose();
    s.ditherMat.dispose();
    s.trailMat.dispose();
    s.trailA.dispose();
    s.trailB.dispose();
    this.surfaces.delete(id);
    if (this.surfaces.size === 0 && this.rafId) {
      cancelAnimationFrame(this.rafId);
      this.rafId = 0;
    }
  }

  private startLoop() {
    if (this.rafId) return;
    const renderFrame = (now: number) => {
      this.rafId = requestAnimationFrame(renderFrame);
      if (!this.renderer || !this.scene || !this.camera || !this.quad) return;
      const elapsed = (now - this.startTime) / 1000;

      for (const s of this.surfaces.values()) {
        if (!s.visible) continue;

        // Update interactive pointer trail FBO while active (up to 120 frames)
        if (s.trailFrames > 0) {
          this.quad.material = s.trailMat;
          s.trailMat.uniforms.uPrevTrail.value = s.trailA.texture;
          s.trailMat.uniforms.uCurrMouse.value.copy(s.pointerCurr);
          s.trailMat.uniforms.uPrevMouse.value.copy(s.pointerPrev);
          s.trailMat.uniforms.uHasMove.value = s.hasMove ? 1 : 0;

          this.renderer.setRenderTarget(s.trailB);
          this.renderer.render(this.scene, this.camera);
          this.renderer.setRenderTarget(null);

          const tmp = s.trailA;
          s.trailA = s.trailB;
          s.trailB = tmp;
          s.hasMove = false;
          s.trailFrames--;
        }

        // Render Bayer dither pass onto shared renderer sized to this surface
        this.renderer.setSize(s.width, s.height, false);
        this.renderer.setClearColor(0x000000, 0);
        this.renderer.clear();

        this.quad.material = s.ditherMat;
        s.ditherMat.uniforms.uTime.value = elapsed;
        s.ditherMat.uniforms.uTrail.value = s.trailA.texture;
        this.renderer.render(this.scene, this.camera);

        // Blit crisp pixelated result into target 2D canvas
        s.ctx2d.clearRect(0, 0, s.width, s.height);
        s.ctx2d.imageSmoothingEnabled = false;
        s.ctx2d.drawImage(this.renderer.domElement, 0, 0, s.width, s.height);
      }
    };
    this.rafId = requestAnimationFrame(renderFrame);
  }
}

export const ditherEngine = new DitherEngineSingleton();
