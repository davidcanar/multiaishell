const path = require('path');
const fs = require('fs');
const { chromium } = require('C:/Users/david/AppData/Roaming/npm/node_modules/@playwright/mcp/node_modules/playwright');

const FPS = 30;
const DUR = 59.8;
const OUTDIR = path.resolve(__dirname, 'frames');

(async () => {
  const browser = await chromium.launch({
    headless: true,
    args: ['--force-color-profile=srgb', '--font-render-hinting=none', '--disable-lcd-text']
  });
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 });
  page.on('pageerror', e => console.error('PAGEERROR:', e.message));
  page.on('console', m => { if (m.type() === 'error') console.error('CONSOLE:', m.text()); });
  await page.goto('file:///' + path.resolve(__dirname, 'index.html').replace(/\\/g, '/'), { waitUntil: 'load' });
  await page.evaluate(async () => {
    await document.fonts.ready;
    await Promise.all([...document.images].map(i => i.complete ? 1 : new Promise(r => { i.onload = r; i.onerror = r; })));
  });
  fs.mkdirSync(OUTDIR, { recursive: true });

  const client = await page.context().newCDPSession(page);
  const total = Math.round(DUR * FPS);
  const t0 = Date.now();
  for (let i = 0; i < total; i++) {
    const t = i / FPS;
    await page.evaluate(tt => window.__render(tt), t);
    const r = await client.send('Page.captureScreenshot', {
      format: 'jpeg', quality: 96, fromSurface: true, captureBeyondViewport: false
    });
    fs.writeFileSync(path.join(OUTDIR, `f${String(i + 1).padStart(5, '0')}.jpg`), Buffer.from(r.data, 'base64'));
    if ((i + 1) % 150 === 0 || i === total - 1) {
      const el = (Date.now() - t0) / 1000;
      const fps = (i + 1) / el;
      console.log(`${i + 1}/${total}  ${el.toFixed(1)}s  ${fps.toFixed(2)} fps  eta ${((total - i - 1) / fps / 60).toFixed(1)}m`);
    }
  }
  console.log(`DONE ${total} frames in ${((Date.now() - t0) / 1000).toFixed(1)}s`);
  await browser.close();
})();
