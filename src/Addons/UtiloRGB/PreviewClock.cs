using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// O compasso dos desenhos pequenos (peças, sequência e exemplo dos LEDs): um timer só, em prioridade baixa, que existe enquanto alguma delas está se mexendo à vista.
    /// </summary>
    static class Compasso
    {
        static readonly List<Action> _quem = [];
        static DispatcherTimer _t;

        public static void Entrar(Action quadro)
        {
            if (_quem.Contains(quadro)) return;
            _quem.Add(quadro);
            if (_t == null) { _t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) }; _t.Tick += Bater; }
            _t.Start();
        }

        public static void Sair(Action quadro) { _quem.Remove(quadro); if (_quem.Count == 0) _t?.Stop(); }

        static void Bater(object s, EventArgs e)
        {
            for (int i = _quem.Count - 1; i >= 0; i--)
                try { _quem[i](); }
                catch (Exception ex) { Falha.Registrar(ex); _quem.RemoveAt(i); }
        }
    }

    /// <summary>A situação da conexão, no canto de cima das páginas.</summary>
    sealed class PilulaDoEstado : StackPanel
    {
        readonly System.Windows.Shapes.Ellipse _ponto = new() { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) };
        readonly TextBlock _texto = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

        public PilulaDoEstado()
        {
            Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center; Children.Add(_ponto); Children.Add(_texto);
            Sound.Cores.Pintar(_texto, TextBlock.ForegroundProperty, Tokens.TextoFraco);
        }

        public void Atualizar(Estado e)
        {
            _texto.Text = e.Situacao switch { Situacao.Pronto => "OpenRGB conectado", Situacao.SemPecas => "Nenhuma luz encontrada", Situacao.SemServidor => "OpenRGB fechado", _ => "Procurando o OpenRGB…" };
            _ponto.Fill = Tokens.Pincel(e.Situacao switch { Situacao.Pronto => Color.FromRgb(0x3F, 0xB9, 0x50), Situacao.SemPecas or Situacao.SemServidor => Color.FromRgb(0xE3, 0x9B, 0x1C), _ => Color.FromRgb(0x8A, 0x8A, 0x8A) });
        }
    }
}
