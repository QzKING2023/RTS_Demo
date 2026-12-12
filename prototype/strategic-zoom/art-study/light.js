// Study-only swatches. Original unit materials, seat colours and event timing are shared.
const originals = {
  O: {
    name: '原版 · 深岩',
    sky: '#d6ecff',
    bounce: '#8e9ab3',
    ambient: 1.7,
    sun: '#fff2d8',
    power: 2.65,
    dir: [-48, 84, 35],
    haze: '#9bbcd1',
    density: 1,
  },
  A: {
    name: '晴日 · 青岚海岸',
    sky: '#e3f3ff',
    bounce: '#b5c3bc',
    ambient: 1.83,
    sun: '#fff0d2',
    power: 2.53,
    dir: [-60, 73, 32],
    haze: '#c4e2ee',
    density: 0.86,
    skyTop: '#69add9',
    grass: '#729e63',
    field: '#b0b888',
    top: '#87a782',
    stone: '#858886',
    sand: '#d8c6a0',
    pine: '#30705c',
    pine2: '#6b9652',
    deep: '#286888',
    water: '#2681a0',
    shoal: '#66bfbb',
    peak: '#729aad',
    cloud: 0.18,
  },
  B: {
    name: '薄雾 · 冰川峡湾',
    sky: '#c5e9ff',
    bounce: '#a2b4d2',
    ambient: 2.15,
    sun: '#fff9f2',
    power: 1.85,
    dir: [-44, 61, -52],
    haze: '#c5dcef',
    density: 1.18,
    skyTop: '#91b6d4',
    grass: '#709599',
    field: '#829da3',
    top: '#a2b6bd',
    stone: '#606e85',
    sand: '#bcd0d2',
    pine: '#365a65',
    pine2: '#478685',
    deep: '#24406d',
    water: '#316599',
    shoal: '#62a9c4',
    peak: '#7889ab',
    cloud: 0.11,
  },
  C: {
    name: '斜阳 · 琥珀台地',
    sky: '#ffe4d9',
    bounce: '#bc9fa9',
    ambient: 1.56,
    sun: '#ffdda7',
    power: 3.36,
    dir: [-60, 46, -45],
    haze: '#f0c9b0',
    density: 0.95,
    skyTop: '#919cca',
    grass: '#a6766a',
    field: '#ceb18d',
    top: '#c19477',
    stone: '#935e51',
    sand: '#efd2a2',
    pine: '#545e48',
    pine2: '#b18037',
    deep: '#234d67',
    water: '#397c91',
    shoal: '#71afbc',
    peak: '#a87462',
    cloud: 0.21,
  },
};
function coastPresets({ A, B }) {
  // Keep A's terrain and sea constant. Change just the illumination and atmosphere first.
  const X = { ...A, name: '海雾 · 青岚海岸' };
  for (const key of ['sky', 'bounce', 'ambient', 'sun', 'power', 'dir', 'haze', 'density', 'skyTop', 'cloud'])
    X[key] = B[key];
  const Y = { ...X, name: '冷杉 · 冷杉海岸' };
  // Cool the land selectively. Keep the sea and shallows unchanged across A, X and Y.
  for (const [key, weight] of Object.entries({
    grass: 0.42,
    field: 0.51,
    top: 0.55,
    stone: 0.82,
    sand: 0.72,
    pine: 0.52,
    pine2: 0.62,
    peak: 0.75,
  }))
    Y[key] = '#' + new T.Color(A[key]).lerp(new T.Color(B[key]), weight).getHexString();
  return { A, X, Y, B };
}
function rockPresets({ A }) {
  const S={...A,name:'冷岩 · 青岚海岸',blueRock:true};
  const W={...A,name:'冷海 · 青岚海岸',deep:'#254f8c',water:'#2e6eb2',shoal:'#5daed2'};
  const M={...W,name:'岩海 · 青岚海岸',blueRock:true};
  return {A,S,W,M};
}
const schemes = studyRocks ? rockPresets(originals) : coastStudy ? coastPresets(originals) : originals;
const defaultChroma = (k) => (coastStudy && k !== 'B' ? 110 : 100);
const hemi = scene.children.find((n) => n.isHemisphereLight);
const surfaces = [terrainMesh, seaMesh, foliage, grit, waves, backdrop];
const originalBuffers = surfaces.map((m) => m.geometry.attributes.color);
const variants = { O: originalBuffers };
const htmlSky = stage.style.background;
const groundLit = lit.clone(),
  seaLit = lit.clone();
