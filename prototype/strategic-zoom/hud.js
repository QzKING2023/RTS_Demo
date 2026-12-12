'use strict';
const glyph = {
  atlas: 'M2 5 6 1h12l4 4v14l-4 4H6l-4-4ZM7 7v10h10V7Zm3 3h4v4h-4Z',
  lattice: 'M12 0 16 8 24 12 16 16 12 24 8 16 0 12 8 8Zm0 7-4 5 4 5 4-5Z',
  amalgam:
    'M12 1c4 0 6 3 6 6 8 2 6 13-2 13-2 5-10 4-11-2C-2 16 0 6 6 6c1-3 3-5 6-5Zm0 7a4 4 0 1 0 0 8 4 4 0 0 0 0-8Z',
  mass: 'M12 1 22 7v11L12 23 2 18V7Zm0 3L6 7.5l6 3.6 6-3.6Zm-7 6v6l5.5 3v-6Zm14 0-5.5 3v6l5.5-3Z',
  power: 'M13 1H7L4 14h6l-1 9L21 9h-7l3-8Z',
  bio: 'M12 0C10 5 4 10 4 15a8 8 0 0 0 16 0c0-5-6-10-8-15Zm-3 14a4 4 0 0 0 4 4v2a6 6 0 0 1-6-6Z',
  core: 'M1 5 7 10 12 2 17 10 23 5 20 18H4Zm3 15h16v2H4Z',
  units: 'M1 8 12 2 23 8 12 14Zm0 4 3-1.5 8 4.5 8-4.5 3 1.5-11 6Zm0 4 3-1.5 8 4.5 8-4.5 3 1.5-11 6Z',
  pause: 'M5 3h5v18H5Zm9 0h5v18h-5Z',
  play: 'M6 2v20l15-10Z',
  chart: 'M2 13h4v9H2Zm8-7h4v16h-4Zm8-4h4v20h-4Z',
  settings: 'M2 5h4V3h4v2h12v2H10v2H6V7H2Zm0 6h12V9h4v2h4v2h-4v2h-4v-2H2Zm0 6h5v-2h4v2h11v2H11v2H7v-2H2Z',
  map: 'M0 21 9 2h5L5 21Zm8 0L17 2h4l-9 19Zm7 0 4-9 5 9Z',
  mono: 'M12 1a11 11 0 1 0 0 22 11 11 0 0 0 0-22Zm0 2.5v17a8.5 8.5 0 0 0 0-17Z',
  hide: 'M1 9V2h7v2H3v5ZM16 2h7v7h-2V4h-5ZM1 15h2v5h5v2H1Zm20 0h2v7h-7v-2h5Z',
  close: 'M4 6 6 4l6 6 6-6 2 2-6 6 6 6-2 2-6-6-6 6-2-2 6-6Z',
};
function icon(k, size = 18) {
  return (
    '<svg width="' +
    size +
    '" height="' +
    size +
    '" viewBox="0 0 24 24" aria-hidden="true"><path fill-rule="evenodd" fill="currentColor" d="' +
    glyph[k] +
    '"/></svg>'
  );
}
const names = { atlas: 'Atlas', lattice: 'Lattice', amalgam: 'Amalgam' };
const statuses = [
  '母厂转产 · 空军 42%',
  '副核在线 · 1 跳',
  '母体分裂 · 3 个囊泡',
  '海军产线 · 建造中',
  '主网在线 · 3 座坞口',
  '母体回收 · 体量增长',
  '物质短缺 · 产速 58%',
  '副核供能 · 主网中断',
];
const mass = [21, 14, 32, 9, 19, 23, -14, 16],
  energy = [118, 64, 2760, 47, 112, 3260, 36, 57];
const units = [462, 375, 526, 349, 428, 519, 302, 265],
  tiers = ['T3', 'T2', 'T3', 'T2', 'T3', 'T3', 'T2', 'T2'];
