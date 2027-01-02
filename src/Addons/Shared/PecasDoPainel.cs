using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons
{
    /// <summary>
    /// As peças das configurações dos painéis da direita, no desenho da Prévia de Dispositivos (o padrão de todos, CLAUDE.md "Painéis da direita"):
    /// título de seção, cartão, linha de opção com ícone, "i" de explicação, chave, escolha lado a lado e botão. Painel novo monta a tela com elas.
    /// </summary>
    static class PecasDoPainel
    {
        static readonly FontFamily Icones = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly FontFamily Letra = new("Segoe UI Variable Text, Segoe UI");

        /// <summary>
        /// De onde sai cada cor (a do escuro e, se não for a do mapa, a do claro). A extensão com tema próprio põe a dela aqui; nas outras vale a do
        /// escuro, e o Utilo converte.
        /// </summary>
        public static Func<string, string, Brush> Cor = Escura;

        static Brush Escura(string escuro, string claro) => Tokens.Pincel((Color)ColorConverter.ConvertFromString(escuro));

        public static TextBlock Glifo(string g, double tamanho, Brush cor = null)
        {
            var t = new TextBlock { Text = g, FontFamily = Icones, FontSize = tamanho, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            if (cor != null) t.Foreground = cor;
            return t;
        }

        /// <summary>O nome de um grupo, em cima do cartão dele.</summary>
        public static TextBlock Secao(string texto, bool primeira = false)
        {
            var t = new TextBlock { Text = texto, Margin = new Thickness(6, primeira ? 2 : 12, 0, 8) };
            t.SetResourceReference(FrameworkElement.StyleProperty, "Section");
            return t;
        }

        public static Border Cartao(UIElement dentro)
        {
            var b = new Border { Child = dentro };
            b.SetResourceReference(FrameworkElement.StyleProperty, "Card");
            return b;
        }

        /// <summary>Linha de opção: ícone, texto (com o "i" de explicação, se tiver) e o controle à direita.</summary>
        public static Grid Linha(string glifo, string texto, string explica, out Border controle)
        {
            var g = new Grid { MinHeight = 38 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Glifo(glifo, 15);
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            g.Children.Add(ic);
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = texto, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) });
            if (explica != null) sp.Children.Add(Explica(explica));
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            controle = new Border { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(controle, 2); g.Children.Add(controle);
            return g;
        }

        /// <summary>O "i" num círculo: ao passar o mouse, explica o que a opção faz.</summary>
        public static FrameworkElement Explica(string texto)
        {
            var t = Glifo("\uE946", 13, Cor("#8A8A8A", null));
            t.IsHitTestVisible = true;
            t.Margin = new Thickness(7, 1, 0, 0);
            // o texto da dica herda a letra e a cor do dono dela, que aqui é um ícone: sem estas, sairia na fonte de ícones (uma fila de quadrados) e em azul
            t.ToolTip = new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, MaxWidth = 240, FontFamily = Letra, FontSize = 12, Foreground = Cor("#F2F2F2", null) };
            ToolTipService.SetInitialShowDelay(t, 150);
            ToolTipService.SetShowDuration(t, 20000);
            t.MouseEnter += (_, __) => Hover.Texto(t, Cor("#4CC2FF", null));
            t.MouseLeave += (_, __) => Hover.Texto(t, Cor("#8A8A8A", null));
            return t;
        }

        public static CheckBox Chave(bool ligada, Action<bool> mudou)
        {
            var c = new CheckBox { IsChecked = ligada, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            c.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            c.Checked += (_, __) => mudou(true);
            c.Unchecked += (_, __) => mudou(false);
            return c;
        }

        /// <summary>Poucas escolhas lado a lado (Claro, Escuro, Automático): a escolhida em azul.</summary>
        public static FrameworkElement Escolha((string id, string texto)[] itens, string atual, Action<string> escolher, double altura = 28, bool inteira = false)
        {
            var fora = new Border { CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Borda = Bordas.Cartao, Background = Cor("#0FFFFFFF", null), Height = altura, ClipToBounds = true };
            // inteira: da largura do lugar, com as células iguais
            Panel sp = inteira ? new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 } : new StackPanel { Orientation = Orientation.Horizontal };
            fora.Child = sp;
            var celulas = new List<Border>();
            void Pintar()
            {
                for (int i = 0; i < itens.Length; i++)
                {
                    bool sim = itens[i].id == atual;
                    Hover.Fundo(celulas[i], sim ? Cor("#4CC2FF", null) : Brushes.Transparent);
                    Hover.Texto((TextBlock)celulas[i].Child, sim ? Cor("#000000", "#FFFFFF") : Cor("#C8C8C8", null));
                }
            }
            foreach (var (id, texto) in itens)
            {
                var c = new Border { Padding = new Thickness(11, 0, 11, 1), Cursor = Cursors.Hand, CornerRadius = new CornerRadius(6), Margin = new Thickness(1), Background = Brushes.Transparent, Child = new TextBlock { Text = texto, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                c.MouseEnter += (_, __) => { if (id != atual) Hover.Fundo(c, Cor("#14FFFFFF", null)); };
                c.MouseLeave += (_, __) => Pintar();
                c.MouseLeftButtonUp += (_, __) => { atual = id; Pintar(); escolher(id); };
                celulas.Add(c);
                sp.Children.Add(c);
            }
            Pintar();
            return fora;
        }

        /// <summary>Botão com ícone. Dentro de um cartão ele fica à esquerda, no tamanho do texto.</summary>
        public static Button Botao(string texto, string glifo, Action clique, string estilo = "Pill")
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            if (glifo != null) sp.Children.Add(new TextBlock { Text = glifo, FontFamily = Icones, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, texto.Length > 0 ? 8 : 0, 0) });
            if (texto.Length > 0) sp.Children.Add(new TextBlock { Text = texto, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = sp, Cursor = Cursors.Hand, Focusable = false };
            b.SetResourceReference(FrameworkElement.StyleProperty, estilo);
            b.Click += (_, __) => clique();
            return b;
        }
    }
}
