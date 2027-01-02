// Vídeos curtos da Loja feitos com as telas de verdade (Utilo Docs, PDF, Fotos, RGB, Gamepad, Record, Synth, Brilho e Tela, Desligar PC e Teletexto). O do Ditado é desenhado, porque na tela ele é só um círculo e o texto. Não são os tutoriais: 10 s, sem som,
// uma ideia por trecho. Motor: tutorial-telas.js. Gravar: previas.sh, que também emenda o fim no começo.

// O que os painéis da direita têm em comum: o monitor desenhado à esquerda, as telas em 2x e a câmera que se move.
const TV = 'left:64px;top:118px;width:660px;height:371px;border-radius:8px;overflow:hidden';
const monitor = () => {
  const app = (x, c) => `<rect x="${x}" y="345" width="20" height="20" rx="5" fill="${c}"/>`;
  return `<div class="abs" style="inset:-400px;background:linear-gradient(150deg,#101A2C 25%,#0B1220 75%)"></div>
      <div class="abs" style="left:338px;top:496px;width:112px;height:74px;background:linear-gradient(#3B4152,#2B303D);clip-path:polygon(14% 0,86% 0,100% 100%,0 100%)"></div><div class="abs" style="left:274px;top:566px;width:240px;height:12px;border-radius:6px;background:#4A5163"></div>
      <div class="abs" style="left:54px;top:108px;width:680px;height:391px;border-radius:14px;background:#14171F;border:1px solid #4A5163;box-shadow:0 18px 50px rgba(0,0,0,.4)"></div>
      <div class="abs" style="${TV}" id="bpc">${$('wall').innerHTML.replace('width="1280" height="720"', 'width="660" height="371"').replace(/id="(\w+)"/g, 'id="b$1"').replace(/url\(#/g, 'url(#b')}
        <svg class="abs" style="left:0;top:0" width="660" height="371"><rect x="96" y="46" width="330" height="212" rx="8" fill="#202226"/><rect x="96" y="46" width="330" height="26" rx="8" fill="#2A2D33"/><rect x="112" y="90" width="150" height="10" rx="5" fill="#E8EAEE"/>
        ${[116, 134, 152, 170, 188, 206].map((y, i) => `<rect x="112" y="${y}" width="${[290, 270, 296, 240, 284, 180][i]}" height="7" rx="3.5" fill="#8C93A1"/>`).join('')}<rect x="456" y="82" width="150" height="150" rx="8" fill="#F3F4F6"/><circle cx="531" cy="146" r="34" fill="none" stroke="#2F82E6" stroke-width="13" stroke-dasharray="140 74"/>
        <rect y="339" width="660" height="32" fill="#1C2433" opacity=".92"/>${app(268, '#4CC2FF')}${app(296, '#F2B532')}${app(324, '#34D399')}${app(352, '#F87171')}${app(380, '#A78BFA')}</svg></div>`;
};
const abrir = async (IMG, pasta, nomes) => { for (const n of nomes) { const i = new Image(); i.src = `file://${pasta}/${n}.png`; await i.decode(); IMG[n] = i; } return { dur: 10.5, capitulos: [] }; };
// uma tela por cima da outra, cada uma entrando em 0,13 s (ou no tempo dela): [[segundo, nome, tempo]]
const telasEm = (g, IMG, t, passos) => { let i = passos.findLastIndex(p => t >= p[0]); if (i < 0) i = 0; const v = i ? P(t, passos[i][0], passos[i][0] + (passos[i][2] || .13)) : 1; for (const [n, o] of [[i - 1, 1], [i, v]]) if (n >= 0 && o) { g.globalAlpha = o; g.drawImage(IMG[passos[n][1]], 0, 0); } g.globalAlpha = 1; };
const camera = (x, y, z) => { $('cam').style.transform = `translate(${640 - x * z}px,${330 - y * z}px) scale(${z})`; };
// [[segundo, x, y, zoom]], parada entre dois pontos iguais
const cameraEm = (t, K) => { const i = Math.max(1, K.findIndex(k => t <= k[0])), b = K.at(t > K.at(-1)[0] ? -1 : i), a = t > K.at(-1)[0] ? b : K[i - 1], v = E(P(t, a[0], b[0])); camera(lerp(a[1], b[1], v), lerp(a[2], b[2], v), lerp(a[3], b[3], v)); };
{
  const naFoto = (u, v) => [317 + 542 * u, 241.5 + 361.3 * v];
  tutorialDeTelas('previa_docs', { previa: true, areas: {}, caps: [
    { d: 3.4, tx: 'Endireita a foto do documento', s: [[0, 'al0'], [1.3, 'al1']], foco: [[0, [0, 52, 1216, 610]]], m: [[0, [860, 480]], [1.1, 'b:Auto-detectar bordas'], [1.9, 'b:Auto-detectar bordas'], [3.2, 'b:Documento']], q: [1.2] },
    { d: 3.2, tx: 'Tira a sombra e clareia o papel', s: [[0, 'al1'], [.8, 'fil_documento']], foco: [[0, [466, 108, 742, 418]]], m: [[0, 'b:Documento'], [1.5, 'b:Documento'], [2.8, [860, 500]]], q: [.7] },
    { d: 3.9, tx: 'Lê o texto e salva em PDF, Word ou Excel', s: [[0, 'ocr0'], [.7, 'ocr1'], [1.3, 'ocr2'], [2.5, 'exp']], foco: [[0, [320, 52, 888, 500]]], m: [[0, [860, 500]], [.5, 'b:Executar OCR'], [1.5, 'b:Executar OCR'], [2.3, 'b:Exportar'], [2.8, 'b:Exportar'], [3.4, [1010, 236]]], q: [.6, 2.4] },
  ] });
  tutorialDeTelas('previa_pdf', { previa: true, areas: {}, caps: [
    { d: 3.4, tx: 'Desenhe e escreva por cima do PDF', s: [[0, 'fer_ret'], [.5, 'ret', 1.1, 14], [1.6, 'ret_14'], [2.5, 'ret_cor']], foco: [[0, [290, 50, 920, 520]]], m: [[0, 'p0:300,300'], [.4, 'p0:56,166'], [.5, 'p0:56,166'], [1.6, 'p0:738,650'], [2.4, [1151, 402]], [2.8, [1151, 402]]], q: [2.45] },
    { d: 3.5, tx: 'Crie campos para preencher em qualquer leitor', s: [[0, 'fer_in'], [.6, 'cin', .9, 12], [1.5, 'cin_12'], [2.2, 'mar']], foco: [[0, 'p0:30,150,734,420']], m: [[0, 'p0:300,300'], [.5, 'p0:70,202'], [.6, 'p0:70,202'], [1.5, 'p0:724,236'], [2.6, 'p0:640,420']], q: [] },
    { d: 3.6, tx: 'A tarja apaga o texto do arquivo de verdade', s: [[0, 'fer_ta'], [.7, 'tar', 1.1, 12], [1.8, 'tar_f']], foco: [[0, 'p1:50,40,694,360']], m: [[0, 'p1:300,300'], [.6, 'p1:100,178'], [.7, 'p1:100,178'], [1.8, 'p1:240,202'], [2.8, 'p1:420,300']], q: [] },
  ] });
  // a colher, do cabo até a concha
  const COLHER = [[.6898, .1833], [.6796, .3056], [.6597, .4368], [.6324, .591], [.6097, .7035]].map(p => naFoto(...p));
  tutorialDeTelas('previa_fotos', { previa: true, areas: {}, caps: [
    { d: 3.2, tx: 'Ajuste luz e cor e compare o antes e o depois', s: [[0, 'comp', 2.8, 15]], foco: [[0, [292, 160, 916, 520]]], m: [[0, [588, 422]], [.67, [729, 422]], [2.07, [447, 422]], [2.8, [588, 422]]], q: [] },
    { d: 3.7, tx: 'Desfoque ou troque o fundo com IA, no seu PC', s: [[0, 'ia1'], [.8, 'iafor', 1.1, 11], [2.4, 'iatro']], foco: [[0, [292, 200, 916, 520]]], m: [[0, [860, 560]], [.6, 'b:Desfocar fundo'], [1.4, 'b:Desfocar fundo'], [2.2, 'b:Trocar fundo'], [2.7, 'b:Trocar fundo'], [3.4, [860, 640]]], q: [.7, 2.3] },
    { d: 3.6, tx: 'Pinte o que quer tirar e ele some', s: [[0, 'apa0'], [.4, 'apa', 1.5, 18], [2.3, 'apaanda'], [2.6, 'apaok']], foco: [[0, [292, 200, 916, 520]]], m: [[0, COLHER[0]], [.4, COLHER[0]], ...COLHER.slice(1).map((p, i) => [.4 + .3 * (i + 1), p]), [2.1, 'b:Apagar'], [2.8, 'b:Apagar'], [3.4, [880, 660]]], q: [2.2] },
  ] });
  tutorialDeTelas('previa_rgb', { previa: true, areas: {}, caps: [
    { d: 3.5, tx: 'Um clique e o PC inteiro muda', s: [[0, 'v1', 1.3, 39], [1.3, 'v2', 2.2, 66]], foco: [[0, [76, 84, 1184, 640]]], m: [[0, [1000, 640]], [1, [672, 520]], [1.6, [672, 520]], [2.8, [760, 600]]], q: [1.25] },
    { d: 3.4, tx: 'Cada peça com a sua luz, ou todas juntas', s: [[0, 'w1', 1.6, 48], [1.6, 'w2', 1.8, 54]], foco: [[0, [76, 80, 840, 440]]], m: [[0, [420, 330]], [1.3, 'b:Saídas RGB / ARGB'], [2.1, 'b:Saídas RGB / ARGB'], [3.2, [360, 420]]], q: [1.55] },
    { d: 3.6, tx: 'Monte a sua sequência e guarde em perfis', s: [[0, 'x1', 1.8, 54], [1.8, 'x2', 1.8, 54]], foco: [[0, [560, 84, 704, 420]], [1.5, [2, 84, 800, 440]]], m: [[0, [1080, 300]], [.4, [1080, 300]], [1.6, [40, 197]], [2.2, [40, 197]], [3.2, [330, 330]]], q: [1.75] },
  ] });
  // as cenas, a webcam e a gravação: a prévia do meio da janela é a do programa
  const camDaPrevia = k => [694 + (118 - 694) * k, 577 + (547 - 577) * k];
  tutorialDeTelas('previa_record', { previa: true, areas: {}, caps: [
    { d: 3.5, tx: 'Troque de cena com um clique', s: [[0, 'pre'], [.6, 'ts', .56, 20], [1.16, 'ts_20'], [1.6, 'tc', .56, 20], [2.16, 'tc_20'], [2.75, 'ta', .56, 20], [3.31, 'ta_20']], foco: [[0, [9, 88, 1192, 600]]], m: [[0, 'b:Só Tela'], [.8, 'b:Só Tela'], [1.4, 'b:Só Cam'], [1.8, 'b:Só Cam'], [2.6, 'b:Tela + Cam'], [2.9, 'b:Tela + Cam'], [3.5, [600, 420]]], q: [.55, 1.55, 2.7] },
    { d: 3.7, tx: 'Arraste a webcam e escolha o formato', s: [[0, 'ta_20'], [.35, 'd_esc'], [.45, 'da', .8, 24], [1.25, 'da_24'], [1.45, 'de', .45, 14], [1.9, 'de_14'], [2.3, 'dm_circulo'], [2.55, 'dm_hexagono'], [3.1, 'dm_organica']], foco: [[0, [9, 140, 1192, 600]]],
      m: [[0, [600, 420]], [.35, camDaPrevia(0)], [.45, camDaPrevia(0)], ...[.2, .35, .5, .65, .8, 1].map(x => [.45 + .8 * x, camDaPrevia(x * x * (3 - 2 * x))]), [1.4, [157, 486]], [1.45, [157, 486]], [1.9, [213, 418]], [2.4, 'b:Hexágono'], [2.65, 'b:Hexágono'], [2.95, 'b:Orgânica'], [3.3, 'b:Orgânica'], [3.7, [980, 700]]], q: [.4, 1.42, 2.5, 3.05] },
    { d: 3.3, tx: 'Grave tudo com um clique', s: [[0, 'dm_organica'], [.6, 'dg', 2.7, 81]], foco: [[0, [9, 206, 1192, 606]]], m: [[0, [980, 700]], [.45, 'b:Iniciar gravação'], [.8, 'b:Iniciar gravação'], [1.7, [700, 690]], [3.3, [560, 700]]], q: [.55] },
    ] });
  tutorialDeTelas('previa_gamepad', { previa: true, areas: {}, caps: [
    { d: 3.7, tx: 'Teste cada botão, analógico e gatilho ao vivo', s: [[0, 'a', 3.7, 111]], foco: [[0, [7, 58, 1138, 630]]], m: [], q: [] },
    { d: 3, tx: 'Faça um botão virar tecla, clique ou mídia', s: [[0, 'b', 3.7, 111]], foco: [[0, [476, 50, 594, 420]]], m: [[0, [700, 470]], [.6, 'z:X'], [1.1, 'z:X'], [1.85, [820, 194]], [2.5, [820, 194]], [3, [700, 300]]], q: [.95, 2.05] },
    { d: 3.8, tx: 'Um perfil para cada controle, que entra sozinho', s: [[0, 'c', 1.8, 54], [1.8, 'd', 2, 60]], foco: [[0, [7, 22, 1138, 630]]], m: [], q: [] },
  ] });
}

