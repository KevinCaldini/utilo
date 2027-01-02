using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// As cores do mixer nos dois temas. A tela é escrita nas cores escuras e cada uma tem o par claro do Windows 11 aqui:
    /// cartões e botões brancos sobre o Mica, bordas e divisores pretos bem fracos. Os estilos já são carregados convertidos e
    /// o que o código pinta aponta para um recurso (<see cref="Pintar{T}"/>), então trocar o tema é trocar os recursos: vale
    /// na hora para tudo, também para as páginas que estão fora da tela, sem reabrir a janela.
    ///
    /// O conversor do Utilo (AddonTheme), que repinta elemento por elemento, fica de fora desta janela: ela se apresenta com
    /// <see cref="Marca"/>.
    /// </summary>
    static class Cores
    {
        /// <summary>Recurso da janela que diz ao Utilo "eu cuido do meu tema"; é também o que ele chama quando o tema muda.</summary>
        public const string Marca = "Utilo.TemaProprio";
        /// <summary>Recurso com o tema da vez (bool: claro), para quem desenha à mão saber que precisa redesenhar.</summary>
        public const string TemaDaVez = "Utilo.Sound.Claro";

        // ligado a todas as raízes (janela, listas suspensas, cartões guardados); por dentro, só o dicionário do tema da vez
        static readonly ResourceDictionary _raiz = new();
        static readonly Dictionary<bool, ResourceDictionary> _prontos = new();
        static readonly HashSet<(Color Cor, bool Borda)> _usadas = new();

        public static bool Claro { get; private set; }
        public static event Action Mudou;

        /// <summary>Dá a um elemento (raiz de janela ou de lista) os estilos e as cores do mixer.</summary>
        public static void Vestir(FrameworkElement raiz)
        {
            if (_raiz.MergedDictionaries.Count == 0) { Claro = ThemeKit.Light; _raiz.MergedDictionaries.Add(DoTema(Claro)); }
            raiz.Resources.MergedDictionaries.Add(_raiz);
            Pintar(raiz, System.Windows.Documents.TextElement.ForegroundProperty, Tokens.Texto);
        }

        /// <summary>O tema do Windows (ou a escolha no Utilo) pode ter mudado.</summary>
        public static void Conferir()
        {
            if (_raiz.MergedDictionaries.Count == 0 || ThemeKit.Light == Claro) return;
            Claro = !Claro;
            _raiz.MergedDictionaries[0] = DoTema(Claro);
            Mudou?.Invoke();
        }

        static ResourceDictionary DoTema(bool claro)
        {
            if (_prontos.TryGetValue(claro, out var d)) return d;
            d = new ResourceDictionary { [TemaDaVez] = claro };
            d.MergedDictionaries.Add(Bordas.DoTema(claro));     // o tema desta extensão pode não ser o do Utilo
            // os últimos só existem no Utilo Faixas, no Utilo Docs, no Utilo PDF, no Utilo Fotos, no Utilo RGB e no Utilo Record, que usam estas mesmas cores
            foreach (var n in new[] { "Theme.xaml.txt", "SoundTheme.xaml.txt", "FaixasTheme.xaml.txt", "DocsTheme.xaml.txt", "PdfTheme.xaml.txt", "FotosTheme.xaml.txt", "RgbTheme.xaml.txt", "RecordTheme.xaml.txt" })
                if (typeof(Cores).Assembly.GetManifestResourceInfo(n) != null) d.MergedDictionaries.Add(Carregar(n, claro));
            foreach (var u in _usadas) d[Chave(u.Cor, u.Borda)] = Tokens.Pincel(claro ? NoClaro(u.Cor, u.Borda) : u.Cor);
            return _prontos[claro] = d;
        }

        // ---------------- pintar pelo código ----------------

        static string Chave(Color c, bool borda) => (borda ? "borda" : "cor") + c;

        static string Recurso(Color c, bool borda)
        {
            var k = Chave(c, borda);
            if (_usadas.Add((c, borda)))
                foreach (var (claro, d) in _prontos) d[k] = Tokens.Pincel(claro ? NoClaro(c, borda) : c);
            return k;
        }

        /// <summary>Pinta com a cor (do tema escuro) e acompanha o tema.</summary>
        public static T Pintar<T>(T el, DependencyProperty p, Color c) where T : FrameworkElement
        {
            if (el is HoverBorder { FundoPorRecurso: false } h && p == System.Windows.Controls.Border.BackgroundProperty) h.FundoPorRecurso = true;
            el.SetResourceReference(p, Recurso(c, p == System.Windows.Controls.Border.BorderBrushProperty));
            return el;
        }

        /// <summary>O mesmo com uma das <see cref="Bordas"/>.</summary>
        public static T Pintar<T>(T el, DependencyProperty p, string borda) where T : FrameworkElement { el.SetResourceReference(p, borda); return el; }

        public static T Pintar<T>(T el, Color texto) where T : FrameworkContentElement
        {
            el.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, Recurso(texto, false));
            return el;
        }

        /// <summary>A cor no tema da vez, para quem desenha à mão.</summary>
        public static Color Da(Color c) => !Claro ? c : Fixa(c) ?? ThemeKit.ToLight(c);

        /// <summary>A cor de um fundo ou texto no tema da vez, para quem não aceita recurso.</summary>
        public static Color NoTema(Color c) => ThemeKit.Light ? NoClaro(c, false) : c;

        /// <summary>
        /// O véu do cabeçalho dos cartões: por cima do fundo do cartão dá o mesmo tom da faixa de cima da janela (0x0D + 0x0C),
        /// nos dois temas. O azul em FE só o separa do 0x0A comum, que no claro tem outro par.
        /// </summary>
        public static readonly Color VeuDoCartao = Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFE);

        // ---------------- o par claro de cada cor ----------------

        static Color Hex(uint v) => Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);

        /// <summary>
        /// Os fundos de botões e cartões ficam todos na família do branco: a transição do hover vai de um branco a outro, sem
        /// passar por um cinza escuro no meio. O resto segue a conversão geral do Utilo.
        /// </summary>
        internal static Color NoClaro(Color c, bool borda)
        {
            if (Fixa(c) is { } fixa) return fixa;
            uint v = (uint)(c.A << 24 | c.R << 16 | c.G << 8 | c.B);
            if (borda) return (v & 0xFFFFFF) == 0xFFFFFF && c.A < 0x60 ? Color.FromArgb(c.A, 0, 0, 0) : ThemeKit.ToLight(c);
            return v switch
            {
                0x0CFFFFFF => Hex(0x0D000000),              // véu do cabeçalho
                0x0AFFFFFE => Hex(0x0D000000),              // véu do cabeçalho dos cartões (VeuDoCartao)
                0x0DFFFFFF => Hex(0xB3FFFFFF),              // fundo do cabeçalho
                0x40000001 => Hex(0x12000000),              // a mesa em volta da foto (Utilo Fotos)
                0x07FFFFFF => Hex(0x73FFFFFF),              // cartão vazio
                0x0FFFFFFF => Hex(0xB3FFFFFF),              // cartão e botão parados
                0x13FFFFFF => Hex(0xE0FFFFFF),              // cartão com o mouse
                0x1AFFFFFF => Hex(0xE6F6F6F6),              // pílula
                0x1FFFFFFF or 0x24FFFFFF => Hex(0xF0F0F0F0),// botão com o mouse
                0x0BFFFFFF => Hex(0xCCEAEAEA),              // botão apertado
                0xF52B2B2B => Hex(0xF7FAFAFA),              // pergunta por cima de um cartão
                0xFF2B2B2B => Hex(0xFFF3F3F3),              // gaveta e fundo sem Mica
                0xFF2C2C2C => Hex(0xFFF9F9F9),              // listas suspensas
                0xFFF2C661 => Hex(0xFF8A5A00),              // texto de atenção: âmbar escuro, para dar leitura no branco
                0xFFFF99A3 => Hex(0xFFB3261E),              // letra de "Descartar alterações": o A3 no fim só a separa do vermelho comum
                _ => ThemeKit.ToLight(c),
            };
        }

        /// <summary>Riscos e chaves que, invertidos, sairiam quase pretos: no claro o Windows usa cinzas médios.</summary>
        static Color? Fixa(Color c) => ((uint)(c.A << 24 | c.R << 16 | c.G << 8 | c.B)) switch
        {
            0xFFE2E2E2 => Hex(0xFF767676),      // anel do dial de ganho, andamento da faixa
            0xFFC4C4C4 => Hex(0xFF8C8C8C),      // valor dos dials pequenos
            0xFF9A9A9A => Hex(0xFF8A8A8A),      // contorno da chave e da caixinha desligadas
            0xFFCFCFCF => Hex(0xFF5D5D5D),      // bolinha da chave desligada
            0xFFE8483F => Hex(0xFFD13438),      // ponto do Gravador
            _ => null,
        };

        static readonly Regex Cor = new("(?<onde>BorderBrush\"?(?: Value)?=\")?#(?<v>[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6})(?![0-9A-Fa-f])", RegexOptions.Compiled);

        /// <summary>Um dicionário de estilos guardado como texto, já nas cores do tema.</summary>
        static ResourceDictionary Carregar(string nome, bool claro)
        {
            var asm = typeof(Cores).Assembly;
            using var r = new StreamReader(asm.GetManifestResourceStream(nome) ?? throw new FileNotFoundException(nome));
            // lido como texto, o XAML precisa dizer em qual assembly está a HoverBorder (compilado, isso é implícito)
            var xaml = r.ReadToEnd().Replace("\"clr-namespace:Utilo.Addons\"", $"\"clr-namespace:Utilo.Addons;assembly={asm.GetName().Name}\"");
            if (claro)
                xaml = Cor.Replace(xaml, m => m.Groups["onde"].Value
                    + ThemeKit.Hex(NoClaro((Color)ColorConverter.ConvertFromString("#" + m.Groups["v"].Value), m.Groups["onde"].Success)));
            return (ResourceDictionary)XamlReader.Parse(xaml);
        }
    }
}
