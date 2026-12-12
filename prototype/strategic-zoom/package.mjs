// This optional exporter only needs Node.js. The project itself runs under file://.
import { readFileSync, writeFileSync, mkdirSync, copyFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const source = (name) => new URL(name, import.meta.url);
const read = (name) => readFileSync(source(name), 'utf8');
const output = source('../../Builds/StrategicZoom-Design/');
mkdirSync(output, { recursive: true });
copyFileSync(source('../../Assets/RtsDemo/Presentation/Palette.uss'), source('palette.css'));
const html = read('index.html')
  .replace(
    /<link rel="stylesheet" href="([^"]+)"\s*\/?\s*>/g,
    (_, file) => '<style>\n' + read(file) + '\n</style>',
  )
  .replace(
    /<script src="([^"]+)"><\/script>/g,
    (_, file) => '<script>\n' + read(file).replace(/<\/script/gi, '<\\/script') + '\n</script>',
  )
  .replace('</head>', () => '<!--\n' + read('vendor/THREE-LICENSE.txt') + '\n-->\n</head>');
if (/<(?:link|script) [^>]*(?:href|src)=/.test(html)) throw new Error('Unresolved file dependency');
const target = new URL('Twin-Straits.html', output);
writeFileSync(target, html);
console.log(fileURLToPath(target));
const showroom = new URL('Atlas-Lattice.html', output);
writeFileSync(
  showroom,
  html
    .replace('<body>', '<body data-gallery="core">')
    .replace('双海峡 · RTS Demo / 观战原型', '双海峡 · 阵营图鉴'),
);
console.log(fileURLToPath(showroom));
