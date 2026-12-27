// Vídeos curtos da Loja feitos com as telas de verdade (Utilo Docs, PDF, Fotos, RGB, Record e Brilho e Tela). Não são os tutoriais: 10 s, sem som, uma ideia por trecho.
// Motor: tutorial-telas.js. Gravar: previas.sh, que também emenda o fim no começo.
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
}

// Brilho e Tela: o painel de verdade à direita e, ao lado, o monitor que ele controla (desenhado: brilho, cor e entrada mudam junto).
{
  const L = 790, A = 20, N = 56, IMG = {};      // onde fica o painel e quantos quadros tem o arrastar do brilho
  const brilho = i => i < 26 ? 80 - 60 * E(i / 25) : i < 30 ? 20 : 20 + 65 * E((i - 30) / 25);
  const TV = 'left:64px;top:118px;width:660px;height:371px;border-radius:8px;overflow:hidden';
  SC.previa_brilho = { cam: [640, 330, 1], dur: 10.5, async preparar(_, pasta) {
    for (const n of [...Array(N).keys()].map(i => 'k_' + String(i).padStart(2, '0')).concat('lista', 'noturno', 'hdmi2')) { const i = new Image(); i.src = `file://${pasta}/${n}.png`; await i.decode(); IMG[n] = i; }
    return { dur: 10.5, capitulos: [] };
  }, build() {
    $('taskbar').style.display = 'none';
    const app = (x, c) => `<rect x="${x}" y="345" width="20" height="20" rx="5" fill="${c}"/>`;
    const jogo = (x, c, d) => `<g transform="translate(${x},150)"><rect width="128" height="150" rx="12" fill="${c}"/><path d="${d}" fill="none" stroke="#fff" stroke-width="5" stroke-linecap="round" stroke-linejoin="round" transform="translate(39,44)"/></g>`;
    $('scene').innerHTML = `<div class="abs" style="inset:0;background:linear-gradient(150deg,#101A2C,#0B1220)"></div>
      <div class="abs" style="left:338px;top:496px;width:112px;height:74px;background:linear-gradient(#3B4152,#2B303D);clip-path:polygon(14% 0,86% 0,100% 100%,0 100%)"></div><div class="abs" style="left:274px;top:566px;width:240px;height:12px;border-radius:6px;background:#4A5163"></div>
      <div class="abs" style="left:54px;top:108px;width:680px;height:391px;border-radius:14px;background:#14171F;border:1px solid #4A5163;box-shadow:0 18px 50px rgba(0,0,0,.4)"></div>
      <div class="abs" style="${TV}" id="bpc">${$('wall').innerHTML.replace('width="1280" height="720"', 'width="660" height="371"').replace(/id="(\w+)"/g, 'id="b$1"').replace(/url\(#/g, 'url(#b')}
        <svg class="abs" style="left:0;top:0" width="660" height="371"><rect x="96" y="46" width="330" height="212" rx="8" fill="#202226"/><rect x="96" y="46" width="330" height="26" rx="8" fill="#2A2D33"/><rect x="112" y="90" width="150" height="10" rx="5" fill="#E8EAEE"/>
        ${[116, 134, 152, 170, 188, 206].map((y, i) => `<rect x="112" y="${y}" width="${[290, 270, 296, 240, 284, 180][i]}" height="7" rx="3.5" fill="#8C93A1"/>`).join('')}<rect x="456" y="82" width="150" height="150" rx="8" fill="#F3F4F6"/><circle cx="531" cy="146" r="34" fill="none" stroke="#2F82E6" stroke-width="13" stroke-dasharray="140 74"/>
        <rect y="339" width="660" height="32" fill="#1C2433" opacity=".92"/>${app(268, '#4CC2FF')}${app(296, '#F2B532')}${app(324, '#34D399')}${app(352, '#F87171')}${app(380, '#A78BFA')}</svg></div>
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