// Brilho e Tela: o painel de verdade à direita e, ao lado, o monitor que ele controla (desenhado: brilho, cor e entrada mudam junto).
{
  const L = 790, A = 20, N = 56, IMG = {};      // onde fica o painel e quantos quadros tem o arrastar do brilho
  const brilho = i => i < 26 ? 80 - 60 * E(i / 25) : i < 30 ? 20 : 20 + 65 * E((i - 30) / 25);
  SC.previa_brilho = { cam: [640, 330, 1], dur: 10.5, async preparar(_, pasta) {
    return abrir(IMG, pasta, [...Array(N).keys()].map(i => 'k_' + String(i).padStart(2, '0')).concat('lista', 'noturno', 'hdmi2'));
  }, build() {
    $('taskbar').style.display = 'none';
    const jogo = (x, c, d) => `<g transform="translate(${x},150)"><rect width="128" height="150" rx="12" fill="${c}"/><path d="${d}" fill="none" stroke="#fff" stroke-width="5" stroke-linecap="round" stroke-linejoin="round" transform="translate(39,44)"/></g>`;
    $('scene').innerHTML = monitor() + `
      <div class="abs" style="${TV};background:linear-gradient(140deg,#2A1650,#0F2A5C 60%,#0B4A63);opacity:0" id="bjogo"><svg width="660" height="371"><text x="34" y="62" font-size="24" font-weight="600" fill="#fff">Continuar jogando</text>
        ${jogo(34, '#7C3AED', 'M8 50 L25 8 L42 50 M15 34 H35')}${jogo(178, '#DB2777', 'M25 6 L44 25 L25 44 L6 25 Z')}${jogo(322, '#EA580C', 'M10 8 L42 25 L10 42 Z')}${jogo(466, '#0891B2', 'M25 6 A19 19 0 1 0 26 6 M25 16 V26 L33 32')}<rect x="30" y="146" width="136" height="158" rx="15" fill="none" stroke="#fff" stroke-width="3"/></svg></div>
      <div class="abs" style="${TV};background:#FF7A1A;mix-blend-mode:multiply;opacity:0" id="bcor"></div><div class="abs" style="${TV};background:#000;opacity:0" id="bluz"></div>
      <div class="abs" style="left:584px;top:138px;padding:9px 16px;border-radius:8px;background:rgba(20,22,28,.92);color:#fff;font-size:16px;font-weight:600;opacity:0" id="bosd">HDMI 2</div>
      <canvas id="bp" class="abs" width="920" height="1360" style="left:${L}px;top:${A}px;width:460px;height:680px;border-radius:8px;box-shadow:0 0 0 1px rgba(255,255,255,.08)"></canvas>`;
  }, render(t) {
    const g = $('bp').getContext('2d'), kf = clamp((t - .5) / 3 * (N - 1), 0, N - 1), k = Math.round(kf), v = brilho(k), pinta = (n, o = 1) => { g.globalAlpha = o; g.drawImage(IMG[n], 0, 0); };
    const lista = Math.min(P(t, 4.15, 4.3), 1 - P(t, 5.15, 5.27)), not = P(t, 5.1, 5.25), h2 = P(t, 7.5, 7.62);
    g.globalAlpha = 1; pinta('k_' + String(k).padStart(2, '0')); if (not) pinta('noturno', not); if (h2) pinta('hdmi2', h2);
    // o clarear de quem está com o mouse em cima
    const hov = (x, y, w, h, o) => { if (o > 0) { g.globalAlpha = .08 * o; g.fillStyle = '#fff'; g.beginPath(); g.roundRect(x * 2, y * 2, w * 2, h * 2, 16); g.fill(); } };
    hov(234, 230, 199, 36, Math.min(P(t, 3.8, 3.95), 1 - P(t, 4.3, 4.4))); hov(131, 274, 96, 34, Math.min(P(t, 7.1, 7.25), 1 - h2));
    if (lista) { g.globalAlpha = lista; g.drawImage(IMG.lista, 234 * 2, (270 + (1 - lista) * 6) * 2); hov(238, 270 + 100, 191, 32, Math.min(lista, P(t, 4.7, 4.85))); }
    // o monitor acompanha: escurece, esquenta e, na troca de entrada, apaga por um instante como um de verdade
    const apaga = Math.min(P(t, 7.65, 7.8), 1 - P(t, 8.15, 8.4)), outra = t > 8 ? 1 : 0;
    $('bluz').style.opacity = Math.max(.72 * (85 - v) / 65, apaga); $('bcor').style.opacity = .42 * E(P(t, 5.15, 5.7)); $('bjogo').style.opacity = outra; $('bosd').style.opacity = Math.min(P(t, 8.2, 8.4), 1 - P(t, 9.7, 9.9));
    const [x, y] = curPath(t, [[0, 56 + 6 + 113 * .8, 248], [.5, 56 + 6 + 113 * .8, 248], [3.5, 56 + 6 + 113 * .85, 248], [4, 340, 248], [4.3, 340, 248], [4.9, 330, 386], [5.2, 330, 386], [7.2, 180, 291], [7.8, 180, 291], [8.6, 250, 600]]), arrasta = t > .5 && t < 3.5;
    setCur(L + (arrasta ? 56 + 6 + 113 * v / 100 : x), A + (arrasta ? 248 : y), arrasta ? .6 : press(t, [4.12, 5.08, 7.5]), 1);
    caps(t, [[-1, 3.5, 'O brilho de cada monitor, sem usar os botões dele'], [3.7, 6.6, 'Cores mais quentes para a noite'], [6.8, 12, 'Troque de entrada com um clique ou um atalho']]);
  } };
}

