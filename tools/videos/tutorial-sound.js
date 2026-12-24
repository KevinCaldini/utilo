// ---------------------------------------------------------------- Tutorial do Utilo Sound (o ícone "i" da janela)
// Sem narração: cada capítulo tem um texto na tela pelo tempo de uma leitura calma, e a tela flutua de leve enquanto isso.
// Música em tutorial-sound.py. Quadros: node render.js tutorial_sound <pasta> 30
(() => {
  const D = SND, W = 860, H = 558, TROCA = .75;
  const ease = (t, a, b) => E(P(t, a, b));
  const linha = (x, y, w, texto, o = {}) => `${o.sob ? `<rect x="${x}" y="${y}" width="${w}" height="32" rx="4" fill="#ffffff14"/>` : ''}${o.g ? D.risco(o.g, x + 8, y + 6) : ''}${D.tx(x + (o.g ? 36 : 10), y + 20.5, texto, 12.5, '#F2F2F2')}${o.certo ? D.risco(D.G.certo, x + w - 28, y + 6, '#4CC2FF', 1.6) : ''}`;
  const lista = (x, y, w, h, v, dentro) => v <= 0 ? '' : `<g opacity="${v}" transform="translate(0,${(1 - v) * -6})"><rect x="${x}" y="${y}" width="${w}" height="${h}" rx="8" fill="#2C2C2C" stroke="#ffffff33"/>${dentro}</g>`;
  const abre = (t, a, b) => Math.min(EO(P(t, a, a + .2)), 1 - P(t, b, b + .15));
  const caixinha = (x, y, on) => `<rect x="${x + .5}" y="${y + .5}" width="16" height="16" rx="3" fill="${on ? '#4CC2FF' : 'none'}" stroke="${on ? '#4CC2FF' : '#9A9A9A'}"/>${on ? D.risco('M3.500,8.500 L7,12 L13,5', x, y, '#000', 1.6) : ''}`;

  // foco: o que fica claro (x, y, largura, altura na janela); z: aproximação; c: onde a câmera olha (padrão: o meio do foco)
  // e(t, s): muda o estado da tela; m: caminho do mouse [tempo, x, y]; q: cliques; por(t): o que aparece por cima
  const CAP = [
    { ti: 'Utilo Sound', tx: 'Uma mesa de som para o seu PC: junta microfone, programas e músicas e manda tudo para onde você quiser.', foco: [0, 0, W, H], z: .9 },
    { ti: 'As três áreas', tx: 'Dispositivo de Entrada é o seu microfone. Entrada Virtual são programas e músicas. Dispositivo de Saída é onde você ouve.', z: .92, c: [430, 279],
      focoEm: t => t < 3.4 ? [12, 48, 415, 272] : t < 6.4 ? [433, 48, 415, 272] : [12, 326, 836, 220] },
    { ti: 'Escolha o microfone', tx: 'Clique no nome do card e escolha o aparelho na lista.', foco: [12, 48, 415, 272], z: 1.42, m: [[0, 330, 330], [1.3, 110, 68], [2.6, 110, 68], [3.4, 120, 147], [9, 120, 147]], q: [1.7, 4.1],
      por: t => lista(20, 84, 262, 112, abre(t, 1.75, 4.2), linha(24, 90, 254, 'Nenhum', { sob: t > 2.6 && t < 3.1 }) + linha(24, 122, 254, 'HyperX Quadcast', { sob: t > 3.1, certo: true }) + linha(24, 154, 254, 'Webcam C920')) },
    { ti: 'Volume', tx: 'Gire a roda do mouse sobre o dial, arraste em volta dele ou clique e digite o valor. Dois cliques voltam ao zero.', foco: [12, 48, 415, 272], z: 1.5, c: [170, 190], m: [[0, 120, 147], [1, 116, 235], [20, 116, 235]], q: [7.3, 7.5],
      e: (t, s) => { s.ganho = Math.round(t < 7.5 ? 18 * ease(t, 1.6, 3.4) - 26 * ease(t, 4.2, 6.2) : -8 * (1 - EO(P(t, 7.5, 7.7)))); s.sobGanho = t > .8; } },
    { ti: 'Noise Gate, Comp e Supressor', tx: 'O Noise Gate corta o ruído nas pausas. O Comp deixa o volume da voz constante. O Supressor usa IA para tirar chiado e ventoinha até enquanto você fala.', foco: [193, 118, 88, 194], z: 1.7, c: [215, 205], m: [[0, 116, 235], [1, 236, 168], [4.2, 236, 168], [4.8, 254, 230], [7.8, 254, 230], [8.4, 236, 292], [20, 236, 292]],
      e: (t, s) => { s.gate = Math.round(6 * ease(t, 1.4, 3) * 2) / 2; s.comp = Math.round(4 * ease(t, 5.2, 6.6) * 2) / 2; s.sup = Math.round(12 * ease(t, 8.7, 10.6)) * 5; s.sobGate = t > .9 && t < 4.5; s.sobComp = t > 4.5 && t < 8; s.sobSup = t > 8; const cala = clamp(Math.sin(t * 1.9) * 3); s.voz *= 1 - .92 * cala; s.gateFx = cala * (s.gate > 1 ? .9 : 0); s.compFx = D.vida(t).compFx * (1 - cala) * s.comp / 4; s.supFx = s.sup / 100 * (.35 + .4 * cala); } },
    { ti: 'Mono, Solo e Mudo', tx: 'Mono: a voz toca igual nos dois ouvidos. Solo: só este canal toca. Mudo: corta o som do canal.', foco: [296, 118, 123, 120], z: 1.7, c: [270, 185], m: [[0, 236, 292], [.9, 330, 142], [2.6, 330, 142], [3, 330, 180], [4.8, 330, 180], [5.2, 330, 218], [20, 330, 218]], q: [1.2, 3.2, 4.6, 5.5, 7.4],
      e: (t, s) => { s.gate = 6; s.mono = EO(P(t, 1.2, 1.35)); s.solo = abre(t, 3.2, 4.6); s.mudo = abre(t, 5.5, 7.4); s.voz *= 1 - s.mudo; s.mus *= 1 - s.solo; } },
    { ti: 'Entrada Virtual', tx: 'Traga o som de um programa, de todo o computador ou de músicas. A seta em círculo atualiza a lista, e Selecionar programa aceita até um que esteja fechado.', foco: [433, 48, 415, 284], z: 1.42, m: [[0, 330, 218], [1.3, 520, 68], [2.4, 520, 68], [3.2, 691, 141], [5, 691, 141], [6, 540, 164], [20, 540, 164]], q: [1.7, 3.6, 7.2],
      e: (t, s) => { s.nome = t < 7.2 ? 'Escolher' : 'Spotify'; s.setaX = t < 7.2 ? 114 : 110; s.mus *= P(t, 7.2, 8); },
      por: t => lista(441, 84, 274, 244, abre(t, 1.75, 7.25), linha(445, 90, 266, 'Todo o áudio do computador', { g: D.G.som }) + D.tx(455, 143, 'Programas com som', 11.5, '#A8A8A8', 'start', 600)
        + `<g transform="rotate(${360 * ease(t, 3.65, 4.4)},690,139)">${D.zera(683, 140, t > 3 && t < 5.4 ? '#4CC2FF' : '#C4C4C4')}</g>` + linha(445, 150, 266, 'Spotify', { g: D.G.nota, sob: t > 5.7 }) + (t > 4.3 ? `<g opacity="${P(t, 4.3, 4.6)}">${linha(445, 182, 266, 'Firefox', { g: D.G.nota })}</g>` : '') + linha(445, 214, 266, 'Selecionar programa (.exe)...', { g: D.G.pasta }) + D.tx(455, 267, 'Arquivos', 11.5, '#A8A8A8', 'start', 600) + linha(445, 278, 266, 'Escolher arquivos…', { g: D.G.pasta })) },
    { ti: 'Tocar arquivos', tx: 'Funciona com MP3, WAV, FLAC, OGG e M4A. Clique na barra, ou arraste, para ir a qualquer ponto da música.', foco: [717, 211, 124, 58], z: 1.8, c: [670, 215], m: [[0, 540, 164], [1.3, 742, 243], [2.4, 742, 243], [3, 790, 243], [4, 790, 243], [5.6, 762, 243], [6.4, 805, 243], [20, 805, 243]], q: [3.2],
      e: (t, s) => { s.nome = 'Minha música.mp3'; s.setaX = 180; const x = curPath(t, CAP[7].m)[0]; const mouse = clamp((x - 732) / 94); s.toca = { dur: 214, em: t < 3.2 ? .09 + t * .004 : t < 4 ? mouse : t < 6.4 ? mouse : mouse + (t - 6.4) * .004, sob: t > 1.1 }; } },
    { ti: 'Graves, Médios e Agudos', tx: 'Graves dão corpo, médios dão clareza e agudos dão brilho. Aumente ou diminua até soar bem para você.', foco: [614, 118, 88, 194], z: 1.7, c: [610, 205], m: [[0, 805, 243], [1, 660, 168], [3, 660, 168], [3.4, 677, 230], [5.2, 677, 230], [5.6, 660, 292], [20, 660, 292]],
      e: (t, s) => { const q = v => Math.round(v * 2) / 2; s.grav = q(4 * ease(t, 1.2, 2.6)); s.med = q(3 * ease(t, 3.5, 4.8)); s.agu = q(-2.5 * ease(t, 5.8, 7)); s.sobGrav = t > .9 && t < 3.2; s.sobMed = t > 3.2 && t < 5.4; s.sobAgu = t > 5.4; } },
    { ti: 'Dispositivo de Saída', tx: 'Seu fone ou suas caixas. As barras L e R mostram o volume do lado esquerdo e do direito, e o EQ liga os ajustes de graves, médios e agudos.', foco: [12, 326, 836, 220], z: 1.18, m: [[0, 660, 292], [1.2, 320, 440], [4.4, 320, 440], [5.4, 266, 520], [20, 266, 520]], q: [5.8, 7.2],
      e: (t, s) => { s.eq = 1 - abre(t, 5.8, 7.2); } },
    { ti: 'Monitorar', tx: 'Marque o que você quer ouvir nesta saída. Saída do PC traz o som do Windows, separado da sua voz, em quantas saídas você quiser.', foco: [604, 330, 242, 210], z: 1.5, c: [630, 420], m: [[0, 266, 520], [1.2, 750, 519], [2.4, 750, 519], [3.2, 704, 447], [20, 704, 447]], q: [1.6, 3.8],
      e: (t, s) => { s.monitora = t < 3.8 ? 'PC, E1, EV1' : 'PC, EV1'; s.sobMon = t > 1.1 && t < 2.6; },
      por: t => lista(608, 334, 227, 164, abre(t, 1.65, 99), D.tx(620, 353, 'Ouvir nesta saída', 11.5, '#A8A8A8', 'start', 600) + (t > 3 ? '<rect x="612" y="429" width="219" height="30" rx="4" fill="#ffffff14"/>' : '')
        + [['Saída do PC (HI-FI Cable)', true], ['Todo o áudio do PC (WASAPI)', false], ['E1  Microfone', t < 3.8], ['EV1  Música', true]].map(([nome, on], i) => caixinha(620, 367 + i * 34, on) + D.tx(646, 380 + i * 34, nome, 12.5)).join('')) },
    { ti: 'Mandar para jogos e chamadas', tx: 'Ligue o botão Utilo Sound nos cards que os outros devem ouvir: o microfone, a música ou os dois.', foco: [296, 262, 123, 48], z: 1.3, c: [430, 200], m: [[0, 704, 447], [1.2, 350, 288], [2.6, 350, 288], [4, 770, 288], [20, 770, 288]], q: [1.7, 4.5],
      focoEm: t => t < 3.2 ? [296, 262, 123, 48] : [717, 262, 123, 48],
      e: (t, s) => { s.liga = EO(P(t, 1.7, 1.85)); s.ligaV = EO(P(t, 4.5, 4.65)); s.sobUs = t > 1 && t < 3; s.sobUsV = t > 3.8; } },
    { ti: 'No Discord', tx: 'Nas configurações de voz, em dispositivo de entrada, escolha Utilo Sound - Entrada. Se não aparecer, procure CABLE Output: é o mesmo.', fora: true, m: [[0, 640, 520], [1.4, 560, 262], [2.6, 560, 262], [3.4, 560, 338], [20, 560, 338]], q: [1.9, 4.2] },
    { ti: 'Gravador', tx: 'Escolha os canais e o formato, WAV ou MP3, e clique em Gravar. As gravações prontas ficam na lista embaixo.', foco: [612, 44, 246, 512], z: 1.12, c: [560, 279], m: [[0, 560, 300], [1.2, 664, 21], [2, 664, 21], [3, 830, 214], [4, 830, 214], [4.8, 735, 162], [20, 735, 162]], q: [1.5, 3.4, 5.3],
      e: (t, s) => { s.sobGrava = t > 1 && t < 2.3; s.liga = s.ligaV = 1; },
      por: (t, s) => { const v = EO(P(t, 1.55, 1.85)); if (v <= 0) return ''; const mp3 = t > 3.4, g = Math.max(0, t - 5.3), nivel = g > 0 ? s.voz : 0;
        const item = (y, n) => `<rect x="622.5" y="${y}" width="225" height="40" rx="6" fill="#ffffff0f" stroke="#ffffff17"/>${D.tx(633, y + 17, n, 11.5, '#F2F2F2')}${D.tx(633, y + 32, 'WAV  •  12 MB', 10, '#A8A8A8')}${D.risco(D.G.play, 796, y + 10)}${D.risco(D.G.lixo, 820, y + 10)}`;
        return `<g clip-path="url(#cg)"><clipPath id="cg"><rect x="0" y="42" width="860" height="516"/></clipPath><g transform="translate(${(1 - v) * 250},0)"><rect x="612" y="42" width="248" height="516" fill="#262B3B"/><path d="M612.500,42 V558" stroke="#ffffff18"/>${D.tx(626, 68, 'Gravador', 14, '#F2F2F2', 'start', 600)}
        <rect x="622.5" y="80.500" width="225" height="150" rx="6" fill="#ffffff0f" stroke="#ffffff17"/>${D.tx(735, 116, '0:' + String(Math.floor(g)).padStart(2, '0'), 27, '#F2F2F2', 'middle', 600)}
        ${[0, 1].map(i => `<rect x="634" y="${126 + i * 7}" width="202" height="4" rx="2" fill="#ffffff1c"/><rect x="634" y="${126 + i * 7}" width="${202 * nivel}" height="4" rx="2" fill="${D.cor(nivel)}"/>`).join('')}
        ${g > 0 ? D.bt(634, 146, 98, 32, 'Pausar', 0) + D.bt(738, 146, 98, 32, 'Parar', 1) : D.bt(634, 146, 202, 32, 'Gravar', 1)}
        ${D.bt(634, 190, 106, 28, '', 0)}${D.tx(644, 208.500, 'E1, EV1')}${D.seta(724, 202)}${D.bt(746, 190, 43, 28, 'WAV', mp3 ? 0 : 1)}${D.bt(793, 190, 43, 28, 'MP3', mp3 ? 1 : 0)}
        ${D.tx(626, 258, 'Gravações', 12, '#A8A8A8', 'start', 600)}${item(268, 'Gravação 22-12-2026 21h10')}${item(314, 'Gravação 21-12-2026 19h42')}</g></g>`; } },
    { ti: 'Configurações', tx: 'A engrenagem mostra a entrada e a saída padrão do Windows e troca cada uma com um clique, no geral e na comunicação. Restaurar volta ao que era antes.', foco: [612, 44, 246, 512], z: 1.12, c: [560, 279], m: [[0, 735, 162], [1.2, 729, 21], [2.2, 729, 21], [3.4, 735, 246], [20, 735, 246]], q: [1.5, 4],
      e: (t, s) => { s.sobConf = t > 1 && t < 2.5; s.conf = EO(P(t, 1.5, 1.65)); s.liga = s.ligaV = 1; },
      por: t => { const v = EO(P(t, 1.55, 1.85)); if (v <= 0) return ''; const feito = t > 4.1;
        const padrao = (y, g, nome, valor) => D.risco(g, 632, y + 11) + D.tx(660, y + 9, nome, 10.5, '#A8A8A8') + D.tx(660, y + 24, valor, 11.5, '#F2F2F2') + D.tx(660, y + 38, 'Padrão geral e de comunicação', 10, '#A8A8A8');
        const nota = (y, ...linhas) => linhas.map((l, i) => D.tx(634, y + i * 14, l, 10, '#A8A8A8')).join('');
        const duas = (y, t1, sob) => D.bt(634, y, 202, 40, '', 0, sob) + D.tx(735, y + 17, t1, 11.5, '#F2F2F2', 'middle') + D.tx(735, y + 31, '(geral + comunicação)', 11.5, '#F2F2F2', 'middle');
        return `<g clip-path="url(#cf)"><clipPath id="cf"><rect x="0" y="42" width="860" height="516"/></clipPath><g transform="translate(${(1 - v) * 250},0)"><rect x="612" y="42" width="248" height="516" fill="#262B3B"/><path d="M612.500,42 V558" stroke="#ffffff18"/>${D.tx(626, 68, 'Configurações', 14, '#F2F2F2', 'start', 600)}${D.tx(626, 90, 'Dispositivos padrão do Windows', 11.5, '#A8A8A8', 'start', 600)}
        <rect x="622.5" y="98.500" width="225" height="112" rx="6" fill="#ffffff0f" stroke="#ffffff17"/>${padrao(105, D.G.mic, 'Entrada atual', feito ? 'Utilo Sound - Entrada' : 'HyperX Quadcast')}<path d="M633,154.500 H837" stroke="#ffffff14"/>${padrao(160, D.G.fone, 'Saída atual', 'Utilo Sound - Saída')}
        <rect x="622.5" y="217.500" width="225" height="248" rx="6" fill="#ffffff0f" stroke="#ffffff17"/><g opacity="${feito ? .5 : 1}">${duas(227, 'Definir microfone como padrão', t > 3.1 && !feito)}</g>${nota(283, 'Com o Utilo Sound desligado no card do', 'microfone, os programas ouvem silêncio.')}
        <g opacity=".5">${duas(308, 'Definir saída como padrão')}</g>${nota(364, 'O PC passa a tocar em "Utilo Sound -', 'Saída", separado da sua voz.')}
        ${D.bt(634, 389, 202, 28, 'Restaurar padrão anterior', 0)}${D.bt(634, 425, 202, 28, 'Abrir som do Windows', 0)}</g></g>`; } },
    { ti: 'Modo avançado', tx: 'Mostra as abas com mais cards. A estrela põe um card nos Favoritos, e Adicionar novo cria outro dentro de cada categoria.', foco: [0, 42, W, 516], z: .92, c: [430, 279], m: [[0, 735, 246], [1.2, 160, 22], [2, 160, 22], [3.2, 26, 156], [3.8, 26, 156], [5, 792, 116], [5.8, 792, 116], [6.8, 330, 478], [20, 330, 478]], q: [1.5, 3.5, 5.4],
      e: (t, s) => { s.av = EO(P(t, 1.5, 1.65)); s.sobAv = t > 1 && t < 2.3; s.liga = s.ligaV = 1; }, avancado: t => [t > 1.55 ? EO(P(t, 1.55, 1.8)) : 0, t > 3.5 ? EO(P(t, 3.5, 3.75)) : 0, t > 5.4, t > 6.6] },
    { ti: 'Stream Deck Virtual', tx: 'No Modo avançado. Um clique toca o som e, num lugar vazio, cria um botão. Com o botão direito, Editar muda texto, imagem, cor e áudio. O lápis troca os botões de lugar.', foco: [0, 42, W, 516], z: 1.06, c: [450, 262], m: [[0, 330, 478], [1.1, 26, 198], [1.8, 26, 198], [2.9, 600, 160], [5.2, 600, 160], [6, 688, 235], [6.7, 688, 235], [7.2, 724, 252], [7.6, 724, 252], [8.7, 705, 218], [9.7, 705, 218], [10.6, 779, 137], [20, 779, 137]], q: [1.4, 3.2, 6.3, 7.4, 9, 10.9],
      e: (t, s) => { s.av = s.liga = s.ligaV = 1; s.deck = { tocando: t > 3.25 ? 2 : 0, em: Math.max(0, t - 3.25), sob: t > 2.7 && t < 5.5 ? 2 : t > 5.8 && t < 7.4 ? 7 : 0, menu: EO(P(t, 6.35, 6.5)) * (1 - EO(P(t, 7.4, 7.5))), sobEditar: t > 7, cor: t > 9, edita: t < 9.5 ? EO(P(t, 7.45, 7.7)) : 1 - EO(P(t, 10.95, 11.2)) }; }, avancado: t => [1, 1, true, t < .5, EO(P(t, 1.45, 1.7))] },
    { ti: 'Pronto!', tx: 'Para rever este vídeo, clique em Tutorial, ao lado de Modo avançado. Passe o mouse sobre um botão para ver o que ele faz.', foco: [192, 4, 88, 34], z: 1.5, c: [270, 150], m: [[0, 420, 300], [1.4, 240, 24], [20, 240, 24]], e: (t, s) => { s.sobI = t > 1.2; s.liga = s.ligaV = 1; } },
  ];
  // leitura calma: 15 letras por segundo e uma folga para olhar a tela
  let soma = 0;
  for (const c of CAP) { c.ini = soma; c.d = Math.max(6, (c.ti.length + c.tx.length) / 15 + 2.4); soma += c.d; }
  const FIM = soma + 1.2;

  // a Entrada de Stream Deck Virtual (836 x 300): a metade esquerda é a da Entrada Virtual, a direita são os botões ou o editor
  const PADS = ['Aplausos', ':)', 'Risada', 'Vitória', 'Tambor', 'Grilos', 'Suspense', 'Buzina', 'Abertura', 'Intervalo'];
  const CORES = ['#D13438', '#F7630C', '#FFB900', '#F9E04B', '#8CBD18', '#13803A', '#12B886', '#0AA5B5', '#5CB8F2', '#1769C4', '#4F56C8', '#8A5CD6', '#B4359F', '#F178A8', '#8A5A36', '#4B535C'], CLARAS = [1, 2, 3, 4, 6, 7, 8, 13];
  const DOS_PADS = { Aplausos: 5, 'Vitória': 2, Buzina: 0, Abertura: 9 };
  const rosto = (x, y, r) => `<circle cx="${x}" cy="${y}" r="${r}" fill="#FFCB3D"/><circle cx="${x - r * .36}" cy="${y - r * .2}" r="${r * .12}" fill="#3A2C00"/><circle cx="${x + r * .36}" cy="${y - r * .2}" r="${r * .12}" fill="#3A2C00"/><path d="M${x - r * .5},${y + r * .2} Q${x},${y + r * .85} ${x + r * .5},${y + r * .2}" fill="none" stroke="#3A2C00" stroke-width="${r * .14}" stroke-linecap="round"/>`;
  function deck(s) {
    const q = s.deck || {}, X0 = 440, Y0 = 52, LP = 91, AP = 74, V = 6, toca = q.tocando > 0, seg = Math.min(q.em || 0, 14), nivel = toca ? s.mus : 0, eixo = 169;
    const pad = (x, y, n, cor, on, sob, larg = LP, alt = AP) => { const tinta = cor == null || !CLARAS.includes(cor) ? '#F2F2F2' : '#1A1A1A';
      return `<rect x="${x + .5}" y="${y + .5}" width="${larg}" height="${alt}" rx="6" fill="${cor != null ? CORES[cor] : on ? '#4CC2FF24' : sob ? '#ffffff20' : '#ffffff0f'}" stroke="${on ? '#4CC2FF' : '#ffffff17'}" stroke-width="${on ? 1.8 : 1}"/>`
        + (n === ':)' ? rosto(x + larg / 2, y + alt / 2, 23) : n ? D.tx(x + larg / 2, y + alt / 2 + 4.5, n, 12, tinta, 'middle', 600) : D.risco('M0,-5 V5 M-5,0 H5', x + larg / 2, y + alt / 2, '#8A8A8A')); };
    const corDe = n => n === 'Suspense' ? (q.cor ? 11 : null) : DOS_PADS[n] ?? null;
    const pads = [...Array(12).keys()].map(i => pad(X0 + (i % 4) * (LP + V), Y0 + Math.floor(i / 4) * (AP + V), PADS[i], corDe(PADS[i]), q.tocando === i + 1, q.sob === i + 1)).join('');
    // o editor em blocos: o visual à esquerda, a cor e o áudio à direita; com a cor trocada, Sair vira Descartar alterações e Concluir
    const bloco = (x, y, l, a, t, qual) => `<rect x="${x + .5}" y="${y + .5}" width="${l - 1}" height="${a - 1}" rx="6" fill="#ffffff0a" stroke="#ffffff17"/>${D.tx(x + 10, y + 20, t, 11.5, '#F2F2F2', 'start', 600)}${qual ? D.tx(x + l - 10, y + 20, qual, 11, '#A8A8A8', 'end') : ''}`;
    const XD = X0 + 170, YB = Y0 + 36;
    const comandos = q.cor ? `<rect x="${X0 + 138.5}" y="${Y0 + .5}" width="151" height="27" rx="4" fill="#FF6B6B" fill-opacity=".11" stroke="#FF6B6B" stroke-opacity=".18"/>${D.risco(D.G.lixo, X0 + 145, Y0 + 5, '#FF99A4')}${D.tx(X0 + 167, Y0 + 18, 'Descartar alterações', 11.5, '#FF99A4')}
      <rect x="${X0 + 296}" y="${Y0}" width="86" height="28" rx="4" fill="#4CC2FF"/>${D.risco('M0,0 H8 L11,3 V11 H0 Z M2.500,0 V3.500 H7 V0 M2.500,11 V6.500 H8.500 V11', X0 + 305, Y0 + 8.5, '#000000', 1.1)}${D.tx(X0 + 322, Y0 + 18.5, 'Concluir', 11.5, '#000000')}` : D.bt(X0 + 330, Y0, 52, 28, 'Sair', 0);
    const editor = `${D.tx(X0, Y0 + 19, 'Botão #7', 14, '#F2F2F2', 'start', 600)}${comandos}
      ${bloco(X0, YB, 162, 168, 'Visual', 'Sem imagem')}${pad(X0 + 10, YB + 32, 'Suspense', corDe('Suspense'), false, false, 141, 56)}
      <rect x="${X0 + 10.5}" y="${YB + 96.5}" width="141" height="27" rx="4" fill="#ffffff0f" stroke="#ffffff1a"/>${D.tx(X0 + 19, YB + 114.5, 'Suspense')}${D.bt(X0 + 10, YB + 130, 142, 28, 'Escolher imagem', 0)}
      ${D.tx(X0 + 10, YB + 187, 'Limpar botão', 11.5, '#A8A8A8')}
      ${bloco(XD, YB, 212, 118, 'Cor do botão')}${CORES.map((c, i) => { const x = XD + 10 + (i % 8) * 24, y = YB + 30 + Math.floor(i / 8) * 25; return `<rect x="${x + 2}" y="${y + 2}" width="19" height="19" rx="4" fill="${c}"/>` + (q.cor && i === 11 ? `<rect x="${x}" y="${y}" width="23" height="23" rx="6" fill="none" stroke="#4CC2FF" stroke-width="1.6"/>` + D.risco('M0,3 L3,6 L8,0', x + 7.5, y + 8.5, '#ffffff', 1.4) : ''); }).join('')}${D.bt(XD + 10, YB + 84, 74, 26, 'Padrão', 0)}${D.bt(XD + 90, YB + 84, 112, 26, 'Personalizada', 0)}
      ${bloco(XD, YB + 126, 212, 72, 'Áudio', 'suspense.mp3')}${D.bt(XD + 10, YB + 160, 60, 28, 'Escolher', 0)}${D.bt(XD + 76, YB + 160, 60, 28, 'Testar', 0)}${D.bt(XD + 142, YB + 160, 60, 28, 'Remover', 0)}`;
    const mn = q.menu || 0, menu = mn > 0 ? `<g transform="translate(684,${172 - 4 * (1 - mn)})" opacity="${mn}"><rect x=".5" y=".5" width="138" height="72" rx="8" fill="#2C2C2C" stroke="#ffffff33"/>${q.sobEditar ? '<rect x="4.500" y="4.500" width="130" height="31" rx="4" fill="#ffffff17"/>' : ''}${D.risco('M2,12 L3,8.500 L10,1.500 L12.500,4 L5.500,11 Z', 14, 13)}${D.tx(40, 24.500, 'Editar', 12)}${D.risco(D.G.lixo, 13, 45)}${D.tx(40, 56.500, 'Limpar botão', 12)}</g>` : '';
    const ed = q.edita || 0;
    return `${D.cartao(0, 0, 836, 300, 'EDV1', 'Memes')}<g transform="translate(421,0)">${D.acoes({ estrela: true })[0]}</g>${D.bt(678, 5, 60, 26, '', 0)}${D.risco('M2,12 L3,8.500 L10,1.500 L12.500,4 L5.500,11 Z', 747, 11, '#E0E0E0', 1.2)}${D.risco('M0,0 h4 v4 h-4 z M7,0 h4 v4 h-4 z M0,7 h4 v4 h-4 z M7,7 h4 v4 h-4 z', 686, 12.5, '#C4C4C4', 1)}${D.tx(704, 22.5, '12')}${D.seta(723, 17)}
      ${D.dial('edv', 108, eixo, 180, 0, nivel, '0', 0, s.t, nivel > .004 ? D.db(nivel, s.t, 2) : 0)}
      ${D.circulo('dx', 217.6, eixo - 62, 55.8, 'Graves', '0', 0, 0, 0)}${D.circulo('dy', 234, eixo, 55.8, 'Médios', '0', 0, 0, 0)}${D.circulo('dz', 217.6, eixo + 62, 55.8, 'Agudos', '0', 0, 0, 0)}
      ${D.lig(290, 52, 111, 'Mono', 0, 28)}${D.lig(290, 85, 111, 'Solo', 0, 28)}${D.lig(290, 118, 111, 'Mudo', 0, 28)}
      <rect x="290.5" y="151.500" width="111" height="88" rx="4" fill="#ffffff0c" stroke="#ffffff17"/>${D.tx(299, 168, toca ? 'Botão 2' : 'Nenhum botão', 11.5, toca ? '#F2F2F2' : '#A8A8A8', 'start', 600)}${D.risco(toca ? D.G.pausa : D.G.play, 336, 178, '#E6E6E6', 1.3)}
      <rect x="299" y="212" width="94" height="3" rx="1.5" fill="#ffffff2c"/><rect x="299" y="212" width="${94 * seg / 14}" height="3" rx="1.5" fill="#E2E2E2"/>${D.tx(299, 230, '0:' + String(Math.floor(seg)).padStart(2, '0'), 9.5, '#A8A8A8')}${toca ? D.tx(393, 230, '0:14', 9.5, '#A8A8A8', 'end') : ''}
      ${D.us(290, 249, 1, 0)}<path d="M420.500,50 V286" stroke="#ffffff18"/>
      <clipPath id="ced"><rect x="430" y="38" width="404" height="260"/></clipPath><g clip-path="url(#ced)">${ed < 1 ? `<g transform="translate(${-ed * 404},0)">${pads}</g>` : ''}${ed > 0 ? `<g transform="translate(${(1 - ed) * 404},0)">${editor}</g>` : ''}</g>${menu}`;
  }

  // a página do Modo avançado: abas à esquerda e os cards da categoria (noDeck: já foi para a aba do Stream Deck Virtual)
  function avancada(v, aba, estrela, sobNovo, s, noDeck = 0) {
    const abas = [null, D.G.mic, D.G.nota, 'M3,4 h14 v12 h-14 z M6,7 h2 v2 h-2 z M11.500,7 h2 v2 h-2 z M6,11 h2 v2 h-2 z M11.500,11 h2 v2 h-2 z', D.G.fone], k = .925;
    const icones = abas.map((g, i) => { const y = 54 + i * 42, on = i === 0 ? 1 - aba : i === 2 ? aba * (1 - noDeck) : i === 3 ? noDeck : 0; return (on > .02 ? `<rect x="6" y="${y}" width="38" height="38" rx="5" fill="#ffffff" opacity="${.1 * on}"/><rect x="6" y="${y + 11}" width="3" height="16" rx="1.500" fill="#4CC2FF" opacity="${on}"/>` : '') + (g ? D.risco(g, 15, y + 9) : D.estrela(25, y + 19, 7.500, false)); }).join('');
    const cards = (x, dentro) => `<g transform="translate(${x},0)">${dentro}</g>`;
    const fav = D.tx(62, 66, 'Favoritos', 13, '#F2F2F2', 'start', 600) + `<g transform="translate(56,76) scale(${k})">${D.entrada(0, 0, { ...s, estrela: true })}${D.virtual(421, 0, { ...s, estrela: true })}</g><g transform="translate(56,334) scale(${k})">${D.saida(0, 0, s)}</g>`;
    const novo = sobNovo ? '#4CC2FF' : '#E6E6E6';
    const ev = D.tx(62, 66, 'Entrada Virtual', 13, '#F2F2F2', 'start', 600) + `<g transform="translate(56,76) scale(${k})">${D.virtual(0, 0, { ...s, estrela: true })}${D.virtual(421, 0, { ...s, id: 'EV2', nome: 'Firefox', setaX: 108, estrela, lixo: true, mus: 0, ligaV: 0, grav: 0, med: 0, agu: 0 })}
      <rect x="37.500" y="315.500" width="340" height="164" rx="6" fill="#ffffff" fill-opacity="${sobNovo ? .1 : .04}" stroke="#ffffff" stroke-opacity=".07"/>${D.risco(D.G.nota, 197, 372, novo, 1.3)}${D.tx(207, 418, 'Adicionar novo', 15, novo, 'middle', 600)}</g>`;
    const dv = noDeck > 0 ? D.tx(62, 66, 'Entrada de Stream Deck Virtual', 13, '#F2F2F2', 'start', 600) + `<g transform="translate(56,76) scale(${k})">${deck(s)}
      <rect x="48.500" y="354.500" width="739" height="120" rx="8" fill="#ffffff" fill-opacity=".04" stroke="#ffffff" stroke-opacity=".07"/>${D.tx(418, 420, 'Adicionar novo', 15, '#E6E6E6', 'middle', 600)}</g>` : '';
    return `<clipPath id="cp"><rect x="50" y="42" width="810" height="516"/></clipPath><g transform="translate(${(1 - v) * 860},0)"><rect y="42" width="860" height="516" fill="#1B2030"/>${icones}<g clip-path="url(#cp)">${aba < 1 ? cards(-aba * 810, fav) : ''}${aba > 0 && noDeck < 1 ? cards((1 - aba - noDeck) * 810, ev) : ''}${noDeck > 0 ? cards((1 - noDeck) * 810, dv) : ''}</g></g>`;
  }

  SC.tutorial_sound = { dur: FIM, cam: [640, 330, 1], build() {
    $('taskbar').style.display = 'none'; $('cap').style.display = 'none';
    $('scene').innerHTML = `
    <div id="tw" style="position:absolute;left:0;top:0;width:${W}px;height:${H}px;transform-origin:0 0;border-radius:8px;background:rgb(27,32,48);box-shadow:0 10px 34px rgba(0,0,0,.35);overflow:hidden;color:#F2F2F2"><svg id="tsvg" width="${W}" height="${H}" style="display:block;font-family:inherit"></svg></div>
    <div id="td" style="position:absolute;left:340px;top:110px;width:600px;height:380px;border-radius:10px;background:#2B2D31;box-shadow:0 10px 34px rgba(0,0,0,.35);color:#F2F2F2;opacity:0"><svg id="dsvg" width="600" height="380" style="display:block;font-family:inherit"></svg></div>
    <div id="tc" style="position:absolute;left:210px;top:572px;width:860px;padding:17px 28px 19px;border-radius:12px;background:rgba(20,25,38,.94);border:1px solid rgba(255,255,255,.14);box-shadow:0 8px 26px rgba(0,0,0,.35);text-align:center;color:#F2F2F2">
      <div id="tt" style="font-size:23px;font-weight:600;line-height:30px"></div><div id="tx" style="font-size:18px;line-height:26px;color:#D6DAE3;margin-top:4px;text-wrap:balance"></div></div>`;
  }, render(T) {
    let n = CAP.findIndex(c => T < c.ini + c.d); if (n < 0) n = CAP.length - 1;
    const c = CAP[n], ant = CAP[n - 1], t = T - c.ini, vai = ant ? E(P(t, 0, TROCA)) : 1;
    const s = { ...D.vida(T), eq: 1, gate: 3, comp: 4, monitora: 'E1, EV1' };
    // cada capítulo parte de como o anterior deixou a tela
    if (n > 1) { s.gate = n > 4 ? 6 : 0; s.comp = n > 4 ? 4 : 0; s.sup = n > 4 ? 60 : 0; s.grav = n > 8 ? 4 : 0; s.med = n > 8 ? 3 : 0; s.agu = n > 8 ? -2.5 : 0; s.compFx *= s.comp / 4; }
    if (n > 5) s.mono = 1;
    if (n > 10) s.monitora = 'PC, EV1';
    c.e?.(t, s);
    s.sai = clamp((n > 5 ? s.mus : Math.max(s.mus, s.voz)) + .02);
    // a janela: a câmera vai de um foco ao outro e, parada, tudo flutua de leve
    const olha = k => { const f = k.focoEm ? k.focoEm(0) : k.foco || [0, 0, W, H]; return k.fora ? [430, 279, .92] : [...(k.c || [f[0] + f[2] / 2, f[1] + f[3] / 2]), k.z]; };
    const A = olha(ant || c), B = olha(c), cam = A.map((v, i) => lerp(v, B[i], vai));
    const flutua = 7 * Math.sin(T * 2 * Math.PI / 5.2), X = 640, Y = 286;
    // janela maior que a tela: não deixa sobrar vazio do lado de dentro mais do que uma folga
    const z = cam[2], px = X - cam[0] * z, py = Y - cam[1] * z;
    const fora = c.fora ? vai : ant?.fora ? 1 - vai : 0;
    const entra = E(P(T, .1, .9)), sai = 1 - P(T, FIM - .8, FIM - .1);
    const tw = $('tw'); tw.style.transform = `translate(${px - fora * 1250}px,${py + flutua + (1 - entra) * 40}px) scale(${z})`; tw.style.opacity = Math.min(entra, sai);
    // o que está sendo explicado fica claro; o resto escurece um pouco
    const F = c.focoEm ? c.focoEm(t) : c.foco || [0, 0, W, H], tudo = F[2] >= W;
    const alvo = this.alvo(n, t), sombra = this.sombra(n, t);
    let dentro = D.tela(s);
    if (c.avancado) { const [v, aba, est, novo, dk] = c.avancado(t); dentro = D.tela(s); if (v > 0) dentro += avancada(v, aba, est, novo, s, dk) + D.topo(s); }
    // o que o capítulo anterior deixou aberto sai junto com a troca
    let resto = '';
    if (ant?.avancado && !c.avancado && t < TROCA) { ant.e(ant.d, s); s.av = 1 - vai; dentro += avancada(1 - vai, ...ant.avancado(ant.d).slice(1, 3), false, s, ant.avancado(ant.d)[4]) + D.topo(s); }
    else if (ant?.por && t < .3) resto = `<g opacity="${1 - P(t, 0, .3)}">${ant.por(ant.d, s)}</g>`;
    const [cx, cy] = curPath(t, c.m || [[0, 760, 470], [9, 760, 470]]);
    $('tsvg').innerHTML = dentro + resto + (c.por?.(t, s) || '') + (sombra > .01 ? `<path fill="#0A0E18" opacity="${.52 * sombra}" fill-rule="evenodd" d="M0,0 H${W} V${H} H0 Z ${buraco(alvo)}"/>` : '');
    const q = press(t, c.q || []);
    if (c.fora || ant?.fora) {
      const td = $('td'), v = fora; td.style.opacity = v; td.style.transform = `translate(${c.fora ? (1 - v) * 700 : (1 - v) * 1250}px,${flutua}px)`;
      const u = c.fora ? t : 99, o = abre(u, 1.95, 4.25), pronto = u > 4.2;
      $('dsvg').innerHTML = `${D.tx(28, 46, 'Voz e vídeo', 18, '#F2F2F2', 'start', 600)}<path d="M28,64 H572" stroke="#ffffff14"/>${D.tx(28, 98, 'DISPOSITIVO DE ENTRADA', 11.5, '#B5BAC1', 'start', 600)}
        <rect x="28.500" y="110.500" width="543" height="42" rx="5" fill="#1E1F22" stroke="${o > 0 ? '#4CC2FF' : '#ffffff14'}"/>${D.tx(42, 136.500, pronto ? 'Utilo Sound - Entrada (VB-Audio Virtual Cable)' : 'Default (HyperX Quadcast)', 14, '#F2F2F2')}${D.seta(546, 130)}
        ${D.tx(28, 192, 'VOLUME DE ENTRADA', 11.5, '#B5BAC1', 'start', 600)}<rect x="28" y="212" width="544" height="5" rx="2.500" fill="#4E5058"/><rect x="28" y="212" width="544" height="5" rx="2.500" fill="#4CC2FF"/><circle cx="564" cy="214.500" r="8" fill="#F2F2F2"/>
        ${D.tx(28, 262, 'TESTE DE MICROFONE', 11.5, '#B5BAC1', 'start', 600)}${[...Array(46).keys()].map(i => `<rect x="${28 + i * 11.8}" y="278" width="6" height="24" rx="2" fill="${pronto && i / 46 < s.voz ? '#3CCB7F' : '#4E5058'}"/>`).join('')}
        ${lista(28, 158, 544, 116, o, '').replace(/#2C2C2C/, '#1E1F22').replace('</g>', '') + (o > 0 ? D.tx(42, 184, 'Default (HyperX Quadcast)', 14) + (u > 2.9 ? '<rect x="32" y="198" width="536" height="36" rx="4" fill="#ffffff18"/>' : '') + D.tx(42, 221, 'Utilo Sound - Entrada (VB-Audio Virtual Cable)', 14, '#FFFFFF', 'start', 600) + D.tx(42, 257, 'Webcam C920', 14) + '</g>' : '')}`;
    } else $('td').style.opacity = 0;
    // o mouse segue a janela (no capítulo do Discord, as medidas são da tela)
    const some = Math.min(c.m ? P(t, .2, .5) : 0, sai);
    // a troca de capítulo já começa onde o mouse estava
    if (c.fora) setCur(cx, cy + flutua, q, some); else setCur(px + cx * z, py + cy * z + flutua, q, some * (1 - fora));
    // texto: some e volta a cada capítulo
    $('tt').textContent = c.ti; $('tx').textContent = c.tx;
    const v = Math.min(EO(P(t, .25, .65)), 1 - P(t, c.d - .3, c.d - .02)), tc = $('tc');
    tc.style.opacity = Math.min(v, sai); tc.style.transform = `translateY(${(1 - v) * 12 - flutua * .45}px)`;
  },
  foco(c, t) { return c.focoEm ? c.focoEm(t) : c.foco || [0, 0, W, H]; },
  // o recorte claro anda de um foco ao outro
  alvo(n, t) {
    const c = CAP[n], agora = this.foco(c, t), passo = .5;
    if (c.focoEm && t > .8) { for (let a = t; a > t - passo; a -= 1 / 60) { const antes = this.foco(c, a); if (antes !== agora && antes.join() !== agora.join()) { const k = E(clamp((t - a) / passo)); return antes.map((v, i) => lerp(v, agora[i], k)); } } return agora; }
    const de = n ? this.foco(CAP[n - 1], CAP[n - 1].d) : agora, k = E(P(t, 0, TROCA)); return de.map((v, i) => lerp(v, agora[i], k));
  },
  sombra(n, t) { const quer = m => { const f = CAP[m] && this.foco(CAP[m], 0); return CAP[m] && !CAP[m].fora && f[2] < W ? 1 : 0; }; return lerp(n ? quer(n - 1) : 0, quer(n), E(P(t, 0, TROCA))); } };
  const buraco = ([x, y, w, h]) => { const r = 8; return `M${x + r},${y} H${x + w - r} A${r},${r} 0 0 1 ${x + w},${y + r} V${y + h - r} A${r},${r} 0 0 1 ${x + w - r},${y + h} H${x + r} A${r},${r} 0 0 1 ${x},${y + h - r} V${y + r} A${r},${r} 0 0 1 ${x + r},${y} Z`; };
  SC.tutorial_sound.capitulos = CAP.map(c => [c.ini, c.d, c.ti, c.q || []]);
})();
