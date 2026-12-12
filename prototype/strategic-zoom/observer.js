'use strict';
const query = new URLSearchParams(location.search);
const presets = [0.994, 0.89, 0.724, 0.15, 0.986];
let view = clamp((Number(query.get('view')) || 3) - 1, 0, 4),
  zoom = presets[view],
  goal = zoom,
  time = Number(query.get('t') || 1.58),
  speed = query.has('pause') ? 0 : 1,
  intel = query.get('intel') || 'ALL',
  focus = view === 1 ? jet : view === 0 ? hero : view === 4 ? mother : null,
  yaw = 0,
  tilt = 0,
  pan = V(),
  drag,
  uiScale = 1,
  drawer = false,
  started = false,
  shorePass = false;
const labels = $('#labels'),
  ctx = labels.getContext('2d'),
  stage = $('#stage');
const look = V(),
  eye = V();
function sizeScene() {
  const dpr = min(2, devicePixelRatio),
    w = innerWidth,
    h = innerHeight;
  uiScale = min(1, w / 1880, h / 1010);
  document.documentElement.style.setProperty('--scale', uiScale);
  renderer.setPixelRatio(dpr);
  renderer.setSize(w, h, false);
  labels.width = w * dpr;
  labels.height = h * dpr;
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  camera.aspect = w / h;
  camera.updateProjectionMatrix();
}
sizeScene();
window.addEventListener('resize', sizeScene);
function canSee(e) {
  if (postMatch && e.id >= 4) return false;
  if (intel === 'ALL' || team(e.id) === intel) return true;
  return abs(e.x) < 7.6 && abs(e.z) < 4 && e !== jet;
}
function setIntel(mode) {
  intel = mode;
  if (focus && !canSee(focus)) {
    focus = null;
    view = 2;
    goal = presets[2];
    pan.set(0, 0, 0);
  }
  refreshHud();
}
function setView(i) {
  shorePass = false;
  view = i;
  focus = i === 0 ? hero : i === 1 ? jet : i === 4 ? mother : null;
  if (focus && !canSee(focus)) {
    view = 2;
    focus = null;
  }
  goal = presets[view];
  pan.set(0, 0, 0);
  yaw = tilt = 0;
  refreshHud();
}
function magnify(delta) {
  goal = clamp(goal + delta, 0.15, 1);
  if (goal > 0.73 && !focus && !pan.lengthSq() && canSee(hero)) focus = hero;
  view = goal <= 0.16 ? 3 : goal > 0.83 && focus === jet ? 1 : goal > 0.83 ? (focus === mother ? 4 : 0) : 2;
}
stage.onwheel = (e) => {
  e.preventDefault();
  magnify(-clamp(e.deltaY, -130, 130) * 0.00052);
};
stage.onpointerdown = (e) => {
  stage.setPointerCapture(e.pointerId);
  drag = { x: e.clientX, y: e.clientY, pan: e.shiftKey || e.button === 2 };
  stage.style.cursor = 'grabbing';
};
stage.oncontextmenu = (e) => e.preventDefault();
stage.onlostpointercapture = () => {
  drag = null;
  stage.style.cursor = 'grab';
};
stage.onpointermove = (e) => {
  if (!drag) return;
  const dx = e.clientX - drag.x,
    dy = e.clientY - drag.y;
  drag.x = e.clientX;
  drag.y = e.clientY;
  if (drag.pan) {
    const k = (camera.position.distanceTo(look) / innerHeight) * 0.78;
    pan.x = clamp(pan.x - (dx * cos(yaw) + dy * sin(yaw)) * k, -58, 58);
    pan.z = clamp(pan.z + (dx * sin(yaw) - dy * cos(yaw)) * k, -34, 34);
  } else {
    yaw -= dx * 0.006;
    tilt = clamp(tilt + dy * 0.003, -0.65, 1.2);
  }
};
function updateCamera(dt) {
  const ease = started ? 1 - Math.exp(-dt * 7.5) : 1;
  zoom = mix(zoom, goal, ease);
  const close = smooth((zoom - 0.71) / 0.29),
    map = smooth((0.73 - zoom) / 0.58),
    follow = focus === jet,
    viscous = focus === mother;
  const reserved = drawer ? 358 : 142;
  const fit = max(
    92 / (0.708 * (1 - ((reserved + 132) * uiScale) / innerHeight)),
    150 / (0.708 * (camera.aspect - (534 * uiScale) / innerHeight)),
  );
  const pass = shorePass ? smooth((zoom - 0.724) / 0.24) : 0;
  const radius = mix(mix(mix(49, follow ? 13 : viscous ? 10.96 : 11, close), fit, map), 14.55, pass);
  camera.fov = mix(39, 54, pass);
  camera.updateProjectionMatrix();
  const pitch = clamp(
    mix(mix(mix(0.63, follow ? 0.4 : viscous ? 0.48 : 0.245, close), PI / 2 - 0.001, map), -0.161, pass) +
      tilt * (1 - map),
    mix(0.072, -0.21, pass),
    1.568,
  );
  const bearing =
    (mix(
      -0.32,
      follow ? -1.06 : viscous ? -0.465 : shorePass ? -0.268 : focus === hero ? 0.62 : -0.32,
      smooth((zoom - 0.724) / 0.164),
    ) +
      yaw) *
    (1 - map);
  const tgt = V(-0.3, 2.18, 1.3);
  if (focus) {
    const a = smooth((zoom - 0.724) / 0.164);
    tgt.lerp(focus.p.position.clone().add(V(0, follow ? -0.44 : viscous ? 1.37 : 1.68, 0)), a);
  }
  tgt.lerp(V(-6.6, 5.75, 6), pass);
  tgt.add(pan).multiplyScalar(1 - map);
  tgt.z += (map * radius * 0.354 * (reserved - 132) * uiScale) / innerHeight;
  look.lerp(tgt, ease);
  const offset = V(sin(bearing) * cos(pitch), sin(pitch), cos(bearing) * cos(pitch)).multiplyScalar(radius);
  eye.lerp(look.clone().add(offset), ease);
  eye.y = max(eye.y, height(eye.x, eye.z) + 0.92);
  for (let k = 1; k <= 12 && zoom > 0.77; k++) {
    const q = k / 13,
      s = look.clone().lerp(eye, q);
    eye.y = max(eye.y, look.y + (height(s.x, s.z) + 0.25 - look.y) / q);
  }
  camera.position.copy(eye);
  camera.lookAt(look);
  camera.updateMatrixWorld();
  scene.fog.density = mix(0.008, 0.00095, smooth((0.89 - zoom) / 0.49));
  backdrop.visible = zoom > 0.6;
  foliage.visible = zoom > 0.47;
  grit.visible = zoom > 0.35;
  waves.visible = zoom > 0.36;
  grid.material.opacity = mix(0.012, 0.044, smooth((0.94 - zoom) / 0.28));
  started = true;
}
function project(p) {
  const v = p.clone().project(camera);
  return {
    x: (v.x + 1) * innerWidth * 0.5,
    y: (1 - v.y) * innerHeight * 0.5,
    inside: abs(v.x) < 1.03 && abs(v.y) < 1.05 && abs(v.z) < 1,
  };
}
// Motion is a pure function of replay time. The observers all view the same pass.
function pose(t) {
  const f = ((t - 2.2) * tau) / 16;
  jet.p.position.set(
    24 * sin(f),
    8.65 + 0.46 * sin(f * 2) + 7.4 * smooth((0.59 - cos(f)) / 0.91),
    7 + 8 * (cos(f) - 1),
  );
  jet.obj.rotation.set(0.09 * sin(f), Math.atan2(8 * sin(f), 24 * cos(f)), 0.035 * cos(f), 'YXZ');
  for (const e of entities) {
    if (e.kind === 'ship') {
      e.p.position.z = e.z + 1.2 * sin((t - 2.2) * 0.49);
      e.obj.rotation.x = 0.028 * cos(t * 1.6);
    } else if (e.kind === 'sub') e.p.position.y = -2.25;
    else if (e.kind === 'lattice') e.obj.position.y = 0.27 + 0.14 * sin(2 * t + e.index);
    else if (e.kind === 'amalgam') {
      const f = t * 1.1 + e.index * 1.61;
      e.p.position.x = e.x + 0.41 * sin(f);
      e.p.position.z = e.z + 0.1 * cos(f);
    }
  }
}
// All values here are cosmetic. Capture the posed marker once at the start
// of a pulse. Previously emitted points stay in world space as the model moves.
const trails = [];
function arc(from, to, h, c, phase, duration) {
  const g = group(),
    atlas = from.kind === 'atlas',
    beam = from.kind === 'core';
  const markers = atlas
    ? ['FX A', 'FX B'].map((k) => from.obj.getObjectByName(k))
    : [from.obj.getObjectByName('FX Core')];
  const p = V(),
    q = V();
  const point = (u, out) => {
    out.lerpVectors(p, q, u);
    out.y += h * 4 * u * (1 - u);
    return out;
  };
  const segments = 44,
    positions = new T.Float32BufferAttribute(new Float32Array(segments * 6), 3);
  const curve = new T.BufferGeometry();
  curve.setAttribute('position', positions);
  const path = new T.LineSegments(
    curve,
    new T.LineBasicMaterial({ color: c, transparent: true, opacity: beam ? 0.88 : 0.65, depthWrite: false }),
  );
  path.frustumCulled = false;
  g.add(path);
  const points = Array.from({ length: 18 }, (_, i) => glow(g, 0, 0, 0, c, 1.46 * (1 - i / 18), 0.86));
  const m = new T.Mesh(
    new T.SphereGeometry(atlas ? 0.105 : 0.155, 10, 8),
    new T.MeshBasicMaterial({ color: beam ? c : white }),
  );
  g.add(m);
  const hit = glow(g, 0, 0, 0, c, 3.2),
    start = glow(g, 0, 0, 0, c, 2.6),
    hot = glow(g, 0, 0, 0, white, 1.02);
  const sample = V();
  let lastCycle = null,
    lastTime = -Infinity;
  function step(t) {
    g.visible = canSee(from) && canSee(to) && zoom > 0.54;
    if (!g.visible) {
      lastCycle = null;
      return;
    }
    const elapsed = t / duration + phase;
    const cycle = Math.floor(elapsed + 1e-9),
      u = max(0, elapsed - cycle);
    // A replay seek can revisit the same emission with a freshly posed model.
    const rewound = t < lastTime;
    lastTime = t;
    if (lastCycle !== cycle || rewound || beam) {
      const marker = markers[Math.abs(cycle) % markers.length];
      if (from === mother) {
        // Sample the high point of the mantle at emission time, independent of LOD.
        from.obj.localToWorld(p.copy(mantleTip((cycle - phase) * duration)));
      } else marker.getWorldPosition(p);
      q.copy(to.p.position).add(V(0, (to === relay ? 3.8 : 1.46) * to.size, 0));
      start.position.copy(p);
      hot.position.copy(p);
      hit.position.copy(q);
      for (let i = 0; i < segments; i++)
        for (let j = 0; j < 2; j++) {
          point((i + j) / segments, sample);
          positions.setXYZ(2 * i + j, sample.x, sample.y, sample.z);
        }
      positions.needsUpdate = true;
      lastCycle = cycle;
    }
    const progress = beam ? 1 : u;
    m.visible = !beam;
    point(progress, m.position);
    // Only show the travelled portion. No pre-drawn path ahead of the shot.
    const end = Math.floor(progress * segments);
    const first = beam ? 0 : max(0, end - (atlas ? 24 : 10));
    curve.setDrawRange(2 * first, 2 * (end - first));
    path.visible = !beam || u < 0.17;
    points.forEach((s, i) => {
      const a = progress - i * 0.006;
      s.visible = !beam && a >= 0;
      if (s.visible) point(a, s.position);
    });
    start.material.opacity = hot.material.opacity = max(0, 1 - (u * duration) / 0.14);
    hit.material.opacity = beam ? max(0, 1 - u / 0.2) : smooth((u - 0.925) / 0.075);
  }
  step.origin = p;
  step.head = m;
  step.flash = start;
  step.trace = path;
  step.group = g;
  trails.push(step);
}
arc(hero, relay, 5.7, tracer, 0.52, 2.6);
arc(lead, front, 1.5, tracer, 0.2, 1.1);
arc(mother, lead, 4.5, colors[5], 0.31, 3.49);
arc(tower, hero, 0, colors[4], 0.76, 1.9);
function symbol(e, x, y, r, alpha, mode) {
  const c = ctx;
  c.save();
  c.translate(x, y);
  c.scale(r, r);
  c.globalAlpha = alpha;
  c.lineJoin = 'round';
  const circle = (r, fill = false) => {
    c.beginPath();
    c.arc(0, 0, r, 0, tau);
    if (fill) c.fill();
    c.stroke();
  };
  const path = (pts) => {
    c.beginPath();
    pts.forEach(([u, v]) => c.lineTo(u, v));
    c.closePath();
    c.fill();
    c.stroke();
  };
  c.strokeStyle = paletteBorder;
  c.fillStyle = colors[e.id];
  c.lineWidth = 1.8 / r;
  if (mode === 'sonar') {
    c.strokeStyle = c.fillStyle = sonar;
    circle(0.68 + (time % 1.5));
    circle(0.66);
    path([
      [0, -0.27],
      [0.27, 0],
      [0, 0.27],
      [-0.27, 0],
    ]);
  } else if (mode === 'radar') {
    c.strokeStyle = white;
    c.strokeRect(-0.62, -0.62, 1.24, 1.24);
    c.beginPath();
    c.moveTo(0.62, -0.62);
    c.lineTo(1.54, -1.72);
    c.stroke();
  } else {
    const role = e.role;
    if (['core', 'command', 'mother'].includes(role)) {
      circle(1.3, true);
      c.fillStyle = ink;
      path(
        Array.from({ length: 10 }, (_, j) => [
          sin((PI * j) / 5) * (j % 2 ? 0.41 : 0.84),
          -cos((PI * j) / 5) * (j % 2 ? 0.41 : 0.84),
        ]),
      );
    } else if (role === 'air')
      path([
        [0, -1.28],
        [1, 0.83],
        [0, 0.43],
        [-1, 0.83],
      ]);
    else if (role === 'sub') {
      path([
        [-1, -0.38],
        [1, -0.38],
        [0, 1.1],
      ]);
      c.fillRect(-1, -0.89, 2, 0.22);
    } else if (role === 'recon') circle(0.86, true);
    else if (role === 'artillery')
      path([
        [0, -1.1],
        [1.1, 0],
        [0, 1.1],
        [-1.1, 0],
      ]);
    else {
      path([
        [-0.91, -0.79],
        [0.91, -0.79],
        [0.91, 0.79],
        [-0.91, 0.79],
      ]);
      if (role === 'aa') {
        c.fillStyle = ink;
        c.fillRect(-0.62, -0.18, 1.24, 0.36);
      }
    }
    c.fillStyle = 'white';
    c.lineWidth = 0.13;
    if (e.tier === 4) {
      c.fillRect(-1, 1.38, 2, 0.26);
      c.strokeStyle = white;
      circle(0.94);
    } else for (let j = 0; j < e.tier; j++) c.fillRect((j - e.tier / 2) * 0.57 + 0.06, 1, 0.39, 0.31);
  }
  c.restore();
}
const sonar = palette('sonar-contact-pulse'),
  paletteBorder = palette('tactical-icon-border');
