using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>
    /// O cartão grande de uma tela: nome, desenho, brilho e temperatura lado a lado e as entradas embaixo. O clique no vazio, no nome ou no desenho abre as
    /// configurações dela; os controles ficam com o clique deles.
    /// </summary>
    sealed class CartaoDaTela : HoverBorder
    {
        readonly Tela _t;
        readonly Silhueta _desenho;
        readonly LinhaDeRegua _brilho;
        readonly ContentControl _temperatura = new() { Focusable = false, IsHitTestVisible = false };
        readonly StackPanel _entradas = new();
        readonly ListaCurta _lista;
        List<(byte Codigo, Botao Botao)> _botoes = new();
        string _montada;
        bool _apertado;

        public CartaoDaTela(Tela t, double alturaDoDesenho, Action abrir)
        {
            _t = t;
            CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); this.Borda = Bordas.Cartao; Background = Tema.B("#0FFFFFFF");
            Padding = Tokens.CartaoPadding; Margin = new Thickness(0, 0, 0, Tokens.Respiro); Cursor = Cursors.Hand;
            MouseEnter += (_, __) => Background = Tema.B("#1AFFFFFF");
            MouseLeave += (_, __) => { _apertado = false; Background = Tema.B("#0FFFFFFF"); };
            MouseLeftButtonDown += (_, __) => _apertado = true;
            MouseLeftButtonUp += (_, __) => { if (_apertado) abrir(); _apertado = false; };

            var tudo = new StackPanel();
            var nome = Peca.Texto(t.Nome, 13.5); nome.FontWeight = FontWeights.SemiBold; nome.HorizontalAlignment = HorizontalAlignment.Center;
            nome.SizeChanged += (_, __) => nome.ToolTip = Cortado(nome) ? t.Nome : null;
            tudo.Children.Add(nome);

            _desenho = new Silhueta(t.Tipo, t.Dados.Proporcao) { Height = alturaDoDesenho, MaxWidth = 380, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 14) };
            tudo.Children.Add(_desenho);

            var controles = new StackPanel { Background = Brushes.Transparent, Cursor = Cursors.Arrow };
            // o clique entre um controle e outro também não é do cartão
            controles.MouseLeftButtonDown += (_, e) => e.Handled = true; controles.MouseLeftButtonUp += (_, e) => e.Handled = true;

            var linha = Peca.Colunas("*", "8", "*");
            var sol = Peca.Glifo("\uE706", 14);
            _brilho = new LinhaDeRegua(sol, v => { Central.Brilho(_t, v); _desenho.Brilho(v); }, () => _t.BrilhoPadrao);
            linha.Children.Add(Peca.Campo(_brilho));
            var g = Peca.Colunas("*", "Auto"); g.Margin = new Thickness(10, 0, 10, 0);
            g.Children.Add(_temperatura); g.Children.Add(Peca.Na(Peca.Glifo("\uE70D", 10, Tema.Fraco), 1));
            var campo = new Botao(g, () => _lista.Abrir()) { Height = 36 };
            _lista = new ListaCurta(campo, () => Temperatura.Todas.Select(x => (x.Nome, CorDe(x), x.Id == _t.Config.Temperatura, (Action)(() => Central.PorTemperatura(_t, x.Id)))));
            linha.Children.Add(Peca.Na(campo, 2));
            controles.Children.Add(linha);
            controles.Children.Add(_entradas);
            tudo.Children.Add(controles);
            Child = tudo;

            Atualizar();
            t.Mudou += Atualizar;
        }

        /// <summary>Saiu da tela.</summary>
        public void Sair() { _t.Mudou -= Atualizar; _lista.Fechar(); }

        static bool Cortado(TextBlock t)
        {
            var f = new FormattedText(t.Text, System.Globalization.CultureInfo.CurrentUICulture, t.FlowDirection, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize, Brushes.Black, 1);
            return t.Parent is FrameworkElement p && f.Width > p.ActualWidth + 1;
        }

        internal static Color CorDe(Temperatura t) => t.Id switch
        {
            "suave" => Color.FromRgb(0xFF, 0xE3, 0xC2),
            "quente" => Color.FromRgb(0xFF, 0xC4, 0x85),
            "noturno" => Color.FromRgb(0xFF, 0x9A, 0x4D),
            "frio" => Color.FromRgb(0xA9, 0xD3, 0xFF),
            _ => Color.FromRgb(0xFF, 0xFF, 0xFF),
        };

        void Atualizar()
        {
            _brilho.Por(_t.Responde == null ? null : _t.Brilho);
            if (_t.Responde != null) _desenho.Brilho(_t.Brilho);
            var temp = Temperatura.De(_t.Config.Temperatura);
            if (_temperatura.Tag as string != temp.Id) { _temperatura.Tag = temp.Id; _temperatura.Content = ListaCurta.Amostra(temp.Nome, CorDe(temp), new Thickness(0)); }
            Entradas();
        }

        void Entradas()
        {
            var l = _t.Entradas;
            // sem nada para escolher, um aviso discreto diz o porquê; nunca um botão que não faz nada
            string aviso = l.Count > 1 ? null
                : _t.Dados.Interna ? "A tela do notebook não tem entradas para trocar."
                : _t.Responde == null || _t.Responde == true && _t.Capacidades == null ? "Procurando as entradas desta tela…"
                : l.Count == 1 ? $"Esta tela só tem uma entrada: {l[0].Nome}."
                : _t.Responde == true ? "Esta tela não informa as entradas dela ao PC."
                : "Esta tela não aceita comandos do PC (DDC/CI). O brilho e a cor são ajustados pelo Windows.";
            var chave = aviso ?? string.Join(",", l.Select(e => e.Codigo));
            if (chave != _montada)
            {
                _montada = chave; _entradas.Children.Clear(); _botoes = new();
                if (aviso != null)
                {
                    var n = Peca.Nota(aviso); n.TextAlignment = TextAlignment.Center; n.Margin = new Thickness(4, 10, 4, 0);
                    _entradas.Children.Add(n);
                }
                else foreach (var fila in Filas(l))
                {
                    var g = new Grid { Margin = new Thickness(0, 8, 0, 0) };
                    for (int i = 0; i < fila.Count; i++)
                    {
                        if (i > 0) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                        g.ColumnDefinitions.Add(new ColumnDefinition());
                        var e = fila[i];
                        var nome = Peca.Texto(e.Nome, 12.5); nome.HorizontalAlignment = HorizontalAlignment.Center; nome.Margin = new Thickness(6, 0, 6, 1);
                        var b = new Botao(nome, () => Central.Entrar(_t, e.Codigo));
                        _botoes.Add((e.Codigo, b)); g.Children.Add(Peca.Na(b, i * 2));
                    }
                    _entradas.Children.Add(g);
                }
            }
            foreach (var (codigo, b) in _botoes) b.Ativo = codigo == _t.EntradaAtual;
        }

        /// <summary>Até 4 numa linha, todas da mesma largura; de 5 em diante, duas linhas (ou mais) equilibradas.</summary>
        static IEnumerable<List<Entrada>> Filas(IReadOnlyList<Entrada> l)
        {
            int filas = (l.Count + 3) / 4, feito = 0;
            for (int f = 0; f < filas; f++)
            {
                int n = (int)Math.Ceiling((l.Count - feito) / (double)(filas - f));
                yield return l.Skip(feito).Take(n).ToList();
                feito += n;
            }
        }
    }
}
