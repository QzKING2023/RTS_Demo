// Run with a local Playwright installation. No web server required.
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PW_CORE || 'playwright');
import { out, keys, rockStudy } from './round.mjs';
import {captureModels} from './model-study.mjs';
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
  await page.goto(new URL('Live.html?capture&pause&t=1.65&tone=' + keys[0], out).href);
  await page.waitForFunction((k) => document.body.dataset.rendered === k, keys[0]);
  for (const v of [3, 2, 1, 4]) {
    await page.evaluate((i) => {
      started = false;
      setView(i - 1);
      delete document.body.dataset.rendered;
    }, v);
    for (const k of keys) {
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
  if (rockStudy) await captureModels(browser,out);
} finally {
  await browser.close();
}
