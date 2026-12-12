'use strict';
// Models share local +X as forward. Armor, undercarriage and light strips
// are independent batches, reused across every formation of a seat.
const hullPaint = lit.clone(),
  accentPaint = flat.clone();
const models = new Map(),
  entities = [],
  deposits = [];
// Animation parameters are plain data, so clones keep their own transforms.
function moving(root, motion, a = 0, phase = 0) {
  const node = group(root);
  node.userData = { motion, a, phase };
  return node;
}
function finishPart(m, light, parent) {
  if (m.p.length) m.build(hullPaint, parent);
  if (light.p.length) light.build(accentPaint, parent, false, false);
}
function poseParts(e, t, near = true) {
  if (!e.parts) {
    e.parts = [];
    e.obj.traverse((node) => {
      if (node.userData.motion) e.parts.push(node);
    });
  }
  for (const node of e.parts) {
    const { motion, a, phase } = node.userData;
    switch (motion) {
      case 'detail':
        node.visible = near;
        break;
      case 'spin':
        node.rotation.y = t * a + phase;
        break;
      case 'orbit':
        node.rotation.set(a + 0.1 * sin(0.85 * t), phase + t * 0.3, t * 0.17, 'YXZ');
        break;
      case 'pulse':
        node.scale.setScalar(1 + 0.072 * sin(t * 2.6 + phase));
        break;
      case 'petal': {
        const open = smooth(0.47 + 0.53 * cos(t * 1.32 + phase));
        node.position.y = 0.15 * sin(t * 1.32 + phase);
        node.position.x = 0.28 * open;
        node.rotation.z = a * (-0.047 - 0.217 * open);
        break;
      }
      case 'fin':
        node.rotation.x = a * (0.14 * sin(1.85 * t + phase) - 0.11);
        node.position.z = a * 0.14 * (0.5 + 0.5 * sin(t * 1.85 + phase));
        node.position.y = 0.06 * cos(t * 1.85 + phase);
        break;
      case 'carriage':
        node.position.z = 0.82 * cos(t * 1.06);
        break;
      case 'lift':
        node.position.y = -0.38 + 0.36 * cos(t * 2.12);
        break;
      case 'scanner':
        node.rotation.y = 0.85 * sin(1.6 * t);
        break;
    }
  }
}

function setModelPaint(t, alpha) {
  crystalTime.value = t;
  eclipseOpacity.value = alpha;
  for (const paint of [hullPaint, accentPaint, ...coats.values()]) {
    paint.transparent = alpha < 1;
    paint.opacity = alpha;
  }
}

