// Tutorial do Utilo Fotos. Motor: tutorial-telas.js. Música: tutorial-musica.py.
{
  // a foto na tela (a mesma medida em quase todos os capítulos) e o caminho do mouse por cima dela, quadro a quadro
  const naFoto = (u, v) => [317 + 542 * u, 241.5 + 361.3 * v];
  const segue = (ini, dur, n, ponto) => Array.from({ length: n + 1 }, (_, i) => [ini + dur * i / n, ponto(i / n)]);
  const pincel = k => { const u = Math.min(1, (1 + 39 * k) / 40); return naFoto(.06 + .88 * u, .83 + .055 * Math.sin(u * 9)); };
  // a colher: do cabo até a concha, e depois duas voltas em cima da concha
  const COLHER = [[.6898, .1833], [.6796, .3056], [.6597, .4368], [.6324, .591], [.6097, .7035]];
  const colher = k => { const n = 59 * k; if (n < 32) { const i = Math.floor(n / 8), x = n / 8 - i, a = COLHER[i], b = COLHER[i + 1]; return naFoto(lerp(a[0], b[0], x), lerp(a[1], b[1], x)); }
    const v = Math.min(26, n - 32), a = v / 26 * 4 * Math.PI, r = .035 * (1 - v / 52); return naFoto(.6097 + r * Math.cos(a), .7035 + r * 1.5 * Math.sin(a)); };

  tutorialDeTelas('tutorial_fotos', {
    areas: { tudo: [0, 0, 1216, 750], fotoEOpcoes: [300, 52, 908, 560], fotoEGavetas: [300, 210, 908, 600], opcoes: [897, 52, 311, 360], gavetas: [897, 410, 311, 408], molduras: [8, 400, 272, 418], moldurasEFoto: [8, 222, 872, 596], documento: [8, 52, 272, 330], documentoEFoto: [8, 52, 872, 560] },
    caps: [
      { ti: 'Utilo Fotos', tx: 'Edite uma foto ou monte várias em camadas. O arquivo original nunca é alterado.', s: [[0, 'ini'], [3.2, 'aberto']], m: [[0, [740, 620]], [2.5, 't:Abrir foto'], [3.4, 't:Abrir foto'], [5.4, [760, 640]]], q: [2.9] },
      { ti: 'Luz e Cor', tx: 'Exposição, contraste, temperatura e saturação mudam na hora. Dê dois cliques num controle para voltar ao zero.', s: [[0, 'aberto'], [1.7, 'luz', 1.7, 12], [4.7, 'cor', 1.7, 12]], foco: [[0, 'opcoes'], [1.5, 'fotoEOpcoes']],
        m: [[0, [1000, 470]], [1.4, [1055, 197]], [1.7, [1055, 197]], [3.4, [1089, 197]], [4.4, [1055, 378]], [4.7, [1055, 378]], [6.4, [1111, 378]], [8, [980, 520]]], q: [] },
      { ti: 'Antes e depois', tx: 'O botão Comparar divide a foto ao meio. Arraste a linha para ver o que mudou.', s: [[0, 'aj'], [1.7, 'comp', 5, 15]], foco: [[0, [288, 222, 600, 596]]],
        m: [[0, [640, 640]], [1.3, [432, 787]], [1.8, [432, 787]], [2.9, [729, 422]], [5.4, [447, 422]], [6.7, [588, 422]]], q: [1.6] },
      { ti: 'Recorte e Proporção', tx: 'Escolha uma proporção pronta para foto ou rede social. O tamanho final aparece em cima do recorte.', s: [[0, 'rec0'], [1.9, 'rec45'], [4.3, 'rec169'], [6.7, 'recok']], foco: [[0, 'gavetas'], [1.7, 'fotoEGavetas']],
        m: [[0, [980, 390]], [1.6, 'b:4:5'], [2.6, 'b:4:5'], [4, 'b:16:9'], [5, 'b:16:9'], [6.4, 'b:Aplicar'], [20, 'b:Aplicar']], q: [1.8, 4.2, 6.6] },
      { ti: 'Filtros e LUTs', tx: 'Um clique muda o clima da foto. A Intensidade deixa o filtro mais leve, e dá para importar um LUT (.cube).', s: [[0, 'fil0'], [2, 'fil2'], [5, 'fil3']], foco: [[0, 'fotoEGavetas']],
        m: [[0, [860, 640]], [1.7, ['b:Preto e branco', 0, -10]], [3, ['b:Preto e branco', 0, -10]], [4.7, ['b:Quente', 0, -10]], [20, ['b:Quente', 0, -10]]], q: [1.9, 4.9] },
      { ti: 'Molduras', tx: 'Cada foto, texto, cor ou gradiente é uma moldura. A de cima fica na frente, e o olho esconde sem apagar.', s: [[0, 'recok'], [2, 'mol1'], [3.8, 'mol2'], [6.3, 'mol3'], [8, 'mol2']], foco: [[0, 'molduras'], [2, 'moldurasEFoto']],
        m: [[0, [200, 640]], [1.5, [256, 417]], [3.9, [256, 417]], [5.9, [254, 551]], [20, [254, 551]]], q: [1.8, 3.6, 6.2, 7.9] },
      { ti: 'Cadeado', tx: 'Prenda uma moldura pronta: ela não sai do lugar, não estica e não é excluída por engano.', s: [[0, 'mol2'], [2, 'mol4']], foco: [[0, 'molduras']], m: [[0, [150, 660]], [1.6, [256, 793]], [2.8, [256, 793]], [4.4, [170, 660]]], q: [1.9] },
      { ti: 'Máscaras e Pincel', tx: 'Ligue o Modo avançado para mexer em só uma parte da foto. Deixe o mouse parado num botão para ver como ele funciona.', s: [[0, 'avs'], [1.9, 'av0'], [5.6, 'pre', 3.4, 24], [9, 'pre', 3.4, 24]], foco: [[0, [4, 3, 300, 38]], [2.5, 'gavetas']],
        m: [[0, [420, 300]], [1.5, [167, 22]], [2.3, [167, 22]], [3.9, [1051, 733]], [20, [1051, 733]]], q: [1.8] },
      { ti: 'Linear', tx: 'A máscara linear muda aos poucos, de um lado ao outro. O vermelho mostra onde a mudança entra.', s: [[0, 'lin0'], [1.8, 'lin1'], [4.6, 'linaj', 2, 12]], foco: [[0, 'fotoEGavetas']], m: [[0, [700, 560]], [1.4, naFoto(.5, .5)], [3, naFoto(.5, .66)], [4.4, [1053, 798]], [4.7, [1053, 798]], [6.6, [992, 798]], [20, [992, 798]]], q: [] },
      { ti: 'Pincel', tx: 'Pinte só a parte que quer mudar. Apagar tira o que passou do limite, e Suavidade amacia a borda.', s: [[0, 'linaj_12'], [1.6, 'pin', 3.4, 16], [6.2, 'pinok']], foco: [[0, 'fotoEGavetas']], m: [[0, [760, 690]], [1.5, pincel(0)], ...segue(1.6, 3.4, 34, pincel), [6.2, [1090, 700]], [20, [1090, 700]]], q: [] },
      { ti: 'Censura', tx: 'Esconda nomes e endereços com tarja, pixels ou desfoque. No arquivo exportado, ninguém consegue desfazer.', s: [[0, 'cen0'], [1.5, 'cen1'], [2.3, 'tar', .9, 12], [4.2, 'pix', .9, 12], [6.1, 'des', .9, 12], [7.6, 'cenok']], foco: [[0, 'gavetas'], [1.6, [309, 233, 558, 378]]],
        m: [[0, [960, 440]], [1.2, 'b:Tarja'], [1.5, 'b:Tarja'], [2.2, naFoto(.232, .312)], [2.3, naFoto(.232, .312)], [3.2, naFoto(.414, .35)], [4.1, naFoto(.228, .352)], [4.2, naFoto(.228, .352)], [5.1, naFoto(.45, .41)], [6, naFoto(.226, .438)], [6.1, naFoto(.226, .438)], [7, naFoto(.372, .483)], [8.2, [600, 440]]], q: [1.4] },
      { ti: 'IA Local', tx: 'As ferramentas de IA baixam uma vez só e rodam no seu PC. Suas fotos não vão para a internet.', s: [[0, 'ia0'], [3, 'ia1']], foco: [[0, 'gavetas']], m: [[0, [980, 440]], [2.4, 'b:Baixar módulo (84,1 MB)'], [3.4, 'b:Baixar módulo (84,1 MB)'], [5, [1010, 424]]], q: [2.8] },
      { ti: 'Fundo', tx: 'Desfoque, remova ou troque o fundo por uma cor ou por outra foto. Trazer o fundo de volta desfaz tudo.', s: Object.assign([[0, 'ia1'], [1.4, 'iaanda', 1.5, 8], [2.9, 'iafor', 1.6, 11], [5.2, 'iarem'], [7.2, 'iatro'], [8.6, 'iatrf']], { zero: true }), foco: [[0, 'fotoEGavetas']], min: 10.5,
        m: [[0, [860, 560]], [1.1, 'b:Desfocar fundo'], [3, 'b:Desfocar fundo'], [4.9, 'b:Remover fundo'], [5.6, 'b:Remover fundo'], [6.9, 'b:Trocar fundo'], [7.4, 'b:Trocar fundo'], [8.4, 'b:Escolher foto...'], [20, 'b:Escolher foto...']], q: [1.3, 5.1, 7.1, 8.5] },
      { ti: 'Apagador mágico', tx: 'Pinte por cima do que quer tirar e clique em Apagar. A foto é completada ali, com a resolução inteira.', s: [[0, 'apa0'], [1.4, 'apa', 3.6, 18], [6, 'apaanda'], [7.4, 'apaok']], foco: [[0, 'fotoEGavetas']], m: [[0, [900, 600]], [1.3, colher(0)], ...segue(1.4, 3.6, 59, colher), [5.8, 'b:Apagar'], [6.6, 'b:Apagar'], [8.2, [860, 690]]], q: [5.9] },
      { ti: 'Versões', tx: 'Salve uma versão antes de testar outra ideia. Um clique leva você de volta a qualquer uma delas.', s: [[0, 'ver2'], [3, 'ver1'], [5, 'ver0'], [7, 'ver2']], foco: [[0, 'documentoEFoto']], m: [[0, [330, 480]], [1, 'b:Salvar versão'], [1.9, 'b:Salvar versão'], [2.7, [120, 311]], [3.8, [120, 311]], [4.7, [120, 273]], [5.8, [120, 273]], [6.7, [120, 349]], [20, [120, 349]]], q: [2.9, 4.9, 6.9] },
      { ti: 'Exportar', tx: 'Salve tudo numa imagem única ou cada moldura num arquivo separado, em PNG, WebP ou JPG.', s: [[0, 'ver1'], [1.6, 'expun'], [4.4, 'expsep']], foco: [[0, 'documento'], [1.6, [368, 110, 480, 598]]], m: [[0, [300, 330]], [1.2, 'b:Exportar'], [2, 'b:Exportar'], [4.1, 'b:Molduras separadas'], [20, 'b:Molduras separadas']], q: [1.5, 4.3] },
      { ti: 'Pronto!', tx: 'Para rever este vídeo, clique em Tutorial, no canto de cima. Passe o mouse sobre um botão para ver o que ele faz.', s: [[0, 'fim']], foco: [[0, [4, 3, 290, 38]]], cam: [0, 0, 700, 420], m: [[0, [420, 300]], [1.5, 'b:Tutorial'], [20, 'b:Tutorial']] },
    ],
  });
}
