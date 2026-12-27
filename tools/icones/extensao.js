// Gera o .ico de uma extensão a partir do ícone dela no catálogo (o mesmo desenho em camadas que o Utilo mostra no cabeçalho e na
// Loja): cada tamanho é desenhado de novo, em PNG de 32 bits com transparência. As cores são as de Ui.AppIcon.
// Uso: node tools/icones/extensao.js <id> <saida.ico>        ex.: node tools/icones/extensao.js sound src/Addons/Sound/Assets/utilo-sound.ico
const fs = require('fs'), path = require('path'), { chromium } = require('playwright');
const [id, saida] = process.argv.slice(2);
const ext = JSON.parse(fs.readFileSync(path.join(__dirname, '../../extensoes/catalogo.json'), 'utf8')).extensoes.find(e => e.id === id);
// os tamanhos que a barra, o Alt+Tab e o Explorador pedem de 100% a 200% de escala
const TAMANHOS = [16, 20, 24, 30, 32, 36, 40, 48, 64, 96, 256];

const cor = [1, 3, 5].map(i => parseInt(ext.cor.substr(i, 2), 16));
const mistura = (com, t) => `rgb(${cor.map(v => Math.trunc(v + (com - v) * t)).join(',')})`;
const FIXAS = { c: mistura(0, 0), d: mistura(0, .22), dd: mistura(0, .45), w: '#fff', w8: 'rgba(255,255,255,.82)', w5: 'rgba(255,255,255,.549)', w2: 'rgba(255,255,255,.2)' };
const DEGRADES = { g: [mistura(255, .32), mistura(0, 0)], g2: [mistura(255, .12), mistura(0, .15)] };
const tinta = f => DEGRADES[f] ? `url(#${f})` : FIXAS[f] || (f.startsWith('#') ? f : (() => { throw new Error('cor sem tradução: ' + f); })());
const defs = Object.entries(DEGRADES).map(([n, [a, b]]) => `<linearGradient id="${n}" x1="0" y1="0" x2="0" y2="1"><stop stop-color="${a}"/><stop offset="1" stop-color="${b}"/></linearGradient>`).join('');
const camadas = ext.icone.map(([d, f]) => d.startsWith('S:')
  ? `<path d="${d.slice(2)}" fill="none" stroke="${tinta(f)}" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"/>` : `<path d="${d}" fill="${tinta(f)}"/>`).join('');

(async () => {
  const b = await chromium.launch(), p = await b.newPage({ deviceScaleFactor: 1 });
  // sem a margem do quadro de 20x20: na barra de tarefas o desenho ocupa o quadrado inteiro, como os dos outros programas
  await p.setContent(`<style>body{margin:0}svg{display:block}</style><svg id="s" xmlns="http://www.w3.org/2000/svg" viewBox="0 0 20 20"><defs>${defs}</defs><g id="desenho">${camadas}</g></svg>`);
  const v = await p.evaluate(() => { const c = document.getElementById("desenho").getBBox({ stroke: true }), l = Math.max(c.width, c.height) + 1.7; return [c.x + c.width / 2 - l / 2, c.y + c.height / 2 - l / 2, l, l].join(' '); });
  const fotos = [];
  for (const n of TAMANHOS) {
    await p.setViewportSize({ width: n, height: n });
    await p.evaluate(([n, v]) => { const s = document.getElementById('s'); s.setAttribute('width', n); s.setAttribute('height', n); s.setAttribute('viewBox', v); }, [n, v]);
    fotos.push(await p.screenshot({ omitBackground: true, clip: { x: 0, y: 0, width: n, height: n } }));
  }
  await b.close();
  const cab = Buffer.alloc(6 + 16 * fotos.length); cab.writeUInt16LE(1, 2); cab.writeUInt16LE(fotos.length, 4);
  let onde = cab.length;
  fotos.forEach((f, i) => { const k = 6 + 16 * i, n = TAMANHOS[i]; cab[k] = cab[k + 1] = n % 256; cab.writeUInt16LE(1, k + 4); cab.writeUInt16LE(32, k + 6); cab.writeUInt32LE(f.length, k + 8); cab.writeUInt32LE(onde, k + 12); onde += f.length; });
  fs.writeFileSync(saida, Buffer.concat([cab, ...fotos]));
  console.log(saida, onde, 'bytes', 'viewBox', v);
})();
