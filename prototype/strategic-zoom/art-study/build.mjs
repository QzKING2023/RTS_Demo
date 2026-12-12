// Build a separate study without changing the baseline spectator or its palette.
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
const read = (f) => readFileSync(new URL(f, import.meta.url), 'utf8');
import { out, keys, coast, rockStudy } from './round.mjs';
mkdirSync(out, { recursive: true });
function replaceOnce(s, a, b) {
  if (s.split(a).length !== 2) throw Error('Expected one occurrence of ' + a);
  return s.replace(a, () => b);
}
function source(f) {
  let s = read('../' + f);
  if (f === 'hud.js')
    s = replaceOnce(
      s,
      'requestAnimationFrame(frame);',
      "window.addEventListener('load',()=>requestAnimationFrame(frame));",
    );
  if (f === 'world.js') {
    s = replaceOnce(s, 'terrain.build();', 'const terrainMesh=terrain.build();');
    s = replaceOnce(s, 'water.build(lit,', 'const seaMesh=water.build(lit,');
    if (rockStudy) s=replaceOnce(s,'for (let i = 0; i < 6400; i++)','const rockEnd=details.c.length;\nfor (let i = 0; i < 6400; i++)');
  }
  if (f === 'observer.js') s = replaceOnce(s, '  finishScene();', '  paintStudy();');
  return s;
}
const html = read('../index.html')
  .replace(/<title>.*?<\/title>/, '<title>双海峡 · 战场光色实验</title>')
  .replace(/<link rel="stylesheet" href="([^"]+)"\s*\/?\s*>/g, (_, f) => '<style>' + source(f) + '</style>')
  .replace(
    /<script src="([^"]+)"><\/script>/g,
    (_, f) => '<script>' + source(f).replace(/<\/script/gi, '<\\/script') + '</script>',
  )
  .replace('</head>', () => '<!--' + read('../vendor/THREE-LICENSE.txt') + '--></head>')
  .replace(
    '</body>',
    () =>
      '<script>const studyRocks='+rockStudy+',coastStudy=' +
      coast +
      ';\n' +
      read('light.js') +
      '</script>' +
      read('controls.html') +
      '</body>',
  );
writeFileSync(new URL('Live.html', out), html);
if (process.argv.includes('--pack')) {
  const files = {};
  for (const v of [1, 2, 3, 4])
    for (const k of keys) {
      const name = k + v;
      files[name] = 'data:image/jpeg;base64,' + readFileSync(new URL(name + '.jpg', out)).toString('base64');
    }
  writeFileSync(
    new URL('Compare.html', out),
    read('compare.html')
      .replace('FRAMES_PLACEHOLDER', () => JSON.stringify(files))
      .replace('COAST_PLACEHOLDER', String(coast)).replace('ROCK_PLACEHOLDER',String(rockStudy)),
  );
}
