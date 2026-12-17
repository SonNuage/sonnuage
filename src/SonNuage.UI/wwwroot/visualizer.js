// Visualiseur plein écran (Visualizer.razor) : contrôles qui s'effacent, et dessins WebGL qui suivent la musique.
// Le son vient de l'hôte (IVisualizerHost) par sonnuageVisualizer.sound ; sans lui, le dessin bouge tout seul.

const IDLE_MS = 5000;
const BANDS = 64;
const POINTS = 128;

// ---- Son ----

const heard = new Uint8Array(BANDS + POINTS).fill(128);
let heardAt = -Infinity;
const level = new Float32Array(BANDS);
const peak = new Float32Array(BANDS);
const wave = new Float32Array(POINTS);
let bass = 0;
let energy = 0;
let playing = false;

window.sonnuageVisualizer = {
  sound: (base64) => {
    const raw = atob(base64);
    for (let i = 0; i < heard.length && i < raw.length; i++) heard[i] = raw.charCodeAt(i);
    heardAt = performance.now();
  },
};

const follow = (now, dt) => {
  const live = now - heardAt < 500;
  const t = now / 1000;
  let low = 0;
  let all = 0;
  for (let i = 0; i < BANDS; i++) {
    let target = 0;
    if (playing && live) target = heard[i] / 255;
    else if (playing) target = Math.max(0, 0.45 + 0.35 * Math.sin(t * 2.1 + i * 0.35) * Math.sin(t * 0.7 + i * 0.11)) * (1 - i / BANDS * 0.5);
    // Monte vite, redescend doucement ; les crêtes tiennent puis tombent.
    level[i] += (target - level[i]) * (1 - Math.exp(-dt * (target > level[i] ? 28 : 7)));
    peak[i] = Math.max(level[i], peak[i] - dt * 0.35);
    if (i < 10) low += level[i] / 10;
    all += level[i] / BANDS;
  }
  bass += (low - bass) * (1 - Math.exp(-dt * 12));
  energy += (all - energy) * (1 - Math.exp(-dt * 4));
  for (let i = 0; i < POINTS; i++) {
    let target = 0;
    if (playing && live) target = (heard[BANDS + i] - 128) / 128;
    else if (playing) target = 0.35 * Math.sin(i * 0.15 + t * 3) * Math.sin(t * 0.9 + i * 0.02);
    wave[i] += (target - wave[i]) * (1 - Math.exp(-dt * 25));
  }
};

// ---- Dessins ----

// Commun à tous : uv de 0 à 1, p centré et à l'échelle de la hauteur. Le son est dans une texture à trois lignes.
const HEAD = `precision mediump float;
varying vec2 uv; uniform vec2 size; uniform float time, bass, energy; uniform sampler2D sound, last;
float lev(float x){ return texture2D(sound, vec2(x, .17)).r; }
float top(float x){ return texture2D(sound, vec2(x, .5)).r; }
float wav(float x){ return texture2D(sound, vec2(x, .83)).r * 2. - 1.; }
vec3 hue(float h){ return .5 + .5 * cos(6.2832 * (h + vec3(0., .33, .67))); }
vec2 rot(vec2 p, float a){ float c = cos(a), s = sin(a); return vec2(c*p.x - s*p.y, s*p.x + c*p.y); }
vec3 back(vec2 p){ return texture2D(last, p * vec2(size.y / size.x, 1.) + .5).rgb; }
`;

