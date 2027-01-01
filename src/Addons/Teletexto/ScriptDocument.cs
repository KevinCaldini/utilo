using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Utilo.Addons.DesligarPC;

namespace Utilo.Addons.Teletexto
{
    /// <summary>O que uma linha tem além do texto.</summary>
    readonly record struct Marca(double? Vel, bool Aberta, string Cor);

    /// <summary>
    /// O roteiro na caixa de texto: um parágrafo é uma linha. A velocidade mora em duas propriedades presas ao parágrafo, e o destaque da linha é o fundo dele; assim
    /// desfazer, colar e quebrar uma linha cuidam delas junto com o texto.
    /// </summary>
    static class ScriptDocument
    {
        /// <summary>Afetar o desenho é o que faz a caixa de texto guardar a mudança no desfazer.</summary>
        public static readonly DependencyProperty VelProperty = DependencyProperty.RegisterAttached("Vel", typeof(double?), typeof(ScriptDocument), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty AbertaProperty = DependencyProperty.RegisterAttached("Aberta", typeof(bool), typeof(ScriptDocument), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public static double? GetVel(DependencyObject o) => (double?)o.GetValue(VelProperty);
        public static void SetVel(DependencyObject o, double? v) { if (v == null) o.ClearValue(VelProperty); else o.SetValue(VelProperty, v); }
        public static bool GetAberta(DependencyObject o) => (bool)o.GetValue(AbertaProperty);
        public static void SetAberta(DependencyObject o, bool v) { if (v) o.SetValue(AbertaProperty, true); else o.ClearValue(AbertaProperty); }

        const byte VeuDoDestaque = 0x5C;
        public const double LarguraDaImagem = 200;

        // ---------------- cores ----------------

        /// <summary>A cor da letra é a da pessoa e não muda com o tema.</summary>
        public static Brush Letra(string cor) => Peca.Fixa(Paleta.De(cor));
        /// <summary>O destaque é a mesma cor, translúcida: a letra continua legível no claro e no escuro.</summary>
        public static Brush Destaque(string cor) { var c = Paleta.De(cor); return Peca.Fixa(Color.FromArgb(VeuDoDestaque, c.R, c.G, c.B)); }
        public static string Texto(Brush b) => b is SolidColorBrush { Color: { A: > 0 } c } ? Paleta.Texto(c) : null;

        // ---------------- do arquivo para a tela ----------------

        public static FlowDocument Montar(Conteudo c)
        {
            var d = new FlowDocument { PagePadding = new Thickness(0), TextAlignment = TextAlignment.Left };
            foreach (var l in c.Linhas) d.Blocks.Add(Montar(l));
            if (d.Blocks.Count == 0) d.Blocks.Add(new Paragraph { Margin = new Thickness(0) });
            return d;
        }

        static Paragraph Montar(Linha l)
        {
            var p = new Paragraph { Margin = new Thickness(0) };
            foreach (var t in l.T) p.Inlines.Add(Montar(t));
            Marcar(p, new Marca(l.Vel, l.Aberta, l.Cor));
            return p;
        }

        public static Inline Montar(Trecho t)
        {
            if (t.Img != null) return new InlineUIContainer(Imagem(t)) { BaselineAlignment = BaselineAlignment.Bottom };
            var r = new Run(t.T);
            if (t.N) r.FontWeight = FontWeights.Bold;
            if (t.I) r.FontStyle = FontStyles.Italic;
            if (t.S) r.TextDecorations = TextDecorations.Underline;
            if (t.Cor != null) r.Foreground = Letra(t.Cor);
            if (t.Fundo != null) r.Background = Destaque(t.Fundo);
            return r;
        }

        /// <summary>
        /// Só o nome do arquivo e a largura ficam no texto: é o que o desfazer da caixa de texto sabe guardar e refazer. A figura vem do estilo (<see cref="ComImagens"/>).
        /// </summary>
        static Image Imagem(Trecho t) => new() { Tag = t.Img, Width = Math.Clamp(t.L > 0 ? t.L : LarguraDaImagem, 24, 1200) };

        /// <summary>Quem mostra um roteiro diz de que pasta vêm as imagens dele.</summary>
        public static void ComImagens(FrameworkElement dono, string midia)
        {
            var e = new Style(typeof(Image));
            e.Setters.Add(new Setter(Image.SourceProperty, new Binding("Tag") { RelativeSource = RelativeSource.Self, Converter = new DoArquivo(midia) }));
            e.Setters.Add(new Setter(Image.StretchProperty, Stretch.Uniform)); e.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(2))); e.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 20.0));
            dono.Resources[typeof(Image)] = e;
        }

        sealed class DoArquivo : IValueConverter
        {
            readonly string _midia;
            public DoArquivo(string midia) { _midia = midia; }
            public object Convert(object nome, Type t, object p, System.Globalization.CultureInfo c)
            {
                if (nome is not string n || Path.GetFileName(n) != n) return null;
                try
                {
                    // lido inteiro e solto: o roteiro pode ser excluído com a imagem na tela
                    var b = new BitmapImage();
                    b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 900; b.UriSource = new Uri(Path.Combine(_midia, n)); b.EndInit(); b.Freeze();
                    return b;
                }
                // o arquivo sumiu ou não abre: o lugar dela continua no texto
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or System.Runtime.InteropServices.COMException or ArgumentException) { Falha.Registrar(ex); return null; }
            }
            public object ConvertBack(object v, Type t, object p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
        }

        public static Marca Ler(Paragraph p) => new(GetVel(p), GetAberta(p), Texto(p.Background));

        public static void Marcar(Paragraph p, Marca m)
        {
            if (Ler(p) == m) return;
            SetVel(p, m.Vel); SetAberta(p, m.Vel != null && m.Aberta);
            if (m.Cor == null) p.ClearValue(TextElement.BackgroundProperty); else if (Texto(p.Background) != m.Cor) p.Background = Destaque(m.Cor);
        }

        // ---------------- da tela para o arquivo ----------------

        public static Conteudo Ler(FlowDocument d) => new() { Linhas = d.Blocks.OfType<Paragraph>().Select(p => Ler(p, null, null)).ToList() };

        /// <summary>Uma linha, ou só a parte dela entre dois pontos.</summary>
        public static Linha Ler(Paragraph p, TextPointer de, TextPointer ate)
        {
            var m = Ler(p);
            var l = new Linha { Vel = m.Vel, Aberta = m.Aberta, Cor = m.Cor };
            void Juntar(Trecho t) { if (l.T.Count > 0 && l.T[^1].MesmaPele(t)) l.T[^1].T += t.T; else l.T.Add(t); }
            void Andar(InlineCollection dentro)
            {
                foreach (var i in dentro)
                {
                    if (de != null && (i.ElementEnd.CompareTo(de) <= 0 || i.ElementStart.CompareTo(ate) >= 0)) continue;
                    if (i is Span s) { Andar(s.Inlines); continue; }
                    if (i is InlineUIContainer { Child: Image { Tag: string nome } im }) { l.T.Add(new Trecho { Img = nome, L = im.Width }); continue; }
                    string texto = i is Run r ? r.Text : i is LineBreak ? " " : null;
                    if (texto != null && de != null && i is Run) texto = new TextRange(i.ContentStart.CompareTo(de) < 0 ? de : i.ContentStart, i.ContentEnd.CompareTo(ate) > 0 ? ate : i.ContentEnd).Text;
                    if (string.IsNullOrEmpty(texto)) continue;
                    Juntar(new Trecho { T = texto, N = i.FontWeight.ToOpenTypeWeight() >= 600, I = i.FontStyle != FontStyles.Normal, S = Propria(i, Inline.TextDecorationsProperty) is TextDecorationCollection { Count: > 0 }, Cor = Texto(Propria(i, TextElement.ForegroundProperty) as Brush), Fundo = Texto(Propria(i, TextElement.BackgroundProperty) as Brush) });
                }
            }
            Andar(p.Inlines);
            return l;
        }

        /// <summary>O valor posto no pedaço ou no que o embrulha, dentro da linha. A cor comum do texto vem de fora e muda com o tema: não conta.</summary>
        static object Propria(TextElement i, DependencyProperty q)
        {
            for (DependencyObject x = i; x is Inline; x = ((Inline)x).Parent)
                if (x.ReadLocalValue(q) is var v && v != DependencyProperty.UnsetValue && v is not Brush { Opacity: 0 }) return v;
            return null;
        }

        /// <summary>Tira a cor ou o destaque do que está escolhido. A caixa de texto não sabe "sem cor": ela marca os pedaços, e aqui a marca sai.</summary>
        public static void Limpar(TextRange onde, DependencyProperty q)
        {
            var marca = new SolidColorBrush(Color.FromArgb(0, 1, 2, 3)); marca.Freeze();
            onde.ApplyPropertyValue(q, marca);
            for (var x = onde.Start; x != null && x.CompareTo(onde.End) <= 0; x = x.GetNextContextPosition(LogicalDirection.Forward))
                if (x.Parent is Inline i && i.ReadLocalValue(q) is SolidColorBrush { Color: { A: 0, R: 1, G: 2, B: 3 } }) i.ClearValue(q);
        }

        // ---------------- copiar e colar ----------------

        public static List<Linha> Recortar(TextSelection s)
        {
            var r = new List<Linha>();
            for (var p = s.Start.Paragraph; p != null; p = p.NextBlock as Paragraph)
            {
                r.Add(Ler(p, s.Start, s.End));
                if (p == s.End.Paragraph || p.ContentEnd.CompareTo(s.End) >= 0) break;
            }
            return r;
        }

        public static string TextoDe(IEnumerable<Linha> linhas) => string.Join("\r\n", linhas.Select(l => l.Texto));

        /// <summary>Põe linhas no lugar do que está escolhido. A primeira e a última se juntam às que já estavam ali; as do meio chegam com a velocidade e o destaque delas.</summary>
        public static void Inserir(RichTextBox caixa, IReadOnlyList<Linha> linhas)
        {
            if (linhas.Count == 0) return;
            caixa.BeginChange();
            try
            {
                if (!caixa.Selection.IsEmpty) caixa.Selection.Text = "";
                var onde = caixa.Selection.End.GetInsertionPosition(LogicalDirection.Backward);
                if (onde.Paragraph == null) { var novo = new Paragraph { Margin = new Thickness(0) }; caixa.Document.Blocks.Add(novo); onde = novo.ContentStart; }
                bool vazia = new TextRange(onde.Paragraph.ContentStart, onde.Paragraph.ContentEnd).IsEmpty;
                for (int i = 0; i < linhas.Count; i++)
                {
                    if (i > 0) { onde = onde.InsertParagraphBreak(); Marcar(onde.Paragraph, default); }
                    if (linhas.Count > 1 && (i > 0 || vazia)) Marcar(onde.Paragraph, new Marca(linhas[i].Vel, linhas[i].Aberta, linhas[i].Cor));
                    foreach (var t in linhas[i].T)
                    {
                        Inline novo;
                        if (t.Img != null) novo = new InlineUIContainer(Imagem(t), onde) { BaselineAlignment = BaselineAlignment.Bottom };
                        else
                        {
                            novo = new Run(t.T, onde);
                            if (t.N) novo.FontWeight = FontWeights.Bold; if (t.I) novo.FontStyle = FontStyles.Italic; if (t.S) novo.TextDecorations = TextDecorations.Underline;
                            if (t.Cor != null) novo.Foreground = Letra(t.Cor); if (t.Fundo != null) novo.Background = Destaque(t.Fundo);
                        }
                        onde = novo.ElementEnd;
                    }
                }
                caixa.CaretPosition = onde.GetInsertionPosition(LogicalDirection.Backward) ?? onde;
            }
            finally { caixa.EndChange(); }
        }

        /// <summary>Texto de fora: só as letras, uma linha por quebra.</summary>
        public static List<Linha> DeTexto(string t)
        {
            var limpo = new StringBuilder(t.Length);
            foreach (char c in t.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\u2028', '\n').Replace('\u2029', '\n')) if (c is '\n' or '\t' || !char.IsControl(c)) limpo.Append(c);
            return limpo.ToString().Split('\n').Select(l => new Linha { T = l.Length == 0 ? new() : new() { new Trecho { T = l } } }).ToList();
        }
    }
}