// Desligar PC: o painel de verdade e o monitor que ele desliga. As telas: e0-e6 (editor do perfil), t0-t6 (timer) e w59-w01 (o aviso do último minuto, um por segundo).
{
  const L = 790, A = 20, IMG = {}, w = n => 'w' + String(n).padStart(2, '0');
  // quantos segundos o aviso mostra: os três primeiros no ritmo de verdade, o resto corre
  const resta = t => clamp(Math.round(t < 9 ? 59 - Math.floor((t - 8.05) / .5) : 57 - 56 * E(P(t, 9, 9.8))), 1, 59);
  SC.previa_desligar = { cam: [640, 330, 1], dur: 10.5, preparar: (_, pasta) => abrir(IMG, pasta, ['e0', 'e1', 'e2', 'e3', 'e4', 'e5', 'e6', 't0', 't1', 't2', 't3', 't4', 't5', 't6', ...[...Array(59).keys()].map(i => w(i + 1))]), build() {
    $('taskbar').style.display = 'none';
    $('scene').innerHTML = monitor() + `<div class="abs" style="${TV};background:#000;opacity:0" id="noite"></div><div class="abs" style="left:391px;top:490px;width:6px;height:3px;border-radius:2px;background:#4CC2FF" id="led"></div>
      <canvas id="dp" class="abs" width="920" height="1360" style="left:${L}px;top:${A}px;width:460px;height:680px;border-radius:8px;box-shadow:0 0 0 1px rgba(255,255,255,.08)"></canvas>
      <canvas id="av" class="abs" width="716" height="300" style="left:776px;top:232px;width:458px;height:192px;border-radius:10px;opacity:0"></canvas>`;
  }, render(t) {
    telasEm($('dp').getContext('2d'), IMG, t, [[-1, 'e0'], [.75, 'e1'], [1, 'e2'], [1.75, 'e3'], [2, 'e4'], [3.15, 'e5'], [3.4, 'e6', .2], [5.55, 't0', .25], [6.35, 't1'], [6.6, 't2', .2], [7.1, 't4', .05], [7.6, 't6', .05]]);
    const sai = E(P(t, 7.75, 8)), entra = EO(P(t, 7.95, 8.2)), fora = P(t, 9.85, 10), apaga = P(t, 9.9, 10.1);
    $('dp').style.opacity = 1 - sai; $('dp').style.transform = `translateY(${40 * sai}px)`;
    $('av').getContext('2d').drawImage(IMG[w(resta(t))], -158, -114); $('av').style.opacity = Math.min(entra, 1 - fora); $('av').style.transform = `translateY(${(1 - entra) * 24}px)`;
    $('noite').style.opacity = apaga; $('led').style.background = apaga < .5 ? '#4CC2FF' : '#F2A33C';
    cameraEm(t, [[0, 906, 345, 1.3], [5.4, 906, 345, 1.3], [5.9, 906, 262, 1.3], [7.6, 906, 262, 1.3], [8.2, 640, 330, 1]]);
    const [x, y] = curPath(t, [[0, 200, 560], [.2, 200, 560], [.85, 347, 311], [1.15, 347, 311], [1.8, 335, 258], [2.2, 335, 258], [3.2, 413, 415], [3.55, 413, 415], [4.3, 300, 560], [5.5, 300, 560], [6.4, 230, 268], [6.75, 230, 268], [7.5, 250, 420], [8.4, 330, 520]]);
    setCur(L + x, A + y, press(t, [1, 2, 3.4, 6.6]), 1 - P(t, 9.3, 9.6));
    caps(t, [[-1, 3.05, 'Escolha os dias e o horário'], [3.2, 5.45, 'Ou siga a sua escala, como 12 × 36'], [5.6, 7.75, 'Ou marque um timer'], [7.9, 12, 'Ele avisa um minuto antes e desliga o PC']]);
  } };
}

