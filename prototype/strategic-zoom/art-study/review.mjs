// Extend an existing --rock export. Leave the original exports and Unity assets alone.
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
const input = new URL('../../../Builds/RockStudy/', import.meta.url);
const output = new URL('../DaylightReview/', input);
mkdirSync(output, { recursive: true });
const read = (f, base = import.meta.url) => readFileSync(new URL(f, base), 'utf8');
function inject(s, key, value) {
  if (s.split(key).length !== 2) throw Error('Expected one ' + key);
  return s.replace(key, () => value);
}
const live = read('Live.html', input);
const finish = '<script>' + read('finish.js') + '\n' + read('industrial.js') + '</script>';
const stage = inject(live, '</body>', finish + '<script>' + read('daylight.js') + '</script></body>');
writeFileSync(new URL('Live.html', output), stage);
writeFileSync(
  new URL('Balance.html', output),
  `<!doctype html><meta charset="utf-8"><title>双海峡 · 晴日海岸</title>
<a href="Live.html?tone=M&amp;balance&amp;pause&amp;view=3&amp;t=1.65">打开晴日海岸</a>
<script>location.replace(document.links[0].href)</script>`,
);
const room = inject(live, "window.addEventListener('load',()=>requestAnimationFrame(frame));", '');
for (const [file, flag] of [
  ['Selected', 'selected'],
  ['Industrial', 'industrial'],
]) {
  writeFileSync(
    new URL(file + '.html', output),
    `<!doctype html><meta charset="utf-8"><title>双海峡 · 晴日海岸</title>
  <a href="Live.html?tone=M&amp;${flag}&amp;pause&amp;view=3&amp;t=1.65">打开晴日海岸</a>
  <script>location.replace(document.links[0].href)</script>`,
  );
}
writeFileSync(
  new URL('Atlas.html', output),
  inject(
    room,
    '</body>',
    finish + '<script>const atlasReview=true;</script>' + read('studio.html') + '</body>',
  ).replace('<title>双海峡 · 战场光色实验', '<title>Atlas · 工业造型评审'),
);
writeFileSync(
  new URL('Models.html', output),
  inject(
    room,
    '</body>',
    finish + '<script>const atlasReview=false;</script>' + read('studio.html') + '</body>',
  ).replace('<title>双海峡 · 战场光色实验', '<title>双海峡 · 阵营造型对照'),
);
const board = read('Compare.html', input);
writeFileSync(
  new URL('Compare.html', output),
  inject(board, '<a id="live"', '<a href="Models.html">阵营造型 ↗</a><a id="live"'),
);
