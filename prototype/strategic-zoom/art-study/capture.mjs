// Run with a local Playwright installation. No web server required.
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PW_CORE || 'playwright');
const out = new URL('../../../Builds/ArtStudy/', import.meta.url);
const browser = await chromium.launch({
  executablePath: process.env.PW_BROWSER,
  channel: 'chromium',
  args: ['--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'],
});
try {
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
  page.setDefaultTimeout(25000);
  const errors = [];
  page.on('pageerror', (e) => {
    errors.push(e);
    console.error(e);
  });
  page.on('console', (m) => {
    if (m.type() === 'error') {
      errors.push(m.text());
      console.log(m.text());
    }
  });
  await page.goto(new URL('Live.html?capture&pause&t=1.65&tone=O', out).href);
  await page.waitForFunction(() => document.body.dataset.rendered === 'O');
  for (const v of [3, 2, 1, 4]) {
    await page.evaluate((i) => {
      started = false;
      setView(i - 1);
      delete document.body.dataset.rendered;
    }, v);
    for (const k of 'OABC') {
      await page.keyboard.press(k);
      await page.waitForFunction((key) => document.body.dataset.rendered === key, k);
      await page.screenshot({
        path: fileURLToPath(new URL(k + v + '.jpg', out)),
        quality: 94,
        timeout: 25000,
      });
      console.log(k + v);
      if (errors.length) throw Error('Check rendering errors above');
    }
  }
} finally {
  await browser.close();
}