// Utilo Synth: a janela de verdade gravada enquanto toca (k_NNN, 30 por segundo) e os quadros do vídeo tutorial que ela cria (v_NNN, do próprio LessonRenderer). Música: Minueto em Sol.
{
  const X = 213, Y = 16, TR = 6.3; let atual = null, pasta;
  const nome = t => t < TR + .3 ? 'k_' + String(Math.round(20 + 30 * Math.min(t, TR)) + 1).padStart(3, '0') : null, aula = t => 'v_' + String(clamp(Math.round((t - TR) * 30), 0, 149)).padStart(3, '0');
  const ler = async n => { const i = new Image(); i.src = `file://${pasta}/${n}.jpg`; await i.decode(); return i; };
  SC.previa_synth = { cam: [640, 330, 1], dur: 10.5, preparar: async (_, p) => { pasta = p; return { dur: 10.5, capitulos: [] }; }, async carregar(t) { atual = [nome(t) && await ler(nome(t)), t >= TR && await ler(aula(t))]; }, build() {
    $('taskbar').style.display = 'none';
    $('scene').innerHTML = `<div class="abs" style="inset:-400px;background:linear-gradient(150deg,#101A2C 25%,#0B1220 75%)"></div>
      <canvas id="sj" class="abs" width="1536" height="1080" style="left:${X}px;top:${Y}px;width:853px;height:600px;border-radius:8px;box-shadow:0 0 0 1px rgba(255,255,255,.1),0 18px 50px rgba(0,0,0,.4)"></canvas>
      <canvas id="sv" class="abs" width="1920" height="1080" style="left:110px;top:20px;width:1060px;height:596px;border-radius:8px;box-shadow:0 0 0 1px rgba(255,255,255,.1),0 18px 50px rgba(0,0,0,.4)"></canvas>`;
  }, render(t) {
    if (!atual) return;
    const [k, v] = atual, entra = EO(P(t, TR, TR + .3));
    if (k) $('sj').getContext('2d').drawImage(k, 0, 0); if (v) $('sv').getContext('2d').drawImage(v, 0, 0);
    $('sj').style.opacity = 1 - entra; $('sv').style.opacity = entra; $('sv').style.transform = `scale(${.94 + .06 * entra})`;
    cameraEm(t, [[0, 640, 424, 1.38], [1.5, 640, 424, 1.38], [2.5, 812, 205, 1.5], [5.7, 812, 205, 1.5], [6.4, 640, 330, 1]]);
    const [x, y] = curPath(t, [[0, 900, 300], [1.6, 900, 300], [2.75, 680, 154], [5.4, 680, 154], [6.1, 840, 330]]);
    setCur(x, y, press(t, [2.93, 5.4]), 1 - P(t, TR - .1, TR + .1));
    caps(t, [[-1, 2.55, 'Ligue o seu teclado e toque'], [2.7, 6.1, 'Grave com um clique'], [6.4, 12, 'E crie um vídeo para aprender a música']]);
  } };
}