function model(kind, id) {
  const key = kind + id;
  if (models.has(key)) return models.get(key);
  const g = new T.Group(),
    b = new Forms(),
    l = new Forms(),
    c = colors[id],
    steel = '#596c80',
    porcelain = '#d3e3e9';
  if (kind === 'atlas') {
    b.hull(0, 0.29, 0, 3.4, 0.73, 2.3, ink, 0.35);
    b.hull(0.12, 0.68, 0, 3.56, 0.53, 2.12, metal, 0.37, 0.84);
    for (const s of sides) {
      const z = s * 1.05;
      b.hull(0, 0.075, z, 3.82, 0.81, 0.75, ink, 0.24);
      for (let j = -3; j <= 3; j++) {
        const pt = [j * 0.45, 0.48, z + s * 0.4];
        b.beam(pt, [pt[0], 0.48, z + s * 0.46], 0.315, metal, 8);
        b.beam([pt[0], 0.48, z + s * 0.47], [pt[0], 0.48, z + s * 0.49], 0.16, steel, 8);
      }
      for (const x of [-1.04, 0.94]) {
        b.hull(x, 0.68, z, 1.78, 0.61, 0.94, metal, 0.19);
        b.hull(x, 0.86, z, 1.67, 0.48, 0.89, porcelain, 0.16);
        b.hull(x, 0.84, z + s * 0.4, 1.37, 0.35, 0.19, steel, 0.08);
        for (const a of [-0.22, 0.09]) {
          l.hull(x + a, 1.344, z, 0.19, 0.017, 0.74, c, 0.01);
          l.hull(x + a, 0.87, z + s * 0.5, 0.19, 0.3, 0.055, c, 0.01);
        }
      }
      l.hull(1.85, 0.81, z, 0.14, 0.18, 0.6, white, 0.025);
      l.hull(-1.94, 0.8, z, 0.07, 0.18, 0.49, c, 0.025);
      b.hull(-1.47, 1.11, z * 0.45, 0.71, 0.23, 0.37, ink);
      for (let i = 0; i < 4; i++) b.hull(-1.68 + i * 0.14, 1.33, z * 0.45, 0.074, 0.042, 0.33, steel);
    }
    b.cyl(0, 1.1, 0, 0.96, 0.32, ink, 10);
    l.cyl(0, 1.37, 0, 0.91, 0.08, c, 10);
    b.hull(-0.09, 1.43, 0, 2, 0.65, 1.72, metal, 0.35, 0.73);
    b.hull(-0.32, 1.8, 0, 1.47, 0.4, 1.4, porcelain, 0.26, 0.81);
    b.hull(0.51, 1.92, 0, 0.58, 0.32, 0.89, ink, 0.11);
    l.hull(0.814, 1.99, 0, 0.04, 0.14, 0.64, c, 0.02);
    b.cyl(-0.49, 2.2, 0, 0.42, 0.13, metal, 10);
    l.ring(-0.49, 2.34, 0, 0.345, 0.075, c, 10);
    const emitters = group(g);
    emitters.name = 'Atlas FX';
    emitters.position.set(0.68, 1.72, 0);
    const slots = new Forms(),
      lights = new Forms();
    for (const s of sides) {
      l.hull(-0.2, 1.63, s * 0.856, 1.02, 0.15, 0.045, c, 0.02);
      const tip = 2.52,
        z = s * 0.36;
      slots.beam([0, 0, z], [tip - 0.27, 0, z], 0.13, steel, 8);
      slots.beam([0, 0, z], [0.77, 0, z], 0.22, ink, 8);
      slots.hull(tip - 0.325, -0.185, z, 0.65, 0.37, 0.36, metal, 0.05);
      lights.hull(tip - 0.505, -0.185, z, 0.08, 0.38, 0.365, c, 0.01);
      const socket = group(emitters);
      socket.name = s < 0 ? 'FX A' : 'FX B';
      socket.position.set(tip, 0, z);
    }
    slots.build(hullPaint, emitters);
    lights.build(accentPaint, emitters, false, false);
    b.beam([-0.78, 2, -0.42], [-0.96, 3, -0.42], 0.035, ink);
  } else if (kind === 'air') {
    b.hull(0, -0.39, 0, 5.5, 0.7, 1.28, metal, 0.45, 0.72, 0.34);
    b.hull(0.75, -0.07, 0, 4.8, 0.43, 1.02, porcelain, 0.36, 0.6, -0.35);
    b.hull(1.04, 0.25, 0, 1.82, 0.5, 0.77, ink, 0.28, 0.6, -0.28);
    l.hull(1.02, 0.39, 0, 1.64, 0.39, 0.68, c, 0.24, 0.6, -0.25);
    for (const s of sides) {
      const wing = (pts, y, color, f = b) => {
        const a = pts.map(([x, z]) => [x, y, s * z]),
          v = a.map(([x, y, z]) => [x, y - 0.16, z]);
        f.cap(a, color);
        f.join(a, v, ink);
        f.cap(v, metal);
      };
      wing(
        [
          [1.8, 0.42],
          [-1.49, 3.68],
          [-2.18, 3.75],
          [-1.61, 0.42],
        ],
        0.05,
        metal,
      );
      wing(
        [
          [1.64, 0.5],
          [-1.45, 3.51],
          [-1.98, 3.51],
          [-0.44, 0.5],
        ],
        0.13,
        porcelain,
      );
      wing(
        [
          [0.2, 1.93],
          [-0.48, 2.6],
          [-1.58, 2.6],
          [-1.29, 1.93],
        ],
        0.19,
        c,
        l,
      );
      wing(
        [
          [-1.2, 0.42],
          [-2.91, 2.13],
          [-3.19, 2.13],
          [-2.5, 0.43],
        ],
        0.18,
        steel,
      );
      const z = s * 0.86;
      b.hull(-1, 0, z, 3.5, 0.6, 0.75, metal, 0.21);
      for (let i = 0; i < 5; i++) b.hull(-1.78 + i * 0.2, 0.6, z, 0.09, 0.04, 0.53, steel);
      b.hull(-2.25, 0.39, z, 0.99, 0.99, 0.14, porcelain, 0.03, 0.52, -0.48, s * 0.47);
      l.hull(-2.63, 1.22, s * 1.25, 0.59, 0.17, 0.15, c, 0.02, 0.8, -0.1, s * 0.08);
      l.beam([-2.72, 0.25, z], [-3.1, 0.25, z], 0.28, c, 10, 1, 0.18);
      glow(g, -3, 0.25, z, c, 1.8);
    }
  } else if (kind === 'lattice' || kind === 'relay' || kind === 'core' || faction[id] === 'lattice') {
    latticeForm(kind, g, b, l, c);
  } else if (kind === 'ship' || kind === 'sub') {
    b.hull(0, -0.28, 0, 6, 0.84, 1.68, ink, 0.64, 0.9);
    b.hull(0.03, 0.39, 0, 5.55, 0.32, 1.45, steel, 0.59);
    b.hull(-0.39, 0.68, 0, 2.33, 0.94, 1.24, metal, 0.31, 0.65);
    b.hull(-0.71, 1.53, 0, 1.16, 0.49, 0.8, porcelain, 0.12);
    for (const s of sides) {
      b.hull(-0.54, 0.02, s, 4.46, 0.66, 0.49, metal, 0.21);
      l.hull(-0.6, 0.66, s, 3.16, 0.05, 0.37, c, 0.06);
      l.hull(-0.45, 1.33, s * 0.53, 1.13, 0.18, 0.08, c);
    }
    b.cyl(1.56, 0.71, 0, 0.53, 0.31, ink, 8);
    b.beam([1.52, 1, 0], [2.96, 1.33, 0], 0.112, porcelain);
    b.beam([-1, 2, 0], [-1, 2.76, 0], 0.05, ink);
    if (kind === 'ship') {
      const wake = new Forms();
      for (const s of sides)
        for (let j = 0; j < 3; j++)
          wake.beam(
            [-2, 0.07, s * (1 + j * 0.3)],
            [-6 + j, 0.07, s * (1.95 + j * 0.16)],
            0.047,
            white,
            4,
            0.58,
            0.01,
          );
      wake.build(accentPaint, g, false, false).name = 'Wake';
    }
  } else {
    b.hull(0, 0, 0, 6, 0.6, 5, ink, 0.49);
    b.hull(0, 0.59, 0, 5.6, 0.54, 4.72, steel, 0.52);
    b.hull(0, 1.1, 0, 4, 0.17, 3.32, metal);
    for (const s of sides) {
      b.hull(-0.34, 1, s * 1.91, 4.8, 2.14, 1.31, metal, 0.24);
      b.hull(-0.89, 2.7, s * 1.91, 3.76, 0.91, 1.47, porcelain);
    }
    b.hull(-2, 1.1, 0, 2, 3.7, 3.28, metal, 0.39);
    l.hull(-0.96, 3.36, 0, 0.13, 0.37, 2.43, c);
    b.hull(-2, 4.8, 0, 1.86, 0.44, 3.19, steel);
  }
  if (faction[id] === 'atlas') atlasDetails(kind, g, c);
  if (faction[id] === 'lattice') {
    const coat = crystalCoat(c);
    g.traverse((part) => {
      if (part.material === hullPaint) part.material = coat;
    });
    if (b.p.length) b.build(coat, g);
  } else b.build(hullPaint, g);
  if (l.p.length) l.build(accentPaint, g, false, false);
  models.set(key, g);
  return g;
}
const faction = ['atlas', 'lattice', 'amalgam', 'atlas', 'lattice', 'amalgam', 'atlas', 'lattice'];
const team = (i) => (i < 4 ? 'ALPHA' : 'BRAVO');
const seat = (i) => (i < 4 ? 'A' : 'B') + (1 + (i % 4));
function place(kind, id, x, z, size = 1, yaw = 0, label = '', role = '', tier = 2) {
  const soft = kind === 'mother' || kind === 'amalgam' ? softUnit(kind, id, entities.length) : null;
  const obj = soft ? soft.body : model(kind, id).clone(),
    p = group();
  p.add(obj);
  obj.scale.setScalar(size);
  p.position.set(x, height(x, z) + 0.052, z);
  obj.rotation.y = yaw;
  const e = {
    kind,
    id,
    p,
    obj,
    x,
    z,
    y: p.position.y,
    size,
    yaw,
    label,
    role: role || kind,
    tier,
    soft,
    index: entities.length,
  };
  entities.push(e);
  return e;
}
function deposit(x, z) {
  const f = new Forms(),
    y = height(x, z) + 0.09;
  f.ring(x, y, z, 1.25, 0.13, green, 20);
  f.ring(x, y, z, 0.9, 0.04, green, 20);
  for (let i = 0; i < 5; i++)
    f.gem(
      x + 0.52 * cos((i * tau) / 5),
      y + 0.24,
      z + 0.52 * sin((i * tau) / 5),
      0.25,
      0.51 + rand() * 0.4,
      0.28,
      green,
    );
  deposits.push(V(x, y, z));
  f.build(flat, scene, false, false);
}
for (const s of sides)
  for (const [x, z] of [
    [5, 1.2],
    [12, -14],
    [28, 9],
    [32, -26],
    [51, 18],
    [53, -18],
    [25, 37],
    [55, 30],
    [60, 0],
  ])
    deposit(x * s, z * s);
