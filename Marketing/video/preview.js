const path = require('path');
const fs = require('fs');
const { chromium } = require(process.env.PW_PATH || 'C:/Users/david/AppData/Roaming/npm/node_modules/@playwright/mcp/node_modules/playwright');

(async () => {
  const times = process.argv.slice(2).map(Number);
  const browser = await chromium.launch({
    headless: true,
    args: ['--force-color-profile=srgb', '--font-render-hinting=none']
  });
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 });
  const url = 'file:///' + path.resolve(__dirname, 'index.html').replace(/\\/g, '/');
  page.on('pageerror', e => console.error('PAGEERROR:', e.message));
  page.on('console', m => { if (m.type() === 'error') console.error('CONSOLE:', m.text()); });
  await page.goto(url, { waitUntil: 'load' });
  await page.evaluate(async () => { await document.fonts.ready; await Promise.all([...document.images].map(i => i.complete ? 1 : new Promise(r => { i.onload = r; i.onerror = r; }))); });
  const out = path.resolve(__dirname, 'preview');
  fs.mkdirSync(out, { recursive: true });
  for (const t of times) {
    await page.evaluate(tt => window.__render(tt), t);
    await page.screenshot({ path: path.join(out, `t${t.toFixed(2)}.png`), caret: 'hide' });
    console.log('shot', t);
  }
  await browser.close();
})();