// Teletexto: o painel (p_NNN, com o mouse em mouse.json) e o teleprompter (t_NNN, só a faixa de cima), gravados do programa por cima de um estúdio desenhado (estudio.png).
{
  const TI = 5.75; let atual = null, pasta, MX = [];
  const ler = async n => { const i = new Image(); i.src = `file://${pasta}/${n}`; await i.decode(); return i; }, num = (x, i) => `${x}_${String(i).padStart(3, '0')}.jpg`;
  const doPainel = t => clamp(Math.round(t / TI * (MX.length - 1)), 0, MX.length - 1), doTele = t => clamp(Math.round((t - TI - .35) * 30), 0, 169);
  SC.previa_teletexto = { cam: [640, 330, 1], dur: 10.5, preparar: async (T, p) => { pasta = p; MX = T.mouse; for (const i of document.querySelectorAll('.estudio')) { i.src = `file://${p}/estudio.png`; await i.decode(); } return { dur: 10.5, capitulos: [] }; },
    async carregar(t) { atual = { p: t < TI + .4 ? await ler(num('p', doPainel(t))) : null, t: t > TI + .3 ? await ler(num('t', doTele(t))) : null }; }, build() {
    $('taskbar').style.display = 'none';
    const tela = id => `<div class="abs" id="${id}" style="left:0;top:0;width:1280px;height:720px;transform-origin:0 0;overflow:hidden;border-radius:0"><img class="estudio" style="width:1280px;height:720px;display:block">`;
    $('scene').innerHTML = `<div class="abs" style="inset:-400px;background:linear-gradient(150deg,#101A2C 25%,#0B1220 75%)"></div>${tela('ve')}</div>${tela('eu')}<canvas id="tp" class="abs" width="920" height="1362" style="left:808px;top:14px;width:460px;height:681px;border-radius:8px"></canvas>
      <canvas id="te" class="abs" width="1520" height="400" style="left:260px;top:0;width:760px;height:200px"></canvas></div>
      ${[['ttEu', 40, 'Na sua tela'], ['ttVe', 650, 'Na gravação']].map(([i, x, tx]) => `<div class="abs" id="${i}" style="left:${x}px;top:112px;width:590px;text-align:center;color:#F2F2F2;font-size:20px;font-weight:600">${tx}</div>`).join('')}`;
  }, render(t) {
    if (!atual) return;
    const { p, t: tele } = atual, cai = P(t, TI, TI + .28) ** 2, entra = EO(P(t, TI + .35, TI + .6)), lado = E(P(t, 8, 8.55));
    if (p) $('tp').getContext('2d').drawImage(p, 1616, 28, 920, 1362, 0, 0, 920, 1362); $('tp').style.transform = `translateY(${720 * cai}px)`;
    if (tele) $('te').getContext('2d').drawImage(tele, 0, 0); $('te').style.opacity = entra;
    // no fim, as duas telas lado a lado: a da pessoa e a que a gravação mostra
    const poe = (id, x, o) => { const z = lerp(1, 590 / 1280, lado), e = $(id); e.style.transform = `translate(${lerp(0, x, lado)}px,${lerp(0, 152, lado)}px) scale(${z})`; e.style.borderRadius = 18 * lado + 'px'; e.style.opacity = o; };
    poe('eu', 40, 1); poe('ve', 650, 1); $('ttEu').style.opacity = $('ttVe').style.opacity = P(t, 8.4, 8.65);
    cameraEm(t, [[0, 806, 245, 1.35], [2.2, 806, 245, 1.35], [2.9, 768, 275, 1.25], [5.7, 768, 275, 1.25], [6.3, 640, 245, 1.34], [7.9, 640, 245, 1.34], [8.4, 640, 330, 1]]);
    const [mx, my, b] = MX[doPainel(t)] || [0, 0, 0]; setCur(mx, my, b ? 1 : 0, 1 - P(t, TI, TI + .2));
    $('cap').style.left = t < TI ? '34%' : '50%';
    caps(t, [[-1, 2.45, 'Guarde os roteiros em pastas'], [2.6, 5.6, 'Dê a cada linha a sua velocidade'], [5.95, 8, 'Leia olhando para a câmera'], [8.2, 12, 'Quem assiste não vê o texto']]);
  } };
}

