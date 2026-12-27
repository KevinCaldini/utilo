using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Vortice.DXGI;

namespace Utilo.Addons.Record
{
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
        Video _cam, _moldura, _vinheta;
        string _camNome, _molduraDe;
        double _camDeNovo, _inicio;
        Cena _sai;
        bool _camCaiu;

        public int W { get; private set; }
        public int H { get; private set; }
        public Textura Imagem { get; private set; }
        public bool TemCam { get; private set; }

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
            Webcam(null); Molde(null); _vinheta?.Dispose(); _vinheta = null; _sai = null;
            foreach (var v in _imagens.Values) v.Dispose(); _imagens.Clear();
            foreach (var t in new[] { _a, _b, _fim, _p1, _p2 }) t?.Dispose();
            _a = _b = _fim = _p1 = _p2 = null; Imagem = null; W = H = 0;
        }

        /// <summary>Começa a troca: "antes" é a cena que sai; a que entra já é a atual.</summary>
        public void Trocar(Ajustes a, Cena antes, double agora)
        {
            _vinheta?.Dispose(); _vinheta = null; _sai = null;
            if (a.Transicao == "corte" || antes == null) return;
            if (a.Transicao == "arquivo")
            {
                if (!File.Exists(a.TransicaoArquivo)) return;
                _vinheta = new Video(a.TransicaoArquivo, false, false);
            }
            _sai = antes; _inicio = agora;
        }

        void Webcam(string nome)
        {
            if (nome == _camNome) return;
            _cam?.Dispose(); _cam = null; _camNome = nome; _camDeNovo = 0; _camCaiu = false;
        }

        void Molde(string arq)
        {
            if (arq == _molduraDe) return;
            _moldura?.Dispose(); _moldura = null; _contorno?.Dispose(); _contorno = null; _molduraDe = arq;
            if (arq != null && File.Exists(arq)) _moldura = new Video(arq, false, true, contorno: true);
        }

        public void Desenhar(Ajustes a, Tela tela, double agora, List<string> cameras)
        {
            var cena = a.Atual;
            // a webcam só fica ligada enquanto uma cena à vista a usa
            bool quer = cena.Cam && a.WebcamLigada || _sai is { Cam: true } && a.WebcamLigada;
            Webcam(quer ? a.Webcam ?? cameras?.FirstOrDefault() : null);
            Molde(quer && a.Mascara == "arquivo" ? a.MascaraArquivo : null);
            if (_camNome != null)
            {
                if (_cam is { Morreu: true })
                {
                    if (!_camCaiu) { _camCaiu = true; Fala.Dizer(new { e = "webcam", texto = _cam.Pronto ? "A webcam foi desconectada. A gravação continua sem ela." : "Não foi possível abrir a webcam. Veja se outro programa está usando." }); }
                    _cam.Dispose(); _cam = null; _camDeNovo = agora + 3;
                }
                if (_cam == null && agora >= _camDeNovo) _cam = _camNome.StartsWith("teste:") ? new Video(_camNome[6..], false, true) : new Video(_camNome, true, false);
                if (_cam is { Pronto: true } && _camCaiu) { _camCaiu = false; Fala.Dizer(new { e = "webcam", texto = "" }); }
            }
            var usadas = a.Camadas.Where(c => c.Tipo != "desfoque" && !string.IsNullOrEmpty(c.Arquivo)).Select(c => c.Arquivo).ToHashSet();
            foreach (var k in _imagens.Keys.Where(k => !usadas.Contains(k)).ToList()) { _imagens[k].Dispose(); _imagens.Remove(k); }
            if (tela != null) _mouse.Andar(a, tela, agora);

            if (_sai == null) { Montar(_a, a, cena, tela, agora); Imagem = _a; return; }
            // o vídeo da transição demora um instante para abrir: o tempo dela só anda depois do primeiro quadro
            if (_vinheta != null)
            {
                if (_vinheta.Morreu) { Fala.Aviso("O arquivo da transição não abriu. A cena foi trocada sem ela."); Fim(); Montar(_a, a, cena, tela, agora); Imagem = _a; return; }
                if (!_vinheta.Pronto) { if (agora - _inicio > 3) Fim(); else { Montar(_a, a, _sai ?? cena, tela, agora); Imagem = _a; return; } }
                else if (_vinhetaEm < 0) _vinhetaEm = agora;
            }
            if (_vinheta != null)
            {
                Montar(_a, a, (agora - _vinhetaEm) * 1000 < a.CorteMs ? _sai : cena, tela, agora);
                if (_vinheta.Da(_g, agora) is { } v && !_vinheta.Acabou)
                    _g.Pintar("PsImagem", new Parametros { Ret = Gpu.Inteiro, Uv = Gpu.Inteiro, Tam = new(W, H, v.W, v.H), A = new(1, 0, 0, 0) }, v.Le, null, true);
                Imagem = _a;
                if (_vinheta.Acabou && (agora - _vinhetaEm) * 1000 >= a.CorteMs) Fim();
                return;
            }
            double t = (agora - _inicio) * 1000 / a.TransicaoMs;
            if (t >= 1 || _sai == null) { Fim(); Montar(_a, a, cena, tela, agora); Imagem = _a; return; }
            _b ??= _g.Nova(W, H); _fim ??= _g.Nova(W, H);
            Montar(_a, a, _sai, tela, agora); Montar(_b, a, cena, tela, agora);
            _g.Alvo(_fim.Alvo, W, H);
            int qual = a.Transicao switch { "deslizar" => 1, "vidro" => 2, "zoom" => 3, _ => 0 };
            _g.Pintar("PsTroca", new Parametros { Ret = Gpu.Inteiro, Uv = Gpu.Inteiro, Tam = new(W, H, W, H), A = new((float)Math.Clamp(t, 0, 1), qual, (float)W / H, 0) }, _a.Le, _b.Le);
            Imagem = _fim;
        }

        double _vinhetaEm = -1;
        void Fim() { _sai = null; _vinheta?.Dispose(); _vinheta = null; _vinhetaEm = -1; _b?.Dispose(); _b = null; _fim?.Dispose(); _fim = null; }

        /// <summary>Cabe inteiro no retângulo (em pixels do alvo), centralizado.</summary>
        static Vector4 Caber(double fw, double fh, double x, double y, double w, double h)
        {
            double k = Math.Min(w / fw, h / fh), nw = fw * k, nh = fh * k;
            return new((float)(x + (w - nw) / 2), (float)(y + (h - nh) / 2), (float)nw, (float)nh);
        }

        void Montar(Textura alvo, Ajustes a, Cena c, Tela tela, double agora)
        {
            _g.Alvo(alvo.Alvo, W, H); _g.Limpar(alvo.Alvo);
            if (c.Tela && tela?.Imagem is { } im && tela.W > 0 && tela.H > 0)
            {
                var px = Caber(tela.W, tela.H, 0, 0, W, H); var p = tela.Pedaco; var v = _mouse.Visto;
                // uma sobra de menos de 2 px vem só do arredondamento: preenche, em vez de deixar um risco preto
                if (W - px.Z < 2 && H - px.W < 2) px = new(0, 0, W, H);
                var r = new Vector4(px.X / W, px.Y / H, px.Z / W, px.W / H);
                var uv = new Vector4(p.X + v.X * p.Z, p.Y + v.Y * p.W, v.Z * p.Z, v.W * p.W);
                _g.Pintar("PsOpaca", new Parametros { Ret = r, Uv = uv, Tam = new(px.Z, px.W, im.W, im.H) }, im.Le);
                foreach (var d in a.Camadas) if (d.Tipo == "desfoque" && d.Visivel && !c.Ocultas.Contains(d.Id)) Borrar(alvo, d);
                _mouse.Desenhar(_g, a, tela, r, W, H, agora);
            }
            TemCam = false;
            if (c.Cam && a.WebcamLigada && _cam?.Da(_g, agora) is { } cam) { TemCam = true; Camera(a, c, cam, agora); }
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
            var r = c.CamCheia ? Gpu.Inteiro : new Vector4((float)c.X, (float)c.Y, (float)c.W, (float)c.H);
            double pw = r.Z * W, ph = r.W * H, k = Math.Max(pw / cam.W, ph / cam.H), uw = pw / (cam.W * k), uh = ph / (cam.H * k);
            // preenche o lugar cortando a sobra pelos dois lados; espelhar é ler da direita para a esquerda
            var uv = a.Espelhar ? new Vector4((float)(0.5 + uw / 2), (float)(0.5 - uh / 2), (float)-uw, (float)uh) : new((float)(0.5 - uw / 2), (float)(0.5 - uh / 2), (float)uw, (float)uh);
            int forma = c.CamCheia ? 0 : a.Mascara switch { "circulo" => 1, "redondo" or "moldura" => 2, "hexagono" => 3, _ => 0 };
            double lado = Math.Min(pw, ph), raio = forma == 3 ? lado * 0.06 : lado * 0.12;
            bool dela = !c.CamCheia && a.Mascara == "arquivo" && _moldura is { Pronto: true };
            var mold = dela ? _moldura.Da(_g, agora) : null;
            if (dela && _contorno == null && _moldura.Contorno is { } m)
            {
                _contorno = _g.Nova(_moldura.W, _moldura.H, Format.R8_UNorm, false);
                fixed (byte* p = m) _g.Ctx.UpdateSubresource(_contorno.Tex, 0, null, (IntPtr)p, (uint)_moldura.W, 0);
            }
            _g.Pintar("PsImagem", new Parametros
            {
                Ret = r, Uv = uv, Tam = new((float)pw, (float)ph, cam.W, cam.H), A = new(1, forma, (float)raio, dela && _contorno != null ? 1 : 0),
                B = new(0.298f, 0.761f, 1, 1), C = new(!c.CamCheia && a.Mascara == "moldura" ? (float)Math.Max(2, H / 360.0) : 0, 0, 0, 0),
            }, cam.Le, dela ? _contorno?.Le : null, true);
            if (mold != null) _g.Pintar("PsImagem", new Parametros { Ret = r, Uv = Gpu.Inteiro, Tam = new((float)pw, (float)ph, mold.W, mold.H), A = new(1, 0, 0, 0) }, mold.Le, null, true);
        }

        /// <summary>
        /// Desfoque de privacidade. A região é reduzida a poucos pontos antes de borrar: o que estava escrito deixa de existir na imagem, em vez de só
        /// ficar embaçado.
        /// </summary>
        void Borrar(Textura alvo, Camada d)
        {
            double x = Math.Clamp(d.X, 0, 1), y = Math.Clamp(d.Y, 0, 1), w = Math.Clamp(d.X + d.W, 0, 1) - x, h = Math.Clamp(d.Y + d.H, 0, 1) - y;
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
