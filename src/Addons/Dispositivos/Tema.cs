using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>
    /// Tema da extensão inteira (painel, aparelhos, botões, alças e opções): Claro, Escuro ou Automático.
    /// No automático segue o Windows: AppsUseLightTheme = 1 é claro, 0 é escuro.
    /// As telas são desenhadas nas cores escuras e, no claro, cada cor passa pelo mesmo mapa do Utilo.
    /// </summary>
    static class Tema
    {
        static Dispatcher _ui;
        static bool _era;
        static ResourceDictionary _dark, _light;
        static readonly ResourceDictionary _bordas = new();   // nas janelas todas; por dentro, só o dicionário do tema da vez

        public static event Action Mudou;

        /// <summary>Quem guarda a escolha é o Utilo, como nas outras extensões. Num Utilo antigo, o arquivo daqui.</summary>
        public static string Escolha => ThemeKit.PodeEscolher ? ThemeKit.Choice : Settings.Current.Tema;
        public static bool Light => Escolha == "claro" || (Escolha == "auto" && ThemeKit.Light);

        public static void Start()
        {
            _ui = Dispatcher.CurrentDispatcher;
            PecasDoPainel.Cor = (escuro, claro) => claro == null ? B(escuro) : B(escuro, claro);
            Trazer();
            _era = Light;
            SystemEvents.UserPreferenceChanged += OnPref;
        }

        /// <summary>Quem já tinha escolhido Claro ou Escuro aqui, antes de o Utilo guardar por extensão, continua com ele.</summary>
        static void Trazer()
        {
            if (!ThemeKit.PodeEscolher || Settings.Current.Tema == "auto") return;
            ThemeKit.Escolher(Settings.Current.Tema);
            Settings.Current.Tema = "auto";
            Settings.Touch();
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
            else { Settings.Current.Tema = tema; Settings.Touch(); }
            Conferir();
        }

        /// <summary>A escolha pelo seletor: a troca refaz a tela em que ele está, então só depois do clique.</summary>
        public static void AoClicar(string tema) => _ui.BeginInvoke(new Action(() => Escolher(tema)));

        /// <summary>Troca tudo na hora se o tema que vale agora é outro (escolha daqui, do Utilo ou do Windows).</summary>
        static void Conferir()
        {
            bool now = Light;
            if (now == _era) return;
            _era = now;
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

        public static Brush Accent => B("#4CC2FF");

        static readonly Regex HexColor = new("#([0-9A-Fa-f]{8}|[0-9A-Fa-f]{6})(?![0-9A-Fa-f])", RegexOptions.Compiled);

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
            d ??= new ResourceDictionary { Source = new Uri("pack://application:,,,/Utilo.Dispositivos;component/Theme.xaml") };
            if (light) _light = d; else _dark = d;
            return d;
        }
    }

    /// <summary>Cores das peças em volta dos aparelhos (moldura, alças, botões redondos, leitura da escala).</summary>
    sealed class Pal
    {
        public readonly Color Bezel, Bezel2, Edge, Side;
        public readonly Brush Handle, Hot, BtnBg, BtnFg, PillBg, PillFg, Base, Groove;

        public Pal(bool light)
        {
            Color H(string s) => (Color)ColorConverter.ConvertFromString(s);
            SolidColorBrush S(string s) { var b = new SolidColorBrush(H(s)); b.Freeze(); return b; }
            if (light)
            {
                Bezel = H("#E9EBEF"); Bezel2 = H("#D9DCE2"); Edge = H("#C9CDD4"); Side = H("#C3C7CE");
                Handle = S("#73000000"); Hot = S("#005FB8");
                BtnBg = S("#F7FFFFFF"); BtnFg = S("#1B1B1B");
                PillBg = S("#F5FFFFFF"); PillFg = S("#404040");
                Base = S("#D5D8DE"); Groove = S("#BFC3CA");
            }
            else
            {
                Bezel = H("#1D1E22"); Bezel2 = H("#141518"); Edge = H("#34363C"); Side = H("#2A2C31");
                Handle = S("#8CFFFFFF"); Hot = S("#4CC2FF");
                BtnBg = S("#F02C2E34"); BtnFg = S("#F2F2F2");
                PillBg = S("#F0202124"); PillFg = S("#C8C8C8");
                Base = S("#2B2D32"); Groove = S("#1E1F23");
            }
        }
    }
}