const uniforms = { tArt: { value: 0 }, patchArt: { value: new T.Color() }, cloudArt: { value: 0 } };
function surfaceShader(shader, wet) {
  Object.assign(shader.uniforms, uniforms);
  shader.vertexShader =
    'varying vec3 artP;\n' +
    shader.vertexShader.replace('#include <begin_vertex>', '#include <begin_vertex>\n artP=position;');
  shader.fragmentShader =
    `
  varying vec3 artP;
  uniform float tArt,cloudArt;
  uniform vec3 patchArt;
  float grain(vec2 p){
    vec3 q=fract(vec3(p.xyx)*vec3(.1031,.1030,.0973));
    q+=dot(q,q.yzx+33.33);
    return fract((q.x+q.y)*q.z);
  }
  float softNoise(vec2 p){
    vec2 f=fract(p),i=floor(p); f=f*f*(3.-2.*f);
    return mix(mix(grain(i),grain(i+vec2(1,0)),f.x),mix(grain(i+vec2(0,1)),grain(i+1.),f.x),f.y);
  }
  ` +
    shader.fragmentShader.replace(
      '#include <color_fragment>',
      `#include <color_fragment>
    vec2 q=artP.xz;
    float broad=softNoise(q*.102+vec2(.8,.1));
    float cl=smoothstep(.32,.74,softNoise(q*.059+vec2(.6+tArt*.016,0.))+.2*(broad-.5));
    diffuseColor.rgb*=1.-cl*cloudArt;
    ` +
        (wet
          ? `
    float ripple=softNoise(q*vec2(1.3,10.)+vec2(.56,.32)*tArt);
    float coast=softNoise(q*vec2(.55,1.4)+.14*tArt);
    diffuseColor.rgb*=.76+.34*broad+.17*coast+.08*ripple;
    diffuseColor.rgb+=vec3(.22,.26,.26)*smoothstep(.82,.98,ripple)*smoothstep(.46,.86,coast);
    `
          : `
    float bands=softNoise(q*.48+3.*broad);
    if(abs(artP.y-1.15)<.01 || abs(artP.y-4.2)<.01)
      diffuseColor.rgb=mix(diffuseColor.rgb,patchArt,.68*smoothstep(.27,.79,broad+.22*(bands-.5)));
    diffuseColor.rgb*=.85+.19*bands+.075*softNoise(q*3.6);
    `),
    );
}

