using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Vortice.DXGI;

namespace Utilo.Addons.Record
{
    /// <summary>O que o ícone de gravador mostra.</summary>
    enum Sinal { Nenhum, Pronto, Gravando, Pausado }

    /// <summary>
    /// Monta a imagem gravada: a tela (com zoom e cursor), a webcam na máscara, os desfoques, as imagens e os textos. Numa troca de cena desenha as
    /// duas e as mistura. A prévia, a foto e o vídeo saem sempre da mesma imagem.
    /// </summary>
    sealed unsafe class Compositor : IDisposable
    {
        readonly Gpu _g;
        readonly EfeitosDoCursor _mouse = new();
        readonly Dictionary<string, Video> _imagens = new();
        readonly HashSet<string> _avisadas = new();
        Textura _a, _b, _fim, _p1, _p2, _contorno;
        Video _cam, _camVelha, _moldura, _vinheta;
        string _camNome, _molduraDe;
        double _camDeNovo, _inicio;
        Cena _sai;
        bool _camCaiu;

        public int W { get; private set; }
        public int H { get; private set; }
        public Textura Imagem { get; private set; }
        public bool TemCam { get; private set; }
        public (int W, int H) TamanhoDaCam => _cam is { Pronto: true } c ? (c.W, c.H) : default;

        /// <summary>A imagem é só para a prévia: a tela gravada é diminuída com a conta que deixa as letras mais nítidas.</summary>
        public bool ParaVer { get; set; }

        /// <summary>Quanto da webcam se vê, de 0 a 1: ela, a máscara e a moldura somem e voltam juntas.</summary>
        double _camSe, _andou;
        /// <summary>A webcam acabou de sair da imagem. O vídeo começa um quadro-chave aqui: sem ele, o codificador do processador deixava riscos da moldura parados no lugar dela.</summary>
        public bool CamSaiu { get; private set; }

        /// <summary>A cena que está saindo, enquanto a troca dura (nulo: nenhuma).</summary>
        public Cena Sai => _sai;
        /// <summary>A troca foi pedida, mas a fonte da cena nova ainda não mandou imagem: a de antes continua à vista.</summary>
        bool _esperando;

        public Compositor(Gpu g) => _g = g;

        public void Tamanho(int w, int h)
        {
            if (w == W && h == H && _a != null) return;
            foreach (var t in new[] { _a, _b, _fim, _p1, _p2 }) t?.Dispose();
            _a = _b = _fim = _p1 = _p2 = null; Imagem = null;
            W = w; H = h; _a = _g.Nova(w, h);
        }

        /// <summary>Solta a webcam, os arquivos e as texturas: a prévia fechou e nada grava.</summary>
        public void Adormecer()
        {
            Largar(); _camNome = null; Molde(null); _vinheta?.Dispose(); _vinheta = null; _sai = null;
            foreach (var v in _imagens.Values) v.Dispose(); _imagens.Clear();
            foreach (var t in new[] { _a, _b, _fim, _p1, _p2 }) t?.Dispose();
            _a = _b = _fim = _p1 = _p2 = null; Imagem = null; W = H = 0;
        }

        /// <summary>Começa a troca: "antes" é a cena que sai; a que entra, com a transição dela, já é a atual.</summary>
        public void Trocar(Ajustes a, Cena antes, double agora)
        {
            _vinheta?.Dispose(); _vinheta = null; _vinhetaEm = -1; _sai = null; var c = a.Atual;
            if (antes == null) return;
            if (c.Transicao == "arquivo" && File.Exists(c.TransicaoArquivo)) _vinheta = new Video(c.TransicaoArquivo, false, false);
            _sai = antes; _inicio = agora; _esperando = true;
        }

