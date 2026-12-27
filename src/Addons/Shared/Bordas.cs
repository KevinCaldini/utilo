using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Utilo.Addons
{
    /// <summary>
    /// As bordas finas do Utilo, nas medidas do Windows 11: 1 px e quase imperceptíveis, sempre branco (escuro) ou preto (claro) translúcido, nunca
    /// cinza opaco. As cores moram nos recursos do programa, uma vez só para o Hub e todas as extensões: trocar o tema troca os recursos, e cada
    /// borda acompanha na hora. No XAML, <c>{DynamicResource Utilo.Borda.Cartao}</c>; no C#, <c>Borda = Bordas.Cartao</c>. Regra no CLAUDE.md.
    /// </summary>
    public static class Bordas
    {
        /// <summary>Contorno de fora: janela, painel, menu, lista, dica, aviso e tudo o que flutua.</summary>
        public const string Janela = "Utilo.Borda.Janela";
        /// <summary>Contorno parado do que fica dentro: cartão, linha, botão, campo, etiqueta.</summary>
        public const string Cartao = "Utilo.Borda.Cartao";
        /// <summary>Risco entre partes.</summary>
        public const string Divisor = "Utilo.Borda.Divisor";
        /// <summary>Tracejado de lugar vazio ou de soltar arquivo.</summary>
        public const string Tracejada = "Utilo.Borda.Tracejada";
        /// <summary>Contorno que clareia com o mouse em cima; também o anel em volta de uma amostra de cor.</summary>
        public const string Destaque = "Utilo.Borda.Destaque";
        /// <summary>Chave, caixinha e bolinha desligadas: só o contorno diz que elas existem, então ele tem de ser lido (o mesmo do Windows).</summary>
        public const string Controle = "Utilo.Borda.Controle";
        /// <summary>O escolhido.</summary>
        public const string Escolhida = "Utilo.Borda.Escolhida";

        static readonly Dictionary<string, (uint Escuro, uint Claro)> Valores = new()
        {
            [Janela] = (0x1AFFFFFF, 0x18000000),
            [Cartao] = (0x12FFFFFF, 0x10000000),
            [Divisor] = (0x10FFFFFF, 0x0E000000),
            [Tracejada] = (0x2AFFFFFF, 0x28000000),
            [Destaque] = (0x2CFFFFFF, 0x26000000),
            [Controle] = (0x8BFFFFFF, 0x72000000),
            [Escolhida] = (0xFF4CC2FF, 0xFF005FB8),
        };

        /// <summary>A cor no tema da vez, para quem desenha à mão (OnRender) e refaz o desenho quando o tema muda.</summary>
        public static Color Cor(string borda) => Cor(borda, ThemeKit.Light);
        static Color Cor(string borda, bool claro)
        {
            var v = claro ? Valores[borda].Claro : Valores[borda].Escuro;
            return Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        }

        /// <summary>As bordas num tema. Janela com tema próprio (Dispositivos) põe nos recursos dela.</summary>
        public static ResourceDictionary DoTema(bool claro)
        {
            var d = new ResourceDictionary();
            foreach (var chave in Valores.Keys)
            {
                var b = new SolidColorBrush(Cor(chave, claro)); b.Freeze();
                d[chave] = ThemeKit.Fixa(b);        // já é a do tema: o AddonTheme não converte
            }
            return d;
        }

        /// <summary>Troca as bordas do programa todo. Quem chama é o Utilo, ao abrir e a cada troca de tema.</summary>
        public static void Aplicar(bool claro)
        {
            var todas = Application.Current.Resources.MergedDictionaries;
            var novas = DoTema(claro);
            for (int i = 0; i < todas.Count; i++)
                if (todas[i].Contains(Janela)) { todas[i] = novas; return; }
            todas.Add(novas);
        }

        // Uma extensão nova pode ser carregada por um Utilo de antes das bordas centrais: sem isto ela ficaria sem borda nenhuma
#pragma warning disable CA2255
        [System.Runtime.CompilerServices.ModuleInitializer]
        internal static void Garantir()
        {
            if (Application.Current is not { } app) return;
            if (!app.Dispatcher.CheckAccess()) { app.Dispatcher.BeginInvoke(new Action(Garantir)); return; }
            if (!app.Resources.Contains(Janela)) Aplicar(ThemeKit.Light);
        }
#pragma warning restore CA2255
    }

    public static class BordasNoCodigo
    {
        extension(Border b)
        {
            /// <summary>Uma das <see cref="Bordas"/> como contorno. Acompanha a troca de tema.</summary>
            public string Borda { set => b.SetResourceReference(Border.BorderBrushProperty, value); }
            /// <summary>Uma das <see cref="Bordas"/> como fundo: o risco feito com uma peça de 1 px.</summary>
            public string Risco { set => b.SetResourceReference(Border.BackgroundProperty, value); }
        }

        extension(Shape s)
        {
            /// <summary>Uma das <see cref="Bordas"/> como traço de uma forma.</summary>
            public string Contorno { set => s.SetResourceReference(Shape.StrokeProperty, value); }
        }
    }
}