// feedback : le dessin repart de l'image précédente, déformée. C'est ce qui donne les traînées.
const SCENES = {
  bars: { height: 540, code: `
    void main(){
      float n = 32., x = uv.x * 1.12 - .06, y = (uv.y - .3) / .62;
      vec3 c = vec3(.01, .015, .04) + vec3(.02, .04, .1) * uv.y;
      if (x > 0. && x < 1.) {
        float i = (floor(x * n) + .5) / n, in1 = step(.12, fract(x * n)) * step(fract(x * n), .88);
        float m = y < 0. ? -y * 2. : y, row = step(.25, fract(m * 28.));
        float on = step(m, lev(i)) * row, cap = step(abs(m - top(i) - .02), .008);
        vec3 k = mix(vec3(.1, .95, .35), vec3(1., .85, .15), smoothstep(.25, .6, m));
        k = mix(k, vec3(1., .2, .15), smoothstep(.6, .9, m));
        c += in1 * (k * on + vec3(.85, .9, 1.) * cap) * (y < 0. ? .22 * max(0., 1. - m * 1.6) : 1.);
      }
      gl_FragColor = vec4(c, 1.);
    }` },
  wave: { height: 360, feedback: true, code: `
    void main(){
      vec2 p = (uv - .5) * vec2(size.x / size.y, 1.);
      vec3 c = back(p * .985) * .9;
      for (int i = 0; i < 3; i++) {
        float f = float(i), y = wav(uv.x) * (.42 - f * .1) + (f - 1.) * .05 * sin(time * .5 + uv.x * 4.);
        c += hue(time * .04 + uv.x * .35 + f * .12) * (.0022 / (abs(p.y - y) + .003)) * (.5 + energy);
      }
      gl_FragColor = vec4(min(c, 1.), 1.);
    }` },
  alchemy: { height: 360, feedback: true, code: `
    void main(){
      vec2 p = (uv - .5) * vec2(size.x / size.y, 1.);
      float r = length(p), a = atan(p.y, p.x);
      vec3 c = back(rot(p, .012 * sin(time * .23)) * (.972 - .03 * bass)) * .955;
      float seg = 6.2832 / 8., k = abs(mod(a + time * .12, seg) - seg * .5) / (seg * .5);
      float d = abs(r - .1 - .22 * lev(k * .7) - .04 * sin(time * .7));
      c += hue(time * .05 + r * 1.3 + k * .2) * (.0016 / (d + .004)) * (.35 + energy);
      gl_FragColor = vec4(min(c, 1.), 1.);
    }` },
  battery: { height: 360, feedback: true, code: `
    void main(){
      vec2 p = (uv - .5) * vec2(size.x / size.y, 1.);
      vec2 q = p + .012 * vec2(sin(p.y * 7. + time * .9), cos(p.x * 6. - time * .7));
      float r = length(q);
      vec3 c = back(rot(q, .03 * cos(r * 6. - time * .4)) * (.985 - .02 * bass)) * .965;
      c = mix(c, c.gbr, .012);
      float a = atan(p.y, p.x) / 6.2832 + .5, w = wav(abs(a * 2. - 1.));
      vec2 o = .12 * vec2(sin(time * .61), cos(time * .47));
      float d = abs(length(p - o) - .15 - .16 * w - .05 * bass);
      c += hue(time * .07 + a) * (.0016 / (d + .004)) * (.3 + energy);
      gl_FragColor = vec4(min(c, 1.), 1.);
    }` },
  vortex: { height: 360, feedback: true, code: `
    void main(){
      vec2 p = (uv - .5) * vec2(size.x / size.y, 1.);
      float r = length(p) + .0001, a = atan(p.y, p.x);
      vec3 c = back(rot(p, .035 + .03 * bass) * (1.03 + .03 * bass)) * .95;
      float arm = abs(sin(a * 2.5 + log(r) * 3. - time * .8));
      float l = lev(clamp(r * 1.1, .02, .98));
      c += hue(time * .06 - r * .8) * smoothstep(1. - .25 * l, 1., arm) * l * .34;
      c += vec3(.5, .6, 1.) * .0012 / (r * r + .004) * bass * .25;
      gl_FragColor = vec4(min(c, 1.), 1.);
    }` },
  // Un point par étoile, et non un calcul par pixel : net en pleine définition, et léger pour la puce d'une télé.
  stars: { height: 1080, points: 1400, vertex: `
    attribute vec3 at; varying float light; varying vec3 tint; uniform vec2 size; uniform float time, bass, travel;
    void main(){
      float z = fract(at.z - travel), a = time * .015;
      vec2 p = (at.xy * 2.2) / (z * 2.4 + .06);
      p = vec2(cos(a) * p.x - sin(a) * p.y, sin(a) * p.x + cos(a) * p.y);
      gl_Position = vec4(p.x * size.y / size.x, p.y, 0., 1.);
      light = smoothstep(1., .75, z) * (.5 + .7 * (1. - z)) * (.85 + .5 * bass);
      gl_PointSize = (2.2 + 6. * (1. - z) * (1. - z) + 2. * bass * (1. - z)) * size.y / 1080. + 1.;
      tint = mix(vec3(.75, .85, 1.), vec3(1., .85, .65), step(.8, fract(at.z * 37.)));
    }`, code: `precision mediump float; varying float light; varying vec3 tint;
    void main(){
      float d = length(gl_PointCoord - .5) * 2.;
      gl_FragColor = vec4(tint * light * smoothstep(1., .55, d), 1.);
    }` },
};

