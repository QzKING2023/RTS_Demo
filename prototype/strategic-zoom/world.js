// Stylized 3D study. All dimensions below are presentation-space metres.
'use strict';
const T = THREE,
  V = (...p) => new T.Vector3(...p),
  { sin, cos, sqrt, PI, abs, min, max, pow } = Math,
  tau = 2 * PI;
const clamp = (v, a = 0, b = 1) => max(a, min(v, b)),
  mix = (a, b, t) => a + (b - a) * t;
const smooth = (t) => clamp(t) ** 2 * (3 - 2 * clamp(t));
const $ = (s) => document.querySelector(s),
  $$ = (s) => [...document.querySelectorAll(s)];
const palette = (name) =>
  getComputedStyle(document.documentElement)
    .getPropertyValue('--palette-' + name)
    .trim()
    .slice(0, 7);
const colors = Array.from({ length: 8 }, (_, i) => palette('seat-' + (i < 4 ? 'a' : 'b') + (1 + (i % 4))));
const ink = palette('unit-ink-outline'),
  white = palette('turret-highlight'),
  metal = palette('atlas-hull-base'),
  core = palette('lattice-core-base'),
  green = palette('mass-deposit'),
  tracer = palette('kinetic-tracer'),
  rim = palette('terrain-cliff-rim'),
  rock = palette('terrain-plateau'),
  plain = palette('terrain-plains');
let seed = 42;
function rand() {
  seed = (Math.imul(1664525, seed) + 1013904223) >>> 0;
  return seed / 4294967296;
}
const pick = (a) => a[Math.floor(rand() * a.length)];
const scene = new T.Scene(),
  camera = new T.PerspectiveCamera(39, 1, 0.15, 800);