function recolour(p) {
  const table = [
    [plain, p.field],
    [rock, p.top],
    [rim, p.sand],
    [ink, p.stone, 0.42],
    [palette('terrain-ramp'), p.stone, 1.3],
    ['#8d99a4', p.sand],
    ['#262d39', p.stone, 0.7],
    ['#556271', p.sand, 0.79],
    ['#333d48', p.stone],
    [sea, p.deep],
    [shallows, p.shoal, 1 / 1.3],
    ['#1a3b58', p.water],
    ['#32617a', p.shoal],
    ['#6aabb4', '#e5faf2'],
    ['#30506a', p.shoal, 1.1],
    ...['#193b3b', '#1b4543', '#2d5150', '#274444', '#315654'].map((c, i) => [
      c,
      i % 2 ? p.pine : p.pine2,
      0.72 + i * 0.09,
    ]),
    ['#19292c', p.stone, 0.48],
    ['#283141', p.stone, 0.69],
    ['#38424d', p.stone, 0.92],
    ['#394654', p.stone, 1.2],
    ['#262b34', p.stone, 0.82],
    ...['#39556a', '#496377', '#35485b'].map((c, i) => [c, p.peak, 0.76 + i * 0.19]),
    ...['#4582a0', '#74b5c8', '#326787', '#2b5977'].map((c, i) => [c, p.shoal, 1.35 - i * 0.19]),
  ].map(([a, b, f = 1]) => [rgb(a), rgb(b).map((v) => v * f)]);
  const coldStone=rgb('#627c9c');
  return originalBuffers.map((attr, idx) => {
    const out = attr.clone(),
      cache = new Map(),
      src = attr.array;
    for (let i = 0; i < src.length; i += 3) {
      const r = src[i],
        g = src[i + 1],
        b = src[i + 2],
        key = r + g * 3 + b * 7;
      let c = cache.get(key);
      if (!c) {
        c = [r, g, b];
        for (const [a, d] of table) {
          const k = g / a[1];
          if (abs(a[0] * k - r) < 0.000001 && abs(a[2] * k - b) < 0.000001) {
            c = d.map((v) => v * k);
            break;
          }
        }
        cache.set(key, c);
      }
      let paint=idx === 3 && grit.geometry.attributes.position.array[i + 1] < 1.14 ? rgb(p.stone) : c;
      if(p.blueRock){
        // Use whole triangles. The tree trunks and the ramp also use stone paint.
        // A colour-token substitution would unintentionally tint both.
        const faceStart=i-i%9;
        const pos=surfaces[idx].geometry.attributes.position.array;
        const y=pos[faceStart+1],y1=pos[faceStart+4],y2=pos[faceStart+7];
        const ramp=abs(pos[faceStart+2])<=4.01 && abs(pos[faceStart])>=11 && abs(pos[faceStart])<=20 &&
          abs(pos[faceStart+5])<=4.01 && abs(pos[faceStart+8])<=4.01;
        const wall=idx===0 && !ramp && (y!==y1 || y!==y2) && min(y,y1,y2)>=.019;
        const boulder=idx===2 && abs(g-rgb(rock)[1])<.000001;
        if(wall || boulder || (idx===3 && i<rockEnd) || idx===5){
          const lum=v=>.2126*v[0]+.7152*v[1]+.0722*v[2];
          const k=lum(paint)/lum(coldStone);
          paint=coldStone.map(v=>v*k);
        }
      }
      out.array.set(paint,i);
    }
    return out;
  });
}
let activeStudy = '',
  studyKey = Object.hasOwn(schemes, query.get('tone')) ? query.get('tone') : 'A';
let artChroma = 1,
  artValue = 1;
const adjustable = surfaces.map((m) => m.material.clone());
adjustable[0] = groundLit;
adjustable[1] = seaLit;
const grade = { chroma: { value: 1 }, exposure: { value: 1 } };
adjustable.forEach((material, i) => {
  material.onBeforeCompile = (s) => {
    if (i < 2) surfaceShader(s, i === 1);
    Object.assign(s.uniforms, grade);
    s.fragmentShader =
      'uniform float chroma,exposure;\n' +
      s.fragmentShader.replace(
        '#include <opaque_fragment>',
        'outgoingLight=exposure*mix(vec3(dot(outgoingLight,vec3(.2126,.7152,.0722))),outgoingLight,chroma);\n#include <opaque_fragment>',
      );
  };
  material.customProgramCacheKey = () => 'environment-' + i;
});
function paintStudy() {
  const p = schemes[studyKey],
    base = studyKey === 'O';
  if (activeStudy !== studyKey) {
    activeStudy = studyKey;
    const buffers = (variants[studyKey] ??= recolour(p));
    surfaces.forEach((m, i) => m.geometry.setAttribute('color', buffers[i]));
    sun.color.set(p.sun);
    sun.intensity = p.power;
    sun.position.set(...p.dir);
    hemi.color.set(p.sky);
    hemi.groundColor.set(p.bounce);
    hemi.intensity = p.ambient;
    scene.fog.color.set(p.haze);
    stage.style.background = base
      ? htmlSky
      : 'linear-gradient(' + p.skyTop + ', ' + p.haze + ' 50%, ' + (studyRocks?originals.A.water:p.water) + ' 80%)';
    surfaces.forEach((m, i) => (m.material = base ? (i === 4 ? flat : lit) : adjustable[i]));
    uniforms.patchArt.value.set(p.grass || plain);
    uniforms.cloudArt.value = p.cloud || 0;
  }
  uniforms.tArt.value = time;
  grade.chroma.value = artChroma;
  grade.exposure.value = artValue;
  scene.fog.density *= p.density;
  if (!base) grid.material.opacity *= 0.36;
  finishScene();
  document.body.dataset.rendered = studyKey;
}
