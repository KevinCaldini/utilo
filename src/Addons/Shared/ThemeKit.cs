using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace Utilo.Addons
{
    /// <summary>
    /// Tema claro e escuro. A escolha do Utilo (Automático, Escuro ou Claro) fica em Configurações e vale para todo mundo: a janela
    /// principal guarda em AppDomain "Utilo.Tema" ("auto", "claro" ou "escuro"). Cada extensão pode ter a sua, em "Utilo.Tema:" mais o nome
    /// do assembly dela; sem ela, segue a do Utilo. Como cada extensão tem a sua cópia desta classe, <see cref="Light"/> já é o tema dela.
    /// As telas são desenhadas nas cores escuras; no claro cada cor passa por <see cref="ToLight"/>: sobreposições brancas
    /// viram pretas, cinzas invertem a luminosidade, o azul de acento vira o azul do tema claro do Windows e as cores
    /// vivas escurecem um pouco para ler bem no fundo claro. Cores com nome (White, Black) no XAML ficam fixas.
    /// </summary>
    public static class ThemeKit
    {
        const string Key = "Utilo.Tema";

        const string ChaveEscolher = "Utilo.EscolherTema";

        /// <summary>As três escolhas, na ordem e com os nomes de todo seletor de tema do Utilo.</summary>
        public static readonly (string Id, string Nome)[] Temas = { ("auto", "Automático"), ("escuro", "Escuro"), ("claro", "Claro") };

        /// <summary>O assembly em que esta cópia mora: "Utilo" ou o da extensão ("Utilo.Notas").</summary>
        public static readonly string Dona = typeof(ThemeKit).Assembly.GetName().Name;

        /// <summary>A escolha que vale aqui: a desta extensão ou, sem uma própria, a do Utilo.</summary>
        public static string Choice
        {
            get => De(Dona);
            set => AppDomain.CurrentDomain.SetData(Key, value);     // só o Utilo grava a geral
        }

        public static bool Light => Claro(Choice);

        /// <summary>A escolha de uma extensão, pelo nome do assembly dela.</summary>
        public static string De(string dona) => AppDomain.CurrentDomain.GetData(Key + ":" + dona) as string ?? AppDomain.CurrentDomain.GetData(Key) as string ?? "auto";

        /// <summary>O Utilo põe aqui a escolha própria de uma extensão (nula: ela segue a do Utilo).</summary>
        public static void Por(string dona, string tema) => AppDomain.CurrentDomain.SetData(Key + ":" + dona, tema);

        /// <summary>No automático é o AppsUseLightTheme do Windows: 1 é claro, 0 é escuro.</summary>
        public static bool Claro(string tema) => tema == "claro" || (tema != "escuro" && SystemLight());

        /// <summary>O Utilo que está rodando sabe guardar a escolha de cada extensão. Num mais antigo, o seletor nem aparece.</summary>
        public static bool PodeEscolher => AppDomain.CurrentDomain.GetData(ChaveEscolher) is Action<string, string>;

        /// <summary>
        /// O clique num seletor: a troca vem depois dele, porque refaz as cores (e, em algumas telas, os controles) da própria janela clicada.
        /// </summary>
        public static void AoClicar(string tema) => Application.Current.Dispatcher.BeginInvoke(new Action(() => Escolher(tema)));

        /// <summary>A pessoa escolheu o tema das janelas desta extensão. O Utilo guarda e troca as cores com elas abertas.</summary>
        public static void Escolher(string tema) => (AppDomain.CurrentDomain.GetData(ChaveEscolher) as Action<string, string>)?.Invoke(Dona, tema);

        /// <summary>Quem guarda e aplica a escolha: o Utilo, uma vez, antes de subir as extensões.</summary>
        public static void AoEscolher(Action<string, string> guardar) => AppDomain.CurrentDomain.SetData(ChaveEscolher, guardar);

        public static bool SystemLight()
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return k?.GetValue("AppsUseLightTheme") is int v && v == 1;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        const string ChaveFixas = "Utilo.CoresFixas";

        /// <summary>
        /// Um pincel que o tema claro não converte: a cor é o assunto (amostra, cor capturada, cor de uma nota ou pasta), não a pele da tela.
        /// No XAML, o mesmo com <c>Tag="cor-fixa"</c> no elemento.
        /// </summary>
        public static T Fixa<T>(T pincel) where T : Brush { Fixas().AddOrUpdate(pincel, pincel); return pincel; }
        internal static bool EhFixa(Brush pincel) => Fixas().TryGetValue(pincel, out _);

        // uma tabela só para o processo: cada extensão tem a sua cópia desta classe
        static ConditionalWeakTable<Brush, Brush> Fixas()
        {
            var d = AppDomain.CurrentDomain;
            if (d.GetData(ChaveFixas) is ConditionalWeakTable<Brush, Brush> t) return t;
            d.SetData(ChaveFixas, t = new());
            return t;
        }

        public static Color Map(Color c) => Light ? ToLight(c) : c;
        public static string Map(string hex) => Light ? Hex(ToLight((Color)ColorConverter.ConvertFromString(hex))) : hex;

        public static Color ToLight(Color c)
        {
            byte a = c.A;
            if (a == 0) return c;   // transparente continua transparente (virava um véu quase invisível em volta dos botões)
            // azul de acento (escuro → claro do Windows 11)
            switch ((c.R << 16) | (c.G << 8) | c.B)
            {
                case 0x4CC2FF: case 0x9FDCFF: case 0x60CDFF: return Color.FromArgb(a, 0x00, 0x5F, 0xB8);
                case 0x62CBFF: return Color.FromArgb(a, 0x19, 0x6E, 0xBF);
                case 0x45B0E6: return Color.FromArgb(a, 0x00, 0x4F, 0x9A);
            }
            int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
            if (max - min <= 14)
            {
                int l = (c.R + c.G + c.B) / 3;
                if (a < 255)
                {
                    if (max <= 8) return c;                                    // escurecer o fundo e sombras: igual
                    if (l >= 200) return Color.FromArgb((byte)Math.Min(255, a * 0.62 + 2), 0, 0, 0); // véu branco → véu preto
                    var g = (byte)Math.Clamp(255 - l * 0.4, 0, 255);           // fundo cinza translúcido → claro
                    return Color.FromArgb(a, g, g, g);
                }
                var v = (byte)(l >= 80 ? Math.Max(0x1B, 255 - l) : Math.Clamp(255 - l * 0.4, 0, 255)); // texto e ícones / fundos
                return Color.FromRgb(v, v, v);
            }
            // cor viva: escurece se for clara demais para o fundo claro
            double r = c.R / 255.0, gg = c.G / 255.0, b = c.B / 255.0;
            double mx = Math.Max(r, Math.Max(gg, b)), mn = Math.Min(r, Math.Min(gg, b)), L = (mx + mn) / 2;
            if (L <= 0.55) return c;
            double k = 0.72;
            return Color.FromArgb(a, (byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));
        }

        public static string Hex(Color c) => c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

        static readonly Regex HexColor = new("#([0-9A-Fa-f]{8}|[0-9A-Fa-f]{6})(?![0-9A-Fa-f])", RegexOptions.Compiled);

        /// <summary>Troca as cores de um XAML para o tema atual.</summary>
        public static string MapXaml(string xaml, bool? claro = null) => !(claro ?? Light) ? xaml : HexColor.Replace(xaml, m =>
        {
            try { return Hex(ToLight((Color)ColorConverter.ConvertFromString(m.Value))); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return m.Value; }
        });

        /// <summary>Carrega um dicionário de estilos guardado como texto no assembly, já nas cores do tema (ou do que a janela com tema próprio escolheu).</summary>
        public static ResourceDictionary Load(Assembly asm, string resource, bool? claro = null)
        {
            using var s = asm.GetManifestResourceStream(resource);
            if (s == null) return null;
            using var r = new StreamReader(s);
            // Lido como texto, o XAML precisa dizer em qual assembly está a HoverBorder (compilado, isso é implícito).
            var xaml = r.ReadToEnd().Replace("\"clr-namespace:Utilo.Addons\"", "\"clr-namespace:Utilo.Addons;assembly=" + asm.GetName().Name + "\"");
            return (ResourceDictionary)XamlReader.Parse(MapXaml(xaml, claro));
        }

        /// <summary>Barra de título e bordas do Windows no tema atual.</summary>
        public static void ApplyFrame(IntPtr hwnd)
        {
            int dark = Light ? 0 : 1;
            try { DwmSetWindowAttribute(hwnd, 20, ref dark, 4); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    }
}
