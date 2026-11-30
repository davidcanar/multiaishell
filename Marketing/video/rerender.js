const path = require('path');
const fs = require('fs');
const { chromium } = require('C:/Users/david/AppData/Roaming/npm/node_modules/@playwright/mcp/node_modules/playwright');

const FPS = 30;
const OUTDIR = path.resolve(__dirname, 'frames');
// Ranges in seconds, inclusive of the first frame at/after start and the last at/before end.
const RANGES = process.env.RANGES ? JSON.parse(process.env.RANGES) : [
  [3.4, 4.1],
  [8.8, 13.2],
  [16.6, 17.3],
  [23.2, 23.9],
  [29.5, 30.3],
  [40.6, 41.3],
  [52.5, 53.3]
];

(async () => {
  const browser = await chromium.launch({
    headless: true,
    args: ['--force-color-profile=srgb', '--font-render-hinting=none', '--disable-lcd-text']
  });
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 });
  page.on('pageerror', e => console.error('PAGEERROR:', e.message));
  await page.goto('file:///' + path.resolve(__dirname, 'index.html').replace(/\\/g, '/'), { waitUntil: 'load' });
  await page.evaluate(async () => {
    await document.fonts.ready;
    await Promise.all([...document.images].map(i => i.complete ? 1 : new Promise(r => { i.onload = r; i.onerror = r; })));
  });
  fs.mkdirSync(OUTDIR, { recursive: true });
  const client = await page.context().newCDPSession(page);

  const indices = new Set();
  for (const [a, b] of RANGES) {
    const first = Math.floor(a * FPS) + 1;
    const last = Math.ceil(b * FPS);
    for (let i = first; i <= last; i++) indices.add(i);
  }
  const list = [...indices].sort((a, b) => a - b);
  console.log('rerendering', list.length, 'frames');
  const t0 = Date.now();
  for (let k = 0; k < list.length; k++) {
    const frame = list[k];
    const t = (frame - 1) / FPS;
    await page.evaluate(tt => window.__render(tt), t);
    const r = await client.send('Page.captureScreenshot', {
      format: 'jpeg', quality: 96, fromSurface: true, captureBeyondViewport: false
    });
    fs.writeFileSync(path.join(OUTDIR, `f${String(frame).padStart(5, '0')}.jpg`), Buffer.from(r.data, 'base64'));
    if ((k + 1) % 50 === 0) console.log(k + 1, '/', list.length, ((Date.now() - t0) / 1000).toFixed(1) + 's');
  }
  console.log('DONE', list.length, 'frames', ((Date.now() - t0) / 1000).toFixed(1) + 's');
  await browser.close();
})();
