// Usage: node check-clearance.cjs path/to/Clearance.html
// Optional local verification. Requires playwright-core and Chrome, with no server.
const assert = require("node:assert/strict");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
const { chromium } = require("playwright-core");

async function check(page) {
  const errors = [];
  page.on("pageerror", e => errors.push(String(e)));
  page.on("console", m => { if (m.type() === "error") errors.push(m.text()); });
  await page.goto(pathToFileURL(path.resolve(process.argv[2])).href);
  assert.deepEqual(errors, []);
  const label = selector => page.locator(selector).innerText();
  const settle = () => page.evaluate(() => new Promise(resolve =>
    requestAnimationFrame(() => requestAnimationFrame(() => resolve()))));
  const ids = [111, 113, 123, 124, 102, 115, 116];

  // Distinguish a painted model from transparent RGB data, text and grid lines.
  async function checkView() {
    await settle();
    const stats = await page.evaluate(() => {
      const coverage = [...document.querySelectorAll("canvas")].map(canvas => {
        const { width, height } = canvas;
        const pixels = canvas.getContext("2d").getImageData(0, 0, width, height).data;
        let total = 0;
        for (let i = 0; i < pixels.length; i += 4) {
          if (pixels[i+3] === 255 && pixels[i] > 80 && pixels[i+1] > 80 &&
              pixels[i+2] > 80 && Math.abs(pixels[i] - pixels[i+2]) < 55) total++;
        }
        return total / (width * height);
      });
      return { coverage, overflow: document.documentElement.scrollWidth - innerWidth };
    });
    assert.equal(stats.coverage.length, 2);
    assert.ok(stats.coverage.every(v => v > 0.004), JSON.stringify(stats));
    assert.ok(stats.overflow <= 0, JSON.stringify(stats));
  }

  assert.match(await label("#count"), /7 \/ 7/);
  await page.click("#tilt");
  await page.click("#tight");
  assert.match(await label("#fit"), /不足/);
  assert.doesNotMatch(await label("#count"), /7 \/ 7/);
  await page.click("#reset");
  await page.click("#zero");

  for (const scale of ["designScale", "products"]) {
    await page.selectOption("#scale", scale);
    await settle();
    for (const n of ids) {
      await page.click('#units [data-id="' + n + '"]');
      assert.match(await label("#title"), new RegExp(n));
      assert.match(await label("#fit"), /可容纳/);
      await checkView();
    }
    // Compare browser results from raw vertices with the independent Unity measurements.
    const rows = await page.evaluate(() => data[$("scale").value].map(row => {
      const rest = pose(row);
      let width = 0, height = 0, length = 0, front = 0, rear = 0, samples = 0;
      for (let y = -5; y <= 5; y++) {
        for (let p = -8; p <= 8; p++) {
          $("pitch").value = p;
          $("yaw").value = y;
          const f = pose(row);
          width = Math.max(width, f.width);
          height = Math.max(height, f.height);
          length = Math.max(length, f.length);
          front = Math.max(front, f.length / 2 + f.depth);
          rear = Math.max(rear, f.length / 2 - f.depth);
          samples++;
        }
      }
      $("pitch").value = $("yaw").value = 0;
      const error = Math.max(...[
        rest.width - row.centeredWidth, rest.height - row.height, rest.length - row.length,
        width - row.sweptWidth, height - row.sweptHeight, length - row.sweptLength,
        front - row.sweptFront, rear - row.sweptRear
      ].map(Math.abs));
      return { id: row.id, error, samples };
    }));
    assert.deepEqual(rows.map(row => row.id), ids);
    assert.ok(rows.every(row => row.samples === 187 && row.error < 1e-5), JSON.stringify(rows));
    console.log(scale, rows.reduce((n, row) => n + row.samples, 0), "poses, max error",
      Math.max(...rows.map(row => row.error)));
  }
  await page.selectOption("#scale", "designScale");
  await page.click('#rows [data-id="123"]');
  await page.click("#tilt");
  assert.match(await label("#title"), /123/);
  for (const width of [860, 390]) {
    await page.setViewportSize({ width, height: 890 });
    await checkView();
  }
  assert.deepEqual(errors, []);
}

(async () => {
  assert.ok(process.argv[2], "Supply the generated Clearance.html path");
  const browser = await chromium.launch({ channel: "chrome", headless: true });
  try {
    await check(await browser.newPage({ viewport: { width: 1430, height: 930 } }));
    console.log("Controls, geometry, measurements and responsive layout passed.");
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
