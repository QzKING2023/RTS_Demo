'use strict';
// Specular bands sweep across the split faces. The small facet pattern
// fades at distance, leaving only the major light / dark planes.
const crystalTime = { value: 0 };
const eclipseOpacity = { value: 1 };
const coats = new Map();
function crystalCoat(c) {
  if (!coats.has(c)) {
    const coat = hullPaint.clone();
    coat.onBeforeCompile = (program) => {
      program.uniforms.crystalTime = crystalTime;
      program.uniforms.signal = { value: new T.Color(c) };
      program.vertexShader =
        'varying vec3 cut;\n' +
        program.vertexShader.replace('#include <begin_vertex>', '#include <begin_vertex>\n cut=position;');
      program.fragmentShader =
        `varying vec3 cut;
         uniform float crystalTime; uniform vec3 signal;
         ` +
        program.fragmentShader.replace(
          '#include <opaque_fragment>',
          `
         float closeUp=1.-smoothstep(19.,39.,length(vViewPosition));
         vec3 axis=normalize(vViewPosition);
         vec3 refl=reflect(-axis,normal);
         float glint=.58*pow(1.-abs(dot(axis,normal)),3.);
         float strip=refl.y-.29*refl.x+.11*refl.z;
         float iridescence=exp(-34.*pow(abs(strip-.24),2.));
         vec3 pearl=vec3(.46,.71,.96);
         float pale=smoothstep(.12,.62,vColor.b);
         outgoingLight*=mix(.89, .72+iridescence*.26,pale);
         outgoingLight+=(pearl*.23+signal*.14)*(glint+iridescence*.62);
         float u=dot(cut,vec3(.62,1.,-.39));
         vec2 st=vec2(cut.x+.6*cut.z+.276*cut.y,u)*3.6;
         vec3 g=fract(vec3(st,st.x-st.y));
         vec3 w=fwidth(vec3(st,st.x-st.y));
         vec3 edge=1.-smoothstep(vec3(0.),max(vec3(.01),w*.73),g);
         float pattern=max(max(edge.x,edge.y),edge.z);
         float wave=pow(.5+.5*cos(u*2.2-crystalTime*2.7),19.);
         outgoingLight*=1.-.136*closeUp*pattern*pale;
         outgoingLight+=closeUp*(.09*wave+.22*pattern*wave)*(signal+.32*pearl);
         #include <opaque_fragment>`,
        );
    };
    coats.set(c, coat);
  }
  return coats.get(c);
}
function latticeForm(kind, g, b, l, c) {
  const shell = '#e5f3ff',
    flash = '#fffcf1',
    frost = '#9abbdb',
    basalt = '#0a101f',
    cobalt = '#344b6a';
  // A split, irregular bipyramid. A second, smaller kite covers only one flank.
  function splinter(m, litPart, base, tip, cross, rise, finish = shell, mid = 0.34) {
    const A = V(...base),
      B = V(...tip),
      U = V(...cross),
      N = V(...rise);
    const pt = (t, u = 0, v = 0) =>
      A.clone().lerp(B, t).addScaledVector(U, u).addScaledVector(N, v).toArray();
    const F = pt(mid, 0, 1),
      R = pt(mid + 0.09, 1),
      L = pt(mid - 0.06, -1),
      D = pt(mid, 0, -0.76);
    for (const [i, edge] of [R, L].entries()) {
      m.tri(base, edge, D, basalt);
      m.tri(D, edge, tip, i ? cobalt : core);
      m.tri(base, F, edge, i ? core : cobalt);
      m.tri(F, tip, edge, i ? basalt : finish);
    }
    // Inset window and detached luminous line along the dark side.
    const bary = (x, y, u, v) =>
      V(...x)
        .lerp(V(...y), u)
        .addScaledVector(N, v)
        .toArray();
    const p = bary(F, L, 0.21, 0.034),
      q = bary(F, L, 0.64, 0.034);
    litPart.tri(p, q, bary(p, tip, 0.87, 0.02), c);
    litPart.tri(bary(p, q, 0.1, 0.02), bary(p, q, 0.26, 0.02), bary(p, tip, 0.57, 0.035), flash);
    m.tri(bary(F, L, 0.78, 0.024), bary(F, L, 0.995, 0.025), bary(L, tip, 0.76, 0.025), finish);
    // Share edges across the lit and unlit batches. A solid backing triangle
    // here would fight the coplanar inlay as the crystal or camera rotates.
    const line = (u, t) => bary(bary(F, R, u, 0.043), tip, t, 0.014);
    const border = [line(0.88, 0.05), line(0.75, 0.05), line(0.82, 0.88)];
    const inlay = [line(0.87, 0.095), line(0.791, 0.095), line(0.818, 0.67)];
    m.join(border, inlay, basalt);
    litPart.tri(...inlay, c);
    const notch = line(0.66, 0.18),
      ridge = line(0.065, 0.54);
    m.tri(ridge, notch, line(0.09, 0.56), cobalt);
    litPart.tri(line(0.06, 0.52), notch, ridge, flash);
    for (let i = 0; i < 3; i++) {
      const u = 0.16 + i * 0.055,
        a = bary(F, R, 0.04, 0.028),
        d = bary(F, R, 0.48 - i * 0.08, 0.028);
      m.quad(
        bary(a, tip, u, 0.01),
        bary(d, tip, u, 0.01),
        bary(d, tip, u + 0.014, 0.01),
        bary(a, tip, u + 0.014, 0.01),
        i === 0 ? basalt : cobalt,
      );
    }
    litPart.tri(bary(F, L, 0.12, 0.025), bary(F, L, 0.66, 0.025), bary(F, base, 0.73, 0.025), c, 0.65);
  }
  // An accretion disc made of discontinuous arcs and diamond nodes.
  function orbit(parent, r, angle, phase) {
    const ring = moving(parent, 'orbit', angle, phase),
      a = new Forms(),
      d = new Forms();
    const point = (u, k = 1, h = 0) => [r * k * cos(u), h, r * k * sin(u)];
    for (let j = 0; j < 4; j++) {
      const offset = j * PI * 0.5;
      for (let i = 0; i < 28; i++) {
        const u = offset + (i * tau) / 128,
          v = u + tau / 128;
        d.quad(point(u), point(v), point(v, 0.979), point(u, 0.979), i < 5 ? flash : c);
        if (i < 19) {
          const k = 1.046 - (0.039 * i) / 19;
          a.quad(point(u, 1.005), point(v, 1.005), point(v, k - 0.002), point(u, k), i < 4 ? shell : core);
        }
        if (i % 3 === 0) d.beam(point(u, 0.921), point(u, 0.967), 0.006 * r, c, 4);
      }
      const [x, y, z] = point(offset - 0.094);
      d.gem(x, y, z, 0.034 * r, 0.068 * r, 0.034 * r, flash);
      a.gem(x, y, z, 0.029 * r, 0.115 * r, 0.029 * r, core);
    }
    finishPart(a, d, ring);
  }
  function eclipse(x, y, z, r, small) {
    const socket = group(g);
    socket.position.set(x, y, z);
    const pulse = moving(socket, 'pulse', 0, small ? 1 : 0);
    const corona = new Forms();

    const teeth = small ? 8 : 16;
    for (let i = 0; i < teeth; i++) {
      const a = (tau * i) / teeth,
        h = i % 4 === 0 ? 1.32 : 1.05;
      corona.gem(0.96 * r * cos(a), 0, 0.96 * r * sin(a), 0.065 * r, 0.095 * r, 0.065 * r, flash);
      corona.beam(
        [r * cos(a), 0, r * sin(a)],
        [h * r * cos(a), 0, h * r * sin(a)],
        0.036 * r,
        c,
        4,
        1,
        0.003,
      );
    }
    corona.build(accentPaint, pulse, false, false);
    // The bright perimeter narrows towards the camera. No painted billboard on the core.
    const rimLight = new T.Mesh(
      new T.SphereGeometry(r * 1.017, 48, 28),
      new T.ShaderMaterial({
        transparent: true,
        uniforms: { tint: { value: new T.Color(c) }, fade: eclipseOpacity },
        vertexShader: `varying vec3 n,v;
      void main(){vec4 p=modelViewMatrix*vec4(position,1.);v=-p.xyz;n=normalMatrix*normal;gl_Position=projectionMatrix*p;}`,
        fragmentShader: `varying vec3 n,v; uniform vec3 tint; uniform float fade;
     void main(){vec3 N=normalize(n);float f=abs(dot(N,normalize(v)));
      float star=abs(N.x*N.y)*5.+.032*length(N.xy);
      float crossLight=1.-smoothstep(0.,.055,star);
      vec3 outColor=vec3(.001,.002,.007)+tint*(2.6*exp(-6.2*f)+.10*pow(f,7.));
      outColor+=vec3(1.)*(1.-smoothstep(.09,.22,f)) + (vec3(.7)+tint)*crossLight;
      outColor+=tint*.38*(1.-smoothstep(.015,.04,abs(f-.68)));
      gl_FragColor=vec4(outColor,fade);}`,
      }),
    );
    pulse.add(rimLight);
    glow(pulse, 0, 0, 0, c, r * 7, 0.92);
    const axes = small ? moving(socket, 'detail') : socket;
    orbit(axes, r * 1.55, 0.37, 0);
    if (!small) orbit(socket, r * 1.94, 1.04, 1.94);
    return socket;
  }
  const isGate = kind === 'relay',
    isSpire = kind === 'core';
  if (isGate || isSpire) {
    const source = group(g);
    source.name = 'FX Core';
    source.position.set(0, 3.8, isGate ? 0.65 : 1.03);
    const hub = eclipse(0, 3.8, 0, isGate ? 0.55 : 0.94, isGate);
    const arm = isGate ? 1.32 : 1.88;
    b.cyl(0, 0, 0, arm, 0.24, basalt, 4, arm * 0.93);
    b.cyl(0, 0.22, 0, arm * 0.93, 0.22, cobalt, 4, arm * 0.73);
    l.ring(0, 0.45, 0, arm * 0.71, 0.09, c, 4);
    // Cut the pedestal and luminous point at their common cross section.
    const waist = loop(0, 0.83, 0, arm * 0.51, arm * 0.51, 4);
    const seam = loop(0, 1.37564, 0, arm * 0.338224, arm * 0.338224, 4);
    for (let i = 0; i < 4; i++) {
      const j = (i + 1) % 4,
        shade = i % 2 ? 1.28 : 0.73;
      b.tri(waist[i], waist[j], [0, -0.466, 0], core, i % 2 ? 0.42 : 0.83);
      b.quad(waist[i], waist[j], seam[j], seam[i], core, shade);
      l.tri(seam[i], seam[j], [0, 2.76, 0], c, shade);
    }
    l.beam([0, 0.43, 0], [0, 3.8, 0], 0.038, flash, 6);
    const spark = moving(g, 'spin', -0.38);
    for (let i = 0; i < 4; i++) {
      const angle = (i * PI) / 2;
      const parent = group(g);
      parent.rotation.y = angle;
      const petal = moving(parent, 'petal', 1, (i % 2) * 0.65);
      const a = new Forms(),
        d = new Forms(),
        foot = new Forms(),
        inlay = new Forms();

      // Radial ground roots, axial light channels and broad white mantle.
      splinter(foot, inlay, [0.22, 0.45, 0], [arm * 1.65, 0.08, 0], [0, 0, 0.55], [0, 0.71, 0], shell, 0.45);
      splinter(
        foot,
        inlay,
        [arm * 0.75, 0.05, 0],
        [arm * 1.5, 1.67, 0],
        [0, 0, 0.39],
        [0.36, -0.08, 0],
        core,
      );
      finishPart(foot, inlay, parent);
      if (isGate) {
        splinter(a, d, [0.6, 0.8, 0], [1.38, 4.14, 0], [0, 0, 0.46], [0.56, -0.08, 0]);
        splinter(a, d, [0.86, 1.6, 0.25], [1.93, 3.84, 0.23], [0, 0, 0.24], [0.25, 0, 0], frost);
        splinter(a, d, [0.89, 4.01, 0], [0.12, 6.2, 0], [0, 0, 0.31], [0.41, 0.15, 0]);
      } else {
        splinter(a, d, [0.91, 0.84, 0], [2.35, 7.97, 0.14], [0, 0, 0.75], [0.83, -0.2, 0], shell, 0.275);
        splinter(a, d, [1.8, 1.32, -0.14], [3.14, 6.09, -0.22], [0, 0, 0.4], [0.5, -0.23, 0], frost);
        splinter(a, d, [2.38, 2.06, 0.06], [4.15, 4.55, 0], [0, 0, 0.35], [0.48, -0.32, 0], shell);
        splinter(a, d, [1.41, 1.47, 0.52], [2.91, 5.19, 0.68], [0, 0, 0.28], [0.24, -0.1, 0], core);
        d.gem(2.42, 3.6, -0.48, 0.085, 0.97, 0.068, c, -0.048);
        // Free upper point, detached across the dark gap above the orbit.
        splinter(a, d, [0.67, 5.31, 0], [0.16, 8.38, 0], [0, 0, 0.32], [0.33, 0, 0], shell, 0.26);
        d.gem(0.51, 5.54, 0, 0.09, 0.36, 0.09, c);
      }
      finishPart(a, d, petal);
    }
    const motes = new Forms();
    for (let i = 0; i < 40; i++) {
      const a = i * 2.4,
        r = arm * (1.12 + 0.55 * sin(i * 7));
      const k = i % 6 ? 0.024 : 0.061;
      motes.gem(
        r * cos(a),
        0.68 + ((i * 1.347) % (isGate ? 4.8 : 6.9)),
        r * sin(a),
        k,
        3.4 * k,
        k,
        i % 4 ? c : flash,
      );
    }
    if (isGate) orbit(hub, 1.28, 1.44, 0.53);
    else {
      l.beam([0, 3.8, 0], [0, 8.17, 0], 0.026, c, 5);
      l.gem(0, 6.7, 0, 0.22, 1.79, 0.22, flash);
      orbit(hub, 2.91, 0.07, 0.3);
    }
    motes.build(accentPaint, spark, false, false);
    glow(g, 0, 1.1, 0, c, 4, 0.95);
  } else {
    const marine = kind === 'ship' || kind === 'sub';
    const y = marine ? 0.94 : 1.19;
    eclipse(0.14, y + 0.14, 0, marine ? 0.48 : 0.385, true);
    splinter(b, l, [0.64, y, 0], [marine ? 3.97 : 2.43, y - 0.19, 0], [0, 0, 0.37], [0, 0.36, 0]);
    splinter(b, l, [-0.52, y, 0], [-2.23, y + 0.32, 0], [0, 0, 0.36], [0, 0.34, 0], core);
    for (const s of sides) {
      const p = moving(g, 'fin', s, 0);
      const a = new Forms(),
        d = new Forms();
      const blade = (base, end, w, h, finish, mid = 0.34) =>
        splinter(a, d, base, end, [0, 0, w * s], [0, h, 0], finish, mid);
      if (marine) {
        blade([-2.91, 0.5, 0.97 * s], [3.62, 0.07, 0.35 * s], 0.56, 0.74, shell, 0.47);
        blade([-2.27, 0.37, 0.77 * s], [-2.91, 2.02, 1.21 * s], 0.44, 0.39, frost);
        blade([-0.48, 0.43, 1.12 * s], [2.73, 1.19, 1.39 * s], 0.32, 0.41, core);
        blade([1.4, 0.63, 0.93 * s], [-2.82, 0.22, 1.86 * s], 0.27, 0.38, shell);
        splinter(a, d, [0.17, 1.21, 0.73 * s], [-2.13, 3.94, 0.28 * s], [0, 0, 0.28], [0.54, 0.24, 0], shell);
      } else {
        blade([-2.22, y + 0.57, 1.83 * s], [1.88, y, 0.33 * s], 0.52, 0.46, shell, 0.42);
        blade([-0.18, y, 0.95 * s], [-2.5, y + 1.02, 2.28 * s], 0.32, 0.46, frost);
        blade([-1.76, y + 0.07, 1.84 * s], [0.97, y - 0.12, 1.14 * s], 0.22, 0.24, shell);
        blade([0.56, y - 0.14, 0.45 * s], [-1.38, y - 0.83, 1.24 * s], 0.27, 0.34, core);
        splinter(
          a,
          d,
          [-0.33, y + 0.28, 0.72 * s],
          [-1.55, y + 1.52, 0.66 * s],
          [0, 0, 0.18],
          [0.32, 0.18, 0],
          shell,
        );
      }
      d.beam([0.14, y + 0.14, 0.26 * s], [-0.54, y + 0.16, 1.41 * s], 0.023, c, 5);
      for (let j = 0; j < 3; j++)
        d.gem(
          -1.93 - j * 0.29,
          y + 0.32 + j * 0.06,
          (marine ? 1.31 : 1.61) * s,
          0.067 - 0.013 * j,
          0.123,
          0.056,
          j ? c : flash,
        );
      finishPart(a, d, p);
    }
  }
}
