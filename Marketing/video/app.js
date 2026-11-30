/* =====================================================================
   MultiAI Shell â€” 60 second motion piece
   Every frame is a pure function of t (seconds). No CSS animations.
   ===================================================================== */

const $ = (s, r = document) => r.querySelector(s);
const $$ = (s, r = document) => [...r.querySelectorAll(s)];
const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x));
const lerp = (a, b, t) => a + (b - a) * t;
const P = (t, a, b) => clamp((t - a) / (b - a));
const smooth = x => x * x * (3 - 2 * x);
const easeOut = x => 1 - Math.pow(1 - x, 3);
const easeOutExpo = x => (x >= 1 ? 1 : 1 - Math.pow(2, -10 * x));
const easeInOut = x => (x < 0.5 ? 4 * x * x * x : 1 - Math.pow(-2 * x + 2, 3) / 2);

const BOUNDARIES = [3.75, 12.75, 16.95, 23.55, 29.9, 40.95, 52.9];
const DURATION = 59.8;

/* ------------------------------------------------------------------ */
/*  icons                                                              */
/* ------------------------------------------------------------------ */
const ICONS = {
  grid: '<rect x="3" y="3" width="7" height="7" rx="1.6"/><rect x="14" y="3" width="7" height="7" rx="1.6"/><rect x="3" y="14" width="7" height="7" rx="1.6"/><rect x="14" y="14" width="7" height="7" rx="1.6"/>',
  folder: '<path d="M3 6.5A2.5 2.5 0 0 1 5.5 4h3.2l2 2h7.8A2.5 2.5 0 0 1 21 8.5v8A2.5 2.5 0 0 1 18.5 19h-13A2.5 2.5 0 0 1 3 16.5z"/>',
  terminal: '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="m7 9 3 3-3 3"/><path d="M13 15h4"/>',
  mic: '<rect x="9" y="3" width="6" height="11" rx="3"/><path d="M6 11a6 6 0 0 0 12 0"/><path d="M12 17v4"/><path d="M9 21h6"/>',
  star: '<path d="m12 3 2.7 5.9 6.3.7-4.7 4.4 1.3 6.3-5.6-3.2-5.6 3.2 1.3-6.3L3 9.6l6.3-.7z"/>',
  broadcast: '<circle cx="12" cy="12" r="2.2"/><path d="M7.5 7.5a6.4 6.4 0 0 0 0 9M16.5 7.5a6.4 6.4 0 0 1 0 9"/><path d="M4.5 4.5a10 10 0 0 0 0 15M19.5 4.5a10 10 0 0 1 0 15"/>',
  image: '<rect x="3" y="4" width="18" height="16" rx="2"/><circle cx="8.5" cy="9" r="1.6"/><path d="m4 17 5-5 4 4 3-3 4 4"/>',
  download: '<path d="M12 4v11"/><path d="m7 11 5 5 5-5"/><path d="M4 20h16"/>',
  check: '<path d="m4 12.5 5 5L20 6.5"/>',
  lock: '<rect x="5" y="10" width="14" height="10" rx="2"/><path d="M8 10V7a4 4 0 0 1 8 0v3"/>',
  update: '<path d="M20 8a8 8 0 1 0 1 6"/><path d="M20 3v5h-5"/>',
  box: '<path d="m12 3 8 4.5v9L12 21l-8-4.5v-9z"/><path d="m4 7.5 8 4.5 8-4.5"/><path d="M12 12v9"/>',
  palette: '<circle cx="12" cy="12" r="9"/><circle cx="8" cy="9" r="1.1"/><circle cx="12" cy="7.5" r="1.1"/><circle cx="16" cy="9.5" r="1.1"/><path d="M12 21a4 4 0 0 1 0-8h1.5"/>',
  search: '<circle cx="11" cy="11" r="6.5"/><path d="m16 16 4.5 4.5"/>',
  play: '<path d="M7 4.5v15l13-7.5z"/>',
  stop: '<rect x="6" y="6" width="12" height="12" rx="1"/>',
  tabs: '<rect x="4" y="4" width="16" height="16" rx="2"/><path d="M4 9h16"/>',
  maximize: '<path d="M4 9V4h5"/><path d="M20 15v5h-5"/><path d="M4 4 10 10"/><path d="M20 20l-6-6"/>',
  escape: '<path d="M9 5 4 12l5 7"/><path d="M4 12h13a4 4 0 0 0 0-8h-1"/>',
  copy: '<rect x="8" y="8" width="12" height="12" rx="2"/><path d="M16 8V6a2 2 0 0 0-2-2H6a2 2 0 0 0-2 2v8a2 2 0 0 0 2 2h2"/>',
  pin: '<path d="M9 4h6l-1 6 3 3H7l3-3z"/><path d="M12 13v7"/>',
  plus: '<path d="M12 5v14"/><path d="M5 12h14"/>',
  keyboard: '<rect x="2.5" y="6" width="19" height="12" rx="2"/><path d="M6 10h.01M9 10h.01M12 10h.01M15 10h.01M18 10h.01M7 14h10"/>',
  windows: '<rect x="3" y="3" width="8" height="8"/><rect x="13" y="3" width="8" height="8"/><rect x="3" y="13" width="8" height="8"/><rect x="13" y="13" width="8" height="8"/>',
  restore: '<path d="M4 10a8 8 0 1 1 2 7"/><path d="M4 4v6h6"/><path d="M12 8v4l3 2"/>',
  detach: '<rect x="3" y="5" width="13" height="10" rx="1.5"/><path d="M8 19h10a2 2 0 0 0 2-2V9"/>',
  chevron: '<path d="m6 9 6 6 6-6"/>',
  close: '<path d="m6 6 12 12"/><path d="m18 6-12 12"/>'
};
function icon(name, size = 18, sw = 1.7) {
  return `<svg width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="${sw}" stroke-linecap="round" stroke-linejoin="round">${ICONS[name] || ''}</svg>`;
}
function hydrateIcons() {
  $$('[data-icon]').forEach(el => {
    const s = Number(el.dataset.size || 18);
    el.innerHTML = icon(el.dataset.icon, s, s > 30 ? 1.5 : 1.7);
  });
}