const feed = [
  [766, 0, '发现空中威胁，母厂转产截击机'],
  [752, 6, '物质短缺，产线降至 58%'],
  [741, 7, '中继失联，转由副核供给算力'],
  [728, 5, '吞噬前线残骸，恢复高阶分裂'],
  [702, 1, '扩张至北岸，部署第二座副核'],
];
const stats = [
  '存活机动单位',
  '物质流入 / s',
  '累计回收物质',
  '能量产出 / s',
  '母体总存量',
  '累计造成伤害',
  '击杀物质价值',
  '战损物质价值',
  '浏览器帧间隔 / ms',
  '在途弹体峰值',
];
const fmt = (n) => n.toLocaleString('en-US'),
  clock = (n) => [Math.floor(n / 60), Math.floor(n % 60)].map((i) => String(i).padStart(2, '0')).join(':');
const HUD = $('#hud'),
  key = (k) => '<kbd>' + k + '</kbd>';
let wasPlaying = 1,
  section = 0,
  metric = 0,
  split = false,
  cursor = null,
  prevSpeed = 1,
  overlay = '',
  frames = [],
  frameStamp,
  second = -1,
  mono = false,
  postMatch = false;
const chartColors = [colors[0], colors[4]];
function button(action, body, title = '', on = false, css = '') {
  return `<button class="${css} ${on ? 'on' : ''}" data-do="${action}" title="${title}" ${title ? 'aria-label="' + title + '"' : ''}>${body}</button>`;
}
function seatCard(i) {
  const k = faction[i],
    bio = k === 'amalgam';
  function res(sym, width, n, col) {
    return `<div class="resource" style="--accent:var(--${col})">${icon(sym, 16)}<div class="track"><i style="width:${width}%"></i></div><b>${n}</b></div>`;
  }
  return `<section style="--seat:${colors[i]}" class="card panel ${i === 6 ? 'stall' : ''} ${postMatch && i > 3 ? 'dead' : ''}">
 <div class="identity hrow">${icon(k, 24)}<span class="id">${seat(i)}</span><strong>${names[k]}</strong><span class="tier">${tiers[i]}</span></div>
 ${res('mass', [76, 53, 85, 44, 64, 72, 6, 58][i], (mass[i] > 0 ? '+' : '') + mass[i] + '/s', mass[i] < 0 ? 'e' : 'm')}
 ${res(bio ? 'bio' : 'power', [55, 74, 52, 83, 78, 61, 34, 40][i], bio ? fmt(energy[i]) : '+' + energy[i] + '/s', bio ? 'soft' : 'e')}
 <div class="status"><i></i>${postMatch && i > 3 ? '核心失守 · 已淘汰' : statuses[i]}</div></section>`;
}
function teamBar(i) {
  const end = postMatch && i;
  return `<div class="team hrow ${i ? 'bravo' : ''}" style="--team:${chartColors[i]}"><strong>${i ? 'BRAVO' : 'ALPHA'}</strong>
 <span title="存活核心">${icon('core')}${end ? 0 : 4}/4</span><span title="机动单位">${icon('units')}${end ? 0 : i ? '1,514' : '1,712'}</span>
 <span title="物质流入每秒">${icon('mass')}${end ? 0 : i ? 368 : 412}/s</span></div>`;
}
const sep = '<span class="vline"></span>',
  views = ['近地', '跟飞', '战术', '全图', '母体'];