        /// <summary>
        /// A webcam fica aberta enquanto estiver ligada e alguma cena a usar, também nas cenas que não a mostram. Fechar e abrir de novo a cada troca levava
        /// segundos e, com o aparelho ainda sendo solto, falhava: era a webcam que desligava ao mexer nas transições.
        /// </summary>
        void Webcam(Ajustes a, List<string> cameras, double agora)
        {
            // sem uma escolhida, continua a que já está no ar: um aparelho novo na lista não troca de câmera sozinho
            var nome = !a.WebcamLigada || !a.Cenas.Any(c => c.Cam) ? null : a.Webcam ?? (_cam is { Morreu: false } ? _camNome : cameras?.FirstOrDefault());
            if (nome != _camNome) { Largar(); _camNome = nome; _camDeNovo = 0; _camCaiu = false; }
            if (nome == null) return;
            if (_cam is { Morreu: true })
            {
                if (!_camCaiu) { _camCaiu = true; Fala.Dizer(new { e = "webcam", texto = _cam.Pronto ? "A webcam foi desconectada. A gravação continua sem ela." : "Não foi possível abrir a webcam. Veja se outro programa está usando." }); }
                Largar(); _camDeNovo = agora + 3;
            }
            if (_camVelha is { Solto: true }) _camVelha = null;
            if (_cam == null && _camVelha == null && agora >= _camDeNovo) _cam = nome.StartsWith("teste:") ? new Video(nome[6..], false, true) : new Video(nome, true, false);
            if (_cam is { Pronto: true } && _camCaiu) { _camCaiu = false; Fala.Dizer(new { e = "webcam", texto = "" }); }
        }

        void Largar() { if (_cam == null) return; _cam.Dispose(); _camVelha = _cam; _cam = null; }

        void Molde(string arq)
        {
            if (arq == _molduraDe) return;
            _moldura?.Dispose(); _moldura = null; _contorno?.Dispose(); _contorno = null; _molduraDe = arq;
            if (arq != null && File.Exists(arq)) _moldura = new Video(arq, false, true, contorno: true);
        }

        /// <summary>
        /// Prepara a webcam, as figuras e o mouse. Verdadeiro: a imagem de agora é diferente da de antes. Com tudo parado, a prévia não desenha nem copia
        /// nada.
        /// </summary>
        public bool Andar(Ajustes a, FontesDasCenas fontes, double agora, List<string> cameras)
        {
            Webcam(a, cameras, agora);
            double era = _camSe, passo = (agora - _andou) / 0.18; _andou = agora;
            _camSe = _camNome == null || _cam is not { Pronto: true } ? 0 : Math.Clamp(_camSe + (a.CamOculta ? -passo : passo), 0, 1);
            CamSaiu = era > 0 && _camSe == 0;
            Molde(_camNome != null && a.Mascara == "arquivo" ? a.MascaraArquivo : null);
            var usadas = a.Camadas.Where(c => c.Tipo != "desfoque" && !string.IsNullOrEmpty(c.Arquivo)).Select(c => c.Arquivo).ToHashSet();
            foreach (var k in _imagens.Keys.Where(k => !usadas.Contains(k)).ToList()) { _imagens[k].Dispose(); _imagens.Remove(k); }
            _mouseEm = fontes.De(a, a.Atual); bool mexeu = _mouseEm != null && _mouse.Andar(a, _mouseEm, agora);
            return mexeu || _sai != null || _camSe != era || _camSe > 0 && (_cam is { TemNovo: true } || _moldura is { TemNovo: true }) || _imagens.Values.Any(v => v.TemNovo);
        }

