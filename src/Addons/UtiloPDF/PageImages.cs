using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.Pdf
{
    /// <summary>Uma página de origem em imagem. Transparente: sem o papel, para um fundo aparecer atrás.</summary>
    readonly record struct Chave(string Origem, int Indice, bool Transparente);

    /// <summary>
    /// As imagens das páginas, feitas fora da linha da interface, uma por vez, com as da tela na frente das miniaturas. As da tela existem só para
    /// as páginas à vista; das miniaturas ficam as últimas usadas. Sem pedido não há linha nenhuma rodando.
    /// </summary>
    sealed class PageImages
    {
        const int LarguraMini = 260, MaisMinis = 260; const double MaisPixels = 26e6;

        /// <summary>Parte: o pedaço da página que a imagem cobre, em frações.</summary>
        public sealed record Imagem(BitmapSource Foto, Rect Parte, int Largura);
        sealed record Pedido(Chave K, bool Tela, int W, int H, Rect Parte);

        static readonly Rect Tudo = new(0, 0, 1, 1);
        readonly Dictionary<Chave, Imagem> _telas = new(), _minis = new();
        readonly List<Pedido> _fila = new();
        readonly Func<PdfDocumentSession> _sessao;
        readonly Dispatcher _d = Dispatcher.CurrentDispatcher;
        Pedido _fazendo; int _vez; bool _parado;

        public event Action<Chave> Chegou;

        public PageImages(Func<PdfDocumentSession> sessao) => _sessao = sessao;

        public static IEnumerable<Chave> De(Folha f)
        {
            yield return new(f.Origem, f.Indice, f.Fundo?.Atras == true);
            if (f.Fundo is { Fonte: FonteDoFundo.Pdf, Chave: { } c } u) yield return new(c, u.Pagina, true);
        }

        public Imagem Mini(Chave k) => _minis.GetValueOrDefault(k);
        /// <summary>A melhor que houver, para desenhar por baixo enquanto a nítida não chega.</summary>
        public (Imagem Base, Imagem Nitida) Tela(Chave k) => (_minis.GetValueOrDefault(k), _telas.GetValueOrDefault(k));

        /// <param name="largura">A largura da página inteira, em pixels da tela.</param>
        /// <param name="visivel">O pedaço à vista, em frações: só ele é feito quando a página inteira ficaria grande demais.</param>
        public void PedirTela(Chave k, double largura, Rect visivel)
        {
            if (_parado || _sessao().De(k.Origem) is not { } o || k.Indice >= o.Paginas.Length) return;
            var (pw, ph) = o.Paginas[k.Indice]; int w = Math.Max(1, (int)Math.Round(largura)), h = Math.Max(1, (int)Math.Round(largura * ph / pw));
            var parte = Tudo;
            if ((double)w * h > MaisPixels)
            {
                // uma folga em volta: andar um pouco não pede outra imagem
                visivel = Rect.Intersect(Tudo, visivel); if (visivel.IsEmpty) return;
                if (_telas.TryGetValue(k, out var ha) && ha.Largura == w && ha.Parte.Contains(visivel)) return;
                double fx = visivel.Width * 0.25, fy = visivel.Height * 0.25; parte = Rect.Intersect(Tudo, Rect.Inflate(visivel, fx, fy));
            }
            else if (_telas.TryGetValue(k, out var ha) && ha.Largura == w && ha.Parte == Tudo) return;
            Por(new Pedido(k, true, w, h, parte));
        }

        public void PedirMini(Chave k)
        {
            if (_parado || _minis.ContainsKey(k) || _sessao().De(k.Origem) is not { } o || k.Indice >= o.Paginas.Length) return;
            var (pw, ph) = o.Paginas[k.Indice]; double e = LarguraMini / Math.Max(pw, ph * 0.75);
            Por(new Pedido(k, false, Math.Max(1, (int)(pw * e)), Math.Max(1, (int)(ph * e)), Tudo));
        }

        void Por(Pedido p)
        {
            if (_fazendo == p) return;
            _fila.RemoveAll(x => x.K == p.K && x.Tela == p.Tela); _fila.Add(p);
            if (_fazendo == null) Andar();
        }

        async void Andar()
        {
            int vez = _vez;
            try
            {
                while (_fila.Count > 0 && vez == _vez)
                {
                    // primeiro as da tela; entre iguais, a pedida por último
                    var p = _fazendo = _fila.LastOrDefault(x => x.Tela) ?? _fila[^1]; _fila.Remove(p);
                    var s = _sessao(); if (s.De(p.K.Origem) is not { } o) continue;
                    BitmapSource b = null; Rect parte = p.Parte;
                    try
                    {
                        b = await Task.Run(() =>
                        {
                            var r = new Int32Rect((int)(p.Parte.X * p.W), (int)(p.Parte.Y * p.H), 0, 0);
                            r.Width = Math.Clamp((int)Math.Ceiling(p.Parte.Width * p.W), 1, p.W - r.X); r.Height = Math.Clamp((int)Math.Ceiling(p.Parte.Height * p.H), 1, p.H - r.Y);
                            parte = new Rect((double)r.X / p.W, (double)r.Y / p.H, (double)r.Width / p.W, (double)r.Height / p.H);
                            return PdfRenderService.Pagina(s, o, p.K.Indice, p.W, p.H, r, p.K.Transparente);
                        });
                    }
                    catch (ObjectDisposedException) { break; }
                    if (vez != _vez) return;
                    if (p.W * (long)p.H <= MaisPixels) parte = Tudo;
                    if (p.Tela) _telas[p.K] = new(b, parte, p.W);
                    else
                    {
                        _minis[p.K] = new(b, Tudo, p.W);
                        if (_minis.Count > MaisMinis) foreach (var k in _minis.Keys.Take(60).ToList()) _minis.Remove(k);
                    }
                    Chegou?.Invoke(p.K);
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally { if (vez == _vez) { _fazendo = null; if (_fila.Count > 0) _ = _d.BeginInvoke(() => { if (_fazendo == null) Andar(); }, DispatcherPriority.Background); } }
        }

        /// <summary>Só estas páginas estão à vista: as imagens grandes das outras são soltas.</summary>
        public void SoEstas(ISet<Chave> vistas) { foreach (var k in _telas.Keys.Where(k => !vistas.Contains(k)).ToList()) _telas.Remove(k); _fila.RemoveAll(p => p.Tela && !vistas.Contains(p.K)); }

        /// <summary>A janela sumiu ou o documento fechou: nenhuma imagem fica.</summary>
        public void Parar() { _parado = true; _vez++; _fila.Clear(); _telas.Clear(); _minis.Clear(); _fazendo = null; }
        public void Voltar() => _parado = false;
        public void LimparMinis() { _minis.Clear(); }
    }

    /// <summary>A página montada: papel, fundo, o PDF, marca d'água e o que foi posto. A tela grande e as miniaturas desenham por aqui.</summary>
    static class PagePainter
    {
        /// <param name="s">Da folha (em pontos) para a tela.</param>
        /// <param name="menos">O objeto que está sendo mexido: quem o desenha é o editor.</param>
        public static void Pintar(DrawingContext d, Folha f, double s, Func<Chave, (PageImages.Imagem, PageImages.Imagem)> imagens, string menos = null)
        {
            var folha = new Rect(0, 0, f.W, f.H);
            d.PushTransform(new ScaleTransform(s, s)); d.PushClip(new RectangleGeometry(folha));
            d.DrawRectangle(Brushes.White, null, folha);
            var (k, x, y) = f.Lugar(); var onde = new Rect(x, y, f.De * k, f.DeAltura * k);
            if (f.Fundo?.Atras == true) Fundo(d, f, imagens);
            Imagem(d, imagens(new Chave(f.Origem, f.Indice, f.Fundo?.Atras == true)), onde);
            if (f.Fundo?.Atras == false) Fundo(d, f, imagens);
            foreach (var i in f.Itens) if (i.Id != menos) Item(d, i, f);
            d.Pop(); d.Pop();
        }

        public static void Item(DrawingContext d, Item i, Folha f) { foreach (var p in Desenho.De(i, f)) Desenho.Pintar(d, p); }

        static void Fundo(DrawingContext d, Folha f, Func<Chave, (PageImages.Imagem, PageImages.Imagem)> imagens)
        {
            var u = f.Fundo; d.PushOpacity(u.Opacidade);
            if (u.Fonte == FonteDoFundo.Pdf)
            {
                var par = imagens(new Chave(u.Chave, u.Pagina, true));
                if ((par.Item2 ?? par.Item1) is { } i) { double w = i.Foto.PixelWidth / i.Parte.Width, h = i.Foto.PixelHeight / i.Parte.Height; Imagem(d, par, PdfWatermarkService.Lugar(w, h, f, u.Encaixe == Encaixe.Preencher)); }
            }
            else
            {
                var (partes, giro) = PdfWatermarkService.De(u, f); d.PushTransform(new MatrixTransform(giro));
                foreach (var p in partes) Desenho.Pintar(d, p);
                d.Pop();
            }
            d.Pop();
        }

        static void Imagem(DrawingContext d, (PageImages.Imagem Base, PageImages.Imagem Nitida) par, Rect onde)
        {
            bool inteira = par.Nitida is { Parte: { Width: >= 1, Height: >= 1 } };
            if (!inteira && par.Base != null) d.DrawImage(par.Base.Foto, onde);
            if (par.Nitida is { } n) d.DrawImage(n.Foto, new Rect(onde.X + n.Parte.X * onde.Width, onde.Y + n.Parte.Y * onde.Height, n.Parte.Width * onde.Width, n.Parte.Height * onde.Height));
        }
    }

    /// <summary>Uma folha inteira num elemento: na tela grande ou numa miniatura.</summary>
    sealed class PageVisual : FrameworkElement
    {
        readonly Func<Chave, (PageImages.Imagem, PageImages.Imagem)> _imagens;
        static readonly Pen Borda = Traco();
        static Pen Traco() { var p = new Pen(Tokens.Pincel(Color.FromArgb(0x38, 0, 0, 0)), 1); p.Freeze(); return p; }
        Folha _f; string _menos;

        public PageVisual(Func<Chave, (PageImages.Imagem, PageImages.Imagem)> imagens) { _imagens = imagens; IsHitTestVisible = false; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }
        public Folha Folha { get => _f; set { if (ReferenceEquals(_f, value)) return; _f = value; InvalidateVisual(); } }
        public string Menos { get => _menos; set { if (_menos == value) return; _menos = value; InvalidateVisual(); } }

        protected override void OnRender(DrawingContext d)
        {
            if (_f == null || ActualWidth < 1) return;
            double s = Math.Min(ActualWidth / _f.W, ActualHeight / _f.H), x = (ActualWidth - _f.W * s) / 2, y = (ActualHeight - _f.H * s) / 2;
            d.PushTransform(new TranslateTransform(x, y));
            PagePainter.Pintar(d, _f, s, _imagens, _menos);
            d.DrawRectangle(null, Borda, new Rect(0.5, 0.5, Math.Max(0, _f.W * s - 1), Math.Max(0, _f.H * s - 1)));
            d.Pop();
        }
    }
}