const hero = place('atlas', 0, -12.41, 6.95, 1.12, 0.47, '', 'heavy', 3);
const ship = place('ship', 3, 0, 7, 1.02, 1.29);
const jet = place('air', 0, -17, 7, 1.06, 0, '', 'air', 3);
const uf = place('factory', 0, -20.55, 0.35, 1.14, 0.16, 'UF  /  AIR   42%', 'factory', 3);
const tower = place('core', 4, 17.4, -7.97, 1.09, 0, '1-HOP   100% BP', 'core', 3);
const relay = place('relay', 4, 9, -4, 0.62, 0);
const mother = place('mother', 5, 13.65, 7.68, 1.28, 2.7, 'MASS   3 260', 'mother', 3);
const front = place('lattice', 4, 4.2, -1.83, 1.06, PI);
const lead = place('atlas', 0, -4, -0.65, 0.94, 0.14);
for (const [x, z, s, yaw] of [
  [-7.7, 1.68, 0.78, 0.31],
  [-12.7, -1.3, 0.84, 0.09],
  [-8.5, -2.25, 0.68, -0.03],
  [-13.6, 3.46, 0.81, 0.45],
  [-18.26, 9.64, 0.76, 0.14],
  [-21, 6.4, 0.9, 0.55],
  [-21.8, 12, 0.7, 0.56],
])
  place('atlas', 0, x, z, s, yaw);