function sightToWater(p) {
  if (camera.position.y < 7) return false;
  const point = V(p.x, 0, p.z);
  for (let i = 1; i < 32; i++) {
    const q = point.clone().lerp(camera.position, i / 32);
    if (q.y < height(q.x, q.z)) return false;
  }
  return true;
}
function annotate() {
  ctx.clearRect(0, 0, innerWidth, innerHeight);
  const taken = [];
  const reserve = (x, y, w, h) => {
    if (taken.some(([a, b, u, v]) => abs(a - x) < u + w && abs(b - y) < v + h)) return false;
    taken.push([x, y, w, h]);
    return true;
  };
  const weight = clamp((0.62 - zoom) / 0.16);
  setModelPaint(time, 1 - weight);
  for (const e of entities) {
    const visible = canSee(e),
      p = e.p.position,
      s = project(e.kind === 'sub' ? V(p.x, 0, p.z) : p);
    const projected = (e.size * innerHeight * 3.5) / (camera.position.distanceTo(p) * 0.708);
    const icon = max(weight, clamp((17 - projected) / 8));
    const r = max(5.3, 10 * uiScale) * (drawer && zoom < 0.4 ? 0.84 : 1);
    e.p.visible = visible && icon < 1 && s.inside && e.kind !== 'sub';
    if (e.p.visible && !e.soft) poseParts(e, time + e.index * 0.24, projected > 66);
    if (e.soft && e.p.visible) updateFlow(e, projected, 1 - icon);
    if (!s.inside) continue;
    if (visible && e.kind === 'sub' && icon < 1 && sightToWater(p)) {
      ctx.save();
      ctx.translate(s.x, s.y);
      ctx.globalAlpha = 0.64 * (1 - icon);
      ctx.strokeStyle = sonar;
      ctx.lineWidth = 1.6;
      ctx.beginPath();
      ctx.ellipse(0, 0, projected * 0.32, projected * 0.63, 0.21, 0, tau);
      ctx.stroke();
      ctx.fillStyle = colors[e.id] + '70';
      ctx.beginPath();
      ctx.ellipse(0, 0, projected * 0.15, projected * 0.49, 0.21, 0, tau);
      ctx.fill();
      ctx.restore();
    }
    if (postMatch && e.id >= 4) continue;
    if (!visible) {
      if (e.index % 3 === 0 || e === jet || e.kind === 'sub') {
        const sonarContact = ['ship', 'sub'].includes(e.kind);
        if (reserve(s.x, s.y, r, r)) symbol(e, s.x, s.y, r, 1, sonarContact ? 'sonar' : 'radar');
      }
    } else if (icon > 0) {
      if (reserve(s.x, s.y, r * 1.02, r * 1.24)) symbol(e, s.x, s.y, r, icon, 'optical');
    } else if (e.label && zoom > 0.42 && zoom < 0.87 && !HUD.hidden && !query.has('clean')) {
      const pos = project(p.clone().add(V(0, 0.28, 2.6 * e.size)));
      const scale = max(0.74, uiScale);
      ctx.save();
      ctx.translate(pos.x, pos.y);
      ctx.scale(scale, scale);
      ctx.font = 'bold 14px Consolas,monospace';
      const w = ctx.measureText(e.label).width + 22;
      ctx.fillStyle = '#0b0e12db';
      ctx.fillRect(-w / 2, 0, w, 25);
      ctx.fillStyle = colors[e.id];
      ctx.fillRect(-w / 2, 0, 3, 25);
      ctx.fillStyle = white;
      ctx.textAlign = 'center';
      ctx.fillText(e.label, 1, 17);
      ctx.restore();
    }
  }
  for (const p of deposits)
    if (weight) {
      const s = project(p);
      ctx.globalAlpha = weight;
      ctx.strokeStyle = green;
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.arc(s.x, s.y, max(4.3, uiScale * 7), 0, tau);
      ctx.stroke();
      ctx.globalAlpha = 1;
    }
  links.visible = linkSources.every(canSee) && zoom > 0.5;
  dome.visible = shieldBase.visible = uf.p.visible && zoom > 0.58;
  for (const f of trails) f(time);
}
let last = 0;
function frame(ms) {
  const dt = min(0.1, (ms - last) / 1000);
  last = ms;
  if (gallery.active) {
    gallery.draw(dt);
    requestAnimationFrame(frame);
    return;
  }
  time += dt * speed;
  if (focus && !canSee(focus)) setView(2);
  pose(time);
  updateCamera(dt);
  annotate();
  finishScene();
  tickHud(ms);
  requestAnimationFrame(frame);
}
// The first frame is scheduled after the HUD has initialized.