function refreshHud() {
  HUD.innerHTML = `<div id="map" class="panel">
 <div class="hrow"><span style="color:var(--a)">${icon('map', 24)}</span><strong>双海峡</strong><small>4v4 · #42</small></div>
 <div class="hrow intel"><span class="small">视野</span>${['ALL', 'ALPHA', 'BRAVO'].map((v, i) => button('intel' + i, i ? v : '全局', '切换观战情报', v === intel)).join('')}</div></div>
 <div id="score" class="panel">${teamBar(0)}<time id="clock">${clock(768 + time)}</time>${teamBar(1)}<div id="balance" ${postMatch ? 'style="background:var(--a)"' : ''}></div></div>
 <div id="play" class="panel">${button('pause', icon(speed ? 'pause' : 'play', 16), '暂停或播放 · 空格')}${[0.5, 1, 2, 4].map((v) => button('rate' + v, v + '×', '播放速度', speed === v)).join('')}${sep}${button('setup', icon('settings', 19), '对局配置与批量预览')}${button('drawer', icon('chart', 17), '战局分析 · Tab', drawer)}</div>
 <div id="perf" class="panel"><div class="hrow"><label>帧间隔</label><output id="fps">—</output><label>P95</label><b id="p95">—</b></div><div class="hrow"><label>单位</label>${postMatch ? '1,712' : '3,226'}<label>弹峰</label>384<label>ECS —</label></div></div>
 <div class="wing" id="alpha">${[0, 1, 2, 3].map(seatCard).join('')}</div><div class="wing" id="bravo">${[4, 5, 6, 7].map(seatCard).join('')}</div>
 <div id="controls" class="panel">${button('replay', key('R') + ' 飞越', '岸边半速重放 · R', shorePass)}${sep}${button('help', key('?') + ' 操作指南')}${sep}${button('hide', icon('hide', 17) + ' 隐藏', '隐藏界面 · H')}</div>
 <div id="camera" class="panel">${views.map((v, i) => button('v' + i, key(i + 1) + v, '切换至' + v, view === i)).join('')}${sep}
 ${button('out', '−', '拉远', false, 'step')}<input type="range" min="15" max="100" value="${Math.round(goal * 100)}" id="range" aria-label="战略缩放">${button('in', '+', '拉近', false, 'step')}<output id="zoom"></output>
 ${sep}${button('mono', icon('mono', 20), '单色剪影 · G', mono, 'icon')}</div>
 <button id="note" class="panel" data-do="gallery"><i></i>阵营图鉴　${key('V')}</button>
 ${drawer ? drawerMarkup() : `<button class="panel" id="event" data-do="drawer">${icon('chart', 18)}<strong>战局分析</strong>${key('Tab')}${sep}<time>12:46</time><b style="color:var(--a)">A1</b>发现空中威胁，母厂转产截击机</button>`}
 ${overlay ? '<div id="overlay"><div class="modal panel">' + modal() + '</div></div>' : ''}`;
  for (const i of [0, 1, 4])
    if (!canSee(i === 4 ? mother : i ? jet : hero)) $('[data-do="v' + i + '"]').disabled = true;
  if (query.has('clean')) {
    HUD.hidden = true;
    stage.classList.add('clean');
  }
  if ($('#plot')) bindChart();
  if ($('#size')) makeSeats();
  second = -1;
}
function drawerMarkup() {
  return `<section id="drawer" class="panel"><header class="hrow"><strong>${postMatch ? 'ALPHA 获胜' : '战局分析'}</strong>
 ${['趋势', '综合交换', '经济', '四域兵力'].map((t, i) => button('tab' + i, t, '', i === section)).join('')}
 <div class="grow"></div>${button('result', postMatch ? '返回观战' : '结算预览')}${sep}${button('drawer', '收起 ' + key('Tab'))}</header>
 <div class="body">${
   section
     ? ledger()
     : `<div class="graph"><div class="hrow"><select id="metric" aria-label="统计指标">${stats.map((s, i) => '<option ' + (metric === i ? 'selected' : '') + '>' + s + '</option>').join('')}</select>
 ${button('split', split ? '8 席分线' : '双队汇总', '切换席位与双队', split)}<output id="readout"></output></div><canvas id="plot"></canvas></div>`
 }
 <aside><strong>AI 教条与事件</strong>${feed.map(([s, i, t], j) => button('event' + j, '<time>' + clock(s) + '</time><b style="color:' + colors[i] + '">' + seat(i) + '</b>' + t)).join('')}</aside></div></section>`;
}
function ledger() {
  const columns = [
    [],
    ['伤害', '护盾拦截', '击杀物质', '损失物质', '交换比'],
    ['总物质', '回收', '转换损耗', '总发电', '停摆 / 退化'],
    ['陆地', '海面', '水下', '空中', '实验级'],
  ];
  return `<div class="scroll"><table><thead><tr><th>${section === 3 ? '建造 / 阵亡 / 击杀' : '席位'}</th>${columns[section].map((s) => '<th>' + s + '</th>').join('')}</tr></thead><tbody>${units
    .map((u, i) => {
      const organic = faction[i] === 'amalgam';
      const row = [
        [],
        [u * 821, u * 104, u * 42, 13951 + i * 371, ((u * 42) / (13951 + i * 371)).toFixed(2)],
        [u * 149, u * 21, u * 7, organic ? '—' : u * 489, organic ? (i % 3) + ' 次' : i * 4 + ' s'],
        [0.52, 0.21, 0.07, 0.2, 0.005].map((f) =>
          [u + 193, 193, 164 + i * 9].map((a) => Math.round(a * f)).join(' / '),
        ),
      ][section];
      return (
        '<tr><td style="color:' +
        colors[i] +
        '">' +
        seat(i) +
        ' ' +
        names[faction[i]] +
        '</td>' +
        row.map((n) => '<td>' + fmt(n) + '</td>').join('') +
        '</tr>'
      );
    })
    .join('')}</tbody></table></div>`;
}
function bindChart() {
  const p = $('#plot');
  p.onpointermove = (e) => {
    const box = p.getBoundingClientRect();
    cursor = clamp((e.clientX - box.left - 42 * uiScale) / (box.width - 56 * uiScale));
    drawChart();
  };
  p.onpointerleave = () => {
    cursor = null;
    drawChart();
  };
  drawChart();
}
function drawChart() {
  const p = $('#plot');
  if (!p) return;
  const w = p.clientWidth,
    h = p.clientHeight;
  p.width = w * 2;
  p.height = h * 2;
  const c = p.getContext('2d');
  c.scale(2, 2);
  c.font = '14px Consolas,monospace';
  const x = (u) => 42 + u * (w - 56),
    y = (v) => h - 26 - v * (h - 42);
  const single = metric >= 8,
    all = split && !single;
  const maximum =
    [2200, 540, 42000, 1900, 4600, 900000, 50000, 50000, 45, 500][metric] / (all && metric !== 4 ? 2.8 : 1);
  const val = (i, t) => {
    if (metric === 8) return frames[Math.max(0, Math.floor(t * (frames.length - 1)))] || 0;
    const base =
      metric === 0
        ? all
          ? units[i]
          : [1712, 1514][i]
        : metric === 1 && !all
          ? [412, 368][i]
          : metric === 9
            ? 384
            : maximum * (0.62 + 0.08 * sin(1.54 * i + 0.61 * metric));
    if (
      (metric === 3 && all && faction[i] === 'amalgam') ||
      (metric === 4 && all && faction[i] !== 'amalgam')
    )
      return 0;
    if ([2, 5, 6, 7, 9].includes(metric)) return base * (0.4 + 0.6 * t);
    return (
      base *
      (0.73 +
        0.27 * t +
        (0.096 * sin(t * 21 + i * 3.5) + 0.037 * sin(t * 63 + i) + 0.022 * cos(127 * t + i)) * (1 - t ** 5))
    );
  };
  for (let i = 0; i <= 4; i++) {
    const v = i / 4;
    c.fillStyle = palette('ui-text-muted');
    c.textAlign = 'right';
    const n = Math.round(maximum * v);
    c.fillText(n >= 10000 ? Math.round(n / 1000) + 'k' : n, 36, y(v) + 4);
    c.fillStyle = palette('ui-border-subtle');
    c.fillRect(42, y(v), w - 56, 1);
    c.textAlign = i === 4 ? 'right' : 'left';
    c.fillStyle = palette('ui-text-muted');
    c.fillText(metric === 8 ? Math.round(v * frames.length) + ' f' : clock(648 + 120 * v), x(v), h - 4);
  }
  if (metric === 8) {
    c.fillStyle = colors[5];
    c.fillRect(42, y(33.3 / maximum), w - 56, 1.5);
  } else
    for (const [s, i] of feed) {
      const xx = x((s - 648) / 120);
      c.fillStyle = colors[i] + '55';
      c.fillRect(xx, 14, 1, h - 40);
      c.fillStyle = colors[i];
      c.fillRect(xx - 3, 10, 7, 7);
    }
  const u = cursor ?? 1;
  let text = '';
  for (let i = 0; i < (single ? 1 : all ? 8 : 2); i++) {
    const col = all ? colors[i] : chartColors[i];
    c.beginPath();
    c.strokeStyle = col;
    c.lineWidth = all ? 1.7 : 2.4;
    for (let j = 0; j <= 120; j++) c.lineTo(x(j / 120), y(clamp(val(i, j / 120) / maximum)));
    c.stroke();
    if (!all) {
      c.lineTo(x(1), y(0));
      c.lineTo(x(0), y(0));
      c.closePath();
      c.fillStyle = col + '15';
      c.fill();
    }
    text +=
      '<span style="color:' +
      col +
      '">' +
      (single ? '' : all ? seat(i) + ' ' : team(i * 4) + ' ') +
      Math.round(val(i, u)) +
      '</span>';
  }
  if (cursor !== null) {
    c.fillStyle = white;
    c.fillRect(x(u), 12, 1.4, h - 38);
  }
  $('#readout').innerHTML = (metric === 8 ? '浏览器　' : clock(648 + u * 120) + '　') + text;
}
function modal() {
  const help = overlay === 'help';
  return `<header class="hrow"><strong>${help ? '观战操作' : '对局配置'}</strong>${button('close', icon('close'), '关闭 · Esc')}</header><section>${
    help
      ? `
 <div class="help"><b>1　2　3　4　5</b><div>近地、跟飞、战术、全图、融聚母体。按 5 近看母体的分流和回收。</div>
 <b>滚轮　/　拖动</b><div>滚轮连续缩放，左键环绕，右键平移。数字键复位。</div>
 <b>空格　/　Tab</b><div>播放或暂停演示，打开或收起战局分析。</div>
 <b>V</b><div>打开阵营图鉴。用左右方向键切换模型，按 Esc 返回战场。</div>
 <b>R</b><div>在岸边半速重放飞机越过陆地和舰船的过程，按 2 接续跟飞。</div>
 <b>G　/　H</b><div>单色检查，隐藏或恢复界面。</div>
 <b>◇　/　□</b><div>蓝色脉冲为声呐，空心方框为雷达。单方视野会隐藏未识别目标。</div>
 <b>战术符号</b><div>尖翼为空中，倒三角为水下。圆形侦察，菱形曲射，方形为前排。下方白点表示科技阶梯。</div>
 <b>原型说明</b><div>编队、战局和复盘为示例。帧间隔来自浏览器，ECS 与 GPU 计时不可用。</div></div>`
      : `
 <div class="hrow"><label>规模<select id="size">${[1, 2, 3, 4].map((v) => '<option ' + (v === 4 ? 'selected' : '') + '>' + v + 'v' + v + '</option>').join('')}</select></label>
 <label>地图种子<input required type="number" id="seed" min="0" max="999999" value="42"></label><label>局数<input required type="number" id="runs" min="1" max="100" value="12"></label></div>
 <div id="seats" class="config"></div><p class="small">仅预览配置及报表样式。示例胜负不代表阵营强弱。</p>
 <div class="hrow"><span class="grow"></span>${button('close', '返回观战')}${button('batch', '预览批量结果', '', false, 'primary')}</div>`
  }</section>`;
}
function makeSeats() {
  const n = $('#size').selectedIndex + 1;
  $('#seats').innerHTML = [0, 4]
    .map(
      (a) =>
        '<div><h3 style="color:' +
        colors[a] +
        '">' +
        team(a) +
        '</h3>' +
        Array.from({ length: n }, (_, j) => {
          let i = a + j;
          return (
            '<div class="hrow"><b style="color:' +
            colors[i] +
            '">' +
            seat(i) +
            '</b><select aria-label="' +
            seat(i) +
            '">' +
            Object.entries(names)
              .map(([k, v]) => '<option ' + (faction[i] === k ? 'selected' : '') + '>' + v + '</option>')
              .join('') +
            '</select></div>'
          );
        }).join('') +
        '</div>',
    )
    .join('');
}
function batch() {
  if (!$('#seed').reportValidity() || !$('#runs').reportValidity()) return;
  const n = clamp(Number($('#runs').value), 1, 100),
    m = Number($('#seed').value),
    a = $$('#seats select').map((s) => s.value);
  const rosters = [a.slice(0, a.length / 2), a.slice(a.length / 2)];
  let wins = {},
    side = [0, 0],
    rows = '';
  for (let i = 0; i < n; i++) {
    const w = (i + m) % 5 < 3 ? 0 : 1,
      left = i % 2;
    side[w === left ? 0 : 1]++;
    rosters.forEach((r, j) =>
      r.forEach((k) => {
        wins[k] ??= [0, 0];
        wins[k][1]++;
        if (w === j) wins[k][0]++;
      }),
    );
    rows +=
      '<tr><td>' +
      (m + i) +
      '</td><td>' +
      team(left * 4) +
      '</td><td>' +
      team(4 * w) +
      '</td><td>' +
      clock(712 + (((m + i) * 79) % 352)) +
      '</td></tr>';
  }
  $('#seats').hidden = true;
  $('#batchResult')?.remove();
  $('#seats').insertAdjacentHTML(
    'afterend',
    '<div id="batchResult"><p>' +
      rosters.map((r) => r.join(' / ')).join('　vs　') +
      '</p><p>出生位胜率　西侧 ' +
      Math.round((side[0] / n) * 100) +
      '%　东侧 ' +
      Math.round((side[1] / n) * 100) +
      '%</p><p>席位胜率　' +
      Object.entries(wins)
        .map(([k, v]) => k + ' ' + Math.round((v[0] / v[1]) * 100) + '%')
        .join('　') +
      '</p><div class="scroll" style="max-height:240px"><table><thead><tr><th>种子</th><th>西侧</th><th>胜方</th><th>时长</th></tr></thead><tbody>' +
      rows +
      '</tbody></table></div></div>',
  );
}
function togglePause() {
  if (speed) {
    prevSpeed = speed;
    speed = 0;
  } else speed = prevSpeed;
}
function action(k) {
  if (k === 'gallery') return gallery.open();
  if (k === 'help' || k === 'setup') overlay = k;
  if (k === 'close') overlay = '';
  if (k === 'batch') {
    batch();
    return;
  }
  if (k === 'pause') togglePause();
  if (k.startsWith('rate')) speed = Number(k.slice(4));
  if (k === 'hide') {
    HUD.hidden = !HUD.hidden;
    stage.classList.toggle('clean', HUD.hidden);
    return;
  }
  if (k === 'replay') {
    time = 0;
    speed = 0.5;
    postMatch = false;
    overlay = '';
    drawer = false;
    intel = 'ALL';
    setView(0);
    shorePass = true;
    refreshHud();
    return;
  }
  if (k === 'mono') {
    mono = !mono;
    stage.classList.toggle('mono', mono);
  }
  if (k === 'drawer') {
    drawer = !drawer;
    cursor = null;
  }
  if (k === 'result') {
    postMatch = !postMatch;
    if (postMatch) {
      if (focus === mother) setView(2);
      wasPlaying = speed;
      speed = 0;
    } else speed = wasPlaying;
  }
  if (postMatch && (['pause', 'drawer'].includes(k) || k.startsWith('rate'))) {
    postMatch = false;
    if (k === 'drawer') speed = wasPlaying;
  }
  if (k === 'in' || k === 'out') magnify(k === 'in' ? 0.075 : -0.075);
  if (k === 'split') split = !split;
  if (k.startsWith('tab')) section = Number(k.slice(3));
  if (k.startsWith('event')) {
    section = 0;
    metric = 0;
    cursor = (feed[Number(k.slice(5))][0] - 648) / 120;
  }
  if (k.startsWith('intel')) {
    setIntel(['ALL', 'ALPHA', 'BRAVO'][Number(k.slice(-1))]);
    return;
  }
  if (/^v[0-4]$/.test(k)) {
    setView(Number(k.slice(1)));
    return;
  }
  refreshHud();
}
HUD.addEventListener('click', (e) => {
  const b = e.target.closest('button');
  if (b) {
    action(b.dataset.do);
    b.blur();
  }
  if (e.target.id === 'overlay') action('close');
});
HUD.addEventListener('input', (e) => {
  if (e.target.id === 'range') magnify(e.target.value / 100 - goal);
  if (e.target.id === 'metric') {
    metric = e.target.selectedIndex;
    drawChart();
  }
  if (e.target.id === 'size' || e.target.id === 'seed' || e.target.id === 'runs') {
    $('#batchResult')?.remove();
    $('#seats').hidden = false;
    if (e.target.id === 'size') makeSeats();
  }
});
window.addEventListener('keydown', (e) => {
  if (e.ctrlKey || e.metaKey || e.altKey) return;
  if (gallery.active) return gallery.keydown(e);
  if (e.key === 'Escape') {
    if (overlay) action('close');
    else if (HUD.hidden) action('hide');
    else if (drawer) action('drawer');
    return;
  }
  if (overlay || e.repeat) return;
  const k = {
    1: 'v0',
    2: 'v1',
    3: 'v2',
    4: 'v3',
    5: 'v4',
    ' ': 'pause',
    tab: 'drawer',
    g: 'mono',
    h: 'hide',
    r: 'replay',
    v: 'gallery',
    '?': 'help',
    '/': 'help',
  }[e.key.toLowerCase()];
  if (k) {
    e.preventDefault();
    if (HUD.hidden && k === 'help') action('hide');
    action(k);
  }
});
function tickHud(ms) {
  if (frameStamp && ms - frameStamp < 1000) {
    frames.push(ms - frameStamp);
    if (frames.length > 180) frames.shift();
  }
  frameStamp = ms;
  $('#zoom').textContent = Math.round(zoom * 100) + '%';
  $('#range').value = Math.round(goal * 100);
  for (let i = 0; i < views.length; i++) $('[data-do="v' + i + '"]').classList.toggle('on', i === view);
  if (Math.floor(ms / 500) === second) return;
  second = Math.floor(ms / 500);
  $('#clock').textContent = clock(768 + time);
  if (frames.length && !query.has('record')) {
    const p = [...frames].sort((a, b) => a - b)[Math.ceil(0.95 * frames.length) - 1];
    $('#fps').textContent = (frames.reduce((s, v) => s + v, 0) / frames.length).toFixed(1) + 'ms';
    $('#p95').textContent = p.toFixed(1);
    $('#p95').style.color = p <= 33.3 ? 'var(--m)' : 'var(--red)';
  }
  if (drawer) drawChart();
}
if (query.has('drawer')) drawer = true;
if (query.has('mono')) {
  mono = true;
  stage.classList.add('mono');
}
refreshHud();
const initialGallery = query.get('gallery') || (!query.has('view') && document.body.dataset.gallery);
if (initialGallery) gallery.open(initialGallery);
requestAnimationFrame(frame);
