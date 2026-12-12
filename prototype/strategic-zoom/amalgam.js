'use strict';
// A surface net extracted from compact density kernels. Only the field, not
// individual ellipsoids, is rendered. The narrow neck can split and rejoin.
class FlowSurface {
  constructor(step) {
    this.step = step;
    this.origin = [-3.4, -1.32, -2.97];
    const [nx, ny, nz] = (this.dims = [8.12, 5.2, 5.94].map((d) => Math.ceil(d / step) + 1));
    this.field = new Float32Array(nx * ny * nz);
    this.vertices = new Int32Array(this.field.length);
    this.stride = [1, nx, nx * ny];
    this.corners = Array.from({ length: 8 }, (_, i) => (i & 1) + ((i >> 1) & 1) * nx + (i >> 2) * nx * ny);
    this.edges = [];
    for (let i = 0; i < 8; i++) for (const axis of [1, 2, 4]) if (!(i & axis)) this.edges.push([i, i | axis]);
    const g = (this.geometry = new T.BufferGeometry());
    const budget = Math.ceil(125 / (step * step));
    g.setAttribute('position', new T.Float32BufferAttribute(new Float32Array(budget * 3), 3));
    g.setAttribute('normal', new T.Float32BufferAttribute(new Float32Array(budget * 3), 3));
    g.setIndex(Array(budget * 7).fill(0));
    g.setDrawRange(0, 0);
  }

  add(x, y, z, rx, ry, rz, gain = 1) {
    const [nx, ny, nz] = this.dims,
      h = this.step;
    const cx = (x - this.origin[0]) / h,
      cy = (y - this.origin[1]) / h,
      cz = (z - this.origin[2]) / h;
    const hx = (rx * 1.41422) / h,
      hy = (ry * 1.41422) / h,
      hz = (rz * 1.41422) / h;
    const ix = 1 / (hx * hx),
      iy = 1 / (hy * hy),
      iz = 1 / (hz * hz);
    const x0 = max(2, Math.ceil(cx - hx)),
      x1 = min(nx - 3, cx + hx);
    for (let k = max(2, Math.ceil(cz - hz)); k <= min(nz - 3, cz + hz); k++) {
      const q = 1 - (k - cz) ** 2 * iz;
      for (let j = max(2, Math.ceil(cy - hy)); j <= min(ny - 3, cy + hy); j++) {
        const v = q - (j - cy) ** 2 * iy;
        if (v <= 0) continue;
        let offset = nx * (j + ny * k);
        for (let i = x0; i <= x1; i++) {
          const w = v - (i - cx) ** 2 * ix;
          if (w > 0) this.field[offset + i] += gain * 8 * w * w * w;
        }
      }
    }
  }

