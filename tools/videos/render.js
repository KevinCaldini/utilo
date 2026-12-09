// Renderiza as cenas de cenas.html em quadros JPG: node render.js <cena> <pasta> <fps> [só estes segundos, separados por vírgula]
const { chromium } = require('playwright');
const path = require('path');
const [,, scene, out, fps, only] = process.argv;
(async () => {
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 1280, height: 720 } });
  await p.goto('file://' + path.resolve(__dirname, 'cenas.html'));
  await p.waitForTimeout(300);
  const dur = await p.evaluate(s => load(s), scene);
  const times = only ? only.split(',').map(Number) : [...Array(Math.round(dur * +fps)).keys()].map(i => i / +fps);
  let i = 0;
  for (const t of times) {
    await p.evaluate(t => renderAt(t), t);
    await p.screenshot({ path: `${out}/${String(i++).padStart(5, '0')}.jpg`, quality: 92 });
  }
  await b.close();
})();
