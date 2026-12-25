using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// O objeto em miniatura na linha dele em Camadas: a forma, o traço, o fundo e a letra de verdade, num papel pequeno. Sai do mesmo
    /// <see cref="Desenho"/> da página, com as medidas trazidas para este tamanho (um traço fino continua visível, um grosso não cobre tudo).
    /// </summary>
    sealed class LayerPreview : FrameworkElement
    {
        const double L = 36, A = 24;
        static readonly Brush Papel = Tokens.Pincel(Color.FromRgb(0xF7, 0xF7, 0xF7)), Cinza = Tokens.Pincel(Color.FromRgb(0x73, 0x7A, 0x82)); static readonly Pen Beira = Caneta();
        static readonly Geometry Corte = Cortar();
        static Pen Caneta() { var p = new Pen(Tokens.Pincel(Color.FromArgb(0x40, 0, 0, 0)), 1); p.Freeze(); return p; }
        static Geometry Cortar() { var g = new RectangleGeometry(new Rect(0, 0, L, A), 3.5, 3.5); g.Freeze(); return g; }

        Item _i; Folha _f;

        public LayerPreview() { Width = L; Height = A; Clip = Corte; IsHitTestVisible = false; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }

        /// <summary>Só se desenha de novo quando muda algo que se vê: arrastar o objeto pela página não conta.</summary>
        public void Mostrar(Item i, Folha f)
        {
            bool igual = _i != null && (ReferenceEquals(_i, i) || _i with { X = i.X, Y = i.Y } == i) && _f?.W == f.W && _f?.H == f.H;
            _i = i; _f = f; if (!igual) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext c)
        {
            if (_i is not { } i || _f == null) return;
            c.DrawRoundedRectangle(SoClaro(i) ? Cinza : Papel, Beira, new Rect(0.5, 0.5, L - 1, A - 1), 3, 3);
            if (i.Tipo >= Tipo.CampoTexto) Campo(c, i);
            else if (i.Tipo == Tipo.Imagem) { if (Midia.Tela(i.Imagem) is { } b) { double k = Math.Min((L - 6) / b.Width, (A - 6) / b.Height); c.DrawImage(b, Meio(b.Width * k, b.Height * k)); } }
            else if (i.Tipo is Tipo.Texto or Tipo.Anotacao)
            {
                if (i.Tipo == Tipo.Anotacao) Forma_(c, i with { Texto = "" });
                Letra(c, i, "Aa", new Rect(2, 0, L - 4, A), 13);
            }
            else if (i.Tipo == Tipo.Lapis && i.E.Pincel != Pincel.Solido)
            {
                // tinta de spray e de óleo é uma imagem: entra a mesma da página, encolhida
                var r = Forma.Caixa(i, _f); double k = Math.Min((L - 8) / Math.Max(1, r.Width), (A - 8) / Math.Max(1, r.Height)); var m = Meio(r.Width * k, r.Height * k);
                c.PushTransform(new MatrixTransform(k, 0, 0, k, m.X - r.X * k, m.Y - r.Y * k)); foreach (var p in Desenho.De(i, _f)) Desenho.Pintar(c, p); c.Pop();
            }
            else Forma_(c, i);
        }

        static Rect Meio(double w, double h) => new((L - w) / 2, (A - h) / 2, w, h);

        /// <summary>A forma no tamanho da miniatura. Uma caixa muito comprida é encurtada; uma linha guarda a inclinação que tem.</summary>
        void Forma_(DrawingContext c, Item i)
        {
            var r = Forma.Caixa(i, _f); double w = Math.Max(0.1, r.Width), h = Math.Max(0.1, r.Height); const double folga = 4;
            bool risco = i.Tipo is Tipo.Linha or Tipo.Lapis; double lado = w / h; if (!risco) lado = Math.Clamp(lado, 0.6, 2.6);
            double mw = L - 2 * folga, mh = mw / lado; if (mh > A - 2 * folga) { mh = A - 2 * folga; mw = mh * lado; }
            double k = Math.Min(mw, mh) / Math.Min(w, h); if (risco) k = Math.Max(mw, mh) / Math.Max(w, h);
            var e = i.E; e = e with { Espessura = e.Espessura <= 0 ? 0 : Math.Clamp(e.Espessura * k, 1.2, 3), Raio = i.Tipo == Tipo.Anotacao ? Math.Min(4, e.Raio * k) : Math.Max(e.Raio > 0 ? 1.5 : 0, e.Raio * k) };
            foreach (var p in Desenho.De(Aqui(i, e, Meio(mw, mh)), Mini)) Desenho.Pintar(c, p);
        }

        // uma folha do tamanho da miniatura, para as contas da página servirem aqui
        static readonly Folha Mini = new() { De = 600, DeAltura = 400 };
        static Item Aqui(Item i, Estilo e, Rect r) => i with { E = e, X = r.X / Mini.W, Y = r.Y / Mini.H, W = r.Width / Mini.W, H = r.Height / Mini.H };

        static void Campo(DrawingContext c, Item i)
        {
            bool marca = i.Tipo is Tipo.CampoMarcar or Tipo.CampoOpcao; var r = marca ? Meio(16, 16) : new Rect(3, 4, L - 6, A - 8);
            var e = i.E with { Espessura = i.E.Espessura <= 0 ? 0 : Math.Clamp(i.E.Espessura, 1, 2) }; var m = i with { E = e }; foreach (var p in Desenho.Moldura(m, r)) Desenho.Pintar(c, p);
            if (marca)
            {
                // desmarcado, a marca aparece fraca: a cor e o desenho dela também distinguem um campo do outro
                if (i.C?.Marcado != true) c.PushOpacity(0.35); foreach (var p in Desenho.Conteudo(m, r, true)) Desenho.Pintar(c, p); if (i.C?.Marcado != true) c.Pop(); return;
            }
            var cor = Tokens.Pincel(Forma.Cor(e.Letra) ?? Colors.Black); double x = r.X + e.Espessura + 1.5, largo = r.Right - e.Espessura - 1.5 - x;
            if (i.Tipo is Tipo.CampoArea or Tipo.CampoMultipla)
            {
                c.PushOpacity(0.75); int n = 0; foreach (var parte in i.Tipo == Tipo.CampoArea ? new[] { 1, 0.85, 0.5 } : new[] { 0.7, 0.9, 0.6 }) c.DrawRectangle(cor, null, new Rect(x, r.Y + e.Espessura + 2.5 + n++ * 3.6, largo * parte, 1.4)); c.Pop(); return;
            }
            var texto = i.Tipo == Tipo.CampoBotao ? string.IsNullOrWhiteSpace(i.Texto) ? "Botão" : i.Texto.Trim() : !string.IsNullOrWhiteSpace(i.C?.Valor) ? i.C.Valor.Trim() : i.Tipo == Tipo.CampoData ? "31/12" : "Ab";
            Letra(c, i, texto, new Rect(x, r.Y, i.Tipo == Tipo.CampoLista ? largo - 11 : largo, r.Height), 9, i.Tipo != Tipo.CampoBotao && string.IsNullOrWhiteSpace(i.C?.Valor) ? 0.55 : 1);
        }

        /// <summary>Um trecho com a letra e a cor do objeto. O que não cabe é cortado.</summary>
        static void Letra(DrawingContext c, Item i, string texto, Rect r, double corpo, double forca = 1)
        {
            texto = texto.ReplaceLineEndings(" "); if (texto.Length > 12) texto = texto[..12];
            var l = Linhas.De(texto, i.E with { Corpo = corpo }, double.PositiveInfinity);
            // o nome de um botão encolhe até caber; abaixo de 6 já não se lê
            if (l.Largura > r.Width && corpo > 6) l = Linhas.De(texto, i.E with { Corpo = corpo = Math.Max(6, corpo * r.Width / l.Largura) }, double.PositiveInfinity);
            bool meio = i.Tipo is Tipo.Texto or Tipo.Anotacao or Tipo.CampoBotao; var a = meio ? Alinhar.Centro : Alinhar.Esquerda;
            double x = Math.Max(r.X, l.Esquerda(0, a, r.X, r.Width));
            c.PushClip(new RectangleGeometry(r)); c.PushOpacity(forca); Desenho.Pintar(c, new Letras(l, 0, x, r.Y + r.Height / 2 + corpo * 0.34, Forma.Cor(i.E.Letra) ?? Colors.Black)); c.Pop(); c.Pop();
        }

        /// <summary>Tudo o que se vê do objeto é quase branco: no papel claro ele sumiria.</summary>
        static bool SoClaro(Item i)
        {
            if (i.Tipo == Tipo.Imagem) return false;
            var e = i.E; bool texto = i.Tipo is Tipo.Texto; bool campo = i.Tipo >= Tipo.CampoTexto || i.Tipo == Tipo.Anotacao;
            var cores = texto ? new[] { e.Letra } : i.Tipo == Tipo.Tarja ? new[] { e.Fundo ?? "#000000" } : new[] { e.Espessura > 0 ? e.Traco : null, i.Tipo is Tipo.Linha or Tipo.Lapis ? null : e.Fundo, campo && e.Fundo == null ? e.Letra : null };
            var vistas = cores.Select(Forma.Cor).Where(x => x != null).Select(x => x.Value).ToList();
            return vistas.Count > 0 && vistas.All(x => 0.3 * x.R + 0.59 * x.G + 0.11 * x.B > 222);
        }
    }
}
