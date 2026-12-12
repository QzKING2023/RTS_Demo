// Isolated design study. Replace only the body shell of the gallery's Atlas sample.
// All flat livery is drawn in the same two vertex-colour batches as the large plates.
const industrialTemplates = new Map();
function industrialShell(id) {
  if (industrialTemplates.has(id)) return industrialTemplates.get(id);
  const root = new T.Group(),
    near = moving(root, 'detail');
  const body = new Forms(),
    paint = new Forms(),
    trim = new Forms();
  const dark = '#101820',
    base = metal,
    iron = '#475765',
    edge = '#798993',
    enamel = '#bbc8c9',
    amber = '#f2a33b',
    seat = colors[id];
  // Cross-sections in the side elevation: one closed extrusion, no separate wheels or links.
  function section(out, profile, z, half, color, outer = color) {
    const ring = (dz) => profile.map(([x, y]) => [x, y, z + dz]);
    const a = ring(-half),
      b = ring(half);
    out.cap(a, outer);
    out.cap(b, outer);
    out.join(a, b, color, 0.87);
  }
  function top(out, x0, x1, z0, z1, y, c, skew = 0) {
    out.quad([x0, y, z0], [x1, y, z0], [x1 + skew, y, z1], [x0 + skew, y, z1], c);
  }
  function side(out, x0, x1, y0, y1, z, c, skew = 0) {
    out.quad([x0, y0, z], [x1, y0, z], [x1 + skew, y1, z], [x0 + skew, y1, z], c);
  }
  // Wide H footprint with the recessed centre spine visible from above.
  body.hull(-0.1, 0.28, 0, 3.9, 0.54, 2.32, base, 0.29, 0.93);
  body.hull(-0.08, 0.68, 0, 3.98, 0.45, 1.92, iron, 0.26, 0.9, -0.09);
  body.hull(-0.23, 1.08, 0, 2.87, 0.22, 1.86, dark, 0.19, 0.93);
  section(
    body,
    [
      [0.72, 0.65],
      [1.85, 0.65],
      [2.12, 0.87],
      [1.41, 1.21],
      [0.72, 1.21],
    ],
    0,
    0.77,
    base,
  );
  for (const s of sides) {
    const z = s * 1.29;
    section(
      body,
      [
        [-2.16, 0.43],
        [-1.76, 0.042],
        [1.63, 0.042],
        [2.22, 0.47],
        [2.18, 0.69],
        [-2.09, 0.69],
      ],
      z,
      0.393,
      dark,
    );
    section(
      body,
      [
        [-2.13, 0.52],
        [-1.87, 0.29],
        [1.64, 0.29],
        [2.11, 0.58],
        [2.08, 0.96],
        [-2.11, 0.96],
      ],
      z,
      0.42,
      iron,
      base,
    );
    // Each flank reads as two interlocking shields with a dark diagonal joint.
    section(
      body,
      [
        [-2.18, 0.77],
        [-1.89, 0.41],
        [-0.58, 0.41],
        [-0.21, 1.13],
        [-0.44, 1.26],
        [-1.97, 1.26],
      ],
      z,
      0.478,
      iron,
      iron,
    );
    section(
      body,
      [
        [-0.47, 0.42],
        [1.72, 0.42],
        [2.26, 0.84],
        [1.84, 1.38],
        [0.04, 1.38],
      ],
      z,
      0.49,
      base,
      iron,
    );
    section(
      body,
      [
        [0.36, 0.74],
        [1.76, 0.74],
        [2.22, 0.96],
        [1.8, 1.39],
        [0.11, 1.39],
      ],
      z,
      0.499,
      enamel,
    );
    body.hull(1.005, 1.38, z, 1.86, 0.13, 0.995, enamel, 0.105, 0.91, -0.038);
    body.hull(-1.27, 1.23, z, 1.76, 0.14, 0.92, base, 0.12, 0.93);
    // Seat markings wrap over the shoulder. Width and separation survive the LOD cut.
    for (const x of [0.67, 0.99]) {
      top(paint, x, x + 0.183, z - 0.444, z + 0.444, 1.514, seat);
      side(paint, x, x + 0.183, 0.743, 1.394, s * 1.794, seat);
      side(paint, x, x + 0.183, 1.394, 1.476, s * 1.79, seat);
      paint.quad(
        [x, 1.475, s * 1.791],
        [x + 0.183, 1.475, s * 1.791],
        [x + 0.183, 1.514, s * 1.734],
        [x, 1.514, s * 1.734],
        seat,
      );
    }
    side(body, -1.81, -0.78, 0.57, 1.08, s * 1.772, base, 0.14);
    side(paint, -1.84, -1.72, 0.57, 1.08, s * 1.778, amber, 0.14);
    side(body, -0.25, 1.43, 0.51, 0.624, s * 1.784, dark, 0.062);
    // The recessed joint reads even when the surface print has been culled.
    section(
      body,
      [
        [-0.55, 0.44],
        [-0.28, 0.44],
        [0.125, 1.22],
        [-0.1, 1.3],
      ],
      1.76 * s,
      0.045,
      dark,
      base,
    );
    side(body, -0.453, -0.374, 0.52, 1.19, s * 1.81, edge, 0.32);
    side(trim, -0.429, -0.353, 0.602, 0.798, s * 1.814, amber, 0.094);
    section(
      body,
      [
        [1.59, 0.71],
        [1.78, 0.71],
        [2.22, 0.946],
        [1.956, 1.214],
        [1.63, 1.214],
      ],
      s * 1.792,
      0.034,
      base,
      iron,
    );
    side(trim, 1.67, 1.894, 0.946, 1.011, s * 1.83, dark, 0.028);
    side(trim, 1.67, 1.819, 0.86, 0.913, s * 1.83, dark, 0.024);
    side(trim, -1.64, 1.51, 0.345, 0.385, s * 1.726, edge, 0.028);
    side(trim, -1.91, -0.7, 0.43, 0.47, s * 1.773, edge);
    side(trim, -0.71, -0.677, 0.6, 1.058, s * 1.775, dark, 0.12);
    top(body, -1.96, -0.62, z - 0.338, z + 0.338, 1.374, dark);
    top(paint, -1.89, -0.69, z + s * 0.253, z + s * 0.29, 1.38, seat);
    // A continuous shadow gap separates the bridge from the shoulders.
    body.hull(-0.38, 1.26, s * 0.72, 2.56, 0.42, 0.46, base, 0.09, 0.91, 0.04);
    body.hull(-0.54, 1.6, s * 0.76, 2.03, 0.37, 0.45, iron, 0.1, 0.84, -0.16);
    side(body, -1.29, 0.212, 1.645, 1.797, s * 0.991, dark, -0.1);
    side(paint, -1.24, 0.138, 1.686, 1.739, s * 0.996, seat, -0.037);
    side(trim, -1.325, -1.3, 1.625, 1.862, s * 0.999, edge, -0.094);
    side(trim, -0.145, -0.115, 1.647, 1.77, s * 1.001, base, -0.08);
    body.hull(-1.59, 1.51, s * 0.595, 0.66, 0.46, 0.51, edge, 0.08, 0.84);
    // Printed inspection strips. Only this small overlay disappears when pulled back.
    for (let j = 0; j < 6; j++) {
      const x = -1.88 + j * 0.2;
      top(trim, x, x + 0.093, z - 0.205, z + 0.205, 1.382, iron, 0.066);
      side(trim, -1.49 + j * 0.107, -1.437 + j * 0.107, 0.73, 0.92, s * 1.78, edge, 0.05);
    }
    for (const x of [0.31, 1.51]) {
      top(trim, x, x + 0.065, z - 0.36, z + 0.36, 1.517, iron);
      side(trim, x, x + 0.062, 0.749, 1.384, s * 1.796, base);
    }
    // Corner lamps and large uninterrupted upper planes, with small stencils instead of fasteners.
    body.hull(2.116, 0.76, z, 0.25, 0.232, 0.702, dark, 0.04, 0.91);
    paint.quad(
      [2.247, 0.821, z - 0.248],
      [2.247, 0.821, z + 0.248],
      [2.247, 0.901, z + 0.248],
      [2.247, 0.901, z - 0.248],
      white,
    );
    for (let j = 0; j < 3; j++) {
      const x = 1.27 + j * 0.073;
      top(trim, x, x + 0.038, z - 0.18, z + 0.18, 1.518, base, 0.087);
    }
    top(trim, -0.79, -0.25, s * 0.665, s * 0.78, 1.974, amber);
    side(trim, 0.02, 0.34, 0.47, 0.655, s * 1.79, amber, 0.078);
  }
  // Asymmetric offset glazed cab and a shallow overhanging roof.
  body.hull(-0.39, 1.33, 0, 2.52, 0.55, 1.63, iron, 0.28, 0.81, -0.16);
  body.hull(-0.57, 1.78, 0, 2.12, 0.36, 1.42, dark, 0.18, 0.87, -0.14);
  body.hull(-0.72, 2.095, 0, 1.97, 0.156, 1.43, enamel, 0.19, 0.93, -0.028);
  body.hull(-1.32, 2.245, -0.22, 0.545, 0.165, 0.73, base, 0.068, 0.91);
  body.hull(-1.33, 2.397, -0.22, 0.503, 0.061, 0.69, edge, 0.058, 0.9);
  top(trim, -1.5, -1.25, -0.48, 0.033, 2.46, base);
  top(trim, -1.18, -1.154, -0.504, -0.176, 2.46, amber);
  body.hull(-1.73, 1.564, 0, 0.32, 0.486, 1.123, base, 0.067, 0.83);
  body.hull(-1.747, 2.024, 0, 0.268, 0.093, 1.047, iron, 0.051, 0.9);
  top(body, -0.98, -0.16, -0.52, 0.52, 2.255, base);
  top(paint, -0.955, -0.877, -0.487, 0.487, 2.26, seat);
  for (const s of sides) {
    side(paint, -1.08, 0.13, 1.983, 2.051, s * 0.691, seat);
    side(trim, -0.488, -0.43, 1.965, 2.078, s * 0.697, base);
    top(body, -0.08, 0.405, s * 0.384, s * 0.516, 2.06, edge);
    top(trim, -1.06, -0.146, s * 0.558, s * 0.6, 2.26, iron);
    top(trim, -0.3, -0.17, s * 0.53, s * 0.634, 2.265, base);
  }
  for (const z of [-0.411, -0.255, -0.099, 0.057, 0.213, 0.369])
    top(trim, -0.794, -0.24, z, z + 0.055, 2.26, iron);
  // Two large painted numerals on the roof at close range.
  const digit = (x, segments) => {
    const paths = [
      [0, 0, 3, 1],
      [0, 0, 1, 3],
      [2, 0, 3, 3],
      [0, 2, 3, 3],
      [0, 2, 1, 5],
      [2, 2, 3, 5],
      [0, 4, 3, 5],
    ];
    for (const j of segments) {
      const [a, b, d, e] = paths[j];
      top(trim, x + 0.054 * a, x + 0.054 * d, 0.218 + 0.054 * b, 0.218 + 0.054 * e, 2.257, dark);
    }
  };
  digit(-1.49, [0, 1, 2, 4, 5, 6]);
  digit(-1.265, [1, 2, 3, 5]);
  body.build(hullPaint, root);
  paint.build(accentPaint, root, false, false);
  trim.build(hullPaint, near, false, false);
  markLips(root);
  industrialTemplates.set(id, root);
  return root;
}

// Preserve the existing display rig, including the original animation and effect markers.
function mountIndustrial(obj, id) {
  const rig = obj.getObjectByName('Atlas FX');
  const previous = new T.Group();
  for (const child of [...obj.children]) if (child !== rig) previous.add(child);
  const shell = industrialShell(id).clone();
  obj.add(previous, shell);
  return (enabled) => {
    previous.visible = !enabled;
    shell.visible = enabled;
  };
}