const VERTEX = 'attribute vec2 at; varying vec2 uv; void main(){ uv = at * .5 + .5; gl_Position = vec4(at, 0., 1.); }';
const COPY = 'precision mediump float; varying vec2 uv; uniform sampler2D last; void main(){ gl_FragColor = texture2D(last, uv); }';

let root = null;
let canvas = null;
let gl = null;
let current = null;
let copy = null;
let soundTexture = null;
let screen = null;
let sky = null;
let targets = [];
let frame = 0;
let before = 0;
let travel = 0;
const pixels = new Uint8Array(POINTS * 3);

const program = (code, vertex = VERTEX) => {
  const p = gl.createProgram();
  for (const [type, source] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, code]]) {
    const shader = gl.createShader(type);
    gl.shaderSource(shader, source);
    gl.compileShader(shader);
    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(shader));
    gl.attachShader(p, shader);
  }
  gl.bindAttribLocation(p, 0, 'at');
  gl.linkProgram(p);
  const at = {};
  for (const name of ['size', 'time', 'bass', 'energy', 'sound', 'last', 'travel']) at[name] = gl.getUniformLocation(p, name);
  return { p, at };
};

const texture = (filter) => {
  const t = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, t);
  for (const [key, value] of [[gl.TEXTURE_MIN_FILTER, filter], [gl.TEXTURE_MAG_FILTER, filter], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]])
    gl.texParameteri(gl.TEXTURE_2D, key, value);
  return t;
};

const start = () => {
  gl = canvas.getContext('webgl', { alpha: false, antialias: false, depth: false, powerPreference: 'high-performance' });
  if (!gl) return;
  const buffer = (data) => {
    const b = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, b);
    gl.bufferData(gl.ARRAY_BUFFER, data, gl.STATIC_DRAW);
    return b;
  };
  screen = buffer(new Float32Array([-1, -1, 3, -1, -1, 3]));
  sky = buffer(new Float32Array(SCENES.stars.points * 3).map((_, i) => (i % 3 === 2 ? Math.random() : Math.random() * 2 - 1)));
  gl.enableVertexAttribArray(0);
  gl.blendFunc(gl.ONE, gl.ONE);
  copy = program(COPY);
  soundTexture = texture(gl.LINEAR);
  targets = [0, 1].map(() => ({ texture: texture(gl.LINEAR), buffer: gl.createFramebuffer() }));
};

const draw = (now) => {
  frame = requestAnimationFrame(draw);
  const dt = Math.min(0.1, (now - before) / 1000);
  before = now;
  follow(now, dt);
  travel = (travel + dt * (0.03 + bass * 0.12)) % 1;

  // La ligne des niveaux est étirée sur la largeur de celle de l'onde.
  for (let i = 0; i < POINTS; i++) {
    pixels[i] = level[i >> 1] * 255;
    pixels[POINTS + i] = peak[i >> 1] * 255;
    pixels[POINTS * 2 + i] = Math.min(255, Math.max(0, wave[i] * 127 + 128));
  }
  gl.activeTexture(gl.TEXTURE0);
  gl.bindTexture(gl.TEXTURE_2D, soundTexture);
  gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.LUMINANCE, POINTS, 3, 0, gl.LUMINANCE, gl.UNSIGNED_BYTE, pixels);

  const { p, at } = current.program;
  gl.useProgram(p);
  gl.uniform2f(at.size, canvas.width, canvas.height);
  gl.uniform1f(at.time, (now / 1000) % 1000);
  gl.uniform1f(at.bass, bass);
  gl.uniform1f(at.energy, energy);
  gl.uniform1f(at.travel, travel);
  gl.uniform1i(at.sound, 0);
  gl.uniform1i(at.last, 1);
  gl.activeTexture(gl.TEXTURE1);
  if (current.points) {
    gl.clear(gl.COLOR_BUFFER_BIT);
    gl.drawArrays(gl.POINTS, 0, current.points);
    return;
  }
  if (!current.feedback) {
    gl.bindTexture(gl.TEXTURE_2D, null);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    return;
  }
  const [from, to] = targets;
  gl.bindTexture(gl.TEXTURE_2D, from.texture);
  gl.bindFramebuffer(gl.FRAMEBUFFER, to.buffer);
  gl.drawArrays(gl.TRIANGLES, 0, 3);
  gl.bindFramebuffer(gl.FRAMEBUFFER, null);
  gl.useProgram(copy.p);
  gl.uniform1i(copy.at.last, 1);
  gl.bindTexture(gl.TEXTURE_2D, to.texture);
  gl.drawArrays(gl.TRIANGLES, 0, 3);
  targets.reverse();
};

