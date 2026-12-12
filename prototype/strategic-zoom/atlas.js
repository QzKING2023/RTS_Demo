'use strict';
// Layered castings and recesses use one static detail batch per template.
// Only the rotor, hoist and sensor assemblies get their own transforms.
function atlasDetails(kind, g, c) {
  const root = kind === 'factory' ? group(g) : moving(g, 'detail'),
    m = new Forms(),
    l = new Forms();
  const grey = '#53677b',
    alloy = '#9eb2bf',
    bright = '#d3e3e9',
    black = '#101922',
    dark = '#354453',
    mark = palette('energy-accent');
  const box = (x, y, z, w, h, d, color, r = 0.024) => m.hull(x, y, z, w, h, d, color, r, 0.91);
  const bar = (a, b, r, color = alloy) => m.beam(a, b, r, color, 6);
  const light = (x, y, z, w, h, d, color = c) => l.hull(x, y, z, w, h, d, color, 0.013, 0.96);
  const vent = (x, y, z, w, d, n) => {
    box(x, y, z, w, 0.046, d, ink);
    for (let i = 0; i < n; i++)
      box(x + w * ((i + 0.5) / n - 0.5), y + 0.044, z, (0.48 * w) / n, 0.031, d * 0.86, grey, 0.006);
  };
  function wheel(x, y, z, r) {
    m.cyl(x, y, z, r * 1.09, 0.068, metal, 24);
    m.cyl(x, y + 0.064, z, r, 0.052, ink, 24);
    m.ring(x, y + 0.121, z, r, 0.051, alloy, 32);
    const fan = moving(root, 'spin', -3.4, x * 6);
    fan.position.set(x, y + 0.121, z);
    const fans = new Forms();
    for (let i = 0; i < 9; i++) {
      const a = (i * tau) / 9;
      const p = (t, h, w) => [w * r * cos(a + t), h, w * r * sin(a + t)];
      fans.quad(p(0, 0.02, 0.12), p(0.36, 0.016, 0.88), p(0.73, 0.011, 0.77), p(0.47, 0.001, 0.09), grey);
    }
    fans.cyl(0, 0.008, 0, r * 0.25, 0.041, alloy, 10);
    fans.cyl(0, 0.04, 0, r * 0.16, 0.026, metal, 8);
    fans.build(hullPaint, fan);
  }
  // Stencil markings in the same geometric batch as the body.
  const digits = ['abcdef', 'bc', 'abged', 'abcgd', 'fgbc', 'afgcd', 'afgecd', 'abc', 'abcdefg', 'abfgcd'];
  function stencil(value, x, y, z, h, face = 'top', paint = bright, batch = m) {
    const strokes = {
      a: [0.05, 0.84, 0.52, 1],
      g: [0.05, 0.42, 0.52, 0.58],
      d: [0.05, 0, 0.52, 0.16],
      f: [0, 0.52, 0.15, 0.95],
      e: [0, 0.05, 0.15, 0.48],
      b: [0.42, 0.52, 0.57, 0.95],
      c: [0.42, 0.05, 0.57, 0.48],
    };
    const point = (u, v) =>
      face === 'side'
        ? [x + u * h, y + v * h, z]
        : face === 'front'
          ? [x, y + v * h, z - u * h]
          : [x + u * h, y, z - v * h];
    [...value].forEach((number, i) => {
      for (const id of digits[number]) {
        let [a, b, e, d] = strokes[id],
          u = (i - 0.5 * value.length) * 0.72 + 0.075;
        batch.quad(point(a + u, b), point(a + u, d), point(e + u, d), point(e + u, b), paint);
      }
    });
  }
  function beacon(x, y, z, r) {
    m.cyl(x, y, z, r * 1.4, r * 0.8, metal, 8);
    l.cyl(x, y + r * 0.8, z, r, r * 1.42, mark, 8);
    glow(root, x, y + 1.7 * r, z, mark, r * 9, 0.56);
  }
  if (kind === 'factory') {
    // Air module. Bridge on two transverse runners with a sliding overhead hoist.
    const safety = '#e5a12c';
    for (const s of sides) {
      const z = s * 1.91;
      for (const x of [-2.11, 1.62]) {
        box(x, 0.06, 2.98 * s, 0.89, 0.44, 1.1, metal, 0.14);
        box(x, 0.43, 2.99 * s, 0.65, 0.23, 0.88, grey, 0.1);
        box(x, 0.63, 3 * s, 0.43, 2.91, 0.48, dark, 0.06);
        bar([x, 0.64, 3.23 * s], [x, 3.54, 3.23 * s], 0.092, alloy);
        box(x, 2.35, 3.04 * s, 0.59, 0.39, 0.62, grey);
        box(x, 3.43, 3.04 * s, 0.66, 0.35, 0.72, metal);
        box(x, 3.74, 3.06 * s, 0.83, 0.48, 0.73, safety, 0.09);
        for (const v of sides) m.cyl(x + v * 0.23, 4.22, 3.1 * s, 0.055, 0.054, alloy, 8);
        for (let j = 0; j < 3; j++) box(x, 1 + j * 0.23, 3.18 * s, 0.51, 0.11, 0.29, ink);
      }
      box(-0.3, 3.44, 3 * s, 5.12, 0.21, 0.53, alloy);
      box(-0.3, 3.62, 3 * s, 5.35, 0.27, 0.36, metal);
      bar([-2.9, 3.92, 3 * s], [2.28, 3.92, 3 * s], 0.057, alloy);
      for (let i = 0; i < 9; i++) {
        const x = -1.82 + i * 0.37;
        bar([x, 3.39, 3.24 * s], [x + 0.37, 2.99, 3.24 * s], 0.042, grey);
      }
      box(-0.28, 2.95, 3.22 * s, 3.71, 0.092, 0.11, grey);
      box(-0.43, 1.14, 2.57 * s, 4.31, 1.44, 0.31, ink);
      for (let i = 0; i < 5; i++) {
        const x = -2.12 + i * 0.8;
        box(x, 1.3, s * 2.68, 0.739, 1.14, 0.18, grey, 0.074);
        box(x, 1.38, s * 2.79, 0.57, 0.99, 0.09, dark);
        for (let k = 0; k < 4; k++) box(x, 1.48 + 0.17 * k, s * 2.84, 0.46, 0.06, 0.065, ink);
        light(x, 2.22, s * 2.85, 0.32, 0.059, 0.04);
      }
      box(-0.65, 2.63, s * 2.62, 3.86, 0.19, 0.16, alloy);
      for (let j = 0; j < 2; j++)
        bar([-2.4, 0.82 + 0.18 * j, 2.57 * s], [1.74, 0.82 + 0.18 * j, 2.57 * s], 0.08, j ? grey : safety);
      box(-1.65, 3.62, z, 1.53, 0.076, 1.19, dark);
      for (let j = 0; j < 3; j++) light(-2.2 + j * 0.25, 3.7, z, 0.124, 0.041, 1.1);
      vent(-1.26, 3.7, z, 0.56, 1.07, 5);
      wheel(0.24, 3.61, z, 0.516);
      box(1.48, 2.87, z, 0.91, 0.32, 1.18, grey, 0.14);
      box(1.51, 3.16, z, 0.86, 0.096, 0.96, bright);
      beacon(1.67, 3.25, z, 0.077);
      // Segmented end-caps and industrial warning paint.
      box(2.06, 1.07, z, 0.31, 1.63, 1.04, grey, 0.09);
      box(2.23, 1.32, z, 0.11, 1.04, 0.82, ink);
      for (let j = 0; j < 4; j++) light(2.28, 1.44 + j * 0.214, z, 0.056, 0.12, 0.6);
      box(2.18, 2.44, z, 0.11, 0.21, 0.86, safety);
      for (let j = 0; j < 4; j++) {
        const u = z - 0.37 + j * 0.2;
        m.quad(
          [2.24, 2.44, u],
          [2.24, 2.44, u + 0.089],
          [2.24, 2.633, u + 0.186],
          [2.24, 2.633, u + 0.1],
          ink,
        );
      }
      box(1.06, 1.21, s * 0.995, 3.94, 0.21, 0.19, grey);
      bar([-1, 1.426, 0.995 * s], [2.84, 1.426, 0.995 * s], 0.036, alloy);
      for (let i = 0; i < 6; i++) box(-0.65 + 0.6 * i, 1.24, s * 0.872, 0.41, 0.11, 0.07, black);
      box(2.85, 0.09, 1.81 * s, 0.49, 0.79, 1.23, metal, 0.07);
      box(2.87, 0.88, 1.81 * s, 0.41, 0.11, 1.12, alloy);
      light(3.101, 0.39, 1.81 * s, 0.04, 0.146, 0.72, mark);
      for (let i = 0; i < 6; i++) box(-2.84, 0.22, s * (0.1 + 0.27 * i), 0.33, 0.63, 0.176, grey);
    }
    // Roof plant, raised control room, glazed observation deck and railings.
    box(-2, 5.23, 0, 1.68, 0.14, 2.78, black, 0.17);
    for (const s of sides) {
      wheel(-2.23, 5.35, s * 0.67, 0.49);
      vent(-1.52, 5.36, s * 0.65, 0.42, 1, 4);
      box(-2, 3.61, 1.47 * s, 1.42, 1.09, 0.24, grey);
      box(-2, 3.87, 1.64 * s, 1.27, 0.41, 0.15, ink);
      for (let j = 0; j < 4; j++) light(-2.47 + 0.32 * j, 3.94, 1.73 * s, 0.25, 0.22, 0.045, c);
      box(-2.62, 3.8, 1.57 * s, 0.21, 0.79, 0.32, bright);
      box(-1.36, 3.83, 1.57 * s, 0.21, 0.74, 0.32, bright);
      for (let i = 0; i < 5; i++)
        bar([-2.79 + i * 0.39, 5.25, 1.38 * s], [-2.79 + i * 0.39, 5.59, 1.38 * s], 0.021, safety);
      bar([-2.85, 5.59, 1.38 * s], [-1.15, 5.59, 1.38 * s], 0.022, safety);
      beacon(-1.21, 5.21, 1.41 * s, 0.068);
    }
    box(-1.07, 3.7, 0, 0.49, 0.97, 2.95, grey);
    box(-0.802, 3.88, 0, 0.121, 0.61, 2.76, ink);
    for (let j = 0; j < 7; j++) light(-0.736, 4.01, -1.136 + j * 0.38, 0.061, 0.324, 0.319);
    box(-0.88, 4.55, 0, 0.51, 0.2, 2.95, bright);
    box(-0.97, 1.17, 0, 0.18, 2.1, 2.68, ink);
    for (let i = 0; i < 8; i++) box(-0.83, 1.29 + i * 0.23, 0, 0.087, 0.18, 2.32, dark);
    bar([-2.71, 5.36, -1.04], [-2.71, 6.61, -1.04], 0.038, alloy);
    bar([-2.71, 5.96, -1.4], [-2.71, 5.96, -0.67], 0.039, alloy);
    beacon(-2.71, 6.56, -1.04, 0.042);
    box(0.51, 4.26, 0, 0.62, 0.54, 6.76, grey, 0.073);
    box(0.53, 4.75, 0, 0.73, 0.146, 6.83, safety);
    box(0.51, 4.22, 0, 0.72, 0.12, 6.89, alloy);
    box(0.837, 4.39, 0, 0.06, 0.27, 6.6, metal);
    for (let i = 0; i < 17; i++) {
      const z = -3.22 + i * 0.376;
      bar([0.88, 4.41, z], [0.88, 4.63, z + 0.25], 0.034, alloy);
    }
    for (const s of sides) {
      box(0.52, 3.9, s * 3, 1.21, 0.63, 0.74, safety, 0.086);
      light(0.52, 4.04, s * 3.38, 0.84, 0.166, 0.04);
      box(0.52, 4.48, s * 3, 0.91, 0.41, 0.64, grey);
    }
    const trolley = moving(g, 'carriage'),
      lift = moving(trolley, 'lift');
    const top = new Forms(),
      bottom = new Forms(),
      led = new Forms();
    top.hull(0.55, 4.64, 0, 1.12, 0.48, 1.04, metal, 0.11);
    top.hull(0.55, 5.07, 0, 0.93, 0.13, 0.93, bright);
    top.hull(1.04, 4.13, 0, 0.28, 0.68, 1.08, safety);
    for (const s of sides) {
      top.beam([0.53, 4.26, 0.2 * s], [0.53, 3.41, 0.2 * s], 0.058, alloy);
      bottom.cyl(0.53, 3.28, s * 0.2, 0.092, 0.85, grey, 8);
      bottom.beam([0.53, 3.39, 0.21 * s], [0.53, 3.11, 0.51 * s], 0.084, safety);
      bottom.beam([0.53, 3.11, 0.51 * s], [0.53, 2.85, 0.42 * s], 0.069, metal);
    }
    bottom.hull(0.53, 3.23, 0, 0.53, 0.27, 0.73, metal);
    led.hull(0.8, 3.31, 0, 0.05, 0.093, 0.54, c);
    stencil('07', 1.187, 4.32, 0, 0.36, 'front', ink, top);
    top.build(hullPaint, trolley);
    finishPart(bottom, led, lift);
    for (let i = 0; i < 12; i++) box(3.94 - 0.094 * i, 0.076 + i * 0.086, 0, 0.215, 0.177, 2.29, dark);
    for (let i = 0; i < 8; i++) box(2.74 - 0.156 * i, 1.143, 0, 0.102, 0.041, 1.69, black);

    // Assembly platform.
    m.cyl(0.48, 1.29, 0, 0.88, 0.11, ink, 20);
    l.ring(0.48, 1.41, 0, 0.794, 0.056, c, 40);
    for (let i = 0; i < 8; i++) {
      const a = (i * tau) / 8;
      box(0.48 + 0.57 * cos(a), 1.4, 0.57 * sin(a), 0.123, 0.06, 0.123, alloy);
    }
  }
  if (kind === 'atlas') {
    for (const s of sides) {
      const z = 1.05 * s;
      // Continuous tread shoes, return plates and recessed hubs.
      for (let j = -8; j <= 8; j++) {
        const x = j * 0.205;
        box(x, 0.011, z, 0.179, 0.14, 0.895, metal, 0.015);
        box(x, 0.153, z + s * 0.425, 0.132, 0.048, 0.1, grey, 0.008);
      }
      for (let j = -3; j <= 3; j++) {
        const x = j * 0.45;
        bar([x, 0.48, s * 1.534], [x, 0.48, s * 1.558], 0.124, ink);
        bar([x, 0.48, s * 1.558], [x, 0.48, s * 1.581], 0.071, alloy);
        bar([x, 0.48, s * 1.583], [x, 0.48, s * 1.592], 0.031, metal);
      }
      for (const h of sides) {
        for (let i = 0; i < 5; i++)
          box(h * (1.739 + 0.13 * sin(i * 0.73)), 0.118 + i * 0.137, z, 0.14, 0.104, 0.79, dark);
      }
      for (const x of [-1.04, 0.94]) {
        for (const v of sides) {
          box(x + v * 0.517, 0.85, 1.539 * s, 0.19, 0.31, 0.083, dark);
          box(x + v * 0.517, 0.98, 1.58 * s, 0.178, 0.066, 0.063, alloy);
          box(x + v * 0.52, 1.31, z, 0.22, 0.056, 0.49, grey);
          for (const j of sides) m.cyl(x + v * 0.52, 1.37, z + j * 0.146, 0.044, 0.031, ink, 6);
        }
        for (const j of sides) box(x, 1.34, z + 0.316 * j, 1.28, 0.037, 0.043, grey, 0.008);
        box(x + 0.257, 1.35, z, 0.046, 0.023, 0.48, metal);
      }
      box(-0.051, 0.78, z, 0.159, 0.389, 0.925, ink, 0.036);
      box(-0.051, 0.841, s * 1.52, 0.133, 0.216, 0.099, alloy);
      box(1.83, 0.73, z, 0.21, 0.36, 0.73, metal, 0.063);
      for (const k of sides) light(1.937, 0.841, z + 0.139 * k, 0.037, 0.131, 0.19, white);
      bar([1.95, 0.789, z - 0.274], [1.95, 0.789, z + 0.274], 0.026, alloy);
      box(-1.79, 0.956, z, 0.17, 0.233, 0.81, grey);
      box(-0.92, 1.43, s * 0.785, 0.47, 0.483, 0.252, grey, 0.058);
      for (let i = 0; i < 4; i++) box(-1.05 + i * 0.094, 1.462, s * 0.924, 0.051, 0.327, 0.057, ink, 0.01);
      bar([-0.62, 1.907, s * 0.826], [0.17, 1.907, s * 0.826], 0.031, alloy);
      for (const x of [-0.62, 0.17]) bar([x, 1.78, s * 0.62], [x, 1.907, s * 0.826], 0.034, alloy);
      box(-0.16, 1.55, s * 0.829, 0.872, 0.256, 0.097, ink);
      for (let j = 0; j < 3; j++) light(-0.443 + j * 0.279, 1.64, s * 0.885, 0.219, 0.085, 0.028);
      box(1.376, 1.025, 0.41 * s, 0.663, 0.18, 0.245, grey);
      light(1.64, 1.201, 0.41 * s, 0.119, 0.023, 0.16, mark);
    }
    vent(-1.495, 1.246, 0, 0.544, 0.445, 4);
    box(-1.101, 1.78, 0, 0.335, 0.38, 1.12, black);
    vent(-1.104, 2.143, 0, 0.286, 0.752, 4);
    box(0.497, 2.239, 0, 0.391, 0.064, 0.659, grey);
    for (let j = 0; j < 4; j++) box(0.456, 2.3, -0.22 + 0.146 * j, 0.219, 0.02, 0.079, ink, 0.005);
    m.cyl(-0.49, 2.33, 0, 0.249, 0.068, dark, 12);
    m.cyl(-0.49, 2.397, 0, 0.206, 0.018, grey, 12);
    for (let j = 0; j < 8; j++)
      m.cyl(-0.49 + 0.379 * cos((j * PI) / 4), 2.33, 0.379 * sin((j * PI) / 4), 0.019, 0.022, alloy, 6);
    const scanner = moving(root, 'scanner');
    scanner.position.set(-0.49, 2.415, 0);
    const a = new Forms(),
      d = new Forms();
    a.hull(0, 0, 0, 0.237, 0.117, 0.293, black, 0.052);
    d.hull(0.114, 0.043, 0, 0.027, 0.057, 0.183, c, 0.005);
    finishPart(a, d, scanner);
    box(-0.83, 2.18, -0.42, 0.15, 0.17, 0.154, metal);
    light(-0.946, 2.92, -0.42, 0.072, 0.071, 0.067, mark);
    stencil('21', -0.305, 2.207, 0.544, 0.161, 'top', metal);
    stencil('21', 1.445, 1.214, 0.163, 0.261, 'top');
  }
  if (kind === 'air') {
    // Split dorsal glazing and a dark forward brow.
    box(0.741, 0.77, 0, 0.076, 0.042, 0.493, black);
    box(0.443, 0.77, 0, 0.076, 0.043, 0.478, black);
    box(-0.38, 0.364, 0, 1.07, 0.09, 0.633, grey);
    vent(-0.409, 0.451, 0, 0.751, 0.452, 7);
    box(1.648, 0.33, 0, 0.53, 0.088, 0.323, grey);
    for (const s of sides) {
      const z = 0.86 * s;
      box(-0.34, 0.576, z, 1.179, 0.087, 0.656, grey);
      box(0.03, 0.661, z, 0.267, 0.032, 0.531, bright);
      light(-0.32, 0.665, z, 0.195, 0.028, 0.526);
      light(-0.539, 0.665, z, 0.096, 0.028, 0.526);
      box(0.68, 0.072, z, 0.239, 0.362, 0.597, grey);
      box(0.796, 0.103, z, 0.06, 0.296, 0.471, ink);
      for (let j = -1; j <= 1; j++) box(0.837, 0.121, z + 0.13 * j, 0.048, 0.233, 0.039, alloy);
      for (let j = 0; j < 3; j++)
        bar(
          [-2.606 - 0.131 * j, 0.257, z],
          [-2.722 - 0.131 * j, 0.257, z],
          0.436 - 0.033 * j,
          j === 1 ? alloy : metal,
        );
      bar([-3.026, 0.257, z], [-3.074, 0.257, z], 0.283, ink);
      l.beam([-3.081, 0.257, z], [-3.151, 0.257, z], 0.231, c, 12);
      bar([-2.14, 0.63, 0.983 * s], [-2.608, 1.324, 1.315 * s], 0.057, metal);
      bar([1.439, 0.431, 0.316 * s], [1.294, 0.779, 0.115 * s], 0.029, grey);
      bar([1.294, 0.779, 0.115 * s], [0.36, 0.779, 0.111 * s], 0.023, black);
      bar([1.294, 0.779, 0.115 * s], [1.294, 0.779, 0], 0.031, grey);
      bar([0.36, 0.779, 0.111 * s], [0.031, 0.43, 0.321 * s], 0.045, grey);
      // Inset trailing flaps and recessed control surfaces.
      const plate = (v, y, color, f = m) =>
        f.cap(
          v.map(([x, k]) => [x, y, k * s]),
          color,
        );
      plate(
        [
          [-0.94, 1.29],
          [-1.98, 3.407],
          [-1.344, 2.913],
          [-0.427, 1.29],
        ],
        0.171,
        dark,
      );
      plate(
        [
          [-1.23, 1.35],
          [-1.735, 2.431],
          [-1.967, 2.71],
          [-1.496, 1.35],
        ],
        0.202,
        grey,
      );
      plate(
        [
          [-0.66, 2.75],
          [-0.771, 2.87],
          [-1.53, 2.87],
          [-1.465, 2.75],
        ],
        0.183,
        metal,
      );
      plate(
        [
          [-0.804, 2.926],
          [-0.891, 3.01],
          [-1.59, 3.01],
          [-1.55, 2.926],
        ],
        0.184,
        c,
        l,
      );
      bar([-1.495, 0.056, 3.633 * s], [-2.27, 0.056, 3.712 * s], 0.089, ink);
      light(-1.848, 0.137, 3.684 * s, 0.394, 0.064, 0.071, s > 0 ? mark : c);
      for (let j = 0; j < 3; j++)
        bar(
          [0.82 - 0.48 * j, 0.148, (0.995 + 0.49 * j) * s],
          [0.68 - 0.48 * j, 0.15, (1.151 + 0.49 * j) * s],
          0.018,
          grey,
        );
      box(-2.317, 0.174, 1.75 * s, 0.435, 0.072, 0.109, dark);
    }
    stencil('09', -0.209, 0.207, 1.74, 0.347, 'top', ink);
    bar([2.568, -0.02, 0], [2.631, -0.02, 0], 0.22, black);
    light(2.664, -0.062, 0, 0.037, 0.121, 0.191, white);
  }
  if (kind === 'ship') {
    box(-0.71, 1.986, 0, 1.31, 0.21, 0.99, grey);
    box(-0.69, 2.189, 0, 1.17, 0.094, 0.86, metal);
    vent(-0.396, 2.28, 0, 0.414, 0.589, 4);
    box(-0.75, 1.653, 0, 1.203, 0.26, 0.878, ink);
    for (let i = 0; i < 4; i++) light(-0.135, 1.71, -0.273 + i * 0.183, 0.04, 0.116, 0.14);
    for (const s of sides) {
      for (let i = 0; i < 5; i++) light(-1.177 + i * 0.206, 1.71, 0.448 * s, 0.157, 0.129, 0.029);
      for (let i = 0; i < 5; i++) {
        const x = -2.314 + i * 0.787;
        box(x, 0.039, s * 1.22, 0.673, 0.529, 0.177, grey, 0.05);
        box(x, 0.144, s * 1.332, 0.517, 0.299, 0.058, metal);
        for (let j = 0; j < 3; j++) box(x, 0.175 + j * 0.084, s * 1.37, 0.436, 0.052, 0.043, ink);
        box(x, 0.633, s, 0.172, 0.186, 0.481, alloy);
      }
      for (let j = 0; j < 6; j++)
        bar([0.573 + j * 0.311, 0.695, 0.637 * s], [0.573 + j * 0.311, 0.895, 0.637 * s], 0.019, alloy);
      bar([0.569, 0.898, 0.637 * s], [2.23, 0.898, 0.637 * s], 0.018, alloy);
      box(0.12, 0.78, 0.614 * s, 0.773, 0.291, 0.247, bright, 0.037);
      box(-1.197, 0.76, 0.588 * s, 0.744, 0.436, 0.314, dark);
      box(-1.175, 1.19, 0.59 * s, 0.699, 0.061, 0.268, alloy);
      bar([-1, 2.215, 0.32 * s], [-1, 2.7, 0], 0.029, grey);
      beacon(-1.246, 2.165, 0.366 * s, 0.048);
    }
    box(-2.062, 0.71, 0, 0.935, 0.284, 1.08, grey, 0.069);
    vent(-2.054, 1, 0, 0.677, 0.932, 6);
    box(-1, 2.38, 0, 0.204, 0.355, 0.19, alloy);
    const rotor = moving(root, 'spin', 1.9);
    rotor.position.set(-1, 2.764, 0);
    const a = new Forms(),
      d = new Forms();
    a.hull(0, 0, 0, 0.151, 0.164, 1.26, bright);
    d.hull(0.089, 0.026, 0, 0.025, 0.069, 1.174, c);
    a.cyl(0, 0.11, 0, 0.035, 0.314, ink, 6);
    finishPart(a, d, rotor);
    box(-0.361, 0.801, 0.662, 1.294, 0.449, 0.142, dark);
    stencil('04', -0.366, 0.86, 0.737, 0.332, 'side', bright);
    for (const s of sides) {
      box(2.322, 0.68, 0.323 * s, 0.27, 0.093, 0.258, alloy);
      light(2.32, 0.774, 0.32 * s, 0.14, 0.034, 0.158);
      box(2.588, 0.024, 0.73 * s, 0.573, 0.234, 0.129, grey);
      for (let i = 0; i < 4; i++) box(1.94 - 0.32 * i, 0.063, 0.811 * s, 0.209, 0.193, 0.071, grey);
      box(0.535, 0.99, 0.441 * s, 0.27, 0.29, 0.157, grey);
      light(0.69, 1.047, 0.44 * s, 0.028, 0.129, 0.136, white);
    }
  }
  finishPart(m, l, root);
}