        public void Desenhar(Ajustes a, FontesDasCenas fontes, double agora)
        {
            var cena = a.Atual;
            if (_sai != null && _esperando)
            {
                // o tempo da transição só anda quando a fonte nova (e o vídeo dela, se houver) tem imagem
                if (_vinheta is { Morreu: true }) { Fala.Aviso("O arquivo da transição não abriu. A cena foi trocada sem ela."); Fim(); }
                else if (!fontes.Pronta(a, cena, agora) || _vinheta is { Pronto: false } && agora - _inicio < 3) { Montar(_a, a, _sai, fontes, agora); Imagem = _a; return; }
                else
                {
                    _esperando = false; _inicio = agora;
                    if (_vinheta != null && _vinheta.Pronto) _vinhetaEm = agora; else if (cena.Transicao is "corte" or "arquivo") Fim();
                }
            }
            if (_sai == null) { Montar(_a, a, cena, fontes, agora); Imagem = _a; return; }
            if (_vinheta != null)
            {
                bool cortou = (agora - _vinhetaEm) * 1000 >= cena.CorteMs;
                Montar(_a, a, cortou ? cena : _sai, fontes, agora);
                if (_vinheta.Da(_g, agora) is { } v && !_vinheta.Acabou)
                    _g.Pintar("PsImagem", new Parametros { Ret = Gpu.Inteiro, Uv = Gpu.Inteiro, Tam = new(W, H, v.W, v.H), A = new(1, 0, 0, 0) }, v.Le, null, true);
                Imagem = _a;
                if (_vinheta.Morreu || _vinheta.Acabou && cortou) Fim();
                return;
            }
            double t = (agora - _inicio) * 1000 / cena.TransicaoMs;
            if (t >= 1) { Fim(); Montar(_a, a, cena, fontes, agora); Imagem = _a; return; }
            _b ??= _g.Nova(W, H); _fim ??= _g.Nova(W, H);
            Montar(_a, a, _sai, fontes, agora); Montar(_b, a, cena, fontes, agora);
            _g.Alvo(_fim.Alvo, W, H);
            int qual = cena.Transicao switch { "deslizar" => 1, "vidro" => 2, "zoom" => 3, _ => 0 };
            _g.Pintar("PsTroca", new Parametros { Ret = Gpu.Inteiro, Uv = Gpu.Inteiro, Tam = new(W, H, W, H), A = new((float)Math.Clamp(t, 0, 1), qual, (float)W / H, 0) }, _a.Le, _b.Le);
            Imagem = _fim;
        }

        // ---------------- o ícone de gravador ----------------

        const double TrocaDoSinal = 0.18;
        Sinal _sinal, _sinalAntes; double _sinalEm = -9;

        /// <summary>O estado do gravador. Verdadeiro: o ícone está trocando de forma, e a prévia precisa andar.</summary>
        public bool Sinalizar(Sinal s, double agora)
        {
            if (s != _sinal) (_sinalAntes, _sinal, _sinalEm) = (_sinal, s, agora);
            return agora - _sinalEm < TrocaDoSinal * 2;
        }

        /// <summary>O círculo vermelho, o único que entra no vídeo: já no primeiro quadro ele está inteiro.</summary>
        public void SinalDoVideo() { if (_sinal == Sinal.Gravando) Desenhar(Imagem, Sinal.Gravando, 1); }

        /// <summary>
        /// Os três estados e a passagem de um para o outro, na imagem que vai para a tela, já no tamanho dela. Diminuído junto com o vídeo, o ícone teria uns 4 pixels ali e não se
        /// veria.
        /// </summary>
        public void SinalDaPrevia(Textura alvo, double agora)
        {
            float t = (float)Math.Clamp((agora - _sinalEm) / TrocaDoSinal, 0, 1); t = 1 - (1 - t) * (1 - t);
            if (t < 1) Desenhar(alvo, _sinalAntes, 1 - t);
            Desenhar(alvo, _sinal, t);
        }

