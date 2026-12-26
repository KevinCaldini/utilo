using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// A barra fixa de ícones: Início e Personalizado em cima; embaixo do divisor, os perfis e o "+". Nunca rola nem abre: a altura de cada item sai
    /// da altura da barra, contando com os seis perfis.
    /// </summary>
    sealed class RgbSidebarControl : Border
    {
        const double Largo = 64, Vao = 4, Menor = 36, Maior = 48;
        // Início, Personalizado, os seis perfis e o "+"
        const int Itens = 2 + Preferencias.MaximoDePerfis + 1;
        readonly StackPanel _cima = new(), _perfis = new();
        readonly Dictionary<string, (RadioButton Botao, Ellipse Ponto)> _todos = [];
        readonly Dictionary<string, (Border Circulo, TextBlock Letra, List<Color> Cores)> _emblemas = [];
        double _alto = Maior;

        public event Action<string> Abrir;
        public event Action Novo;
        public event Action<UIElement, Perfil> Menu;

        public RgbSidebarControl()
        {
            Width = Largo; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); Padding = new Thickness(Tokens.Respiro - 1);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            Por(_cima, UtiloRgbView.Inicio, "Início", Kit.Glifo("\uE80F", 18));
            Por(_cima, UtiloRgbView.Personalizado, "Personalizado", Kit.Glifo("\uE790", 18));
            var r = Kit.Divisor(); r.Margin = new Thickness(4, Tokens.Respiro - Vao, 4, Tokens.Respiro);
            var tudo = new StackPanel(); tudo.Children.Add(_cima); tudo.Children.Add(r); tudo.Children.Add(_perfis);
            Child = tudo;
            SizeChanged += (_, e) => { if (e.HeightChanged) Medir(); };
        }

        void Medir()
        {
            double livre = ActualHeight - 2 * Tokens.Respiro - (2 * Tokens.Respiro - Vao + 1) - Itens * Vao;
            _alto = Math.Floor(Math.Clamp(livre / Itens, Menor, Maior));
            foreach (FrameworkElement f in _cima.Children.Cast<FrameworkElement>().Concat(_perfis.Children.Cast<FrameworkElement>())) f.Height = _alto;
        }

        RadioButton Por(Panel onde, string pagina, string nome, UIElement icone)
        {
            // o ponto azul diz de onde veio a luz que está nas peças agora
            var ponto = Cores.Pintar(new Ellipse { Width = 6, Height = 6, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -3, -7, 0), Visibility = Visibility.Collapsed }, Shape.FillProperty, Tokens.Acento);
            var b = Kit.Estilo(new RadioButton { Content = new Grid { Children = { icone, ponto } }, ToolTip = nome, GroupName = "Utilo.RGB.Barra", Tag = pagina, Height = _alto, Margin = new Thickness(0, 0, 0, Vao) }, "ItemDaBarra");
            b.Click += (_, __) => Abrir?.Invoke(pagina);
            onde.Children.Add(b); _todos[pagina] = (b, ponto);
            return b;
        }

        /// <summary>Refaz os perfis. "Em uso": a página de onde veio a luz de agora.</summary>
        public void Montar(IReadOnlyList<Perfil> perfis, string emUso)
        {
            foreach (var k in _todos.Keys.Where(k => k is not (UtiloRgbView.Inicio or UtiloRgbView.Personalizado)).ToList()) _todos.Remove(k);
            _perfis.Children.Clear(); _emblemas.Clear();
            foreach (var p in perfis)
            {
                var b = Por(_perfis, p.Id, p.Nome, Emblema(p)); Pintar(p);
                b.MouseRightButtonUp += (_, e) => { e.Handled = true; Menu?.Invoke(b, p); };
            }
            if (perfis.Count < Preferencias.MaximoDePerfis)
            {
                var mais = Kit.Botao("NovoPerfil", Kit.Glifo(Icone.Mais, 14), "Novo perfil", () => Novo?.Invoke()); mais.Height = _alto;
                _perfis.Children.Add(mais);
            }
            Medir(); Usar(emUso);
        }

        public void Marcar(string pagina) { foreach (var (k, v) in _todos) v.Botao.IsChecked = k == pagina; }
        public void Usar(string pagina) { foreach (var (k, v) in _todos) v.Ponto.Visibility = k == pagina ? Visibility.Visible : Visibility.Collapsed; }

        /// <summary>A primeira letra do nome; em "Perfil 3", o 3.</summary>
        static string Letra(string nome) => nome.Length == 0 ? "?" : char.IsAsciiDigit(nome[^1]) && nome.StartsWith("Perfil ", StringComparison.OrdinalIgnoreCase) ? nome[^1].ToString() : char.ToUpper(nome[0]).ToString();

        /// <summary>Um círculo nas cores do perfil, com a primeira letra do nome.</summary>
        Border Emblema(Perfil p)
        {
            var letra = new TextBlock { Text = Letra(p.Nome.Trim()), FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) };
            // o risco fino fica por cima da cor, para o branco não sumir no claro nem o preto no escuro
            var risco = Cores.Pintar(new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1) }, Border.BorderBrushProperty, Bordas.Destaque);
            var c = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Child = new Grid { Children = { letra, risco } } };
            _emblemas[p.Id] = (c, letra, []);
            return c;
        }

        /// <summary>As cores de agora do perfil, com o que ainda não foi salvo nele.</summary>
        public void Pintar(Perfil p)
        {
            if (!_emblemas.TryGetValue(p.Id, out var e)) return;
            var cores = ProfileColors.De(p.Atual);
            if (cores.SequenceEqual(e.Cores)) return;
            _emblemas[p.Id] = (e.Circulo, e.Letra, cores);
            var (fundo, letra) = ProfileColors.Pintura(cores);
            e.Circulo.Background = fundo; e.Letra.Foreground = Tokens.Pincel(letra);
        }
    }
}