// Screen-space ink, contact darkening and a very small bloom around bright markings.
const target = new T.WebGLRenderTarget(1, 1, { samples: 4 });
target.depthTexture = new T.DepthTexture(1, 1);
const post = new T.Scene(),
  screenCamera = new T.OrthographicCamera(-1, 1, 1, -1, 0, 1);
const shader = new T.ShaderMaterial({
  uniforms: {
    pic: { value: target.texture },
    depth: { value: target.depthTexture },
    pixel: { value: new T.Vector2() },
    strength: { value: 1 },
  },
  vertexShader: 'varying vec2 st; void main(){st=uv;gl_Position=vec4(position.xy,0.,1.);}',
  fragmentShader: `
 varying vec2 st;
 uniform sampler2D pic,depth;
 uniform vec2 pixel;
 uniform float strength;
 float zAt(vec2 uv){return .15/(1.-texture2D(depth,uv).x*.9998125);}
 void main(){
  float z=zAt(st), edge=0., ao=0.;
  vec3 col=texture2D(pic,st).rgb, light=vec3(0.);
  for(int i=0;i<8;i++){
    float a=float(i)*.7854;
    vec2 dir=vec2(cos(a),sin(a))*pixel;
    float dz=(z-zAt(st+dir*1.38))/z;
    edge=max(edge,smoothstep(.010,.042,dz));
    float gap=(z-zAt(st+dir*6.5))/z;
    ao+=smoothstep(.003,.029,gap)*(1.-smoothstep(.08,.19,gap));
    vec3 c=texture2D(pic,st+dir*3.2).rgb;
    light+=max(c-.58,0.);
  }
  col+=light*.041;
  col*=1.-ao*.054*strength;
  col=mix(col,vec3(.0034,.0044,.0061),edge*.78*strength);
  col*=1.08-.70*dot(st-.5,st-.5);
  gl_FragColor=vec4(col,texture2D(pic,st).a);
  #include <colorspace_fragment>
 }`,
});
post.add(new T.Mesh(new T.PlaneGeometry(2, 2), shader));
function finishScene(source = scene, lens = camera, strength = smooth((zoom - 0.29) / 0.32)) {
  const w = renderer.domElement.width,
    h = renderer.domElement.height;
  target.setSize(w, h);
  shader.uniforms.pixel.value.set(1 / w, 1 / h);
  shader.uniforms.strength.value = strength;
  renderer.setRenderTarget(target);
  renderer.render(source, lens);
  renderer.setRenderTarget(null);
  renderer.render(post, screenCamera);
}
