// ---------------------------------------------------------------- Tutoriais feitos com as telas de verdade (Utilo PDF, Docs e Fotos)
// As telas saem do próprio programa, em 2x, num roteiro que clica e fotografa a janela; cada uma traz um .json com o lugar de cada botão e texto.
// Aqui só se diz o que aparece, onde o mouse vai e o texto de cada capítulo. Padrão (veja o CLAUDE.md): sem narração, uma ideia por capítulo,
// texto na tela pelo tempo de uma leitura calma e a janela flutuando de leve enquanto isso.
//   node render-tutorial.js <cena> <pasta das telas> <pasta dos quadros> 30
//
// capítulo: { ti, tx, s: [[t, tela] ou [t, prefixo, duração, quadros]], foco: [[t, lugar]], z: [mínimo, máximo], m: [[t, alvo]], q: [cliques] }
// lugar: nome de uma área da janela, [x, y, l, a], um alvo ou uma lista deles (a união); alvo: [x, y], 'b:Botão', 't:Texto', 'p0:x,y' (ponto da
// página 1, em 794 x 1123) ou [alvo, dx, dy]. 'b:Botão#1' é o segundo com o mesmo nome.
const TROCA_TELA = .16, TROCA_CAP = .8, LETRAS_POR_SEGUNDO = 15;
// Com "previa: true" sai o vídeo curto da Loja (previas.js): capítulos com a duração dita (d), só a legenda em pílula (tx), a janela parada, a câmera perto
// do que muda, sem escurecer o resto e sem entrada nem saída, porque a emenda da repetição é feita depois.
function tutorialDeTelas(id, { areas, caps, previa }) {
  let T = {}, IMG = {}, W = 1216, H = 836, FIM = 0;
  // numa gravação ao vivo (muitos quadros seguidos) só o primeiro traz o .json, que vale para todos
  const tela = t => T[t] ?? T[t.replace(/_\d+$/, m => '_' + '1'.padStart(m.length - 1, '0'))], cv = () => $('tcv');
  const base = n => n.split('#');
  function acha(alvo, nome) {
    const j = tela(nome);
    if (Array.isArray(alvo)) { if (typeof alvo[0] === 'number') return alvo.length === 4 ? alvo : [alvo[0], alvo[1], 0, 0]; const r = acha(alvo[0], nome); return [r[0] + r[2] / 2 + (alvo[1] || 0), r[1] + r[3] / 2 + (alvo[2] || 0), 0, 0]; }
    if (areas[alvo]) return areas[alvo];
    const [tipo, resto] = [alvo.slice(0, alvo.indexOf(':')), alvo.slice(alvo.indexOf(':') + 1)];
    if (/^p\d$/.test(tipo)) { const p = j.pg[+tipo[1]], v = resto.split(',').map(Number); const r = [p[0] + v[0] / 794 * p[2], p[1] + v[1] / 1123 * p[3]]; return v.length === 4 ? [...r, v[2] / 794 * p[2], v[3] / 1123 * p[3]] : [...r, 0, 0]; }
    const [txt, n] = base(resto), l = j.el.filter(e => e[0] === tipo && (e[1] === txt || e[1].endsWith(' ' + txt) || (e[2] && e[2].startsWith(txt))));
    if (!l[+(n || 0)]) throw new Error(`${id}: não achei "${alvo}" em ${nome}`);
    return l[+(n || 0)].slice(3);
  }
  // o botão pode ter sumido com o próprio clique: vale o lugar dele na tela de antes
  const emAlguma = (alvo, nomes) => { let erro; for (const n of nomes) try { return acha(alvo, n); } catch (e) { erro ??= e; } throw erro; };
  const uniao = l => { const x = Math.min(...l.map(r => r[0])), y = Math.min(...l.map(r => r[1])); return [x, y, Math.max(...l.map(r => r[0] + r[2])) - x, Math.max(...l.map(r => r[1] + r[3])) - y]; };
  const folga = (r, f) => [Math.max(2, r[0] - f), Math.max(2, r[1] - f), Math.min(W - 2, r[0] + r[2] + f) - Math.max(2, r[0] - f), Math.min(H - 2, r[1] + r[3] + f) - Math.max(2, r[1] - f)];
  const lugar = (l, nome) => typeof l === 'string' && areas[l] ? areas[l] : Array.isArray(l) && typeof l[0] !== 'number' ? folga(uniao(l.map(a => acha(a, nome))), 8) : typeof l === 'string' ? folga(acha(l, nome), 8) : l;
  /** a tela que está à vista no instante t do capítulo: [nome, quando entrou, é sequência] */
  const quadro = (s, t) => { const nome = ([a, n, d, q], t) => d ? `${n}_${String(clamp(Math.floor((t - a) / d * q) + (s.zero ? 0 : 1), s.zero ? 0 : 1, s.zero ? q - 1 : q)).padStart(q > 99 || T[n + '_001'] ? 3 : 2, '0')}` : n; let i = 0; while (i + 1 < s.length && s[i + 1][0] <= t) i++; return { nome: nome(s[i], t), entrou: s[i][0], seq: !!s[i][2], antes: i ? nome(s[i - 1], s[i][0]) : null }; };
  const camera = r => { if (previa) { const z = clamp(Math.min(1264 / r[2], 704 / r[3]), .8, 2.2); const no = (c, meio, tam) => tam * z < 2 * meio ? tam / 2 : clamp(c, meio / z, tam - meio / z); return [no(r[0] + r[2] / 2, 640, W), no(r[1] + r[3] / 2, 360, H), z]; }
    const z = clamp(Math.min(1130 / r[2], 500 / r[3]), r[2] > 1000 ? .72 : .78, 1.95); const meia = 640 / z; let cx = r[0] + r[2] / 2, cy = r[1] + r[3] / 2;
    // sem mostrar mais que uma folga do vazio em volta da janela
    const so = 26 / z; cx = W * z < 1280 ? W / 2 : clamp(cx, meia - so, W - meia + so); cy = r[3] > 600 ? 270 / z : H * z < 560 ? H / 2 : clamp(cy, 286 / z - so, H - 270 / z + so); return [cx, cy, z]; };

  const caps_ = t => window.caps(t, caps.map(c => [c.ini - (c.ini ? 0 : 1), c.ini + c.d - .1 + (c.ini + c.d >= FIM ? 1 : 0), c.tx]));

  SC[id] = { cam: [640, 330, 1], build() {
    $('taskbar').style.display = 'none'; $('cap').style.display = previa ? '' : 'none';
    $('scene').innerHTML = `<canvas id="tcv" width="1280" height="720" style="position:absolute;left:0;top:0"></canvas>
    <div id="tc" style="position:absolute;left:210px;top:572px;width:860px;padding:17px 28px 19px;border-radius:12px;background:rgba(20,25,38,.95);border:1px solid rgba(255,255,255,.14);box-shadow:0 8px 26px rgba(0,0,0,.35);text-align:center;color:#F2F2F2">
      <div id="tt" style="font-size:23px;font-weight:600;line-height:30px"></div><div id="tx" style="font-size:18px;line-height:26px;color:#D6DAE3;margin-top:4px;text-wrap:balance"></div></div>`;
    this.dur = FIM;
  },
  /** recebe as telas já lidas pelo render-tutorial.js e confere cada alvo antes de gravar */
  async preparar(telas, pasta) {
    T = telas; ({ w: W, h: H } = Object.values(T)[0]);
    let soma = 0; caps.forEach((c, i) => {
      c.ini = soma; c.d = previa ? c.d : Math.max(6, c.min || 0, (c.ti.length + c.tx.length) / LETRAS_POR_SEGUNDO + 2.4); soma += c.d;
      if (c.s.zero === undefined) c.s.zero = c.s.some(x => x[2] && T[x[1] + '_00']);
      const f = c.foco ? (typeof c.foco[0]?.[0] === 'number' && c.foco[0].length === 2 ? c.foco : [[0, c.foco]]) : [[0, 'tudo']]; c.F = f.map(([t, l]) => [t, lugar(l, quadro(c.s, t + .01).nome)]);
      c.K = f.map(([t], k) => [t, camera(c.cam ? lugar(c.cam, quadro(c.s, t + .01).nome) : c.F[k][1])]);
      c.M = (c.m || []).map(([t, a]) => { const r = emAlguma(a, [quadro(c.s, t).nome, ...c.s.map(x => quadro(c.s, x[0]).nome)]); return [t, r[0] + r[2] / 2, r[1] + r[3] / 2]; });
    }); FIM = soma + (previa ? 0 : 1.2); this.dur = FIM;
    const usadas = new Set(); for (const c of caps) for (let t = 0; t < c.d; t += 1 / 60) { const q = quadro(c.s, t); usadas.add(q.nome); if (q.antes) usadas.add(q.antes); }
    const abre = async f => { const i = new Image(); i.src = `file://${pasta}/${f}`; await i.decode(); IMG[f] = i; };
    for (const n of usadas) { if (!tela(n)) throw new Error('falta a tela ' + n); if (T[n]) await abre(n + '.jpg'); for (const p of tela(n).pop) if (!IMG[p[0]]) await abre(p[0]); }
    // os quadros de uma gravação ao vivo não cabem todos na memória: entram na vez deles e saem depois
    let vivos = [];
    this.carregar = async t => { const c = caps.find(c => t < c.ini + c.d) || caps[caps.length - 1], n = caps.indexOf(c), q = quadro(c.s, t - c.ini), quer = [q.nome, q.antes, n ? quadro(caps[n - 1].s, caps[n - 1].d).nome : null].filter(x => x && !T[x]).map(x => x + '.jpg');
      for (const v of vivos) if (!quer.includes(v)) delete IMG[v]; for (const f of quer) if (!IMG[f]) await abre(f); vivos = quer; };
    // a sombra leve em volta da janela, desenhada uma vez
    const s = document.createElement('canvas'); s.width = W + 160; s.height = H + 160; const g = s.getContext('2d'); g.shadowColor = 'rgba(0,0,0,.5)'; g.shadowBlur = 44; g.shadowOffsetY = 14; g.fillStyle = '#202020'; g.beginPath(); g.roundRect(80, 80, W, H, 8); g.fill(); IMG.sombra = s;
    return { dur: FIM, capitulos: caps.map(c => [c.ini, c.d, c.ti, c.q || []]) };
  },
  render(Tt) {
    let n = caps.findIndex(c => Tt < c.ini + c.d); if (n < 0) n = caps.length - 1;
    const c = caps[n], ant = caps[n - 1], t = Tt - c.ini, g = cv().getContext('2d');
    const no = (c, t, k) => { let i = 0; const L = c[k]; while (i + 1 < L.length && L[i + 1][0] <= t) i++; return [L[i][1], i ? L[i - 1][1] : null, t - L[i][0]]; };
    // câmera e recorte claro andam de um lugar ao outro, no capítulo e entre capítulos
    const anda = (k, passo) => { let [b, a, dt] = no(c, t, k); if (!a) { a = ant ? ant[k][ant[k].length - 1][1] : b; dt = t; } const x = E(clamp(dt / passo)); return b.map((v, i) => lerp(a[i], v, x)); };
    const [cx0, cy0, z] = anda('K', TROCA_CAP), F = anda('F', TROCA_CAP * .8);
    const flutua = previa ? 0 : 6 * Math.sin(Tt * 2 * Math.PI / 5.2), entra = previa ? 1 : E(P(Tt, .1, .9)), sai = previa ? 1 : 1 - P(Tt, FIM - .8, FIM - .1);
    const px = 640 - cx0 * z, py = (previa ? 360 : 286) - cy0 * z + flutua + (1 - entra) * 40;
    g.setTransform(1, 0, 0, 1, 0, 0); g.clearRect(0, 0, 1280, 720); g.globalAlpha = Math.min(entra, sai); g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high'; g.setTransform(z, 0, 0, z, px, py);
    g.drawImage(IMG.sombra, -80, -80); g.save(); g.beginPath(); g.roundRect(0, 0, W, H, 8); g.clip();
    const pinta = nome => g.drawImage(IMG[nome + '.jpg'], 0, 0, W, H);
    const q = quadro(c.s, t), antes = q.antes ?? (ant ? quadro(ant.s, ant.d).nome : null), troca = q.seq ? 1 : E(clamp((t - q.entrou) / (q.antes ? TROCA_TELA : .4)));
    const a0 = g.globalAlpha; if (troca < 1 && antes) { pinta(antes); g.globalAlpha = a0 * troca; } pinta(q.nome); g.globalAlpha = a0;
    const [mx, my] = c.M.length ? curPath(t, c.M) : [W / 2, H * .7];
    // o hover: o botão embaixo do mouse clareia, como no programa
    const sob = tela(q.nome).el.filter(e => e[0] === 'b' && mx >= e[3] && mx <= e[3] + e[5] && my >= e[4] && my <= e[4] + e[6] && e[5] < 420 && e[6] < 120).sort((a, b) => a[5] * a[6] - b[5] * b[6])[0];
    if (sob && c.M.length && t > .4) { g.fillStyle = 'rgba(255,255,255,.07)'; g.beginPath(); g.roundRect(sob[3], sob[4], sob[5], sob[6], 8); g.fill(); }
    g.restore();
    // o que está sendo explicado fica claro; o resto escurece um pouco
    const quer = r => r[2] >= W - 8 ? 0 : 1, sombra = lerp(ant ? quer(ant.F[ant.F.length - 1][1]) : 0, quer(c.F[0][1]), E(clamp(t / TROCA_CAP)));
    if (sombra > .01 && !previa) { g.globalAlpha = a0 * .46 * sombra; g.fillStyle = '#0A0E18'; g.beginPath(); g.roundRect(0, 0, W, H, 8); g.roundRect(F[0], F[1], F[2], F[3], 8); g.fill('evenodd'); }
    // menus e dicas abertos ficam por cima de tudo
    for (const p of tela(q.nome).pop) { g.globalAlpha = a0 * troca; g.drawImage(IMG[p[0]], p[1], p[2] + (1 - troca) * 6, p[3], p[4]); }
    if (troca < 1 && antes) for (const p of tela(antes).pop) if (!tela(q.nome).pop.length) { g.globalAlpha = a0 * (1 - troca); g.drawImage(IMG[p[0]], p[1], p[2], p[3], p[4]); }
    g.globalAlpha = 1;
    setCur(px + mx * z, py + my * z, press(t, c.q || []), Math.min(c.M.length ? P(t, .2, .5) : 0, sai));
    if (previa) { $('tc').style.display = 'none'; caps_(Tt); return; }
    $('tt').textContent = c.ti; $('tx').textContent = c.tx; const v = Math.min(EO(P(t, .25, .65)), 1 - P(t, c.d - .3, c.d - .02)), tc = $('tc'); tc.style.opacity = Math.min(v, sai); tc.style.transform = `translateY(${(1 - v) * 12 - flutua * .45}px)`;
  } };
}