  extract() {
    const [nx, ny, nz] = this.dims,
      [ox, oy, oz] = this.origin;
    const { field, vertices, corners, stride, geometry: g, step: h } = this;
    const pos = g.attributes.position,
      norm = g.attributes.normal,
      idx = g.index;
    let count = 0,
      n = 0;
    const values = new Float32Array(8);
    for (let k = 0; k < nz - 1; k++)
      for (let j = 0; j < ny - 1; j++)
        for (let i = 0; i < nx - 1; i++) {
          const a = i + nx * (j + ny * k);
          let mask = 0;
          for (let b = 0; b < 8; b++) {
            values[b] = field[a + corners[b]] - 1;
            if (values[b] > 0) mask |= 1 << b;
          }
          if (!mask || mask === 255) continue;
          let x = 0,
            y = 0,
            z = 0,
            q = 0;
          for (const [b, c] of this.edges) {
            if (values[b] > 0 === values[c] > 0) continue;
            const t = values[b] / (values[b] - values[c]),
              axis = b ^ c;
            x += axis === 1 ? t : b & 1;
            y += axis === 2 ? t : (b >> 1) & 1;
            z += axis === 4 ? t : b >> 2;
            q++;
          }
          x /= q;
          y /= q;
          z /= q;
          const px = ox + (i + x) * h,
            py = oy + (j + y) * h,
            pz = oz + (k + z) * h;
          // Compress the bottom against the ground, keeping a rounded contact edge.
          pos.setXYZ(count, px, max(-0.065, py), pz);
          // Interpolate the field gradient at the actual crossing, not the cell
          // centre. This keeps reflections smooth while the grid topology changes.
          let dx = 0,
            dy = 0,
            dz = 0;
          for (let b = 0; b < 8; b++) {
            const m = a + corners[b];
            const weight = (b & 1 ? x : 1 - x) * (b & 2 ? y : 1 - y) * (b & 4 ? z : 1 - z);
            dx += weight * (field[m - 1] - field[m + 1]);
            dy += weight * (field[m - nx] - field[m + nx]);
            dz += weight * (field[m - stride[2]] - field[m + stride[2]]);
          }
          const len = Math.hypot(dx, dy, dz) || 1;
          norm.setXYZ(count, dx / len, dy / len, dz / len);
          vertices[a] = count;
          // Stitch the four neighbouring cells around each crossing grid edge.
          for (let b = 0; b < 3; b++) {
            if (values[0] > 0 === values[1 << b] > 0) continue;
            const u = stride[(b + 1) % 3],
              v = stride[(b + 2) % 3];
            const l = vertices[a - u],
              d = vertices[a - v],
              m = vertices[a - u - v];
            idx.array[n++] = count;
            idx.array[n++] = values[0] > 0 ? l : d;
            idx.array[n++] = m;
            idx.array[n++] = count;
            idx.array[n++] = m;
            idx.array[n++] = values[0] > 0 ? d : l;
          }
          count++;
        }
    if (count > pos.count || n > idx.count) throw Error('Amalgam surface capacity exceeded');
    g.setDrawRange(0, n);
    for (const attr of [pos, norm, idx]) {
      attr.clearUpdateRanges();
      attr.addUpdateRange(0, attr === idx ? n : 3 * count);
      attr.needsUpdate = true;
    }
  }
}