/* ------------------------------------------------------------------ */
/*  deterministic random                                               */
/* ------------------------------------------------------------------ */
function mulberry32(a) {
  return function () {
    a |= 0; a = (a + 0x6D2B79F5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/* ------------------------------------------------------------------ */
/*  helpers                                                            */
/* ------------------------------------------------------------------ */
function esc(s) {
  return s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
}
function lineHTML(s) {
  if (s.startsWith('\u276F')) return `<span class="pr">\u276F</span>${esc(s.slice(1))}`;
  if (s.startsWith('\u2713')) return `<span class="ok">\u2713</span>${esc(s.slice(1))}`;
  if (s.startsWith('\u270E')) return `<span class="warn">\u270E</span>${esc(s.slice(1))}`;
  if (s.startsWith('\u25CF')) return `<span class="dim">${esc(s)}</span>`;
  return esc(s);
}
function termHTML(lines, base, step) {
  return lines.map((s, i) =>
    `<div class="tline" data-start="${(base + i * step).toFixed(3)}" data-dur="${(0.26 + Math.min(0.2, s.length * 0.004)).toFixed(3)}">${lineHTML(s)}</div>`
  ).join('');
}
function mask(el, p, dist = 112) {
  if (!el) return;
  const s = el.querySelector('span');
  if (!s) return;
  s.style.transform = `translate3d(0,${((1 - p) * dist).toFixed(2)}%,0)`;
  s.style.opacity = p > 0.001 ? 1 : 0;
}
function shine(el, t, start, dur) {
  if (!el) return;
  const sh = el.querySelector('.shine');
  if (!sh) return;
  const p = P(t, start, start + dur);
  if (p <= 0 || p >= 1) { sh.style.opacity = 0; return; }
  sh.style.opacity = (Math.sin(p * Math.PI) * 0.5).toFixed(3);
  sh.style.transform = `rotate(14deg) translateX(${lerp(-420, 1500, p)}px)`;
}
function setOp(el, o) { if (el) el.style.opacity = o; }

/* ------------------------------------------------------------------ */
/*  window builder                                                     */
/* ------------------------------------------------------------------ */
const T = {
  api: { name: 'api', folder: 'D:\\acme\\api', shell: 'cmd', accent: '#4ec9b0', live: true, lines: ['\u276F opencode', 'model \u00B7 claude-sonnet', '\u25CF read src/api/routes.ts', '\u25CF read src/api/auth.ts', '\u270E edit src/api/auth.ts', '+ 18  \u2212 6', '\u2713 3 files changed', '\u276F dotnet test', '\u2713 42 passed   0 failed'] },
  frontend: { name: 'frontend', folder: 'D:\\acme\\web', shell: 'PowerShell', accent: '#4b8fd6', live: true, lines: ['\u276F claude', '\u25CF plan: rebuild dashboard', '  \u251C layout shell', '  \u251C charts + empty states', '  \u2514 keyboard navigation', '\u270E src/components/Chart.tsx', '\u2713 typecheck passed', '\u276F npm run dev', 'ready on localhost:5173'] },
  cli: { name: 'cli', folder: 'D:\\acme\\tools', shell: 'cmd', accent: '#9b7bf0', live: true, lines: ['\u276F pi', '\u25CF task: add retry logic', '\u25CF read src/fetch.ts', '\u270E exponential backoff', '\u270E jitter + timeout', '\u2713 6 tests passed', '\u276F git status', 'clean \u00B7 2 commits ahead'] },
  infra: { name: 'infra', folder: 'D:\\acme\\infra', shell: 'WSL', accent: '#e5c07b', live: true, lines: ['\u276F node', '\u25CF deploy preview', '  \u2713 build        12.4s', '  \u2713 upload assets   9s', '  \u2713 health check', '\u25CF watching for changes', 'ready \u00B7 preview.acme.dev'] },
  tests: { name: 'tests', folder: 'D:\\acme\\api', shell: 'cmd', accent: '#4ec9b0', live: true, lines: ['\u276F opencode', '\u25CF run integration suite', '\u2713 128 passed', '\u2713 coverage 94%', '\u25CF watching'] },
  docs: { name: 'docs', folder: 'D:\\acme\\docs', shell: 'PowerShell', accent: '#4b8fd6', live: true, lines: ['\u276F claude', '\u25CF rewrite API reference', '\u270E 12 pages', '\u2713 links checked'] },
  mobile: { name: 'mobile', folder: 'D:\\acme\\app', shell: 'cmd', accent: '#9b7bf0', live: true, lines: ['\u276F pi', '\u25CF fix deep links', '\u270E router.ts', '\u2713 9 tests'] },
  data: { name: 'data', folder: 'D:\\acme\\etl', shell: 'WSL', accent: '#e5c07b', live: true, lines: ['\u276F node', '\u25CF backfill 30 days', '\u2713 1.2M rows', '\u25CF idle'] },
  worker: { name: 'worker', folder: 'D:\\acme\\queue', shell: 'cmd', accent: '#ef7f6a', live: true, lines: ['\u276F opencode', '\u25CF scale consumers', '\u2713 8 workers online'] }
};

function toolbarHTML(cfg) {
  const { grid = 2, tabActive = false, agent = 'opencode' } = cfg;
  return `<div class="win-bar">
    <div class="brand"><img src="assets/logo.png" alt=""><span>MultiAI</span></div>
    <div class="tbtn primary">+ New Window</div>
    <div class="glabel">Grid:</div>
    <div class="num" data-g>${grid}</div><div class="num" data-g>${grid}</div>
    <div class="tbtn">Apply</div>
    <div class="seg"><div class="thumb" style="transform:translateX(${tabActive ? 86 : 0}px)"></div><span class="${tabActive ? '' : 'on'}">Tiles</span><span class="${tabActive ? 'on' : ''}">Tabs</span></div>
    <div class="spacer"></div>
    <div class="dd">${icon('grid', 14)}<span>${agent}</span><span class="chev">\u25BE</span></div>
    <div class="tbtn launch">${icon('play', 11)}Launch All</div>
    <div class="tbtn stop">${icon('stop', 10)}Stop All</div>
    <div class="wctl"><i>\u2014</i><i>\u25A2</i><i class="x">\u2715</i></div>
  </div>`;
}

function tileHTML(ts, i, base, grid) {
  const step = grid === 3 ? 0.16 : 0.22;
  return `<div class="tile" data-i="${i}">
    <div class="tile-head">
      <div class="statusdot ${ts.live ? 'live' : 'idle'}"></div>
      <div class="sname">${esc(ts.name)}</div>
      <div class="path">${esc(ts.folder)}</div>
      <div class="shellsel">${esc(ts.shell)}</div>
      <div class="iconbtn">${icon('folder', 13)}</div>
      <div class="iconbtn hide3">${icon('terminal', 13)}</div>
      <div class="iconbtn hide3">${icon('detach', 13)}</div>
      <div class="runbtn">${icon('play', 9)}</div>
      <div class="stopbtn">${icon('stop', 9)}</div>
      <div class="closebtn">\u2715</div>
    </div>
    <div class="term">${termHTML(ts.lines, base, step)}</div>
  </div>`;
}

function railHTML(selected = 0) {
  const items = [['api', 'live'], ['frontend', 'live'], ['cli', 'live'], ['infra', 'idle']];
  return `<div class="rail">${items.map(([n, st], i) =>
    `<div class="ritem ${i === selected ? 'sel' : ''}"><span class="statusdot ${st}"></span>${n}</div>`
  ).join('')}</div>`;
}

function windowHTML(cfg) {
  const { mode = 'tiles', grid = 2, tiles = [], tabActive = false, selected = 0, base = 4.3, consoleLines = null, showTilesLayer = false } = cfg;
  const tilesArr = tiles.length ? tiles : [T.api, T.frontend, T.cli, T.infra];
  const tileGrid = `<div class="tiles g${grid}">${tilesArr.map((ts, i) => tileHTML(ts, i, base + i * 0.16, grid)).join('')}</div>`;
  let body = '';
  if (mode === 'tabs') {
    const cl = consoleLines || ['\u276F opencode', '\u25CF read 14 files', '\u25CF edit src/api/auth.ts', '+ 62  \u2212 18', '\u25CF run dotnet test', '\u2713 42 passed   0 failed', '\u25CF watching for changes'];
    body = `<div class="tabs-wrap"><div class="console-main"><div class="term">${termHTML(cl, base + 0.15, 0.24)}</div></div>${railHTML(selected)}</div>`;
    if (showTilesLayer) body += `<div class="tiles g2" style="opacity:0" data-tiles-layer>${[T.api, T.frontend, T.cli, T.infra].map((ts, i) => tileHTML(ts, i, base + 0.5 + i * 0.16, 2)).join('')}</div>`;
  } else if (mode === 'both') {
    const cl = consoleLines || [];
    body = `<div class="tiles g2" data-tiles-layer>${[T.api, T.frontend, T.cli, T.infra].map((ts, i) => tileHTML(ts, i, base + i * 0.16, 2)).join('')}</div>`;
    body += `<div class="tabs-wrap" style="opacity:0" data-tabs-layer><div class="console-main"><div class="term">${termHTML(cl, base + 0.15, 0.24)}</div></div>${railHTML(selected)}</div>`;
  } else {
    body = tileGrid;
    if (cfg.extraGrid3) body += `<div class="tiles g3" style="opacity:0" data-grid3>${cfg.extraGrid3.map((ts, i) => tileHTML(ts, i, 8.8 + i * 0.1, 3)).join('')}</div>`;
  }
  return toolbarHTML({ grid, tabActive }) + `<div class="win-body">${body}</div>`;
}

/* ------------------------------------------------------------------ */
/*  setup                                                              */
/* ------------------------------------------------------------------ */
function setup() {
  hydrateIcons();

  // scene 1 ghost tiles enter from different angles
  // scene 2 â€” 2x2 grid that grows to 3x3
  $('#s2-win').innerHTML = windowHTML({
    mode: 'tiles', grid: 2, base: 4.2, tiles: [T.api, T.frontend, T.cli, T.infra],
    extraGrid3: [T.api, T.frontend, T.cli, T.infra, T.tests, T.docs, T.mobile, T.data, T.worker]  });
  const swapFlash = document.createElement('div');
  swapFlash.className = 'swapflash';
  $('#s2-win').appendChild(swapFlash);

  // scene 3 â€” tiles that flip to tabs
  $('#s3-win').innerHTML = windowHTML({
    mode: 'both', grid: 2, base: 13.35, selected: 0,
    consoleLines: ['\u276F opencode', '\u25CF read 14 files', '\u25CF edit src/api/auth.ts', '+ 62  \u2212 18', '\u25CF run dotnet test', '\u2713 42 passed   0 failed', '\u25CF watching for changes', '\u25CF 3 sessions still running', '\u25CF api    frontend    cli    infra']
  });

  // scene 4 â€” dimmed background window
  $('#s4-win').innerHTML = windowHTML({ mode: 'tiles', grid: 2, base: 16.5, tiles: [T.api, T.frontend, T.cli, T.infra] });

  // scene 5 â€” focus + palette
  $('#s5-win').innerHTML = windowHTML({ mode: 'tiles', grid: 2, base: 22.55, tiles: [T.api, T.frontend, T.cli, T.infra] });

  // particles
  const rnd = mulberry32(20261130);
  const pw = $('#particles');
  for (let i = 0; i < 44; i++) {
    const d = document.createElement('div');
    d.className = 'particle';
    const x = rnd() * 1920, y = rnd() * 1080, s = 1 + rnd() * 2.4;
    d.style.width = d.style.height = s.toFixed(1) + 'px';
    d.style.left = x.toFixed(0) + 'px';
    d.style.top = y.toFixed(0) + 'px';
    d.dataset.x = x; d.dataset.y = y;
    d.dataset.sp = (6 + rnd() * 18).toFixed(2);
    d.dataset.ph = (rnd() * 6.28).toFixed(3);
    d.dataset.base = (0.10 + rnd() * 0.35).toFixed(3);
    pw.appendChild(d);
  }

  // shine overlays
  $$('.mask').forEach(m => {
    const i = document.createElement('i');
    i.className = 'shine';
    m.appendChild(i);
  });

  // scene 6 â€” mini terminals
  const minis = [
    ['api', 'opencode', T.api.lines.slice(0, 2), 31.6],
    ['frontend', 'claude', T.frontend.lines.slice(0, 2), 31.68],
    ['cli', 'pi', T.cli.lines.slice(0, 2), 31.76],
    ['infra', 'node', T.infra.lines.slice(0, 2), 31.84]
  ];
  $('#b6-minis').innerHTML = minis.map(([n, a, lines, echo], i) => {
    const x = 180 + i * 396;
    return `<div class="miniterm" style="left:${x}px;top:560px" data-mini="${i}">
      <div class="mh"><span class="statusdot live" style="width:7px;height:7px"></span>${n}<span style="margin-left:auto;color:#8a8a8a;font-size:10px">${a}</span></div>
      <div class="mb">${lines.map((s, k) => `<div class="tline" data-start="${(30.35 + i * 0.12 + k * 0.2).toFixed(2)}" data-dur="0.24">${lineHTML(s)}</div>`).join('')}
      <div class="tline" data-start="${echo}" data-dur="0.3" data-echo="1"><span class="pr">\u276F</span> run the tests</div>
      <div class="tline" data-start="${(echo + 0.55).toFixed(2)}" data-dur="0.3" data-echo="1"><span class="ok">\u2713</span> sent</div>
      </div></div>`;
  }).join('');

  // scene 6 â€” ripples
  $('#s6-ripples').innerHTML = [0, 1, 2].map(() => '<div class="ripple"></div>').join('');

  // scene 6 â€” waveform
  const wrnd = mulberry32(77);
  const wave = $('#b6-wave');
  for (let i = 0; i < 46; i++) {
    const b = document.createElement('i');
    b.dataset.h = (0.25 + wrnd() * 0.75).toFixed(3);
    b.dataset.ph = (wrnd() * 6.28).toFixed(3);
    wave.appendChild(b);
  }

  // scene 7 â€” update ring
  // scene 8 â€” outro grid
  const og = $('#outro-grid');
  for (let i = 0; i < 16; i++) {
    const d = document.createElement('div');
    d.className = 'otile';
    d.dataset.i = i;
    og.appendChild(d);
  }

  // focus clone
  const win = $('#s5-win');
  const body = $('.win-body', win);
  const src = $('.tiles .tile[data-i="1"]', win);
  if (src && body) {
    const clone = src.cloneNode(true);
    clone.classList.add('focus-clone');
    clone.removeAttribute('data-i');
    clone.dataset.fx = '1';
    body.appendChild(clone);
    const dims = {
      x: 3 + src.offsetLeft,
      y: 3 + src.offsetTop,
      w: src.offsetWidth,
      h: src.offsetHeight,
      bx: 0, by: 0,
      bw: body.clientWidth,
      bh: body.clientHeight
    };
    clone.style.left = dims.x + 'px';
    clone.style.top = dims.y + 'px';
    clone.style.width = dims.w + 'px';
    clone.style.height = dims.h + 'px';
    clone.style.zIndex = 20;
    window.__focus = dims;
    window.__clone = clone;
  }

  // base positions for ghost tiles
  window.__ghosts = [
    { el: $('.ghost.g1'), x: -46, y: 26, r: -6 },
    { el: $('.ghost.g2'), x: 42, y: 18, r: 5 },
    { el: $('.ghost.g3'), x: -34, y: -22, r: 4 },
    { el: $('.ghost.g4'), x: 38, y: -18, r: -5 }
  ];
}

/* ------------------------------------------------------------------ */
/*  background                                                         */
/* ------------------------------------------------------------------ */
function renderBG(t) {
  const au1 = $('#au1'), au2 = $('#au2'), au3 = $('#au3');
  au1.style.transform = `translate(${Math.sin(t * 0.13) * 40}px, ${Math.cos(t * 0.11) * 30}px) scale(${1 + 0.03 * Math.sin(t * 0.2)})`;
  au2.style.transform = `translate(${Math.cos(t * 0.10 + 1) * 55}px, ${Math.sin(t * 0.14) * 36}px) scale(${1 + 0.04 * Math.sin(t * 0.17 + 2)})`;
  au3.style.transform = `translate(${Math.sin(t * 0.08 + 3) * 46}px, ${Math.cos(t * 0.12 + 1) * 26}px) scale(${1 + 0.03 * Math.cos(t * 0.22)})`;
  $('#gridbg').style.transform = `translateY(${((t * 3.2) % 88).toFixed(2)}px)`;
  $('#gridfine').style.transform = `translateY(${((t * 1.6) % 22).toFixed(2)}px)`;
  $('#floor').style.opacity = (0.22 + 0.05 * Math.sin(t * 0.5)).toFixed(3);
  $('#toplight').style.opacity = (0.65 + 0.25 * Math.sin(t * 0.35)).toFixed(3);

  const shards = [
    ['#shA', -30 + Math.sin(t * 0.18) * 8, 46 + Math.cos(t * 0.15) * 6, -7],
    ['#shB', 26 + Math.cos(t * 0.14) * 7, 30 + Math.sin(t * 0.17) * 8, 6],
    ['#shC', -22 + Math.sin(t * 0.12 + 1) * 9, 20 + Math.cos(t * 0.19 + 1) * 7, -4],
    ['#shD', 18 + Math.cos(t * 0.16 + 2) * 6, 16 + Math.sin(t * 0.13 + 2) * 6, 5]
  ];
  for (const [sel, x, y, r] of shards) {
    const el = $(sel);
    if (el) el.style.transform = `translate(${x.toFixed(1)}px,${y.toFixed(1)}px) rotate(${r}deg)`;
  }

  $$('#particles .particle').forEach(el => {
    const x = Number(el.dataset.x), y = Number(el.dataset.y);
    const sp = Number(el.dataset.sp), ph = Number(el.dataset.ph), base = Number(el.dataset.base);
    const yy = (y - t * sp + 1080 * 4) % 1080;
    const o = base * (0.55 + 0.45 * Math.sin(t * 1.4 + ph));
    el.style.transform = `translate3d(${(Math.sin(t * 0.5 + ph) * 26).toFixed(1)}px,${yy.toFixed(1)}px,0)`;
    el.style.opacity = o.toFixed(3);
  });

  // flash at scene boundaries
  let f = 0;
  for (const b of BOUNDARIES) {
    const d = Math.abs(t - b);
    if (d < 0.22) f = Math.max(f, Math.pow(1 - d / 0.22, 2));
  }
  $('#flash').style.opacity = (f * 0.45).toFixed(3);
  $('#tbar').style.opacity = (f * 0.9).toFixed(3);
  $('#tbar').style.transform = `scaleX(${(0.2 + f * 0.9).toFixed(3)})`;
}

/* ------------------------------------------------------------------ */
/*  terminal reveal                                                    */
/* ------------------------------------------------------------------ */
function renderTerminals(t) {
  $$('.tline[data-start]').forEach(el => {
    const s = +el.dataset.start, d = +el.dataset.dur;
    if (t < s) {
      el.style.opacity = 0;
      el.style.clipPath = 'inset(0 100% 0 0)';
      return;
    }
    const p = clamp((t - s) / d, 0, 1);
    el.style.opacity = 1;
    el.style.clipPath = `inset(0 ${((1 - p) * 100).toFixed(2)}% 0 0)`;
  });
}

/* ------------------------------------------------------------------ */
/*  scene 1                                                            */
/* ------------------------------------------------------------------ */
function scene1(t) {
  const enter = 1 - easeOut(P(t, 0.0, 0.95));
  $('#endfade').style.opacity = Math.max(enter * 0.9, 0);

  const drift = P(t, 0, 3.75);
  $('#s1-halo').style.opacity = (0.55 + 0.25 * Math.sin(t * 1.5)).toFixed(3);
  $('#s1-halo').style.transform = `translate(-50%,-50%) scale(${0.92 + drift * 0.1})`;

  const lp = easeOut(P(t, 0.18, 1.05));
  $('#s1-logo').style.opacity = lp;
  $('#s1-logo').style.transform = `translateX(-50%) translateY(${((1 - lp) * 28).toFixed(1)}px) scale(${lerp(0.72, 1, lp).toFixed(3)})`;

  const r1 = P(t, 0.55, 2.6);
  $('#s1-ring').style.width = (240 + r1 * 300) + 'px';
  $('#s1-ring').style.height = (240 + r1 * 300) + 'px';
  $('#s1-ring').style.opacity = ((1 - r1) * 0.5).toFixed(3);
  const r2 = P(t, 0.9, 3.0);
  $('#s1-ring2').style.width = (350 + r2 * 380) + 'px';
  $('#s1-ring2').style.height = (350 + r2 * 380) + 'px';
  $('#s1-ring2').style.opacity = ((1 - r2) * 0.28).toFixed(3);

  // ghost tiles
  for (const g of window.__ghosts) {
    const p = easeOut(P(t, 0.25, 1.8));
    g.el.style.opacity = (p * 0.55).toFixed(3);
    g.el.style.transform = `translate(${(g.x * (1 - p)).toFixed(1)}px,${(g.y * (1 - p)).toFixed(1)}px) rotate(${g.r}deg)`;
  }

  const kp = P(t, 0.95, 1.45);
  $('#s1-kicker').style.opacity = kp;
  $('#s1-kicker').style.transform = `translateY(${((1 - kp) * 16).toFixed(1)}px)`;

  mask($('#s1-line1'), easeOut(P(t, 1.12, 1.75)));
  mask($('#s1-line2'), easeOut(P(t, 1.3, 2.0)));
  shine($('#s1-line2'), t, 2.35, 0.9);

  const sp = P(t, 2.5, 3.05);
  $('#s1-sub').style.opacity = sp;
  $('#s1-sub').style.transform = `translateY(${((1 - sp) * 16).toFixed(1)}px)`;

  const copy = $('.s1-copy');
  copy.style.transform = `translateX(-50%) translateY(${(drift * -8).toFixed(1)}px) scale(${(1 + drift * 0.012).toFixed(3)})`;
}

/* ------------------------------------------------------------------ */
/*  scene 2                                                            */
/* ------------------------------------------------------------------ */
function scene2(t) {
  const settle = easeInOut(P(t, 3.85, 5.6));
  const ex = easeInOut(P(t, 8.82, 9.78));
  const x = lerp(596, 150, ex);
  const y = lerp(118, 86, ex);
  const s = lerp(0.78, 0.968, ex) + 0.006 * P(t, 10.2, 12.7);
  const ry = -13 * (1 - settle);
  const rx = 5 * (1 - settle);
  const w = $('#s2-win');
  w.style.transform = `translate3d(${x.toFixed(2)}px,${y.toFixed(2)}px,0) scale(${s.toFixed(4)}) rotateY(${ry.toFixed(2)}deg) rotateX(${rx.toFixed(2)}deg)`;
  $('#s2-glow').style.opacity = (0.75 + 0.25 * Math.sin(t * 1.1)).toFixed(3);
  $('#s2-glow').style.transform = `translate(${x - 140}px,${y - 90}px) scale(${s * 1.05})`;

  const cp = 1 - P(t, 8.6, 9.1);
  const copy = $('#s2-copy');
  copy.style.opacity = cp;
  copy.style.transform = `translateX(${((1 - cp) * -34).toFixed(1)}px)`;
  $('#s2-accent').style.opacity = cp;

  const kp = P(t, 3.95, 4.4);
  $('#s2-kicker').style.opacity = kp;
  $('#s2-kicker').style.transform = `translateY(${((1 - kp) * 14).toFixed(1)}px)`;
  mask($('#s2-line1'), easeOut(P(t, 4.08, 4.72)));
  mask($('#s2-line2'), easeOut(P(t, 4.26, 4.9)));
  mask($('#s2-line3'), easeOut(P(t, 4.42, 5.06)));
  shine($('#s2-line3'), t, 5.9, 0.8);

  const sp = P(t, 4.8, 5.25);
  $('#s2-sub').style.opacity = sp;
  $('#s2-sub').style.transform = `translateY(${((1 - sp) * 12).toFixed(1)}px)`;

  $$('#s2-chips .chip').forEach((c, i) => {
    const p = easeOut(P(t, 5.1 + i * 0.11, 5.55 + i * 0.11));
    c.style.opacity = p;
    c.style.transform = `translateY(${((1 - p) * 14).toFixed(1)}px)`;
  });

  // grid flip
  const g2 = $('[data-tiles-layer], .tiles.g2', w);
  const g3 = $('[data-grid3]', w);
  if (g2) g2.style.opacity = 1 - P(t, 9.48, 9.55);
  if (g3) g3.style.opacity = P(t, 9.53, 9.60);

  const sf = $('.swapflash', w);
  if (sf) {
    const d = Math.abs(t - 9.56);
    sf.style.opacity = d < 0.22 ? (Math.pow(1 - d / 0.22, 2) * 0.34).toFixed(3) : 0;
  }

  if (t > 9.56) $$('.num', w).forEach(n => { n.textContent = '3'; });
  else $$('.num', w).forEach(n => { n.textContent = '2'; });

  const bp = easeOut(P(t, 9.9, 10.35));
  $('#s2-badge').style.opacity = bp;
  $('#s2-badge').style.transform = `translateX(-50%) translateY(${((1 - bp) * -14).toFixed(1)}px)`;

  // terminal flash for echoed sessions
  $$('#s2-win [data-echo]').forEach(e => { });
}

/* ------------------------------------------------------------------ */
/*  scene 3                                                            */
/* ------------------------------------------------------------------ */
function scene3(t) {
  const w = $('#s3-win');
  w.style.transform = `translate3d(650px,130px,0) scale(${(0.78 + 0.008 * P(t, 13.2, 16.8)).toFixed(4)})`;
  $('#s3-glow').style.opacity = (0.8 + 0.2 * Math.sin(t * 1.2)).toFixed(3);

  const kp = P(t, 12.95, 13.35);
  $('#s3-kicker').style.opacity = kp;
  $('#s3-kicker').style.transform = `translateY(${((1 - kp) * 14).toFixed(1)}px)`;
  mask($('#s3-line1'), easeOut(P(t, 13.05, 13.65)));
  mask($('#s3-line2'), easeOut(P(t, 13.22, 13.9)));
  shine($('#s3-line2'), t, 14.6, 0.8);

  const sp = P(t, 13.75, 14.2);
  $('#s3-sub').style.opacity = sp;
  $('#s3-sub').style.transform = `translateY(${((1 - sp) * 12).toFixed(1)}px)`;
  $$('#s3-chips .chip').forEach((c, i) => {
    const p = easeOut(P(t, 14.2 + i * 0.12, 14.62 + i * 0.12));
    c.style.opacity = p;
    c.style.transform = `translateY(${((1 - p) * 14).toFixed(1)}px)`;
  });

  // toggle
  const thumb = $('.seg .thumb', w);
  const tp = easeInOut(P(t, 13.02, 13.5));
  thumb.style.transform = `translateX(${(86 * tp).toFixed(1)}px)`;
  const labels = $$('.seg span', w);
  if (labels.length === 2) {
    labels[0].classList.toggle('on', tp < 0.5);
    labels[1].classList.toggle('on', tp >= 0.5);
  }

  const tabsLayer = $('[data-tabs-layer]', w);
  const tilesLayer = $('[data-tiles-layer]', w);
  const swap = smooth(P(t, 13.14, 13.55));
  if (tabsLayer) tabsLayer.style.opacity = swap;
  if (tilesLayer) tilesLayer.style.opacity = 1 - swap;

  const rail = $('.rail', w);
  if (rail) rail.style.transform = `translateX(${((1 - swap) * 50).toFixed(1)}px)`;

  const cp = easeOut(P(t, 14.35, 14.85));
  const callout = $('#s3-callout');
  callout.style.opacity = cp;
  callout.style.transform = `translateY(${((1 - cp) * 12).toFixed(1)}px)`;

  // callout pulse
  const dot = callout.querySelector('.dot');
  if (dot) dot.style.boxShadow = `0 0 ${8 + 10 * (0.5 + 0.5 * Math.sin(t * 5))}px #7ef0d8`;
}

/* ------------------------------------------------------------------ */
/*  scene 4                                                            */
/* ------------------------------------------------------------------ */
function scene4(t) {
  const w = $('#s4-win');
  w.style.transform = `translate3d(150px,70px,0) scale(0.94) rotateY(-2deg)`;
  w.style.opacity = 0.24;

  const dp = easeOut(P(t, 17.12, 17.75));
  const dlg = $('#s4-dialog');
  dlg.style.opacity = dp;
  dlg.style.transform = `translateY(${((1 - dp) * 46).toFixed(1)}px) scale(${lerp(0.965, 1, dp).toFixed(3)})`;
  const dOut = 1 - P(t, 23.05, 23.45);
  dlg.style.opacity = dp * dOut;

  const kp = P(t, 16.98, 17.36);
  $('#s4-kicker').style.opacity = kp;
  $('#s4-kicker').style.transform = `translateY(${((1 - kp) * 12).toFixed(1)}px)`;
  mask($('#s4-line1'), easeOut(P(t, 17.08, 17.6)));
  mask($('#s4-line2'), easeOut(P(t, 17.24, 17.8)));
  shine($('#s4-line2'), t, 18.9, 0.75);

  const sp = P(t, 17.7, 18.15);
  $('#s4-sub').style.opacity = sp;
  $('#s4-sub').style.transform = `translateY(${((1 - sp) * 12).toFixed(1)}px)`;
  $$('#s4-chips .chip').forEach((c, i) => {
    const p = easeOut(P(t, 18.15 + i * 0.1, 18.55 + i * 0.1));
    c.style.opacity = p;
    c.style.transform = `translateY(${((1 - p) * 12).toFixed(1)}px)`;
  });

  const copyOut = 1 - P(t, 23.05, 23.45);
  $('#s4-copy').style.opacity = copyOut;

  // folder pulse as voice says "folder"
  $('#s4-folder').classList.toggle('pulse', t > 17.95 && t < 18.55);

  // accent swatches
  const swatches = $$('#s4-swatches .swatch');
  const colorIdx = t < 18.55 ? 0 : 2;
  swatches.forEach((s, i) => {
    const ring = s.querySelector('.ring');
    const on = i === colorIdx;
    ring.style.borderColor = on ? '#ffffff' : 'transparent';
    ring.style.boxShadow = on ? `0 0 0 2px ${s.dataset.c}, 0 0 24px ${s.dataset.c}` : 'none';
    s.style.transform = on ? 'scale(1.14)' : 'scale(1)';
  });
  const selColor = swatches[colorIdx]?.dataset.c || '#4ec9b0';
  const glow = $('#s4-glow');
  glow.style.background = `radial-gradient(ellipse at center, ${selColor}38, transparent 66%)`;
  glow.style.opacity = 0.9;

  // tag pop
  const tag = $('#s4-tag');
  const tgp = easeOut(P(t, 19.28, 19.62));
  tag.style.opacity = tgp;
  tag.style.transform = `scale(${lerp(0.7, 1, tgp).toFixed(3)})`;

  // notes type-on
  const notes = $('#s4-notes-text');
  const np = P(t, 20.05, 20.62);
  notes.style.clipPath = `inset(0 ${((1 - np) * 100).toFixed(1)}% 0 0)`;

  // pin
  const star = $('#s4-star');
  const on = t > 21.18;
  star.classList.toggle('on', on);
  star.style.transform = on ? `scale(${(1 + 0.14 * Math.sin(clamp((t - 21.18) / 0.4) * Math.PI)).toFixed(3)})` : 'scale(1)';

  // duplicate emphasis
  const dup = $('#s4-dup');
  dup.style.boxShadow = (t > 22.1 && t < 23.0) ? '0 0 0 2px rgba(78,201,176,.6), 0 0 26px rgba(78,201,176,.35)' : 'none';
}

/* ------------------------------------------------------------------ */
/*  scene 5                                                            */
/* ------------------------------------------------------------------ */
function scene5(t) {
  const w = $('#s5-win');
  w.style.transform = `translate3d(250px,190px,0) scale(0.88)`;
  $('#s5-copy').style.opacity = 1 - P(t, 29.2, 29.55);

  const kp = P(t, 23.66, 24.02);
  $('#s5-kicker').style.opacity = kp;
  $('#s5-kicker').style.transform = `translateY(${((1 - kp) * 12).toFixed(1)}px)`;
  mask($('#s5-line'), easeOut(P(t, 23.74, 24.3)));
  shine($('#s5-line'), t, 24.6, 0.6);

  $$('#s5-chips .chip').forEach((c, i) => {
    const p = easeOut(P(t, 24.05 + i * 0.09, 24.42 + i * 0.09));
    c.style.opacity = p;
    c.style.transform = `translateY(${((1 - p) * 10).toFixed(1)}px)`;
  });

  // focus mode
  const focus = smooth(P(t, 23.72, 24.10)) * (1 - smooth(P(t, 24.55, 24.9)));
  const tiles = $$('#s5-win .tiles .tile');
  tiles.forEach((el, i) => {
    el.style.opacity = i === 1 ? (1 - 0.35 * focus) : (1 - 0.78 * focus);
  });
  const clone = window.__clone;
  const dims = window.__focus;
  if (clone && dims) {
    clone.style.opacity = focus > 0.005 ? 1 : 0;
    clone.style.left = lerp(dims.x, dims.bx, focus) + 'px';
    clone.style.top = lerp(dims.y, dims.by, focus) + 'px';
    clone.style.width = lerp(dims.w, dims.bw, focus) + 'px';
    clone.style.height = lerp(dims.h, dims.bh, focus) + 'px';
    clone.style.borderColor = focus > 0.5 ? 'rgba(126,240,216,.55)' : '#5a6b7c';
  }
  const ft = $('#s5-focustag');
  ft.style.opacity = P(t, 23.9, 24.25) * (1 - P(t, 24.5, 24.75));
  ft.style.transform = `translateY(${((1 - P(t, 23.9, 24.25)) * -10).toFixed(1)}px)`;

  // palette
  const scrim = $('#s5-scrim');
  scrim.style.opacity = 0.82 * smooth(P(t, 25.32, 25.7)) * (1 - P(t, 29.25, 29.6));
  const pal = $('#s5-palette');
  const pp = easeOut(P(t, 25.45, 25.95));
  pal.style.opacity = pp * (1 - P(t, 29.3, 29.65));
  pal.style.transform = `translateY(${((1 - pp) * 26).toFixed(1)}px) scale(${lerp(0.97, 1, pp).toFixed(3)})`;

  const typed = $('#s5-typed');
  typed.style.clipPath = `inset(0 ${((1 - P(t, 25.62, 26.15)) * 100).toFixed(1)}% 0 0)`;

  const items = $$('#s5-list .pal-item');
  items.forEach((it, i) => {
    const p = easeOut(P(t, 26.0 + i * 0.1, 26.35 + i * 0.1));
    it.style.opacity = p;
    it.style.transform = `translateX(${((1 - p) * 16).toFixed(1)}px)`;
  });
  const sel = t < 26.75 ? 0 : t < 27.25 ? 1 : t < 27.75 ? 2 : 3;
  items.forEach((it, i) => it.classList.toggle('sel', i === sel));
}

/* ------------------------------------------------------------------ */
/*  scene 6                                                            */
/* ------------------------------------------------------------------ */
function beatVis(el, t, a, b, dIn = 0.4, dOut = 0.3) {
  const i = smooth(P(t, a - dIn, a));
  const o = 1 - smooth(P(t, b - dOut, b));
  const op = Math.min(i, o);
  el.style.opacity = op;
  el.style.transform = `translateY(${((1 - i) * 26 - (1 - o) * 18).toFixed(1)}px)`;
  return op;
}

function scene6(t) {
  $('#s6-cam').style.transform = `scale(${(1 + 0.008 * P(t, 30, 40.8)).toFixed(4)})`;
  beatVis($('#b6a'), t, 30.0, 33.02);
  beatVis($('#b6b'), t, 33.02, 35.62);
  beatVis($('#b6c'), t, 35.62, 40.95);

  // â”€â”€ beat A
  const bar = $('#b6-bar');
  const bp = easeOut(P(t, 30.12, 30.55));
  bar.style.opacity = bp;
  bar.style.transform = `translateX(-50%) translateY(${((1 - bp) * 22).toFixed(1)}px) scale(${lerp(0.97, 1, bp).toFixed(3)})`;
  bar.style.borderColor = (t > 31.2 && t < 32.3) ? 'rgba(126,240,216,.85)' : 'rgba(126,240,216,.32)';
  bar.style.boxShadow = (t > 31.2 && t < 32.3)
    ? '0 40px 100px rgba(0,0,0,.65), 0 0 110px rgba(78,201,176,.45)'
    : '0 40px 100px rgba(0,0,0,.65), 0 0 70px rgba(78,201,176,.16)';

  $('#b6-text').style.clipPath = `inset(0 ${((1 - P(t, 30.38, 31.15)) * 100).toFixed(1)}% 0 0)`;
  const caret = $('#b6-caret');
  caret.style.opacity = (t < 31.15 || Math.floor(t * 2.4) % 2 === 0) ? 1 : 0;
  caret.style.opacity = t > 30.3 ? 1 : 0;

  const send = $('#b6-send');
  const press = clamp((t - 31.18) / 0.28);
  send.style.transform = `scale(${(1 + 0.09 * Math.sin(press * Math.PI)).toFixed(3)})`;
  send.style.filter = t > 31.18 ? 'brightness(1.18)' : 'none';

  $$('#s6-ripples .ripple').forEach((r, i) => {
    const start = 31.2 + i * 0.17;
    const p = clamp((t - start) / 1.15);
    r.style.left = '960px';
    r.style.top = '478px';
    const sc = 1 + p * 10;
    r.style.width = '130px';
    r.style.height = '130px';
    r.style.transform = `translate(-50%,-50%) scale(${sc.toFixed(3)})`;
    r.style.opacity = (p > 0 && p < 1 ? (1 - p) * 0.55 : 0).toFixed(3);
  });

  $$('#b6-minis .miniterm').forEach((m, i) => {
    const p = easeOut(P(t, 30.3 + i * 0.08, 30.72 + i * 0.08));
    m.style.opacity = p;
    m.style.transform = `translateY(${((1 - p) * 26).toFixed(1)}px)`;
    const echo = $('[data-echo]', m);
    if (echo) {
      const glow = t > 31.55 ? 0.5 + 0.5 * Math.sin((t - 31.55) * 8) : 0;
      m.style.boxShadow = `0 24px 60px rgba(0,0,0,.6), 0 0 ${glow * 40}px rgba(78,201,176,.45)`;
      m.style.borderColor = t > 31.55 ? `rgba(126,240,216,${0.35 + glow * 0.5})` : '#39414b';
    }
  });

  const badge = $('#b6-badge');
  const bdp = easeOut(P(t, 31.9, 32.35));
  badge.style.opacity = bdp * (1 - P(t, 32.85, 33.0));
  badge.style.transform = `translateX(-50%) translateY(${((1 - bdp) * -12).toFixed(1)}px)`;

  // â”€â”€ beat B
  const pc = $('#b6-console');
  const pcp = easeOut(P(t, 33.12, 33.5));
  pc.style.opacity = pcp;
  pc.style.transform = `translateX(-50%) translateY(${((1 - pcp) * 24).toFixed(1)}px)`;

  const drop = $('#b6-drop');
  drop.style.opacity = P(t, 33.2, 33.5) * (1 - P(t, 34.4, 34.7));
  drop.style.boxShadow = `0 0 ${20 + 22 * Math.sin(t * 6)}px rgba(78,201,176,.14) inset`;

  const shot = $('#b6-shot');
  const fly = easeInOut(P(t, 33.32, 34.0));
  shot.style.opacity = P(t, 33.25, 33.45);
  shot.style.left = lerp(1500, 1130, fly).toFixed(1) + 'px';
  shot.style.top = lerp(425, 392, fly).toFixed(1) + 'px';
  shot.style.transform = `rotate(${lerp(7, 0, fly).toFixed(2)}deg) scale(${lerp(1.08, 1, fly).toFixed(3)})`;
  shot.style.borderColor = fly > 0.98 ? 'rgba(126,240,216,.65)' : 'rgba(160,200,220,.35)';

  $('#b6-pasteline').style.opacity = P(t, 34.0, 34.3);
  $('#b6-pasteline2').style.opacity = P(t, 34.35, 34.65);
  $('#b6-keys').style.opacity = P(t, 33.9, 34.3);

  // â”€â”€ beat C
  const mic = $('#b6-mic');
  const mp = easeOut(P(t, 35.75, 36.2));
  mic.style.opacity = mp;
  mic.style.transform = `translateX(-50%) scale(${lerp(0.8, 1, mp).toFixed(3)})`;
  mic.style.boxShadow = `0 0 0 ${18 + 8 * Math.sin(t * 3)}px rgba(78,201,176,.08), 0 0 0 ${44 + 10 * Math.sin(t * 3)}px rgba(78,201,176,.04), 0 0 110px rgba(78,201,176,.45), inset 0 2px 14px rgba(255,255,255,.45)`;

  const ring = $('#b6-ring');
  const rp = P(t, 35.8, 40.2);
  ring.style.opacity = mp * (1 - rp) * 0.7;
  ring.style.transform = `translate(-50%,-50%) scale(${(1 + rp * 2.4).toFixed(3)})`;

  const wave = $$('#b6-wave i');
  const speak = t < 38.6 ? 1 : Math.max(0, 1 - P(t, 38.6, 39.2));
  wave.forEach((b, i) => {
    const h = Number(b.dataset.h), ph = Number(b.dataset.ph);
    const v = 0.5 + 0.5 * Math.sin(t * 9 + i * 0.7 + ph);
    const hh = 10 + (h * 34 + 22 * v) * speak;
    b.style.height = hh.toFixed(1) + 'px';
    b.style.opacity = (0.35 + 0.65 * speak).toFixed(3);
  });

  const words = $('#b6-words');
  const wp2 = P(t, 36.35, 38.75);
  words.style.clipPath = `inset(0 ${((1 - wp2) * 100).toFixed(1)}% 0 0)`;
  $('#b6-transcript').style.opacity = P(t, 36.2, 36.55);
  $('#b6-transcript').style.transform = `translateX(-50%) translateY(${((1 - P(t, 36.2, 36.55)) * 16).toFixed(1)}px)`;

  const q2 = $('#b6-q2');
  if (q2) q2.style.opacity = P(t, 38.75, 39.05);

  const off = $('.offline');
  off.style.opacity = P(t, 38.6, 38.95);
  off.style.transform = `translateY(-50%) scale(${lerp(0.9, 1, P(t, 38.6, 38.95)).toFixed(3)})`;
}

/* ------------------------------------------------------------------ */
/*  scene 7                                                            */
/* ------------------------------------------------------------------ */
function scene7(t) {
  const kp = P(t, 40.95, 41.3);
  $('#s7-kicker').style.opacity = kp;
  $('#s7-kicker').style.transform = `translateY(${((1 - kp) * 12).toFixed(1)}px)`;
  mask($('#s7-line1'), easeOut(P(t, 41.05, 41.55)));
  mask($('#s7-line2'), easeOut(P(t, 41.2, 41.75)));
  shine($('#s7-line2'), t, 42.5, 0.7);
  const sp = P(t, 41.65, 42.05);
  $('#s7-sub').style.opacity = sp;
  $('#s7-sub').style.transform = `translateY(${((1 - sp) * 10).toFixed(1)}px)`;
  $$('#s7-chips .chip').forEach((c, i) => {
    const p = easeOut(P(t, 42.05 + i * 0.1, 42.45 + i * 0.1));
    c.style.opacity = p;
    c.style.transform = `translateY(${((1 - p) * 10).toFixed(1)}px)`;
  });

  const starts = [41.0, 44.08, 45.4, 47.08, 48.72];
  $$('#s7-rows .frowcard').forEach((row, i) => {
    const appear = easeOut(P(t, 41.0 + i * 0.09, 41.5 + i * 0.09));
    const active = easeOut(P(t, starts[i], starts[i] + 0.45));
    row.style.opacity = (appear * (0.30 + 0.70 * active)).toFixed(3);
    row.style.transform = `translateX(${((1 - appear) * 56).toFixed(1)}px)`;
    row.classList.toggle('hot', t > starts[i] - 0.1 && t < starts[i] + 1.45);
  });

  // shells highlight
  const shells = [$('#sh-cmd'), $('#sh-ps'), $('#sh-wsl')];
  shells.forEach(s => s.classList.remove('on'));
  if (t < 41.85) shells[0].classList.add('on');
  else if (t < 42.75) shells[1].classList.add('on');
  else shells[2].classList.add('on');

  // themes highlight
  const themes = [$('#th-dark'), $('#th-light'), $('#th-mid')];
  const thIdx = t < 44.5 ? 0 : t < 44.85 ? 1 : 2;
  themes.forEach((el, i) => {
    const on = i === thIdx;
    el.style.borderColor = on ? 'rgba(126,240,216,.75)' : 'rgba(255,255,255,.14)';
    el.style.boxShadow = on ? '0 0 0 2px rgba(78,201,176,.35), 0 0 34px rgba(78,201,176,.35)' : '0 10px 22px rgba(0,0,0,.35)';
    el.style.transform = on ? 'translateY(-4px)' : 'none';
  });

  // update ring
  const rp = easeInOut(P(t, 47.1, 48.45));
  $('#s7-ring').setAttribute('stroke-dashoffset', (163.4 * (1 - rp)).toFixed(2));
  $('#s7-pct').textContent = Math.round(rp * 100) + '%';

  // row 5 accent
  const r5 = $('#s7-r5');
  if (r5) r5.style.borderColor = t > 49.0 ? 'rgba(126,240,216,.32)' : 'rgba(132,180,210,.14)';
}

/* ------------------------------------------------------------------ */
/*  scene 8                                                            */
/* ------------------------------------------------------------------ */
function scene8(t) {
  $$('#outro-grid .otile').forEach((el, i) => {
    const r = Math.floor(i / 4), c = i % 4;
    const p = easeOut(P(t, 52.95 + (r + c) * 0.085, 53.45 + (r + c) * 0.085));
    el.style.opacity = (p * (0.55 - 0.3 * P(t, 56.4, 57.6))).toFixed(3);
    el.style.transform = `translateY(${((1 - p) * 26).toFixed(1)}px) scale(${lerp(0.92, 1, p).toFixed(3)})`;
    el.style.borderColor = p > 0.6 ? 'rgba(126,240,216,.24)' : 'rgba(126,240,216,.14)';
  });

  const lock = $('#s8-lockup');
  const lp = easeOut(P(t, 52.98, 53.6));
  lock.style.opacity = lp;
  lock.style.transform = `translateX(-50%) translateY(${((1 - lp) * 24).toFixed(1)}px) scale(${lerp(0.9, 1, lp).toFixed(3)})`;

  const kp = P(t, 53.45, 53.85);
  $('#s8-kicker').style.opacity = kp;
  $('#s8-kicker').style.transform = `translateX(-50%) translateY(${((1 - kp) * 12).toFixed(1)}px)`;

  mask($('#s8-line1'), easeOut(P(t, 54.18, 54.72)));
  mask($('#s8-line2'), easeOut(P(t, 54.35, 54.92)));
  shine($('#s8-line2'), t, 55.7, 0.9);

  const bp = easeOut(P(t, 56.2, 56.6));
  $('#s8-beautiful').style.opacity = bp;
  $('#s8-beautiful').style.transform = `translateX(-50%) translateY(${((1 - bp) * 18).toFixed(1)}px) scale(${lerp(1.06, 1, bp).toFixed(3)})`;
  $('#s8-beautiful').style.textShadow = `0 0 ${40 + 25 * Math.sin(t * 3)}px rgba(78,201,176,.35)`;

  const sp = P(t, 56.85, 57.25);
  $('#s8-sub').style.opacity = sp;
  $('#s8-sub').style.transform = `translateX(-50%) translateY(${((1 - sp) * 12).toFixed(1)}px)`;

  const cta = $('#s8-cta');
  const cp = easeOut(P(t, 57.35, 57.85));
  cta.style.opacity = cp;
  cta.style.transform = `translateX(-50%) translateY(${((1 - cp) * 22).toFixed(1)}px)`;

  const glow = $('#s8-glow');
  glow.style.opacity = (0.7 + 0.3 * Math.sin(t * 1.1)).toFixed(3);

  const end = P(t, 59.05, 59.75);
  $('#endfade').style.opacity = end;
}

/* ------------------------------------------------------------------ */
/*  master render                                                      */
/* ------------------------------------------------------------------ */
function sceneOpacity(el, t, a, b) {
  const visible = t >= a && t < b;
  el.style.opacity = visible ? 1 : 0;
  const punch = easeOut(P(t, a, a + 0.55));
  el.style.transform = `scale(${(1 + 0.014 * (1 - punch)).toFixed(4)})`;
  el.style.transformOrigin = '50% 50%';
}

window.__render = function (t) {
  renderBG(t);
  renderTerminals(t);

  sceneOpacity($('#s1'), t, 0.0, 3.75, 0.4, 0.35);
  sceneOpacity($('#s2'), t, 3.75, 12.75, 0.5, 0.35);
  sceneOpacity($('#s3'), t, 12.75, 16.95, 0.5, 0.35);
  sceneOpacity($('#s4'), t, 16.95, 23.55, 0.5, 0.35);
  sceneOpacity($('#s5'), t, 23.55, 29.9, 0.45, 0.3);
  sceneOpacity($('#s6'), t, 29.9, 40.95, 0.45, 0.3);
  sceneOpacity($('#s7'), t, 40.95, 52.9, 0.45, 0.3);
  sceneOpacity($('#s8'), t, 52.9, 60.0, 0.45, 0.35);

  scene1(t); scene2(t); scene3(t); scene4(t); scene5(t); scene6(t); scene7(t); scene8(t);
};

/* ------------------------------------------------------------------ */
setup();
window.__render(0);



