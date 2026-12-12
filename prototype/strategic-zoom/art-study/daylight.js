// A, S and W are fixed colour references. M interpolates their independent vertex-colour deltas.
(() => {
  const panel = $('#tuneArt'),
    nav = $('#study');
  const button = document.createElement('button');
  button.title = '切换 Atlas 与 Amalgam 的材质试样，保留 Lattice 作为参照';
  button.id = 'finishSwitch';
  $('#hudArt').before(button);
  function setFinish(v) {
    studyFinish.value = v;
    button.setAttribute('aria-pressed', !!v);
    button.textContent = v ? '试验材质' : '原材质';
  }
  setFinish(0);
  button.onclick = () => setFinish(1 - studyFinish.value);
  const link = document.createElement('a');
  link.href = 'Models.html';
  link.textContent = '三阵营对照 ↗';
  button.after(link);
  const sliders = [];
  for (const name of ['岩石冷调', '海水冷调']) {
    const field = document.createElement('label');
    field.innerHTML = name + '<input type="range" min="0" max="100" value="100"><output>100%</output>';
    panel.append(field);
    sliders.push(field.querySelector('input'));
  }
  let mixed;
  function blend() {
    for (const key of 'ASW') variants[key] ??= recolour(schemes[key]);
    mixed ??= variants.A.map((a) => a.clone());
    const [s, w] = sliders.map((n) => n.value / 100);
    mixed.forEach((buffer, i) => {
      const a = variants.A[i].array,
        stone = variants.S[i].array,
        water = variants.W[i].array;
      for (let j = 0; j < a.length; j++)
        buffer.array[j] = a[j] + (stone[j] - a[j]) * s + (water[j] - a[j]) * w;
      buffer.needsUpdate = true;
    });
    variants.M = mixed;
    activeStudy = '';
  }
  function update() {
    for (const field of sliders) field.parentElement.style.display = studyKey === 'M' ? 'flex' : 'none';
    balanced.style.display = studyKey === 'M' ? 'block' : 'none';
  }
  for (const n of sliders) n.addEventListener('input', blend);
  const balanced = document.createElement('button');
  balanced.textContent = '试用 50% 冷岩 · 65% 冷海';
  balanced.style.cssText = 'color:#bcece6;font-size:14px;margin:6px auto 0';
  panel.append(balanced);
  function balance() {
    sliders.forEach((n, i) => {
      n.value = i ? 65 : 50;
      n.nextElementSibling.value = n.value + '%';
    });
    blend();
  }
  balanced.onclick = balance;
  if (query.has('balance')) balance();
  const approved = document.createElement('button');
  approved.textContent = '已选方案 · 50% 冷岩 / 100% 冷海 / 试验材质';
  approved.style.cssText = balanced.style.cssText;
  panel.append(approved);
  function applySelection() {
    if (studyKey !== 'M') $('[data-tone="M"]').click();
    const fields = panel.querySelectorAll('input');
    [100, 110, 50, 100].forEach((v, i) => (fields[i].value = v));
    fields[0].dispatchEvent(new Event('input', { bubbles: true }));
    blend();
    setFinish(1);
  }
  approved.onclick = applySelection;
  if (query.has('selected') || query.has('industrial')) applySelection();
  if (query.has('industrial')) {
    const switches = entities.filter((e) => e.kind === 'atlas').map((e) => mountIndustrial(e.obj, e.id));
    const swap = document.createElement('button');
    let redesigned = false;
    swap.onclick = () => {
      redesigned = !redesigned;
      switches.forEach((f) => f(redesigned));
      swap.textContent = redesigned ? 'Atlas · 工业试样' : 'Atlas · 原版';
      swap.setAttribute('aria-pressed', redesigned);
    };
    link.href = 'Atlas.html';
    link.textContent = '造型对照 ↗';
    link.before(swap);
    swap.click();
  }
  $('#zeroArt').addEventListener('click', () => {
    if (query.has('selected') || query.has('industrial')) return applySelection();
    if (studyKey !== 'M') return;
    for (const n of sliders) {
      n.value = 100;
      n.nextElementSibling.value = '100%';
    }
    blend();
    setFinish(0);
  });
  nav.addEventListener('click', update);
  new MutationObserver(update).observe(nav, {
    subtree: true,
    attributes: true,
    attributeFilter: ['aria-pressed'],
  });
  update();
})();