        /// <summary>10 x 10 pixels, a 24 de cima e da direita, numa imagem de até 1080 linhas. Em 2K e 4K ele cresce junto, para ser visto do mesmo tamanho.</summary>
        void Desenhar(Textura alvo, Sinal s, float opaco)
        {
            int w = alvo.W, h = alvo.H; float k = Math.Max(1, Math.Min(w, h) / 1080f), lado = MathF.Round(10 * k), margem = MathF.Round(24 * k), x = w - margem - lado, y = margem;
            if (s == Sinal.Nenhum || opaco <= 0 || w < lado + margem * 2 || h < lado + margem * 2) return;
            _g.Alvo(alvo.Alvo, w, h);
            void Peca(float px, float larga, float raio, Vector4 cor) =>
                _g.Pintar("PsBloco", new Parametros { Ret = new(px / w, y / h, larga / w, lado / h), Uv = Gpu.Inteiro, Tam = new(larga, lado, 1, 1), A = new(opaco, 0, raio, 0), B = cor }, null, null, true);
            switch (s)
            {
                case Sinal.Pronto: Peca(x, lado, lado * 0.2f, new(0, 0x78 / 255f, 0xD4 / 255f, 1)); break;
                case Sinal.Gravando: Peca(x, lado, lado / 2, new(0xE8 / 255f, 0x11 / 255f, 0x23 / 255f, 1)); break;
                case Sinal.Pausado:
                    float barra = Math.Max(1, MathF.Round(lado * 0.35f)); var cinza = new Vector4(0x8A / 255f, 0x8A / 255f, 0x8A / 255f, 1);
                    Peca(x, barra, barra * 0.25f, cinza); Peca(x + lado - barra, barra, barra * 0.25f, cinza); break;
            }
        }

        Tela _mouseEm;
        double _vinhetaEm = -1;
        void Fim() { _sai = null; _esperando = false; _vinheta?.Dispose(); _vinheta = null; _vinhetaEm = -1; _b?.Dispose(); _b = null; _fim?.Dispose(); _fim = null; }

        /// <summary>Cabe inteiro no retângulo (em pixels do alvo), centralizado.</summary>
        static Vector4 Caber(double fw, double fh, double x, double y, double w, double h)
        {
            double k = Math.Min(w / fw, h / fh), nw = fw * k, nh = fh * k;
            return new((float)(x + (w - nw) / 2), (float)(y + (h - nh) / 2), (float)nw, (float)nh);
        }

