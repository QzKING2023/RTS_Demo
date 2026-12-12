'use strict';
// The inspection camera shares the battlefield's assets, renderer and outline pass.
const gallery = (() => {
  const el = $('#gallery'),
    room = new T.Scene(),
    lens = new T.PerspectiveCamera(32, 1, 0.15, 800);
  const list = [
    // kind, seat, local title, caption, framing centre, distance, azimuth, elevation
    ['factory', 0, '通用母厂', 'Universal Factory', 2.51, 21.8, 0.92, 0.39],
    ['atlas', 0, '重型装甲', 'Heavy Armor', 1.22, 11.05, 0.68, 0.37],
    ['air', 0, '截击机', 'Interceptor', 1.38, 14.2, 0.87, 0.53],
    ['ship', 0, '水面舰', 'Surface Vessel', 1.43, 12.45, 0.68, 0.32],
    ['core', 4, '中央母核', 'Prime Core', 3.79, 22.9, 0.74, 0.26],
    ['relay', 4, '晶格中继桩', 'Lattice Relay', 2.98, 17.3, 0.63, 0.33],
    ['lattice', 4, '悬浮单位', 'Hover Chassis', 1.46, 10.55, 0.64, 0.55],
    ['skimmer', 4, '跨水悬浮单位', 'Sea Skimmer', 1.62, 14.9, 0.61, 0.31],
    ['mother', 5, '母体核心', 'Mother-Mass', 1.28, 14.8, 0.42, 0.38],
    ['amalgam', 5, '融聚子体', 'Amalgam', 0.89, 9.2, 0.56, 0.43],
  ];
  const factions = ['Atlas', 'Lattice', 'Amalgam'];
  const symbols = [
    'M1 2h6v11l4 4V2h3v15l4-4V2h6v14L12.5 24 1 16Z',
    'M12.5 0l3.6 8.9L25 6l-9.3 9.1-3.2 9.9-3.2-9.9L0 6l8.9 2.9Zm0 5.8L11 11.5l1.5 7 1.5-7Z',
    'M22 12A10 10 0 1 1 5.7 4.5c-3 5.8.4 13.2 6.2 13.2s7.6-4.7 6.2-9.8C21 6 22 8 22 12ZM8 8a4 4 0 1 1 8 0 4 4 0 1 1-8 0Z',
  ];
  let active = false,
    selected = 4,
    entry,
    turn,
    pitch,
    factor,
    clockTime = Number(query.get('t') || 0.35),
    running = !query.has('pause'),
    hidden = query.has('clean'),
    pointer,
    previousHidden;
  const cache = new Map();
  const key = new T.DirectionalLight('#fff5e6', 3.05);
  key.position.set(5, 12, 6);
  key.castShadow = true;
  key.shadow.mapSize.set(2048, 2048);
  Object.assign(key.shadow.camera, { left: -6, right: 6, top: 8, bottom: -6, near: 1, far: 36 });
  key.shadow.bias = -0.00115;
  key.shadow.normalBias = 0.001;
  const back = new T.DirectionalLight('#a3d8ff', 3.54);
  back.position.set(-7, 5, -5);
  room.add(key, back, new T.HemisphereLight('#d0e6ff', '#93b7e9', 1.51));
  room.fog = new T.FogExp2('#172231', 0.004);
  // Distant horizon and a light pool behind the sculpture.
  const backdrop = new T.Mesh(
    new T.PlaneGeometry(2, 2),
    new T.ShaderMaterial({
      depthTest: false,
      depthWrite: false,
      vertexShader: `varying vec2 uv0;void main(){uv0=uv;gl_Position=vec4(position.xy,1.,1.);}`,
      fragmentShader: `varying vec2 uv0;void main(){vec2 p=(uv0-vec2(.5,.43))*vec2(1.36,1.5);
     vec3 fog=vec3(.009,.019,.036)+vec3(.052,.086,.142)*exp(-5.*dot(p,p));
     float dither=(fract(52.982*fract(dot(gl_FragCoord.xy,vec2(.06711,.00583))))-.5)*.004;
     gl_FragColor=vec4(fog+dither,1.);}`,
    }),
  );
  backdrop.frustumCulled = false;
  backdrop.renderOrder = -10;
  room.add(backdrop);
  const ground = new T.Mesh(
    new T.PlaneGeometry(200, 200),
    new T.ShaderMaterial({
      transparent: true,
      depthWrite: false,
      uniforms: { tint: { value: new T.Color() }, radius: { value: 3 }, contact: { value: 1 } },
      vertexShader: `varying vec2 p;void main(){p=position.xy;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}`,
      fragmentShader: `varying vec2 p;uniform float radius,contact;uniform vec3 tint;
   float band(float d,float w){return 1.-smoothstep(w,w+max(.002,fwidth(d)),abs(d));}
   void main(){
     vec2 v=p/radius;
     float r=length(v),a=atan(v.y,v.x);
     vec2 lines=abs(fract(v*4.+.5)-.5)/max(fwidth(v*4.),vec2(.001));
     float grid=1.-smoothstep(.08,.65,min(lines.x,lines.y));
     float col=.016+.019*exp(-r*r*.38);
     vec3 light=vec3(.53,.79,1.)*(col+grid*.012);
     float t=fract(a*30.55775+.5)-.5;
     float ticks=band(t,.048)*band(r-1.023,.014);
     float arc=band(r-1.,.0014)+.45*band(r-1.047,.001)+.4*band(r-1.38,.001);
     light+=vec3(.028,.053,.075)*(arc+ticks);
     light+=tint*(band(r-1.,.003)*step(.93,cos(a*4.))*.58+.16*ticks+.026*exp(-r*r*2.));
     light+=(fract(52.982*fract(dot(gl_FragCoord.xy,vec2(.06711,.00583))))-.5)*.004;
     light*=1.-contact*.92*exp(-3.7*r*r);
     gl_FragColor=vec4(light,(1.-smoothstep(1.4,4.6,r))*smoothstep(0.,.12,cameraPosition.y*.4));
   }`,
    }),
  );
  ground.rotation.x = -PI / 2;
  ground.renderOrder = -3;
  room.add(ground);
  // Soft directional cast shadow on the matte floor.
  const floor = new T.Mesh(
    new T.PlaneGeometry(16, 16),
    new T.MeshLambertMaterial({
      color: '#26394e',
      transparent: true,
      opacity: 0.32,
      depthWrite: false,
      map: halo,
    }),
  );
  floor.rotation.x = -PI / 2;
  floor.receiveShadow = true;
  floor.renderOrder = -2;
  room.add(floor);
  const svg = (i) =>
    '<svg width="22" height="22" viewBox="0 0 25 25" fill="currentColor"><path fill-rule="evenodd" d="' +
    symbols[i] +
    '"/></svg>';
  function ui() {
    const [, id, title, en] = list[selected],
      fi = Math.floor(selected / 4);
    const tabs = factions
      .map((f, i) => `<button data-show="${i * 4}" aria-pressed="${i === fi}">${svg(i)}${f}</button>`)
      .join('');
    const choices = list
      .map(([k, s, zh], i) =>
        s !== id
          ? ''
          : `<button data-show="${i}" aria-pressed="${i === selected}"><small>0${1 + (i % 4)}</small>${zh}</button>`,
      )
      .join('');
    el.classList.toggle('minimal', hidden);
    el.style.setProperty('--signal', colors[id]);
    el.innerHTML = `<header><div class="collection"><strong>双海峡</strong><span>/</span> 阵营图鉴</div>
   <nav aria-label="阵营">${tabs}</nav>
   <button data-studio="exit">返回战场 <kbd>Esc</kbd></button></header>
   <footer><div class="identity"><div class="serial">${svg(fi)} ${factions[fi]}　/　0${(selected % 4) + 1}</div>
   <h1>${title}</h1><div class="english">${en}</div></div>
   <div class="instruments"><span>拖动旋转　滚轮缩放</span>
   <button data-studio="reset">复位 <kbd>R</kbd></button>
   <button data-studio="gray" aria-pressed="${mono}">单色 <kbd>G</kbd></button>
   <button data-studio="hide">隐藏 <kbd>H</kbd></button>
   <button data-studio="pause">${running ? '暂停' : '播放'} <kbd>空格</kbd></button></div>
   <nav aria-label="模型">${choices}</nav></footer>`;
  }
  function resetCamera() {
    factor = 1;
    turn = list[selected][6];
    pitch = list[selected][7];
  }
  function show(i) {
    selected = (i + list.length) % list.length;
    const [kind, id] = list[selected];
    if (entry) room.remove(entry.obj);
    if (!cache.has(kind)) {
      const soft = faction[id] === 'amalgam' ? softUnit(kind, id, 0) : null;
      const obj = soft ? soft.body : model(kind === 'skimmer' ? 'ship' : kind, id).clone();
      // Water trails are only present on the battlefield.
      obj.getObjectByName('Wake')?.removeFromParent();
      cache.set(kind, { obj, soft });
    }
    entry = cache.get(kind);
    room.add(entry.obj);
    resetCamera();
    ground.material.uniforms.tint.value.set(colors[id]);
    ground.material.uniforms.radius.value = [4.65, 2.96, 4.36, 3.48, 4.18, 2.78, 3.17, 3.97, 4.32, 2.58][
      selected
    ];
    ground.material.uniforms.contact.value = kind === 'air' ? 0.55 : 1;
    ui();
  }
  function open(name) {
    previousHidden = HUD.hidden;
    HUD.hidden = true;
    active = true;
    el.hidden = false;
    labels.style.visibility = 'hidden';
    stage.classList.add('clean');
    setModelPaint(clockTime, 1);
    show(
      name
        ? Math.max(
            0,
            list.findIndex((v) => v[0] === name),
          )
        : selected,
    );
  }
  function actionStudio(k) {
    if (k === 'exit') {
      if (hidden && !query.has('clean')) hidden = false;
      el.hidden = true;
      active = false;
      pointer = null;
      HUD.hidden = previousHidden;
      stage.classList.toggle('clean', HUD.hidden);
      labels.style.visibility = '';
      refreshHud();
      return;
    }
    if (k === 'reset') return resetCamera();
    if (k === 'gray') {
      mono = !mono;
      stage.classList.toggle('mono', mono);
    }
    if (k === 'pause') running = !running;
    if (k === 'hide') hidden = !hidden;
    ui();
  }
  function draw(dt) {
    if (running) clockTime += dt;
    crystalTime.value = clockTime;
    const [kind, , , , center, dist] = list[selected],
      obj = entry.obj;
    lens.aspect = innerWidth / innerHeight;
    lens.updateProjectionMatrix();
    const r = dist * factor * max(1, 1.19 / lens.aspect);
    lens.position.set(r * cos(pitch) * sin(turn), center + r * sin(pitch), r * cos(pitch) * cos(turn));
    lens.lookAt(0, center, 0);
    if (entry.soft) updateFlow(entry, 600, 1, clockTime);
    else poseParts(entry, clockTime);
    if (kind === 'air') {
      obj.position.y = 1.4 + 0.106 * sin(clockTime * 1.61);
      obj.rotation.x = 0.083 * sin(clockTime);
    }
    if (kind === 'lattice' || kind === 'skimmer') obj.position.y = 0.17 + 0.123 * sin(2 * clockTime);
    if (kind === 'ship') obj.position.y = 0.32 + 0.045 * sin(clockTime * 1.91);
    if (kind === 'atlas') obj.getObjectByName('Atlas FX').rotation.z = 0.075;
    finishScene(room, lens, 0.65);
  }
  el.addEventListener('click', (e) => {
    const b = e.target.closest('button');
    if (!b) return;
    if (b.dataset.show != null) show(+b.dataset.show);
    else actionStudio(b.dataset.studio);
  });
  el.addEventListener(
    'wheel',
    (e) => {
      e.preventDefault();
      factor = clamp(factor * Math.exp(e.deltaY * 0.0008), 0.4, 1.8);
    },
    { passive: false },
  );
  el.oncontextmenu = (e) => e.preventDefault();
  el.onpointerdown = (e) => {
    if (!e.target.closest('button')) {
      el.setPointerCapture(e.pointerId);
      pointer = [e.clientX, e.clientY];
    }
  };
  el.onpointermove = (e) => {
    if (!pointer || !el.hasPointerCapture(e.pointerId)) return;
    turn -= (e.clientX - pointer[0]) * 0.009;
    pitch = clamp(pitch + (e.clientY - pointer[1]) * 0.007, -0.045, 1.55);
    pointer = [e.clientX, e.clientY];
  };
  el.onlostpointercapture = () => (pointer = null);
  function keydown(e) {
    const k = e.key.toLowerCase();
    if (k === 'arrowleft' || k === 'arrowright') {
      e.preventDefault();
      show(selected + (k === 'arrowleft' ? -1 : 1));
      return;
    }
    if (e.repeat) return;
    const key = { escape: 'exit', v: 'exit', r: 'reset', ' ': 'pause', h: 'hide', g: 'gray' }[k];
    if (key) {
      e.preventDefault();
      actionStudio(key);
    }
  }
  return {
    get active() {
      return active;
    },
    open,
    draw,
    keydown,
  };
})();