// Asymmetric pressure waves. A leading tongue anchors first; the mantle
// advances into it. The trailing edge closes a little later.
function mantleTip(t) {
  const w = t * 1.72,
    reach = smooth((1 - cos((t * tau) / 7)) * 0.5);
  return V(
    0.12 + 0.23 * sin(w) - 0.22 * reach,
    2.44 + 0.16 * sin(w - 0.62) - 0.22 * reach + 0.09 * sin(w) + 0.018 * sin(2.4 * tau * t),
    0.12 * cos(w),
  );
}
function sculpt(s, t, isMother) {
  const w = t * 1.72,
    beat = sin(2.4 * tau * t),
    curl = sin(1.3 * t);
  s.field.fill(0);
  if (isMother) {
    const cycle = (1 - cos((t * tau) / 7)) * 0.5;
    const reach = smooth(cycle),
      separate = smooth((reach - 0.52) / 0.38);
    const crown = mantleTip(t);
    const lean = crown.x;
    const radius = 0.88 + 0.09 * sin(w) + 0.018 * beat;
    s.add(-0.16, 0.4, 0, 1.66 + 0.07 * curl, 0.67, 1.35);
    s.add(lean - 0.24, 1.03, 0, 1.25 - 0.14 * reach, 1.09 - 0.06 * reach, 1.03);
    s.add(lean, crown.y - radius, crown.z, 0.86, radius, 0.8);
    s.add(-0.77 + 0.18 * sin(w - 0.65), 1.04 + 0.16 * cos(w), -0.51, 0.77, 0.69, 0.67);
    s.add(0.45 + 0.28 * cos(w), 0.77, 0.61, 0.89, 0.68, 0.67);
    // The feeding stream necks down before the bud pinches free.
    const tip = 1.12 + 2.17 * reach;
    for (let i = 0; i <= 9; i++) {
      const a = i / 9;
      const r = (0.4 - 0.22 * sin(PI * a)) * (1 - 0.84 * separate) + 0.035 * sin(6 * a - w);
      if (r > 0.079)
        s.add(
          mix(0.64, tip, a),
          0.17 + 0.21 * (1 - a),
          -0.23 - 0.37 * a + 0.13 * sin(a * 4 + w),
          0.34,
          r * 0.81,
          r,
          0.6,
        );
    }
    s.add(
      tip,
      0.23 + 0.058 * reach,
      -0.59 + 0.1 * cos(w),
      0.57 + 0.15 * reach,
      0.34 + 0.09 * reach,
      0.57 + 0.09 * reach,
    );
    s.add(tip + 0.26, 0.091, -0.22 + 0.14 * cos(w), 0.44, 0.146, 0.53);
    s.add(tip - 0.18, 0.08, -1, 0.38, 0.16, 0.53);
    s.add(tip + 0.18, 0.09, -0.69, 0.56, 0.18, 0.35);
    s.add(tip - 0.19, 0.57 + 0.14 * reach, -0.61, 0.41, 0.34, 0.33);
    // A crest starts as a sheet and rolls into a thin filament. Its
    // neighbours rise later and draw back into the mantle independently.
    for (let j = 0; j < 4; j++) {
      const wave = w * 0.86 - 1.57 * j,
        lift = 0.5 + 0.5 * sin(wave);
      const a = j * 1.57 + 0.52 + 0.17 * sin(wave);
      for (let i = 0; i <= 13; i++) {
        const u = i / 13,
          p = a + 0.82 * u + 0.19 * sin(wave - 2 * u);
        const d = 0.68 + (0.46 + 0.38 * lift) * u + 0.19 * sin(wave - u);
        const y = 0.8 + (0.47 + lift * 1.42) * sin(PI * u * 0.68) + 0.17 * sin(wave + 2 * u);
        const width = 0.41 - 0.31 * u;
        s.add(cos(p) * d, y, sin(p) * d, width, width * 1.24, width, 0.69);
        if (u < 0.77) {
          const inner = p + 0.29 * (1 - u * u);
          s.add(
            cos(inner) * d * 0.92,
            y * (1 - 0.19 * u),
            sin(inner) * d * 0.92,
            width * 0.85,
            width * 1.03,
            width * 0.85,
            0.83,
          );
        }
      }
      if (lift > 0.77) {
        for (let i = 0; i < 3; i++) {
          const r = (0.085 + 0.021 * cos(3 * i + w)) * smooth((lift - 0.77) / 0.15);
          if (r > 0.042) {
            const theta = a + 0.82 + 0.09 * i;
            s.add(
              1.61 * cos(theta),
              2.24 + 0.75 * (lift - 0.7) + 0.17 * i,
              1.61 * sin(theta),
              r,
              1.23 * r,
              r,
            );
          }
        }
      }
    }
  } else {
    const push = 0.22 * sin(w * 1.36);
    s.add(-0.32 + push, 0.37, 0, 1.49, 0.57, 0.87);
    s.add(0.49 + push, 0.76, 0.07 * sin(w), 0.91, 0.81 + 0.115 * cos(w), 0.84);
    s.add(0.81 + push, 0.91, 0.06, 0.61, 0.55 + 0.14 * sin(w - 1.1), 0.65);
    for (const side of [-1, 1]) {
      for (let i = 0; i < 7; i++) {
        const u = i / 6,
          a = w + side - 2.6 * u,
          r = 0.3 - 0.145 * u;
        s.add(
          0.44 - u * 1.84,
          0.6 + (0.78 + 0.33 * sin(a)) * sin(PI * u * 0.95),
          side * (0.52 + 0.22 * cos(a)),
          r * 1.66,
          r,
          r,
        );
      }
    }
    s.add(-0.44 + push, 0.65, 0.2, 0.64, 0.61, 0.52);
  }
  const count = isMother ? 7 : 5;
  const divide = isMother ? smooth(((1 - cos((t * tau) / 7)) * 0.5 - 0.6) / 0.25) : 0;
  for (let j = 0; j < count; j++) {
    const base = (j * tau) / count + (isMother ? 0.73 : 0.04),
      phase = w * 1.09 - j * 1.81;
    const reach = 0.5 + 0.5 * sin(phase),
      stretch = 0.5 + 0.5 * cos(phase - 0.8);
    for (let i = 0; i <= 9; i++) {
      const u = i / 9,
        a = base + 0.26 * sin(phase - u * 2.6) * u + 0.13 * u;
      const d = (isMother ? 0.94 : 0.57) + u * ((isMother ? 0.78 : 0.64) + reach * (isMother ? 0.83 : 0.58));
      const x = (isMother ? 1 : 1.24) * d * cos(a) * (1 - 0.51 * divide * smooth(cos(a))),
        z = (isMother ? 0.88 : 0.74) * d * sin(a);
      const r = (isMother ? 0.46 : 0.37) * (1 - u) ** 1.6 + 0.12 + 0.085 * smooth((u - 0.7) / 0.3);
      s.add(
        x,
        0.076 + (1 - u) * 0.16 + 0.035 * sin(5 * u - phase),
        z,
        r * 1.1,
        r * (0.7 + 0.2 * stretch),
        r,
        0.65,
      );
    }
  }
  s.extract();
}

