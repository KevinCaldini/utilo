using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>Um cartão do painel da direita. Quem mostra algo que muda se refaz em <see cref="Atualizar"/>.</summary>
    abstract class Bloco
    {
        public Border Cartao { get; protected init; }
        public abstract void Atualizar();
        /// <summary>Quem só mostra medidores: chamado umas 30 vezes por segundo, com a janela à vista.</summary>
        public virtual void Medir() { }
        protected static Ajustes A => Escolhas.A;
    }

    /// <summary>Uma página do painel: os cartões dela, numa rolagem só.</summary>
    sealed class Pagina
    {
        readonly Bloco[] _blocos;
        public ScrollViewer Tela { get; }
        public Pagina(params Bloco[] blocos) { _blocos = blocos; Tela = Peca.Rolagem(Peca.Pagina(Array.ConvertAll(blocos, b => (UIElement)b.Cartao))); }
        public void Atualizar() { foreach (var b in _blocos) b.Atualizar(); }
        public void Medir() { foreach (var b in _blocos) b.Medir(); }
    }

    /// <summary>As peças do Utilo Record que as outras telas não têm.</summary>
    static class Pecas
    {
        /// <summary>Um botão que abre uma lista. O texto é posto por <see cref="Por"/>.</summary>
        public static Button Lista(Action<Suspensa> montar, string dica = null)
        {
            Button b = null;
            b = Kit.Botao("Caixa", new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }, dica, () => Suspensa.Abrir(b, Math.Max(200, b.ActualWidth), montar));
            return b;
        }
        public static void Por(Button lista, string texto) => ((TextBlock)lista.Content).Text = texto;

        /// <summary>O "i" que explica uma opção, no lugar de um parágrafo embaixo dela.</summary>
        public static TextBlock Info(string titulo, string texto, params string[] passos)
        {
            var i = Cores.Pintar(Kit.Glifo(Icone.Info, 13), TextBlock.ForegroundProperty, Tokens.TextoFraco);
            i.Margin = new Thickness(6, 0, 0, 0); i.Background = Brushes.Transparent;
            return Kit.Dica(i, titulo, texto, passos);
        }

        /// <summary>O nome de uma opção, com o "i" ao lado.</summary>
        public static StackPanel Nome(string nome, FrameworkElement info = null)
        {
            var t = Kit.Meio(nome); t.FontSize = 12.5; var f = Kit.Fila(t); if (info != null) f.Children.Add(info);
            return f;
        }

        /// <summary>Nome em cima, controle embaixo, com 8 px até a opção de antes.</summary>
        public static StackPanel Campo(string nome, FrameworkElement controle, FrameworkElement info = null, bool primeiro = false)
        {
            var n = Nome(nome, info); n.Margin = new Thickness(0, 0, 0, 6);
            return new StackPanel { Margin = new Thickness(0, primeiro ? 0 : 12, 0, 0), Children = { n, controle } };
        }

        /// <summary>Uma chave com o "i" depois do nome.</summary>
        public static CheckBox Chave(string nome, Action<bool> mudou, out FrameworkElement linha, FrameworkElement info = null)
        {
            var c = Peca.Interruptor(nome, false, mudou, out linha);
            if (info != null) { var g = (Grid)linha; var t = (TextBlock)g.Children[0]; g.Children.Remove(t); t.Margin = default; g.Children.Insert(0, Kit.Fila(t, info)); }
            linha.Margin = new Thickness(0, 4, 0, 0);
            return c;
        }

        public static StackPanel Grupo(params UIElement[] itens) { var s = new StackPanel(); foreach (var i in itens) s.Children.Add(i); return s; }

        /// <summary>Partes de um botão só, sem as dicas.</summary>
        public static Border Partes<T>(string grupo, int colunas, Action<T> escolheu, params (T Valor, string Nome)[] itens) =>
            Peca.Partes("Record." + grupo, colunas, escolheu, Array.ConvertAll(itens, i => (i.Valor, i.Nome, (Func<RadioButton, RadioButton>)null)));

        /// <summary>Um texto de uma linha, guardado ao sair da caixa ou no Enter; o Esc devolve o de antes.</summary>
        public static TextBox Texto(Action<string> guardar, int maior = 120, bool linhas = false)
        {
            var t = Kit.Estilo(new TextBox { MaxLength = maior, FontSize = 12.5, Padding = new Thickness(9, 6, 9, 7), VerticalContentAlignment = VerticalAlignment.Center }, "FieldBox");
            if (linhas) { t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.MinHeight = 56; t.VerticalContentAlignment = VerticalAlignment.Top; } else t.Height = 32;
            string antes = null; t.GotKeyboardFocus += (_, __) => antes = t.Text;
            t.LostKeyboardFocus += (_, __) => { if (t.Text != antes) guardar(t.Text); };
            t.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) t.Text = antes; else if (e.Key != Key.Enter || linhas) return;
                e.Handled = true; Keyboard.ClearFocus();
            };
            return t;
        }

        /// <summary>Uma cor que é dado, e não tema: a amostra ao lado do nome.</summary>
        public static Border Amostra(double lado) => new() { Width = lado, Height = lado, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
    }

    /// <summary>O nível de um som ao vivo: uma barra fina que sobe na hora e desce devagar, com uma marca no pico. Só anda enquanto alguém manda.</summary>
    sealed class Medidor : FrameworkElement
    {
        double _nivel, _pico; int _espera; bool _parado = true;
        static readonly Color Alto = Color.FromRgb(0xF2, 0xC6, 0x61), Estoura = Color.FromRgb(0xE8, 0x48, 0x3F);
        static readonly DependencyProperty ClaroProperty = DependencyProperty.Register("Claro", typeof(object), typeof(Medidor), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public Medidor() { Height = 4; SnapsToDevicePixels = true; SetResourceReference(ClaroProperty, Cores.TemaDaVez); }

        /// <summary>De -60 dB a 0 dB na largura toda.</summary>
        static double Lugar(double pico) => pico <= 0.001 ? 0 : Math.Clamp(1 + 20 * Math.Log10(pico) / 60, 0, 1);

        public void Por(double amplitude)
        {
            double alvo = Lugar(amplitude); _nivel = alvo > _nivel ? alvo : Math.Max(alvo, _nivel - 0.035);
            if (alvo >= _pico) { _pico = alvo; _espera = 24; } else if (--_espera < 0) _pico = Math.Max(alvo, _pico - 0.02);
            bool parado = _nivel <= 0 && _pico <= 0; if (parado && _parado) return;
            _parado = parado; InvalidateVisual();
        }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 4) return;
            d.DrawRoundedRectangle(Tokens.Pincel(Cores.Da(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF))), null, new Rect(0, 0, w, h), h / 2, h / 2);
            if (_nivel > 0.01)
            {
                var cor = Cores.Da(_nivel > 0.985 ? Estoura : _nivel > 0.88 ? Alto : Tokens.Acento);
                d.DrawRoundedRectangle(Tokens.Pincel(cor), null, new Rect(0, 0, Math.Max(h, w * _nivel), h), h / 2, h / 2);
            }
            if (_pico > 0.02) d.DrawRectangle(Tokens.Pincel(Cores.Da(_pico > 0.985 ? Estoura : Tokens.TextoFraco)), null, new Rect(Math.Min(w - 2, w * _pico), 0, 2, h));
        }
    }
}
