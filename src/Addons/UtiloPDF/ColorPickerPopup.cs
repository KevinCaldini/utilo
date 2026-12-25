using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// A cor nas Opções: as 16 prontas em duas linhas de oito e, embaixo, "Sem cor", preto, branco e "RGB", que abre o seletor livre numa
    /// lista suspensa sem sombra.
    /// </summary>
    sealed class ColorPickerPopup : StackPanel
    {
        readonly CoresProntas _prontas; readonly Button _sem, _rgb; readonly Border _amostra, _preto, _branco;
        string _cor; bool _semCor;

        /// <summary>A cor nova ("#RRGGBB"), ou nulo: sem cor.</summary>
        public event Action<string> Mudou;

        /// <param name="podeSem">Falso para letras e tarjas: transparentes, não fariam o que prometem.</param>
        public ColorPickerPopup(bool podeSem)
        {
            _prontas = new CoresProntas(c => Escolher(CorDoBotao.Texto(c)));
            _sem = Peca.Botao("PilulaCurta", "Sem cor", "Transparente", () => Escolher(null)); _sem.Height = 26; _sem.Visibility = Peca.Se(podeSem); _sem.Margin = new Thickness(0, 0, 8, 0);
            _preto = Quadro(Colors.Black, "Preto"); _branco = Quadro(Colors.White, "Branco");
            _amostra = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 7, 0) }; Cores.Pintar(_amostra, Border.BorderBrushProperty, Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
            _rgb = Kit.Botao("PilulaCurta", Kit.Fila(_amostra, Kit.Meio("RGB")), "Escolher outra cor", Abrir); _rgb.Height = 26; _rgb.Margin = new Thickness(5, 0, 0, 0);
            var linha = Kit.Fila(_sem, _preto, _branco, _rgb); linha.Margin = new Thickness(podeSem ? 0 : -2.5, 8, 0, 0);
            Children.Add(_prontas); Children.Add(linha);
        }

        Border Quadro(Color c, string nome)
        {
            var dentro = new Border { CornerRadius = new CornerRadius(4), Background = Tokens.Pincel(c), BorderBrush = Tokens.Pincel(Color.FromArgb(0x60, 0x90, 0x90, 0x90)), BorderThickness = new Thickness(1) };
            var b = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.5), Padding = new Thickness(1), ToolTip = nome, Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent, Child = dentro, Margin = new Thickness(0, 0, 5, 0) };
            b.MouseEnter += (_, __) => Hover.Fundo(b, Tokens.Pincel(Cores.Da(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)))); b.MouseLeave += (_, __) => Hover.Fundo(b, Brushes.Transparent);
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Escolher(CorDoBotao.Texto(c)); };
            return b;
        }

        void Escolher(string c) { Por(c); Mudou?.Invoke(c); }

        /// <summary>Mostra esta cor sem avisar.</summary>
        public void Por(string cor)
        {
            _cor = cor; var c = CorDoBotao.Ler(cor); _semCor = c == null; _prontas.Marcar(c);
            foreach (var (b, de) in new[] { (_preto, Colors.Black), (_branco, Colors.White) }) if (c == de) Cores.Pintar(b, Border.BorderBrushProperty, Tokens.Acento); else b.BorderBrush = Brushes.Transparent;
            _amostra.Background = c is { } x ? Tokens.Pincel(x) : Brushes.Transparent; _sem.Opacity = _semCor ? 1 : 0.75; _sem.FontWeight = _semCor ? FontWeights.SemiBold : FontWeights.Normal;
        }

        void Abrir() => Suspensa.Abrir(_rgb, 332, s =>
        {
            var previa = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), MinHeight = 24 }; Cores.Pintar(previa, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            var sel = new SeletorDeCor(previa) { Height = 158 }; var de = CorDoBotao.Ler(_cor) ?? Color.FromRgb(0x17, 0x69, 0xC4);
            sel.Por(de); previa.Background = Tokens.Pincel(de);
            sel.Mudou += c => { previa.Background = Tokens.Pincel(c); Escolher(CorDoBotao.Texto(c)); };
            s.Por(sel);
        }, direita: true);
    }
}