/** Change de dessin (null : aucun). video : une vidéo joue sous la page, qui devient transparente. */
export const scene = (name, video) => {
  cancelAnimationFrame(frame);
  document.documentElement.classList.toggle('vis-video-on', !!video);
  if (!name || !root) return;
  if (!gl) start();
  if (!gl) return;
  const { height, feedback, points, vertex, code } = SCENES[name];
  current = { feedback, points, program: points ? program(code, vertex) : program(HEAD + code) };
  gl.bindBuffer(gl.ARRAY_BUFFER, points ? sky : screen);
  gl.vertexAttribPointer(0, points ? 3 : 2, gl.FLOAT, false, 0, 0);
  if (points) gl.enable(gl.BLEND);
  else gl.disable(gl.BLEND);
  gl.clearColor(0, 0, 0, 1);
  canvas.height = height;
  canvas.width = Math.round(height * innerWidth / innerHeight);
  gl.viewport(0, 0, canvas.width, canvas.height);
  for (const t of targets) {
    gl.bindTexture(gl.TEXTURE_2D, t.texture);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, canvas.width, canvas.height, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);
    gl.bindFramebuffer(gl.FRAMEBUFFER, t.buffer);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, t.texture, 0);
    gl.clear(gl.COLOR_BUFFER_BIT);
  }
  gl.bindFramebuffer(gl.FRAMEBUFFER, null);
  gl.clearColor(0.008, 0.012, 0.035, 1);
  before = performance.now();
  frame = requestAnimationFrame(draw);
};

// ---- Contrôles ----

let idleTimer = 0;
const wake = () => {
  clearTimeout(idleTimer);
  root.classList.remove('idle');
  // En pause, ils restent, comme sur un lecteur vidéo.
  if (playing) idleTimer = setTimeout(() => root?.classList.add('idle'), IDLE_MS);
};

const onKey = (e) => {
  const idle = root.classList.contains('idle');
  wake();
  // La touche qui réveille les contrôles n'en actionne aucun.
  if (idle && ['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Enter', ' '].includes(e.key)) {
    e.preventDefault();
    e.stopImmediatePropagation();
  } else if (!root.contains(document.activeElement)) {
    root.querySelector('.vis-play').focus();
  }
};

export const open = (element, surface) => {
  root = element;
  canvas = surface;
  document.documentElement.classList.add('vis-open');
  addEventListener('keydown', onKey, true);
  addEventListener('pointermove', wake, true);
  addEventListener('pointerdown', wake, true);
  root.querySelector('.vis-play').focus();
  wake();
};

const setPlaying = (value) => {
  playing = value;
  if (root) wake();
};
export { setPlaying as playing };

export const close = () => {
  cancelAnimationFrame(frame);
  clearTimeout(idleTimer);
  removeEventListener('keydown', onKey, true);
  removeEventListener('pointermove', wake, true);
  removeEventListener('pointerdown', wake, true);
  document.documentElement.classList.remove('vis-open', 'vis-video-on');
  gl?.getExtension('WEBGL_lose_context')?.loseContext();
  root = canvas = gl = current = null;
  document.querySelector('.player-bar .play-btn')?.focus();
};