const renderer = new T.WebGLRenderer({
  canvas: $('#world'),
  antialias: true,
  alpha: true,
  preserveDrawingBuffer: true,
});
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = T.PCFShadowMap;
scene.fog = new T.FogExp2('#9bbcd1', 0.0065);
const sun = new T.DirectionalLight('#fff2d8', 2.65);
sun.position.set(-48, 84, 35);
sun.castShadow = true;
Object.assign(sun.shadow.camera, { left: -52, right: 52, top: 52, bottom: -52, near: 2, far: 210 });
sun.shadow.mapSize.set(2048, 2048);
sun.shadow.bias = -0.00054;
sun.shadow.normalBias = 0.005;
scene.add(sun, new T.HemisphereLight('#d6ecff', '#8e9ab3', 1.7));
const lit = new T.MeshLambertMaterial({ vertexColors: true, side: T.DoubleSide, flatShading: true });
const flat = new T.MeshBasicMaterial({ vertexColors: true, side: T.DoubleSide });
const shades = new Map();
function rgb(c) {
  if (!shades.has(c)) shades.set(c, new T.Color(c).toArray());
  return shades.get(c);
}
// Batch the faceted scenery and armor into vertex-coloured solids.
class Forms {
  constructor() {
    this.p = [];
    this.c = [];
  }
  tri(a, b, c, color, k = 1) {
    const [r, g, v] = rgb(color);
    this.p.push(...a, ...b, ...c);
    for (let i = 0; i < 3; i++) this.c.push(r * k, g * k, v * k);
  }
  quad(a, b, c, d, color, k = 1) {
    this.tri(a, b, c, color, k);
    this.tri(a, c, d, color, k);
  }
  join(a, b, c, k = 1) {
    a.forEach((v, i) => {
      const j = (i + 1) % a.length;
      this.quad(v, a[j], b[j], b[i], c, k);
    });
  }
  cap(loop, c, k = 1) {
    for (let i = 2; i < loop.length; i++) this.tri(loop[0], loop[i - 1], loop[i], c, k);
  }
  // Clockwise x,z cross sections. The last layer can be swept or offset.
  hull(x, y, z, w, h, d, c, b = 0.15, scale = 0.86, dx = 0, dz = 0) {
    const a = w / 2,
      f = d / 2,
      r = min(b, a * 0.95, f * 0.95);
    const profile = [
      [-a + r, -f],
      [a - r, -f],
      [a, -f + r],
      [a, f - r],
      [a - r, f],
      [-a + r, f],
      [-a, f - r],
      [-a, -f + r],
    ];
    const ring = (u, t) => profile.map(([i, j]) => [x + i * u + dx * t, y + t * h, z + j * u + dz * t]);
    const lo = ring(1, 0),
      mid = ring(1, 0.72),
      hi = ring(scale, 1);
    this.cap(lo, c, 0.5);
    this.join(lo, mid, c, 0.75);
    this.join(mid, hi, c, 1.12);
    this.cap(hi, c);
  }
  cyl(x, y, z, r, h, c, n = 12, r2 = r, k = 1) {
    const a = loop(x, y, z, r, r, n),
      b = loop(x, y + h, z, r2, r2, n);
    this.join(a, b, c, k);
    this.cap(b, c, k);
    this.cap(a, c, k * 0.65);
  }
  ring(x, y, z, r, w, c, n = 40, k = 1) {
    this.join(loop(x, y, z, r, r, n), loop(x, y, z, r - w, r - w, n), c, k);
  }
  blob(x, y, z, w, h, d, c, n = 12, k = 1) {
    let prev;
    for (let i = 0; i <= n / 2; i++) {
      let t = (i * tau) / n,
        next = loop(x, y - cos(t) * h, z, sin(t) * w, sin(t) * d, n);
      if (prev) this.join(prev, next, c, k);
      prev = next;
    }
  }
  beam(a, b, r, c, n = 6, k = 1, end = r) {
    const f = V(...b)
        .sub(V(...a))
        .normalize(),
      u = f
        .clone()
        .cross(abs(f.y) > 0.95 ? V(0, 0, 1) : V(0, 1, 0))
        .normalize(),
      v = f.clone().cross(u);
    const section = (p, s) =>
      Array.from({ length: n }, (_, i) =>
        V(...p)
          .addScaledVector(u, s * cos((tau * i) / n))
          .addScaledVector(v, s * sin((tau * i) / n))
          .toArray(),
      );
    const p = section(a, r),
      q = section(b, end);
    this.join(p, q, c, k);
    this.cap(q, c, k);
  }
  gem(x, y, z, w, h, d, c, lean = 0) {
    const a = loop(x, y, z, w, d, 4);
    for (let i = 0; i < 4; i++) {
      this.tri(a[i], a[(i + 1) % 4], [x, y + h, z + lean], c, i % 2 ? 1.28 : 0.73);
      this.tri(a[i], a[(i + 1) % 4], [x, y - h * 0.8, z - lean], c, i % 2 ? 0.42 : 0.83);
    }
  }
  build(material = lit, parent = scene, cast = true, receive = true) {
    const g = new T.BufferGeometry();
    g.setAttribute('position', new T.Float32BufferAttribute(this.p, 3));
    g.setAttribute('color', new T.Float32BufferAttribute(this.c, 3));
    g.computeVertexNormals();
    const m = new T.Mesh(g, material);
    m.castShadow = cast;
    m.receiveShadow = receive;
    parent.add(m);
    return m;
  }
}
function loop(x, y, z, w, d, n) {
  return Array.from({ length: n }, (_, i) => [x + w * cos((i * tau) / n), y, z + d * sin((i * tau) / n)]);
}
function group(parent = scene) {
  let g = new T.Group();
  parent.add(g);
  return g;
}
function radial() {
  const c = document.createElement('canvas');
  c.width = c.height = 128;
  const ctx = c.getContext('2d'),
    g = ctx.createRadialGradient(64, 64, 0, 64, 64, 64);
  [1, 0.49, 0.21, 0.085, 0.038, 0].forEach((a, i) =>
    g.addColorStop([0, 0.1, 0.23, 0.42, 0.66, 1][i], 'rgba(255,255,255,' + a + ')'),
  );
  ctx.fillStyle = g;
  ctx.fillRect(0, 0, 128, 128);
  return new T.CanvasTexture(c);
}
const halo = radial();
function glow(parent, x, y, z, c, s, opacity = 0.8) {
  const m = new T.Sprite(
    new T.SpriteMaterial({
      map: halo,
      color: c,
      transparent: true,
      opacity,
      blending: T.AdditiveBlending,
      depthWrite: false,
    }),
  );
  m.position.set(x, y, z);
  m.scale.setScalar(s);
  parent.add(m);
  return m;
}
const terrain = new Forms(),
  details = new Forms(),
  forest = new Forms(),
  lights = new Forms(),
  water = new Forms(),
  foam = new Forms();