// Ditado: um editor de texto, o círculo do microfone no alto da tela (as medidas e os tempos do DitadoIndicador.cs) e as palavras chegando aos pedaços, como no programa.
{
  const X = 640, Y = 36, DESCE = .9, FALA = 1.75, CALA = 6.35, SAI = 8.05;
  const TEXTO = [[2.5, 'Oi, Marina! '], [3, 'Terminei a proposta '], [3.55, 'e já coloquei '], [3.95, 'os valores novos. '], [4.75, 'Se estiver tudo certo, '], [5.3, 'envio para o cliente '], [5.9, 'amanhã às dez '], [6.5, 'da manhã.']];
  const volta = x => 1 + 1.55 * (x - 1) ** 3 + .55 * (x - 1) ** 2;      // BackEase de saída, com 0,55 de folga
  SC.previa_ditado = { cam: [640, 254, 1.3], dur: 10.5, preparar: () => ({ dur: 10.5, capitulos: [] }), build() {
    $('scene').innerHTML = `<div class="win" style="left:262px;top:84px;width:756px;height:520px"><div class="bar" style="height:44px;font-size:13px;color:#F2F2F2">${ICO(G.note, '#4CC2FF')}<span style="margin-left:10px;flex:1">Mensagem para a Marina</span>${ICO(G.min, '#bbb', 14)}<span style="width:16px"></span>${ICO(G.x, '#bbb', 14)}</div>
      <div style="padding:30px 34px;font-size:25px;line-height:1.55;color:#F2F2F2">${TEXTO.map(([, x], i) => `<span id="dt${i}">${x}</span>`).join('')}<span id="dtc" style="position:absolute;width:2px;height:29px;background:#F2F2F2"></span></div></div>
      <div class="abs" id="dm" style="left:${X - 36}px;top:0;width:72px;height:72px;z-index:40">
        <div class="abs" id="dl" style="inset:4px;border-radius:50%;background:radial-gradient(circle closest-side,rgba(76,194,255,.56) 62%,rgba(76,194,255,0))"></div>
        <div class="abs" id="df" style="inset:14px;border-radius:50%;background:#2B2B2B;border:1px solid rgba(255,255,255,.1)"></div><div class="abs" id="da" style="inset:14px;border-radius:50%;border:1.5px solid #4CC2FF"></div>
        <svg class="abs" id="di" style="left:26px;top:26px" width="20" height="20"><path d="M10,2.2 A2.9,2.9 0 0 1 12.9,5.1 V9.4 A2.9,2.9 0 0 1 7.1,9.4 V5.1 A2.9,2.9 0 0 1 10,2.2 Z" fill="#fff"/><path d="M4.7,9.2 A5.3,5.3 0 0 0 15.3,9.2 M10,14.6 V17.6" fill="none" stroke="#fff" stroke-width="1.6" stroke-linecap="round"/></svg>
        <svg class="abs" id="dx" style="left:26px;top:26px" width="20" height="20"><path d="M5.2,5.2 L14.8,14.8 M14.8,5.2 L5.2,14.8" fill="none" stroke="#fff" stroke-width="1.6" stroke-linecap="round"/></svg></div>`;
  }, render(t) {
    $('dm').style.transform = `translateY(${-72 * (1 - volta(P(t, DESCE, DESCE + .52))) - 72 * P(t, SAI + .05, SAI + .21) ** 3}px)`;
    const voz = EO(P(t, FALA, FALA + .15)) * (1 - EO(P(t, CALA, CALA + .32))), em = EO(P(t, 7.4, 7.55)) * (1 - P(t, SAI + .2, SAI + .3));
    $('da').style.opacity = voz; $('dl').style.opacity = voz; $('dl').style.transform = `scale(${1.01 - .09 * Math.cos((t - FALA) * Math.PI / .7)})`;
    $('df').style.background = `rgb(${43 + 22 * em},${43 + 22 * em},${43 + 22 * em})`;
    $('di').style.opacity = 1 - em; $('di').style.transform = `rotate(${90 * em}deg)`; $('dx').style.opacity = em; $('dx').style.transform = `rotate(${90 * em - 90}deg)`;
    let fim = null; TEXTO.forEach(([q], i) => { $('dt' + i).style.opacity = P(t, q, q + .1); if (t >= q) fim = i; });
    const c = $('dtc'), pai = c.parentNode, um = $('dt' + (fim ?? 0)), r = um.getClientRects(), u = r[fim == null ? 0 : r.length - 1], b = pai.getBoundingClientRect(), z = 1.3;
    c.style.left = ((fim == null ? u.left : u.right) - b.left) / z + 1 + 'px'; c.style.top = (u.top - b.top) / z + 49 + 'px';
    c.style.opacity = t % 1.06 < .6 || TEXTO.some(([q]) => t >= q && t < q + .5) ? 1 : 0;
    const [x, y] = curPath(t, [[0, 742, 330], [6.75, 742, 330], [7.45, X + 2, Y + 3], [8.5, X + 2, Y + 3], [9.5, 742, 330]]); setCur(x, y, press(t, [SAI]));
    caps(t, [[-1, 2.35, 'Ligue o Ditado e comece a falar'], [2.45, 6.6, 'O texto aparece enquanto você fala'], [6.75, 8.5, 'Para parar, clique no ×'], [8.6, 12, 'Tudo no seu PC, sem internet']]);
  } };
}
