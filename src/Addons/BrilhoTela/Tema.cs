using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>
    /// Tema do painel: Claro, Escuro ou Automático.
    /// No automático segue o Windows: AppsUseLightTheme = 1 é claro, 0 é escuro.
    /// As telas são desenhadas nas cores escuras e, no claro, cada cor passa pelo mesmo mapa do Utilo.
    /// </summary>
    static class Tema
    {
        static Dispatcher _ui;
        static ResourceDictionary _dark, _light;
        static readonly ResourceDictionary _bordas = new();   // nas janelas todas; por dentro, só o dicionário do tema da vez

        public static event Action Mudou;

        /// <summary>Quem guarda a escolha é o Utilo, como nas outras extensões. Num Utilo antigo, o arquivo daqui.</summary>
        public static string Escolha => ThemeKit.PodeEscolher ? ThemeKit.Choice : Settings.Atual.Tema;
        /// <summary>O que vale agora. No automático é o AppsUseLightTheme do Windows: 1 é claro, 0 é escuro.</summary>
        public static bool Light { get; private set; }
        static bool Agora => Escolha == "claro" || Escolha == "auto" && ThemeKit.SystemLight();

        public static void Start()
        {
            _ui = Dispatcher.CurrentDispatcher;
            PecasDoPainel.Cor = (escuro, claro) => claro == null ? B(escuro) : B(escuro, claro);
            Trazer();
            Light = Agora;
            if (_bordas.MergedDictionaries.Count > 0) _bordas.MergedDictionaries[0] = Bordas.DoTema(Light);
            SystemEvents.UserPreferenceChanged += OnPref;
        }

        /// <summary>Quem já tinha escolhido Claro ou Escuro aqui, antes de o Utilo guardar por extensão, continua com ele.</summary>
        static void Trazer()
        {
            if (!ThemeKit.PodeEscolher || Settings.Atual.Tema == "auto") return;
            ThemeKit.Escolher(Settings.Atual.Tema);
            Settings.Atual.Tema = "auto";
            Settings.Mudou();
        }

        public static void Stop()
        {
            SystemEvents.UserPreferenceChanged -= OnPref;
            Mudou = null;
        }

        public static void Escolher(string tema)
        {
            if (Escolha == tema) return;
            if (ThemeKit.PodeEscolher) ThemeKit.Escolher(tema);
            else { Settings.Atual.Tema = tema; Settings.Mudou(); }
            Conferir();
        }

        /// <summary>A escolha pelo seletor: a troca refaz a tela em que ele está, então só depois do clique.</summary>
        public static void AoClicar(string tema) => _ui.BeginInvoke(new Action(() => Escolher(tema)));

        /// <summary>Troca tudo na hora se o tema que vale agora é outro (escolha daqui, do Utilo ou do Windows).</summary>
        static void Conferir()
        {
            bool now = Agora;
            if (now == Light) return;
            Light = now;
            if (_bordas.MergedDictionaries.Count > 0) _bordas.MergedDictionaries[0] = Bordas.DoTema(now);
            Mudou?.Invoke();
        }

        /// <summary>
        /// A janela já nasce nas cores do tema: o Utilo não converte as cores dela e chama aqui quando o tema dele muda. Sem isto o
        /// painel era convertido duas vezes quando o tema do Utilo não era o do Windows: texto escuro no fundo escuro.
        /// </summary>
        public static void Propria(Window w)
        {
            Conferir();     // o tema pode ter mudado sem nenhuma janela daqui para avisar
            w.Resources["Utilo.TemaProprio"] = new Action(Conferir);
            // as bordas também são as do tema daqui, que pode não ser o do Utilo
            if (_bordas.MergedDictionaries.Count == 0) _bordas.MergedDictionaries.Add(Bordas.DoTema(Light));
            w.Resources.MergedDictionaries.Add(_bordas);
        }

        // tema do Windows mudou: no automático, troca tudo na hora (sem reiniciar o Utilo)
        static void OnPref(object s, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color && e.Category != UserPreferenceCategory.VisualStyle) return;
            _ui?.BeginInvoke(new Action(Conferir));
        }

        public static Color C(string hex)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            return Light ? ThemeKit.ToLight(c) : c;
        }

        public static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }

        /// <summary>Cor fixa (sem passar pelo mapa), escolhida para cada tema.</summary>
        public static SolidColorBrush B(string dark, string light)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Light ? light : dark)); b.Freeze(); return b;
        }

        public static SolidColorBrush Acento => B("#4CC2FF");
        public static SolidColorBrush Texto => B("#F2F2F2");
        public static SolidColorBrush Fraco => B("#A8A8A8");

        /// <summary>Os estilos padrão do Utilo (campos, chaves, botões, rolagem...) nas cores do tema atual.</summary>
        public static ResourceDictionary Estilos()
        {
            bool light = Light;
            if (light ? _light != null : _dark != null) return light ? _light : _dark;
            ResourceDictionary d = null;
            try
            {
                // ThemeKit.Load diz em qual assembly está a HoverBorder (lido como texto, o XAML não sabe sozinho)
                d = ThemeKit.Load(typeof(Tema).Assembly, "Theme.xaml.txt", light);
            }
            catch (Exception ex) { Shell.Log("estilos: " + ex.Message); }
            d ??= new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.BrilhoTela;component/Theme.xaml") };
            if (light) _light = d; else _dark = d;
            return d;
        }
    }
}
