// Grava um tutorial feito com as telas do programa: node render-tutorial.js <cena> <pasta das telas> <pasta dos quadros> 30 [só estes segundos | parte/partes]
// Também grava <pasta dos quadros>/capitulos.json, que a música usa. Com "0/4", "1/4"... cada processo faz a sua parte dos quadros.
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const [, , cena, telas, saida, fps, so] = process.argv;
(async () => {
  const b = await chromium.launch(), p = await b.newPage({ viewport: { width: 1280, height: 720 } });
  p.on('pageerror', e => console.error(String(e)));
  await p.goto('file://' + path.resolve(__dirname, 'cenas.html')); await p.waitForTimeout(300);
  const T = {}; for (const f of fs.readdirSync(telas)) if (f.endsWith('.json')) T[f.slice(0, -5)] = JSON.parse(fs.readFileSync(path.join(telas, f), 'utf8'));
  await p.evaluate(s => load(s), cena);
  const r = await p.evaluate(([c, T, d]) => SC[c].preparar(T, d), [cena, T, path.resolve(telas)]);
  fs.mkdirSync(saida, { recursive: true }); fs.writeFileSync(path.join(saida, 'capitulos.json'), JSON.stringify(r.capitulos));
  const total = Math.round(r.dur * +fps), parte = /^\d+\/\d+$/.test(so || '') ? so.split('/').map(Number) : null;
  const lista = so && !parte ? so.split(',').map(x => x.startsWith('c') ? r.capitulos[+x.slice(1).split('+')[0]][0] + +(x.split('+')[1] || 0) : +x) : [...Array(total).keys()].filter(i => !parte || Math.floor(i * parte[1] / total) === parte[0]).map(i => i / +fps);
  for (const [i, t] of lista.entries()) { await p.evaluate(async ([c, t]) => { await SC[c].carregar?.(t); renderAt(t); }, [cena, t]); await p.screenshot({ path: path.join(saida, String(so && !parte ? i : Math.round(t * +fps)).padStart(5, '0') + '.jpg'), type: 'jpeg', quality: 92 }); }
  console.log(cena, r.dur.toFixed(1) + ' s', lista.length + ' quadros'); await b.close();
})().catch(e => { console.error(e.message); process.exit(1); });
