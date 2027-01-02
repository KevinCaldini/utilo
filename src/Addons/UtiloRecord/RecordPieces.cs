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

    /// <summary>
    /// Uma página do painel: os cartões dela, numa rolagem só. Os cartões são montados um por vez, por quem chama <see cref="Montar"/>, ou todos de uma vez no
    /// primeiro uso.
    /// </summary>
    sealed class Pagina
    {
        readonly List<Bloco> _blocos = new(); readonly Queue<Func<Bloco>> _faltam; readonly StackPanel _cartoes = Peca.Pagina();
        public ScrollViewer Tela { get; }
        public Pagina(params Func<Bloco>[] blocos) { _faltam = new(blocos); Tela = Peca.Rolagem(_cartoes); }
        /// <summary>Monta o próximo cartão. Falso: já estão todos.</summary>
        public bool Montar()
        {
            if (!_faltam.TryDequeue(out var faz)) return false;
            var b = faz(); _blocos.Add(b); _cartoes.Children.Add(b.Cartao); b.Atualizar();
            return true;
        }
        public void Atualizar() { while (Montar()) { } foreach (var b in _blocos) b.Atualizar(); }
        public void Medir() { foreach (var b in _blocos) b.Medir(); }
        /// <summary>Rola até um dos cartões, depois que a página estiver medida.</summary>
        public void Mostrar(int cartao) => Tela.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (cartao < _blocos.Count) Tela.ScrollToVerticalOffset(_blocos[cartao].Cartao.TranslatePoint(default, _cartoes).Y);
        });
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

        /// <summary>
        /// O nome com o "i" à esquerda e a chave à direita. Só a própria chave liga e desliga: um clique no nome, ou na dica, não pode acender a webcam nem mudar a
        /// gravação sem querer.
        /// </summary>
        public static CheckBox Chave(string nome, Action<bool> mudou, out FrameworkElement linha, FrameworkElement info = null)
        {
            var c = Kit.Estilo(new CheckBox { VerticalAlignment = VerticalAlignment.Center }, "Switch"); c.Click += (_, __) => mudou(c.IsChecked == true);
            var g = Kit.Colunas("*", "Auto"); g.MinHeight = 28; g.Children.Add(Nome(nome, info)); g.Children.Add(Kit.Em(c, 1));
            g.Margin = new Thickness(0, 4, 0, 0); linha = g;
            return c;
        }

        /// <summary>O ícone de gravador: a mesma opção no modo simples e em Captura, Imagem.</summary>
        public static CheckBox IconeDeGravador(out FrameworkElement linha) => Chave("Mostrar ícone de gravador", x => Escolhas.Mudar(a => a.IconeDeGravador = x), out linha, Info("Ícone de gravador",
            "Um sinal pequeno no canto de cima do seu monitor, à direita e por cima de tudo, enquanto o Utilo Record está aberto ou gravando. Só você o vê: ele não sai no vídeo.", "Quadrado azul: pronto para gravar", "Círculo vermelho: gravando", "Duas barras cinza: em pausa"));

        /// <summary>Põe um "i" ao lado do nome de uma barra feita por Peca.Barra.</summary>
        public static void Explicar(FrameworkElement caixa, FrameworkElement info)
        {
            var topo = (Grid)((StackPanel)caixa).Children[0]; var nome = (TextBlock)topo.Children[0]; topo.Children.RemoveAt(0); topo.Children.Insert(0, Nome(nome.Text, info));
        }

        /// <summary>O título de um cartão, com o "i" ao lado.</summary>
        public static FrameworkElement Titulo(string nome, FrameworkElement info)
        {
            var t = Peca.Titulo(nome); t.Margin = default; t.VerticalAlignment = VerticalAlignment.Center;
            var f = Kit.Fila(t, info); f.Margin = new Thickness(0, 0, 0, 8); f.HorizontalAlignment = HorizontalAlignment.Left;
            return f;
        }

        /// <summary>Uma parte dentro de um cartão: o risco e o nome dela.</summary>
        public static StackPanel Parte(string nome, FrameworkElement info, params UIElement[] itens)
        {
            var risco = Kit.Divisor(); risco.Margin = new Thickness(0, 12, 0, 10); var s = Grupo(risco, Titulo(nome, info));
            foreach (var i in itens) s.Children.Add(i);
            return s;
        }

        /// <summary>Parar: um quadrado de cantos redondos, desenhado, para ficar no centro exato do botão. O da fonte de ícones é vazado e fica fora do meio.</summary>
        public static FrameworkElement Quadrado(double lado = 11) => DaCorDoTexto(new System.Windows.Shapes.Rectangle { Width = lado, Height = lado, RadiusX = 2.5, RadiusY = 2.5 });

        /// <summary>Pausar: duas barras da mesma altura do quadrado de parar.</summary>
        public static FrameworkElement Barras(double alto = 12)
        {
            static System.Windows.Shapes.Shape Uma(double h) => DaCorDoTexto(new System.Windows.Shapes.Rectangle { Width = 3.5, Height = h, RadiusX = 1, RadiusY = 1 });
            var b = Uma(alto); b.Margin = new Thickness(3.5, 0, 0, 0); var f = Kit.Fila(Uma(alto), b); f.HorizontalAlignment = HorizontalAlignment.Center; return f;
        }

        public static T DaCorDoTexto<T>(T s) where T : System.Windows.Shapes.Shape
        {
            s.VerticalAlignment = VerticalAlignment.Center; s.HorizontalAlignment = HorizontalAlignment.Center; s.SnapsToDevicePixels = true;
            s.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding { RelativeSource = System.Windows.Data.RelativeSource.Self, Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty) });
            return s;
        }

        /// <summary>Um desenho e o nome ao lado, para dentro de um botão.</summary>
        public static StackPanel ComDesenho(FrameworkElement desenho, string texto) { desenho.Margin = new Thickness(0, 0, 8, 0); return Kit.Fila(desenho, Kit.Meio(texto)); }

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
