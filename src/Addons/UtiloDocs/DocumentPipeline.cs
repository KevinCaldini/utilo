using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCvSharp;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// Uma imagem pronta para a tela, em vários tamanhos (inteira, metade, um quarto...). A área de documento escolhe o que serve para o zoom
    /// da vez e deixa só o ajuste fino para a placa de vídeo: reduzir 12 MP a cada quadro do zoom, o WPF faria no processador.
    /// </summary>
    sealed class Quadro
    {
        public BitmapSource[] Niveis;
        public int Largura => Niveis[0].PixelWidth;
        public int Altura => Niveis[0].PixelHeight;
        public double Aspecto => (double)Largura / Altura;

        public BitmapSource Para(double pixels)
        {
            var r = Niveis[0];
            foreach (var n in Niveis) if (n.PixelWidth >= pixels * 0.92) r = n;
            return r;
        }

        public static Quadro De(Mat m, int menor = 480)
        {
            var l = new List<BitmapSource> { Bitmap(m) };
            Mat a = m; int w = m.Width, h = m.Height;
            try
            {
                while (Math.Max(w, h) > menor)
                {
                    w = Math.Max(1, w / 2); h = Math.Max(1, h / 2);
                    var b = new Mat(); Cv2.Resize(a, b, new Size(w, h), 0, 0, InterpolationFlags.Area);
                    if (a != m) a.Dispose();
                    a = b; l.Add(Bitmap(a));
                }
            }
            finally { if (a != m) a.Dispose(); }
            return new Quadro { Niveis = l.ToArray() };
        }

        public static BitmapSource Bitmap(Mat m)
        {
            Mat x = m;
            // no formato da placa de vídeo já aqui, fora da linha da interface
            if (m.Channels() == 3) { x = new Mat(); Cv2.CvtColor(m, x, ColorConversionCodes.BGR2BGRA); }
            try
            {
                var b = BitmapSource.Create(x.Width, x.Height, 96, 96, x.Channels() == 1 ? PixelFormats.Gray8 : m.Channels() == 4 ? PixelFormats.Bgra32 : PixelFormats.Bgr32, null, x.Data, checked((int)(x.Step() * x.Height)), (int)x.Step());
                b.Freeze();
                return b;
            }
            finally { if (x != m) x.Dispose(); }
        }
    }

    /// <summary>
    /// Mantém a página da vez na tela: abre a foto, procura as bordas e refaz o resultado a cada mudança, tudo fora da linha da interface.
    /// Enquanto a pessoa arrasta, trabalha numa cópia pequena; parou, refaz na grande. Só o pedido mais novo é feito. Escondida a janela,
    /// <see cref="Parar"/> solta todas as imagens. Os eventos chegam na linha da interface.
    /// </summary>
    sealed class DocumentPipeline
    {
        /// <summary>Uma foto de 12 MP cabe inteira. A exportação não usa estas cópias: abre a original de novo.</summary>
        const int Lado = 4096, LadoRapido = 1100, Guardadas = 2;

        /// <summary>Uma foto aberta. É solta só quando ninguém mais a usa.</summary>
        sealed class Fonte
        {
            public Pagina Pagina; public Mat Grande, Pequena; public Quadro Tela;
            int _uso = 1;
            public void Usar() => Interlocked.Increment(ref _uso);
            public void Soltar() { if (Interlocked.Decrement(ref _uso) == 0) { Grande.Dispose(); Pequena.Dispose(); } }
        }

        readonly List<Fonte> _fontes = new();       // a mais recente no fim
        Pagina _pagina;
        Fonte _fonte;
        CancellationTokenSource _abre;
        bool? _quer;
        bool _fazendo;

        /// <summary>A foto como veio (sem giro).</summary>
        public event Action<Pagina, Quadro> Original;
        /// <summary>A página endireitada e com o filtro. "Final" é falso nas cópias rápidas de quem ainda está arrastando.</summary>
        public event Action<Pagina, Quadro, bool> Resultado;
        /// <summary>As bordas acabaram de ser procuradas.</summary>
        public event Action<Pagina> Procurou;
        public event Action<Pagina> Falhou;
        public event Action<bool> Ocupado;

        public Pagina Pagina => _pagina;

        public async void Mostrar(Pagina p)
        {
            _abre?.Cancel();
            _pagina = p; _fonte = null; _quer = null;
            if (p == null || p.Erro != null) { Ocupado?.Invoke(false); return; }
            var c = _abre = new CancellationTokenSource(); var fim = c.Token;
            try
            {
                var f = _fontes.FirstOrDefault(x => x.Pagina == p);
                if (f != null) { _fontes.Remove(f); _fontes.Add(f); }
                else
                {
                    Ocupado?.Invoke(true);
                    f = await Task.Run(async () =>
                    {
                        var m = await DocumentLoader.Abrir(p, Lado, fim).ConfigureAwait(false);
                        Mat q = null;
                        try
                        {
                            fim.ThrowIfCancellationRequested();
                            double k = Math.Min(1, (double)LadoRapido / Math.Max(m.Width, m.Height));
                            q = new Mat(); Cv2.Resize(m, q, new Size(Math.Max(1, Math.Round(m.Width * k)), Math.Max(1, Math.Round(m.Height * k))), 0, 0, InterpolationFlags.Area);
                            return new Fonte { Pagina = p, Grande = m, Pequena = q, Tela = Quadro.De(m) };
                        }
                        catch { q?.Dispose(); m.Dispose(); throw; }
                    }, fim);
                    if (fim.IsCancellationRequested) { f.Soltar(); return; }
                    _fontes.Add(f);
                    while (_fontes.Count > Guardadas) { _fontes[0].Soltar(); _fontes.RemoveAt(0); }
                }
                _fonte = f;
                Original?.Invoke(p, f.Tela);
                if (!p.Procurada && UtiloDocsSettings.Valor.AcharBordas)
                {
                    f.Usar();
                    try { await Procurar(p, f.Grande, fim); } finally { f.Soltar(); }
                    if (fim.IsCancellationRequested) return;
                    Procurou?.Invoke(p);
                }
                Refazer(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                p.Erro = DocumentLoader.Traduzir(ex, p.Arquivo);
                if (_pagina == p) { Ocupado?.Invoke(false); Falhou?.Invoke(p); }
            }
        }

        /// <summary>Acha as bordas uma vez só por página, se a opção estiver ligada. Quem já mexeu nos cantos não perde o que fez.</summary>
        public static async Task Procurar(Pagina p, Mat foto, CancellationToken fim)
        {
            if (p.Procurada || !UtiloDocsSettings.Valor.AcharBordas) return;
            var q = await Task.Run(() => PerspectiveService.Detectar(foto), fim).ConfigureAwait(false);
            if (p.Procurada) return;
            p.Procurada = true;
            if (q == null) return;
            // as bordas achadas sozinhas não são trabalho da pessoa
            bool nada = !p.PorExportar;
            p.Cantos = q; p.MudouForma();
            if (nada) p.Guardar();
        }

        /// <summary>Procura de novo, a pedido. Falso: nenhum papel se destacou do fundo.</summary>
        public async Task<bool> ProcurarDeNovo()
        {
            var f = _fonte; var p = _pagina;
            if (f == null) return false;
            f.Usar();
            try
            {
                var q = await Task.Run(() => PerspectiveService.Detectar(f.Grande));
                p.Procurada = true;
                p.Cantos = q ?? Pagina.Inteira; p.MudouForma();
                return q != null;
            }
            finally { f.Soltar(); }
        }

        /// <summary>A página mudou (cantos, giro, filtro, luz).</summary>
        public async void Refazer(bool rapido)
        {
            _quer = rapido;
            if (_fazendo) return;
            _fazendo = true;
            try
            {
                while (_quer is { } depressa && _fonte is { } f && _pagina is { } p)
                {
                    _quer = null;
                    var a = p.Ajuste;
                    if (!depressa) Ocupado?.Invoke(true);
                    f.Usar();
                    Quadro q;
                    try { q = await Task.Run(() => Render(depressa ? f.Pequena : f.Grande, a, depressa ? LadoRapido : Lado)); }
                    finally { f.Soltar(); }
                    if (_pagina == p && _fonte == f) Resultado?.Invoke(p, q, !depressa);
                    // parou de arrastar: refaz na grande, se nada novo chegar logo
                    if (depressa && _quer == null) { await Task.Delay(160); _quer ??= false; }
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally { _fazendo = false; Ocupado?.Invoke(false); }
        }

        static Quadro Render(Mat foto, Ajuste a, int lado)
        {
            using var reta = PerspectiveService.Endireitar(foto, a.Cantos, a.Giro, lado);
            using var r = EnhanceService.Aplicar(reta, a.Filtro, a.Brilho, a.Contraste);
            return Quadro.De(r);
        }

        /// <summary>A miniatura de uma página que ainda não foi aberta, já com as bordas procuradas e o filtro.</summary>
        public static Task<BitmapSource> Miniatura(Pagina p, int lado, CancellationToken fim) => Task.Run(async () =>
        {
            using var m = await DocumentLoader.Abrir(p, 1600, fim).ConfigureAwait(false);
            await Procurar(p, m, fim).ConfigureAwait(false);
            var a = p.Ajuste;
            using var r = PerspectiveService.Endireitar(m, a.Cantos, a.Giro, lado);
            using var c = EnhanceService.Aplicar(r, a.Filtro, a.Brilho, a.Contraste);
            return Quadro.Bitmap(c);
        }, fim);

        /// <summary>Solta todas as imagens. As edições continuam nas páginas.</summary>
        public void Parar()
        {
            _abre?.Cancel(); _abre = null;
            _quer = null; _fonte = null; _pagina = null;
            foreach (var f in _fontes) f.Soltar();
            _fontes.Clear();
        }

        /// <summary>Uma página saiu da fila.</summary>
        public void Esquecer(Pagina p)
        {
            foreach (var f in _fontes.Where(f => f.Pagina == p).ToList()) { _fontes.Remove(f); f.Soltar(); }
            if (_pagina == p) { _abre?.Cancel(); _pagina = null; _fonte = null; }
        }
    }
}