const sea = palette('terrain-seabed'),
  shallows = palette('terrain-shallows'),
  sides = [1, -1];
const profile = [
  [0, 0],
  [3, 0],
  [3.4, 4.5],
  [4.6, 7.3],
  [8, 8.4],
  [10, 11],
  [14, 10],
  [19, 15],
  [22, 14],
  [27, 10],
  [32, 10],
  [35, 7],
  [39, 8],
  [44, 13],
];
function shore(z) {
  z = min(44, abs(z));
  const i = profile.findIndex((p) => p[0] >= z);
  if (i < 1) return 0;
  const [a, b] = profile[i - 1],
    [c, d] = profile[i];
  return mix(b, d, (z - a) / (c - a));
}
const land = 1.15,
  cliff = 4.2;
const edge = [
  [-44, 26],
  [-38, 21],
  [-33, 20],
  [-31, 16],
  [-25, 17],
  [-22, 22],
  [-15, 22],
  [-13, 17],
  [-11, 15],
  [-7, 15],
  [-4, 11],
  [3, 11],
  [6, 15],
  [8, 19],
  [14, 21],
  [20, 23],
  [22, 18],
  [27, 16],
  [32, 18],
  [36, 22],
  [44, 22],
];
function height(x, z) {
  if (abs(z) > 44 || abs(x) > 72 || abs(x) < shore(z)) return 0;
  if (x < 0) {
    z = -z;
    x = -x;
  }
  const i = edge.findIndex((p) => p[0] >= z);
  const [a, b] = edge[max(0, i - 1)],
    [c, d] = edge[i];
  const boundary = c === a ? d : mix(b, d, (z - a) / (c - a));
  if (x < boundary || x > 46) return land;
  if (z >= -3.7 && z <= 2.7) return mix(land, cliff, clamp((x - 11) / 9));
  return cliff;
}
// Water facets, shallow shelves, foaming strand and stratified basalt rims.
water.quad([-350, -0.12, -350], [350, -0.12, -350], [350, -0.12, 350], [-350, -0.12, 350], sea);
for (const sign of sides) {
  for (let i = 1; i < profile.length; i++) {
    let [za, xa] = profile[i - 1],
      [zb, xb] = profile[i];
    za *= sign;
    zb *= sign;
    const line = (x1, x2, y) => [
      [-x1, y, za],
      [x1, y, za],
      [x2, y, zb],
      [-x2, y, zb],
    ];
    water.quad(...line(xa, xb, -0.04), shallows, 1.3);
    water.quad(...line(max(0, xa - 2), max(0, xb - 2), -0.025), '#1a3b58');
    for (const s of sides) {
      const strip = (a, b, u, v, col, k = 1) => {
        const pt = (x, r, y, z) => [s * max(0, x - r), y, z];
        terrain.quad(pt(xa, a, u, za), pt(xb, a, u, zb), pt(xb, b, v, zb), pt(xa, b, v, za), col, k);
      };
      if (xb > 0) {
        strip(1.15, 0.78, 0.001, 0.004, '#32617a');
        strip(0.78, 0.55, 0.006, 0.01, '#6aabb4');
        strip(0.55, 0.32, 0.012, 0.02, '#30506a');
        strip(0.32, 0.18, 0.02, 0.45, ink);
        strip(0.18, 0, 0.45, land - 0.18, plain);
        strip(0, -0.18, land - 0.18, land, rim);
      }
      terrain.quad(
        [s * (xa ? xa + 0.18 : 0), land, za],
        [s * 72, land, za],
        [s * 72, land, zb],
        [s * (xb ? xb + 0.18 : 0), land, zb],
        plain,
      );
      if (!xa && xb) strip(0, -0.2, land, land, plain);
    }
  }
  // Plateau surface with a cut-out for a gently inclined access lane.
  const pt = (x, y, z) => [sign * x, y, sign * z];
  for (let i = 1; i < edge.length; i++) {
    const [za, xa] = edge[i - 1],
      [zb, xb] = edge[i];
    const strip = (x1, x2, y1, y2, c, k = 1) =>
      terrain.quad(pt(xa + x1, y1, za), pt(xb + x1, y1, zb), pt(xb + x2, y2, zb), pt(xa + x2, y2, za), c, k);
    const ramp = za === -4;
    const a = ramp ? 20 : xa + 0.42,
      b = ramp ? 20 : xb + 0.42;
    terrain.quad(pt(a, cliff, za), pt(b, cliff, zb), pt(46, cliff, zb), pt(46, cliff, za), rock);
    if (!ramp) {
      strip(-0.6, 0, land, land + 0.36, ink);
      strip(0, 0.26, land + 0.36, cliff - 0.83, '#262d39');
      strip(0.26, 0.14, cliff - 0.83, cliff - 0.63, '#556271');
      strip(0.14, 0.12, cliff - 0.63, cliff - 0.23, '#333d48');
      strip(0.12, 0.42, cliff - 0.23, cliff, rim);
      const count = Math.ceil((zb - za) / 0.65);
      for (let j = 0; j < count; j++) {
        let t = j / count,
          x = mix(xa, xb, t),
          z = mix(za, zb, t);
        details.cyl(
          ...pt(x - 0.13, land, z),
          0.45 + rand() * 0.57,
          1 + rand() * 1.75,
          pick([plain, '#283141', '#38424d']),
          5,
          0.18 + rand() * 0.42,
        );
      }
    }
  }
  for (const z of [-4, 3])
    terrain.quad(pt(11, land, z), pt(11, cliff, z), pt(20, cliff, z), pt(20, land, z), plain);
  const r = (x, z, y = 0.02) => pt(x, land + ((x - 11) / 9) * (cliff - land) + y, z);
  terrain.quad(r(11, -4), r(11, 3), r(20, 3), r(20, -4), palette('terrain-ramp'));
  for (const s of sides) {
    const dz = (x) => s * x - 0.5;
    terrain.quad(
      r(11, dz(3.5), 0.05),
      r(11, dz(3.23), 0.05),
      r(20, dz(3.23), 0.05),
      r(20, dz(3.5), 0.05),
      rim,
    );
    for (let j = 11; j < 19; j += 1.65) {
      terrain.quad(
        r(j, dz(2.55), 0.05),
        r(j + 0.92, -0.5, 0.05),
        r(j + 1.32, -0.5, 0.05),
        r(j + 0.4, dz(2.55), 0.05),
        '#8d99a4',
      );
      lights.cyl(...r(j, dz(3.32), 0.1), 0.085, 0.05, tracer, 6);
    }
  }
  terrain.quad(pt(46, land, -44), pt(46, land, 44), pt(46, cliff, 44), pt(46, cliff, -44), plain);
  terrain.quad(pt(-72, 0, 44), pt(72, 0, 44), pt(72, land, 44), pt(-72, land, 44), plain);
  terrain.quad(pt(22, land, 44), pt(46, land, 44), pt(46, cliff, 44), pt(22, cliff, 44), rock);
  terrain.quad(pt(72, 0, -44), pt(72, 0, 44), pt(72, land, 44), pt(72, land, -44), plain);
}
for (let i = 0; i < 2500; i++) {
  const z = rand() * 106 - 53,
    x = rand() * 42 - 21,
    w = rand() ** 3 * 1.1 + 0.04;
  if (abs(z) < 44 && abs(x) > shore(z) - 0.48) continue;
  foam.quad(
    [x - w, 0.03, z],
    [x, 0.03, z - 0.04],
    [x + w, 0.03, z],
    [x, 0.03, z + 0.04],
    pick(['#4582a0', '#74b5c8', '#326787', '#2b5977']),
    0.85,
  );
}
function pine(x, y, z, h) {
  const c = pick(['#193b3b', '#1b4543', '#2d5150', '#274444', '#315654']);
  forest.cyl(x, y, z, 0.12 * h, 0.65 * h, '#19292c', 5, 0.04 * h);
  for (let i = 0; i < 3; i++)
    forest.cyl(
      x,
      y + h * (0.16 + i * 0.19),
      z,
      h * (0.26 - 0.042 * i),
      h * (0.5 - i * 0.018),
      c,
      7,
      0.012,
      0.74 + 0.29 * i,
    );
}
for (const s of sides) {
  for (const [xx, zz, radius, count] of [
    [17, -10, 3, 22],
    [24, -17, 6, 53],
    [21, 11, 3.5, 16],
    [24, 16, 6, 30],
    [19, 26, 4, 24],
    [31, 31, 8, 66],
    [34, -32, 6, 56],
    [53, 12, 7, 64],
    [55, -19, 8, 66],
    [62, 34, 6, 37],
    [11, -38, 4, 28],
    [39, 5, 4, 17],
  ]) {
    for (let j = 0; j < count; j++) {
      const x = s * (xx + (rand() - 0.5) * radius * 2),
        z = s * (zz + (rand() - 0.5) * radius * 2),
        y = height(x, z);
      if ((y !== cliff && y !== land) || abs(z) < 4.6) continue;
      if (j % 4) pine(x, y, z, 0.65 + rand() ** 1.4 * 3.1);
      else forest.cyl(x, y, z, rand() * 1.4 + 0.38, rand() * 1.6 + 0.32, rock, 5, 0.56);
    }
  }
  for (let i = 0; i < 330; i++) {
    const z = rand() * 86 - 43,
      x = s * (shore(z) + rand() * 1.8 - 0.3),
      r = (0.08 + rand() ** 2 * 0.86) * (x > 0 && z > 4 && z < 14 ? 0.23 : 1);
    if (abs(z) > 4.7)
      details.cyl(x, 0.02, z, r, land + r * 1.13, pick([plain, rock, '#394654', '#262b34']), 5, r * 0.58);
  }
}
for (let i = 0; i < 6400; i++) {
  const x = rand() * 144 - 72,
    z = rand() * 88 - 44,
    y = height(x, z);
  if (y !== land && y !== cliff) continue;
  const w = 0.06 + rand() ** 4 * 0.84;
  details.cyl(x, y, z, w, 0.01 + rand() * 0.045, y === land ? plain : rock, 5, w * 0.89, 0.7 + rand() * 0.55);
}
const mountain = new Forms();
for (let i = 0; i < 155; i++) {
  const t = (i * tau) / 155,
    x = cos(t) * (108 + rand() * 35),
    z = sin(t) * (80 + rand() * 31);
  mountain.cyl(
    x,
    -1,
    z,
    8 + rand() * 16,
    5 + rand() ** 2 * 22,
    pick(['#39556a', '#496377', '#35485b']),
    6,
    rand() * 4,
  );
}
const backdrop = mountain.build(lit, scene, false);
terrain.build();
water.build(lit, scene, false);
const foliage = forest.build(),
  grit = details.build(),
  waves = foam.build(flat, scene, false, false);
lights.build(flat, scene, false, false);
const gridPoints = [];
for (let x = -72; x < 72; x += 2)
  for (let z = -44; z < 44; z += 2) {
    const y = height(x, z);
    if (y !== land && y !== cliff) continue;
    for (const [a, b] of [
      [x + 2, z],
      [x, z + 2],
    ])
      if (height(a, b) === y) gridPoints.push(V(x, y + 0.065, z), V(a, y + 0.065, b));
  }
const grid = new T.LineSegments(
  new T.BufferGeometry().setFromPoints(gridPoints),
  new T.LineBasicMaterial({ color: white, transparent: true, opacity: 0.058, depthWrite: false }),
);
scene.add(grid);