        static (float R, float G, float B) Cor(string hex) { uint v = Convert.ToUInt32(hex[1..], 16); return ((v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f); }

        void Montar(Textura alvo, Ajustes a, Cena c, FontesDasCenas fontes, double agora)
        {
            var (fr, fg, fb) = Cor(c.Fundo); _g.Alvo(alvo.Alvo, W, H); _g.Limpar(alvo.Alvo, fr, fg, fb);
            if (c.Tela && fontes.De(a, c) is { Imagem: { } im } tela && tela.W > 0 && tela.H > 0)
            {
                // o zoom e os efeitos do cursor são da fonte da cena de agora; a outra, numa troca, aparece como é
                bool dela = tela == _mouseEm; var v = dela ? _mouse.Visto : Gpu.Inteiro; var p = tela.Pedaco; var l = c.LugarDaTela;
                double lx = l.X * W, ly = l.Y * H, lw = l.W * W, lh = l.H * H; var px = Caber(tela.W, tela.H, lx, ly, lw, lh);
                // uma sobra de menos de 2 px vem só do arredondamento: preenche, em vez de deixar um risco do fundo
                if (lw - px.Z < 2 && lh - px.W < 2) px = new((float)lx, (float)ly, (float)lw, (float)lh);
                // na prévia o retângulo começa e acaba em pontos inteiros: meio ponto fora do lugar já amacia tudo
                if (ParaVer) { float x0 = MathF.Round(px.X), y0 = MathF.Round(px.Y); px = new(x0, y0, Math.Max(1, MathF.Round(px.X + px.Z) - x0), Math.Max(1, MathF.Round(px.Y + px.W) - y0)); }
                var r = new Vector4(px.X / W, px.Y / H, px.Z / W, px.W / H);
                var uv = new Vector4(p.X + v.X * p.Z, p.Y + v.Y * p.W, v.Z * p.Z, v.W * p.W);
                if (ParaVer && !_g.PeloProcessador && uv.Z * im.W > px.Z * 1.02) _g.Reduzir(im, uv, alvo.Alvo, W, H, r, px.Z, px.W);
                else _g.Pintar("PsOpaca", new Parametros { Ret = r, Uv = uv, Tam = new(px.Z, px.W, im.W, im.H) }, im.Le);
                // o desfoque é preso à tela gravada: anda com ela, e o zoom no clique não descobre o que ele esconde
                foreach (var d in a.Camadas)
                    if (d.Tipo == "desfoque" && d.Visivel && !c.Ocultas.Contains(d.Id)) Borrar(alvo, d, r, new(r.X + (float)(d.X - v.X) / v.Z * r.Z, r.Y + (float)(d.Y - v.Y) / v.W * r.W, (float)d.W / v.Z * r.Z, (float)d.H / v.W * r.W));
                if (dela) _mouse.Desenhar(_g, a, c, tela, r, W, H, agora);
            }
            TemCam = false;
            if (c.Cam && a.WebcamLigada && _camSe > 0 && _cam?.Da(_g, agora) is { } cam) { TemCam = true; Camera(a, c, cam, agora); }
            foreach (var d in a.Camadas)
            {
                if (d.Tipo == "desfoque" || !d.Visivel || c.Ocultas.Contains(d.Id) || string.IsNullOrEmpty(d.Arquivo)) continue;
                if (!_imagens.TryGetValue(d.Arquivo, out var v)) _imagens[d.Arquivo] = v = new Video(d.Arquivo, false, true);
                if (v.Morreu && _avisadas.Add(d.Arquivo)) Fala.Aviso($"A imagem \"{Path.GetFileName(d.Arquivo)}\" não abriu.");
                if (v.Da(_g, agora) is not { } t) continue;
                var px = Caber(t.W, t.H, d.X * W, d.Y * H, d.W * W, d.H * H);
                _g.Pintar("PsImagem", new Parametros { Ret = new(px.X / W, px.Y / H, px.Z / W, px.W / H), Uv = Gpu.Inteiro, Tam = new(px.Z, px.W, t.W, t.H), A = new((float)d.Opacidade, 0, 0, 0) }, t.Le, null, true);
            }
        }

        void Camera(Ajustes a, Cena c, Textura cam, double agora)
        {
            var (cx0, cy0, cw, ch) = c.LugarDaCam(a.Mascara, W / (double)H); var r = new Vector4((float)cx0, (float)cy0, (float)cw, (float)ch);
            double pw = r.Z * W, ph = r.W * H, k = Math.Max(pw / cam.W, ph / cam.H) * a.CamZoom, uw = pw / (cam.W * k), uh = ph / (cam.H * k);
            // preenche o lugar cortando a sobra; o enquadramento diz de que lado ela sai. Espelhar é ler da direita para a esquerda
            double cx = 0.5 + (a.Espelhar ? -a.CamX : a.CamX) * (1 - uw) / 2, cy = 0.5 + a.CamY * (1 - uh) / 2;
            var uv = a.Espelhar ? new Vector4((float)(cx + uw / 2), (float)(cy - uh / 2), (float)-uw, (float)uh) : new((float)(cx - uw / 2), (float)(cy - uh / 2), (float)uw, (float)uh);
            int forma = c.CamCheia ? 0 : Formas.Da(a.Mascara).Numero;
            double lado = Math.Min(pw, ph), raio = forma == 3 ? lado * 0.06 : a.Mascara == "quadrado" ? lado * 0.2 : lado * 0.12;
            bool azul = a.Mascara == "moldura", contorno = !c.CamCheia && (azul || a.Contorno && a.Mascara != "arquivo");
            bool dela = !c.CamCheia && a.Mascara == "arquivo" && _moldura is { Pronto: true };
            var mold = dela ? _moldura.Da(_g, agora) : null;
            if (dela && _contorno == null && _moldura.Contorno is { } m)
            {
                _contorno = _g.Nova(_moldura.W, _moldura.H, Format.R8_UNorm, false);
                fixed (byte* p = m) _g.Ctx.UpdateSubresource(_contorno.Tex, 0, null, (IntPtr)p, (uint)_moldura.W, 0);
            }
            _g.Pintar("PsImagem", new Parametros
            {
                Ret = r, Uv = uv, Tam = new((float)pw, (float)ph, cam.W, cam.H), A = new((float)_camSe, forma, (float)raio, dela && _contorno != null ? 1 : 0),
                B = azul ? new(0.298f, 0.761f, 1, 1) : new(1, 1, 1, 0.92f), C = new(contorno ? (float)Math.Max(2, H / 360.0) : 0, 0, 0, 0),
            }, cam.Le, dela ? _contorno?.Le : null, true);
            if (mold != null) _g.Pintar("PsImagem", new Parametros { Ret = r, Uv = Gpu.Inteiro, Tam = new((float)pw, (float)ph, mold.W, mold.H), A = new((float)_camSe, 0, 0, 0) }, mold.Le, null, true);
        }

        /// <summary>
        /// Desfoque de privacidade. A região é reduzida a poucos pontos antes de borrar: o que estava escrito deixa de existir na imagem, em vez de só
        /// ficar embaçado.
        /// </summary>
        /// <param name="tela">Onde a tela gravada está: o desfoque nunca passa dela.</param>
        /// <param name="q">Onde ele fica, em frações da imagem.</param>
        void Borrar(Textura alvo, Camada d, Vector4 tela, Vector4 q)
        {
            double x0 = Math.Max(0, tela.X), y0 = Math.Max(0, tela.Y), x1 = Math.Min(1, tela.X + tela.Z), y1 = Math.Min(1, tela.Y + tela.W); if (x1 <= x0 || y1 <= y0) return;
            double x = Math.Clamp(q.X, x0, x1), y = Math.Clamp(q.Y, y0, y1), w = Math.Clamp(q.X + q.Z, x0, x1) - x, h = Math.Clamp(q.Y + q.W, y0, y1) - y;
            if (w * W < 4 || h * H < 4) return;
            double bloco = H / 1080.0 * (8 + 22 * d.Forca);
            int pw = Math.Clamp((int)Math.Ceiling(w * W / bloco), 2, 256), ph = Math.Clamp((int)Math.Ceiling(h * H / bloco), 2, 256);
            _p1 ??= _g.Nova(256, 256); _p2 ??= _g.Nova(256, 256);
            var sub = new Vector4(0, 0, pw / 256f, ph / 256f);
            // meio ponto para dentro: a leitura suave não alcança o que sobrou de outra região
            var ler = new Vector4(0.5f / 256, 0.5f / 256, (pw - 1) / 256f, (ph - 1) / 256f);
            _g.Alvo(_p1.Alvo, 256, 256);
            _g.Pintar("PsOpaca", new Parametros { Ret = sub, Uv = new((float)x, (float)y, (float)w, (float)h), Tam = new(pw, ph, W, H) }, alvo.Le);
            _g.Alvo(_p2.Alvo, 256, 256);
            _g.Pintar("PsBorrar", new Parametros { Ret = sub, Uv = ler, Tam = new(pw, ph, 256, 256), A = new(1 / 256f, 0, 1, 0) }, _p1.Le);
            _g.Alvo(_p1.Alvo, 256, 256);
            _g.Pintar("PsBorrar", new Parametros { Ret = sub, Uv = ler, Tam = new(pw, ph, 256, 256), A = new(0, 1 / 256f, 1, 0) }, _p2.Le);
            _g.Alvo(alvo.Alvo, W, H);
            _g.Pintar("PsImagem", new Parametros { Ret = new((float)x, (float)y, (float)w, (float)h), Uv = ler, Tam = new((float)(w * W), (float)(h * H), 256, 256), A = new(1, 2, (float)Math.Min(8 * H / 1080.0, Math.Min(w * W, h * H) / 2), 0) }, _p1.Le, null, true);
        }

        public void Dispose() { Adormecer(); _mouse.Dispose(); }
    }
}
