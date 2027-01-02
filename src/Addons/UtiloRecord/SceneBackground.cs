using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// A cor de fundo de uma cena: as prontas e, na ponta direita, a roda que abre o seletor livre. As cores que a pessoa salva ficam na linha de baixo, nas mesmas colunas, e
    /// valem para todas as cenas.
    /// </summary>
    sealed class ParteDoFundo : StackPanel
    {
        const double Lado = 28; const int Colunas = 9;
        static readonly (string Cor, string Nome)[] Prontas = { ("#000000", "Preto"), ("#1C1C1E", "Grafite"), ("#3A3A3C", "Cinza"), ("#FFFFFF", "Branco"), ("#10243E", "Azul"), ("#2B1A3F", "Roxo"), ("#4A1526", "Vinho"), ("#00B140", "Verde de recorte") };
        readonly Grid _grade = new(); readonly List<Border> _todas = new(); readonly Border _roda; readonly StackPanel _editor; readonly SeletorDeCor _livre; readonly Border _amostra = Pecas.Amostra(16);
        string _montadas, _era; Cena _cena; bool _quieto;
        static Ajustes A => Escolhas.A;

        public ParteDoFundo()
        {
            // as colunas do meio são folga: a primeira cor começa e a roda termina rente ao cartão, em qualquer largura
            for (int i = 0; i < Colunas; i++) { if (i > 0) _grade.ColumnDefinitions.Add(new ColumnDefinition()); _grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); }
            for (int i = 0; i < 1 + (Ajustes.MaximoDeCores + Colunas - 1) / Colunas; i++) _grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            foreach (var (cor, nome) in Prontas) Por(Bolinha(cor, nome), _todas.Count, 0);
            _roda = Aro(new RodaDeCores(), "Montar uma cor"); _roda.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (_cena == null) Abrir(); else Fechar(false); }; _grade.Children.Add(Kit.Em(_roda, (Colunas - 1) * 2));

            _amostra.Height = 26; _amostra.Width = double.NaN; _livre = new SeletorDeCor(_amostra) { Height = 158 };
            _livre.Mudou += c => { if (_quieto || _cena == null) return; _amostra.Background = Tokens.Pincel(c); Escolhas.Mudar(_ => _cena.Fundo = CorDoBotao.Texto(c), false); Marcar(); };
            var salvar = Kit.Botao("BotaoNovo", Peca.ComIcone(Icone.Mais, "Salvar cor", 12), "Guarda esta cor na linha de baixo", () => Fechar(true)); var nao = Peca.Botao("BotaoLargo", "Cancelar", null, () => Fechar(false)); salvar.Height = nao.Height = 32;
            var pe = Kit.Colunas("*", "8", "*"); pe.Margin = new Thickness(0, 10, 0, 0); pe.Children.Add(nao); pe.Children.Add(Kit.Em(salvar, 2));
            _editor = Pecas.Grupo(_livre, pe); _editor.Margin = new Thickness(0, 10, 0, 0); _editor.Visibility = Visibility.Collapsed;
            Children.Add(_grade); Children.Add(_editor);
            // sair da aba ou fechar a janela no meio da escolha é desistir dela
            IsVisibleChanged += (_, __) => { if (!IsVisible) Fechar(false); };
        }

        void Por(Border b, int coluna, int linha) { b.Margin = new Thickness(0, linha == 0 ? 0 : Tokens.Respiro, 0, 0); _todas.Add(b); _grade.Children.Add(Kit.Em(b, coluna * 2, linha)); }

        /// <summary>O círculo com o anel em volta: azul na escolhida, claro de leve sob o mouse.</summary>
        static Border Aro(UIElement dentro, string dica)
        {
            var b = new Border { Width = Lado, Height = Lado, CornerRadius = new CornerRadius(Lado / 2), BorderThickness = new Thickness(2), Padding = new Thickness(2), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = dica, Child = dentro };
            b.MouseEnter += (_, __) => Hover.Fundo(b, Tokens.Pincel(Cores.Da(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)))); b.MouseLeave += (_, __) => Hover.Fundo(b, Brushes.Transparent);
            return b;
        }

        /// <summary>Uma cor de fundo: é dado, e não tema.</summary>
        Border Bolinha(string cor, string nome, bool minha = false)
        {
            var dentro = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Background = Tokens.Pincel(CorDoBotao.Ler(cor) ?? Colors.Black) };
            Cores.Pintar(dentro, Border.BorderBrushProperty, Bordas.Destaque); var b = Aro(dentro, nome); b.Tag = cor;
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Largar(); Escolhas.Mudar(a => a.Atual.Fundo = cor); };
            if (minha) b.MouseRightButtonUp += (_, e) => { e.Handled = true; MenuDeContexto.Abrir(b, new MenuDeContexto.Item[] { new(Icone.Lixeira, "Remover cor", () => Escolhas.Mudar(a => a.CoresDeFundo.Remove(cor)), true, true) }); };
            return b;
        }

        // ---------------- a cor livre ----------------

        /// <summary>A prévia mostra a cor enquanto ela é escolhida; nada fica guardado até "Salvar cor".</summary>
        void Abrir()
        {
            _cena = A.Atual; _era = _cena.Fundo; var c = CorDoBotao.Ler(_era) ?? Colors.Black; _quieto = true; _livre.Por(c); _quieto = false; _amostra.Background = Tokens.Pincel(c);
            _editor.Visibility = Visibility.Visible; Marcar(); _editor.Dispatcher.BeginInvoke(() => _editor.BringIntoView(new Rect(0, 0, 1, _editor.ActualHeight + 2 * Tokens.Respiro)), System.Windows.Threading.DispatcherPriority.Background);
        }

        void Largar() { _cena = null; _editor.Visibility = Visibility.Collapsed; }

        void Fechar(bool salva)
        {
            if (_cena is not { } c) return;
            var cor = CorDoBotao.Texto(_livre.Cor); Largar();
            Escolhas.Mudar(a =>
            {
                if (!salva) { c.Fundo = _era; return; }
                c.Fundo = cor; if (Prontas.Any(p => p.Cor == cor)) return;
                a.CoresDeFundo.RemoveAll(x => string.Equals(x, cor, StringComparison.OrdinalIgnoreCase)); a.CoresDeFundo.Add(cor); if (a.CoresDeFundo.Count > Ajustes.MaximoDeCores) a.CoresDeFundo.RemoveAt(0);
            });
        }

        void Marcar()
        {
            var cor = A.Atual.Fundo; bool achou = false;
            foreach (var b in _todas) { bool esta = _cena == null && string.Equals((string)b.Tag, cor, StringComparison.OrdinalIgnoreCase); achou |= esta; Anel(b, esta); }
            Anel(_roda, !achou);
        }
        static void Anel(Border b, bool sim) { if (sim) Cores.Pintar(b, Border.BorderBrushProperty, Tokens.Acento); else b.BorderBrush = Brushes.Transparent; }

        public void Atualizar()
        {
            // outra cena no meio da escolha: a cor da anterior volta a ser a dela
            if (_cena != null && _cena != A.Atual) { var c = _cena; Largar(); if (A.Cenas.Contains(c)) Escolhas.Mudar(_ => c.Fundo = _era, false); }
            var como = string.Join("|", A.CoresDeFundo);
            if (como != _montadas)
            {
                _montadas = como; foreach (var b in _todas.Skip(Prontas.Length)) _grade.Children.Remove(b); _todas.RemoveRange(Prontas.Length, _todas.Count - Prontas.Length);
                for (int i = 0; i < A.CoresDeFundo.Count; i++) Por(Bolinha(A.CoresDeFundo[i], A.CoresDeFundo[i], true), i % Colunas, 1 + i / Colunas);
            }
            Marcar();
        }
    }

    /// <summary>Todas as cores em volta de um círculo, com um "mais" no meio: o botão de montar uma cor.</summary>
    sealed class RodaDeCores : FrameworkElement
    {
        static readonly Drawing Desenho = Fazer();

        static Drawing Fazer()
        {
            var d = new DrawingGroup(); const int N = 48;
            using (var c = d.Open())
            {
                for (int i = 0; i < N; i++)
                {
                    // um tico além de cada fatia, para não sobrar risco entre elas
                    double a = i * 2 * Math.PI / N, b = (i + 1.3) * 2 * Math.PI / N; Point Em(double x) => new(10 + 10 * Math.Sin(x), 10 - 10 * Math.Cos(x));
                    var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(new Point(10, 10), true, true); s.LineTo(Em(a), false, false); s.ArcTo(Em(b), new Size(10, 10), 0, false, SweepDirection.Clockwise, false, false); }
                    c.DrawGeometry(Tokens.Pincel(CorDoBotao.DeHsb(i * 360.0 / N, 0.82, 0.98)), null, g);
                }
                c.DrawEllipse(Brushes.White, null, new Point(10, 10), 5.5, 5.5); var p = Tokens.Pincel(Color.FromRgb(0x30, 0x30, 0x30));
                c.DrawRectangle(p, null, new Rect(7, 9.4, 6, 1.2)); c.DrawRectangle(p, null, new Rect(9.4, 7, 1.2, 6));
            }
            d.Freeze(); return d;
        }

        protected override Size MeasureOverride(Size s) => new(20, 20);
        protected override void OnRender(DrawingContext d) => d.DrawDrawing(Desenho);
    }
}