for (const [x, z] of [
  [6.8, 0.33],
  [9.63, 1.82],
  [10, -1.67],
  [13.5, 0.45],
  [18, -2],
  [20, 0.7],
  [22, -2],
  [23, 2],
])
  place('lattice', 4, x, z, 0.8, PI);
for (const [x, z] of [
  [6.7, 3.48],
  [16.4, 12.65],
  [18.07, 8.8],
  [16.3, 3.97],
])
  place('amalgam', 5, x, z, 0.66, PI);
for (const s of sides) {
  const a = s < 0 ? 0 : 4;
  for (let j = 0; j < 4; j++) {
    const id = a + j,
      k = faction[id],
      z = (j - 1.5) * 20;
    place(
      k === 'atlas' ? 'factory' : k === 'lattice' ? 'core' : 'mother',
      id,
      s * 58,
      z,
      1.24,
      s < 0 ? 0 : PI,
      '',
      'command',
      j === 0 ? 4 : 3,
    );
    for (let i = 0; i < 13; i++) {
      const x = s * (26.1 + (i % 5) * 4.56),
        zz = z + (Math.floor(i / 5) - 1) * 4 + rand();
      place(
        k,
        id,
        x,
        zz,
        0.69,
        s < 0 ? 0.08 : PI,
        '',
        ['heavy', 'artillery', 'recon', 'aa'][i % 4],
        1 + (i % 3),
      );
    }
  }
  for (let i = 0; i < 6; i++)
    place('ship', a + 3, s * (3.3 + (i % 2) * 3), s * (16 + Math.floor(i / 2) * 11), 0.82, -s * 1.37);
  place('sub', a + 3, 0, s * 24, 0.69, -s * 1.55);
  for (let i = 0; i < 5; i++)
    place(faction[a + 1], a + 1, s * (11 + i * 2.28), s * (26 + (i % 2) * 3), 0.72, s < 0 ? 0 : PI);
}
// Pose these two display models for the demo. The tip markers are children
// of the animated part, so the effect inherits the final pose and scale.
hero.obj.getObjectByName('Atlas FX').rotation.z = 0.6;
lead.obj.getObjectByName('Atlas FX').rotation.z = 0.72;
const linkSources = [tower, relay, entities.find((e) => e.role === 'command' && e.id === 4)];
const path = new Forms();
for (const e of [relay, linkSources[2]]) {
  const pos = (q) =>
    q.p.position
      .clone()
      .add(V(0, 3.8 * q.size, 0))
      .toArray();
  path.beam(pos(tower), pos(e), e === relay ? 0.066 : 0.037, colors[4], 6, 1);
}
const links = path.build(flat, scene, false, false);
const dome = new T.Mesh(
  new T.SphereGeometry(5.23, 40, 24, 0, tau, 0, PI / 2),
  new T.ShaderMaterial({
    transparent: true,
    depthWrite: false,
    side: T.DoubleSide,
    vertexShader:
      'varying vec3 n;varying vec3 v;void main(){n=normalMatrix*normal;vec4 p=modelViewMatrix*vec4(position,1.); v=-p.xyz;gl_Position=projectionMatrix*p;}',
    fragmentShader:
      'varying vec3 n;varying vec3 v;void main(){float f=pow(1.-abs(dot(normalize(n),normalize(v))),3.5);gl_FragColor=vec4(0.,.87,1.,.044+.44*f);}',
  }),
);
dome.position.copy(uf.p.position);
scene.add(dome);
const domeRing = new Forms();
domeRing.ring(uf.x, uf.y + 0.04, uf.z, 5.24, 0.082, colors[0], 64);
const shieldBase = domeRing.build(flat, scene, false, false);
const tails = group(jet.obj);
for (let s of sides) {
  const f = new Forms();
  f.beam([-3, 0.25, s * 0.86], [-9, 0.24, s * 0.86], 0.172, colors[0], 8, 1, 0.005);
  f.build(
    new T.MeshBasicMaterial({
      vertexColors: true,
      transparent: true,
      opacity: 0.42,
      blending: T.AdditiveBlending,
      depthWrite: false,
    }),
    tails,
    false,
    false,
  );
}