// Subsurface currents and a broad, moving sky reflection. No separate shell
// pieces or opaque nucleus meshes interrupt the outline.
function flowPaint(id, large) {
  return new T.ShaderMaterial({
    side: T.DoubleSide,
    uniforms: {
      seatTint: { value: new T.Color(colors[id]) },
      phase: { value: 0 },
      opacity: { value: 1 },
      large: { value: large ? 1 : 0 },
      fog: { value: scene.fog.color },
      density: { value: scene.fog.density },
    },
    vertexShader: `
    varying vec3 p, n, eyeDir;
    void main(){
      p=position;
      n=mat3(modelMatrix)*normal;
      vec4 world=modelMatrix*vec4(position,1.);
      eyeDir=cameraPosition-world.xyz;
      gl_Position=projectionMatrix*viewMatrix*world;
    }`,
    fragmentShader: `
    uniform vec3 seatTint, fog;
    uniform float phase, opacity, large, density;
    varying vec3 p,n,eyeDir;
    float grain(vec3 x) {
      x=fract(x*.1031);
      x+=dot(x,x.yzx+33.33);
      return fract((x.x+x.y)*x.z);
    }
    float band(float x,float w){return exp(-x*x/(w*w));}
    void main(){
      float t=phase;
      vec3 v=normalize(eyeDir), N=normalize(n);
      vec3 q=p*vec3(1.1,1.7,1.32);
      float s=q.x*.96+q.z*.8+q.y*.63;
      float flow=sin(3.*q.z+1.28*sin(1.95*s-t)+.73*t)+.59*cos(3.74*s-2.2*t)+.31*sin(q.y*5.+1.7*q.z-t);
      float vein=1.51*flow+q.y*2.32+q.x*.93+.72*sin(4.*s-t*1.5);
      float line=abs(sin(vein));
      float fine=sin(11.*vein+2.*flow+4.*t);
      N=normalize(N+.029*vec3(flow,sin(vein),fine*.39));
      float facing=abs(dot(N,v)), fres=pow(1.-facing,3.2);
      vec3 reflex=reflect(-v,N);
      float sky=smoothstep(.08,.88,reflex.y);
      float horizon=band(reflex.y-.27,.14);
      float key=max(0.,dot(reflex,normalize(vec3(-.6,.74,.4))));
      vec3 skin=mix(vec3(.007,.010,.017),vec3(.107,.17,.235),sky);
      skin+=vec3(.17,.22,.29)*horizon*(.6+.4*reflex.x);
      skin+=vec3(.52,.60,.70)*pow(key,36.)+vec3(1.)*pow(key,180.);
      skin+=vec3(.25,.31,.38)*band(reflex.y-.78,.065)*(.55+.45*reflex.z);
      float pocket=smoothstep(.37,1.,.57*sin(vein*.74)+.44*flow+.16);
      float current=band(line,.068+.03*sin(s*4.-t))*.92+band(line,.27)*.19;
      float mask=smoothstep(.1,.57,p.y)+.42*band(p.y-.18,.085);
      float speck=grain(floor((p+vec3(.05*sin(q.z*3.+t),.042*t,.021*cos(t+q.x)))*99.));
      float signal=sin(vein*6.+1.4*sin(vein*2.-t)+5.*t);
      vec3 liquid=skin*(.62+.28*sky+.19*speck);
      liquid+=seatTint*(.004+.089*pocket*pocket+mask*current*(.05+.86*pocket));
      liquid+=seatTint*(.04+.75*pocket)*smoothstep(.84,1.,speck)*(.6+.4*signal);
      liquid+=vec3(.42,.62,.93)*fres*.9;
      liquid+=seatTint*(.82*band(p.y-.11,.052)+.36*fres);
      float coarse=smoothstep(10.,36.,length(eyeDir));
      liquid+=seatTint*coarse*(.22*smoothstep(.5,1.38,p.y)+fres*.58+current*.45);
      float pulse=.5+.5*sin(t*15.08);
      vec3 center=mix(vec3(.86+.22*sin(t*2.34),1.47,.06),vec3(.11+.23*sin(t*1.72),2.15+.14*sin(t*1.72-.62)-.22*(.5-.5*cos(t*.898)),.0),large);
      vec3 delta=(p-center)*vec3(1.1,.85,1.);
      float heat=length(delta)+.07*flow;
      liquid+=seatTint*1.03*band(heat,.49+.025*pulse);
      liquid+=vec3(1.,.94,.88)*1.38*band(heat,.294+.024*pulse);
      liquid*=.52+.48*smoothstep(-.06,.37,p.y);
      float haze=1.-exp(-density*density*dot(eyeDir,eyeDir));
      gl_FragColor=vec4(mix(liquid,fog,haze),opacity);
    }`,
  });
}
const flows = new Map();
function softUnit(kind, id, index) {
  const body = new T.Group(),
    large = kind === 'mother';
  const variant = large ? 0 : index % 4;
  const key = id + '-' + kind + variant;
  if (!flows.has(key)) {
    const shape = new FlowSurface(large ? 0.14 : 0.19);
    flows.set(key, { large, shape, variant, material: flowPaint(id, large), detail: null });
  }
  const f = flows.get(key);
  const mesh = new T.Mesh(f.shape.geometry, f.material);
  mesh.castShadow = true;
  mesh.frustumCulled = false;
  body.add(mesh);
  return { body, mesh, flow: f };
}
function updateFlow(e, projected, alpha, clockTime = time) {
  const f = e.soft.flow;
  const detailed = projected > (f.large ? 188 : 235);
  if (detailed && !f.detail) f.detail = new FlowSurface(f.large ? 0.072 : 0.096);
  const surface = detailed ? f.detail : f.shape;
  const phase = clockTime + f.variant * 1.83;
  const rate = f.large ? 24 : 15;
  const sample = detailed ? phase : Math.floor(phase * rate) / rate;
  if (surface.stamp !== sample) {
    sculpt(surface, sample, f.large);
    surface.stamp = sample;
  }
  e.soft.mesh.geometry = surface.geometry;
  const m = f.material;
  m.uniforms.phase.value = phase;
  m.uniforms.density.value = scene.fog.density;
  m.uniforms.opacity.value = alpha;
  m.transparent = alpha < 1;
}
