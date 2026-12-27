using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// As cores de um efeito, uma por uma: escolha um quadrado e mude a cor dele nas prontas ou no seletor livre. Nada abre em janela.
    /// </summary>
    sealed class ColorSlots : StackPanel
    {
        const double Lado = 28;
        readonly WrapPanel _fila = new() { Margin = new Thickness(-1.5, 0, 0, 0) };
        readonly CoresProntas _prontas;
        readonly SeletorDeCor _seletor;
        readonly Button _outra, _tirar;
        readonly Border _previa = new() { CornerRadius = Tokens.Raio, MinHeight = 24 };
        List<string> _cores = ["#1769C4"];
        int _qual, _maximo = 1;

        public event Action<List<string>> Mudou;

        public ColorSlots()
        {
            Children.Add(_fila);
            _prontas = new CoresProntas(c => { Por(c); _seletor.Por(c); });
            var linha = Kit.Colunas("*", "Auto"); linha.Margin = new Thickness(0, 10, 0, 0);
            linha.Children.Add(_prontas);
            _outra = Kit.Botao("BotaoIcone", Kit.Glifo("\uEF3C", 14), "Escolher outra cor", Alternar); _outra.VerticalAlignment = VerticalAlignment.Top;
            _tirar = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Lixeira, 13), "Tirar esta cor", Tirar);
            var lado = new StackPanel { Children = { _outra, _tirar } }; linha.Children.Add(Kit.Em(lado, 1));
            Children.Add(linha);
            _seletor = new SeletorDeCor(_previa) { Height = 158, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
            _seletor.Mudou += Por;
            Children.Add(_seletor);
        }

        void Alternar() => _seletor.Visibility = Peca.Se(_seletor.Visibility != Visibility.Visible);

        public void Mostrar(IEnumerable<string> cores, int maximo)
        {
            _maximo = Math.Clamp(maximo, 1, Luz.MaximoDeCores);
            _cores = cores.ToList(); _qual = Math.Clamp(_qual, 0, Math.Min(_cores.Count, _maximo) - 1);
            Montar(); _seletor.Por(Atual);
        }

        Color Atual => CorDoBotao.Ler(_cores[_qual]) ?? Tokens.Acento;

        void Por(Color c) { _cores[_qual] = CorDoBotao.Texto(c); Montar(); Mudou?.Invoke([.. _cores]); }

        void Tirar() { if (_cores.Count < 2) return; _cores.RemoveAt(_qual); _qual = Math.Min(_qual, _cores.Count - 1); Montar(); _seletor.Por(Atual); Mudou?.Invoke([.. _cores]); }

        void Mais()
        {
            // a nova nasce diferente da última, para já aparecer no efeito
            var (m, s, b) = CorDoBotao.ParaHsb(CorDoBotao.Ler(_cores[^1]) ?? Tokens.Acento);
            _cores.Add(CorDoBotao.Texto(CorDoBotao.DeHsb((m + 50) % 360, Math.Max(s, 0.6), Math.Max(b, 0.8)))); _qual = _cores.Count - 1;
            Montar(); _seletor.Por(Atual); Mudou?.Invoke([.. _cores]);
        }

        void Montar()
        {
            _fila.Children.Clear();
            int n = Math.Min(_cores.Count, _maximo);
            for (int i = 0; i < n; i++)
            {
                int qual = i; var cor = CorDoBotao.Ler(_cores[i]) ?? Tokens.Acento;
                var q = new Border
                {
                    Width = Lado + 4, Height = Lado + 4, CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1.5), Padding = new Thickness(1.5), Margin = new Thickness(0, 0, 3, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = CorDoBotao.Texto(cor),
                    Child = new Border { CornerRadius = new CornerRadius(5), Background = Tokens.Pincel(cor) },
                };
                if (i == _qual && _maximo > 1) Cores.Pintar(q, Border.BorderBrushProperty, Tokens.Acento); else q.BorderBrush = Brushes.Transparent;
                q.MouseEnter += (_, __) => Hover.Fundo(q, Tokens.Pincel(Cores.Da(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF))));
                q.MouseLeave += (_, __) => Hover.Fundo(q, Brushes.Transparent);
                q.MouseLeftButtonUp += (_, e) => { e.Handled = true; _qual = qual; Montar(); _seletor.Por(Atual); };
                _fila.Children.Add(q);
            }
            if (n < _maximo) { var m = Kit.Botao("NovoPerfil", Kit.Glifo(Icone.Mais, 11), "Mais uma cor", Mais); m.Width = m.Height = Lado + 2; m.Margin = new Thickness(1, 0, 0, 0); _fila.Children.Add(m); }
            // com uma cor só, a escolhida já aparece marcada nas prontas
            _fila.Visibility = Peca.Se(_maximo > 1); ((FrameworkElement)Children[1]).Margin = new Thickness(0, _maximo > 1 ? 10 : 0, 0, 0);
            _tirar.Visibility = Peca.Se(_maximo > 1 && n > 1);
            _prontas.Marcar(Atual); _previa.Background = Tokens.Pincel(Atual);
        }
    }
}
