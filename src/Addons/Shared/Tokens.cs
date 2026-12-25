using System.Windows;
using System.Windows.Media;

namespace Utilo.Addons
{
    /// <summary>
    /// Os valores visuais únicos de todos os painéis da barra de tarefas do Utilo, tirados dos painéis de referência
    /// (Atalhos de texto, Notas, Prateleira e Conta-gotas). Nenhum painel inventa fundo, cartão ou borda própria:
    /// usa estes (ou os estilos do Theme.xaml, que têm os mesmos valores). Documentado no CLAUDE.md.
    /// </summary>
    public static class Tokens
    {
        // ---- janela ----
        /// <summary>Véu escuro por cima do acrílico do Windows (DWMSBT_TRANSIENTWINDOW, o mesmo dos menus do sistema).</summary>
        public static readonly Color Superficie = Color.FromArgb(0xD6, 0x24, 0x24, 0x24);
        /// <summary>Sem acrílico (Windows 10, transparência desligada): fundo sólido.</summary>
        public static readonly Color SuperficieSolida = Color.FromRgb(0x2B, 0x2B, 0x2B);
        public const int Backdrop = 3;          // DWMSBT_TRANSIENTWINDOW (acrílico): o fundo dos painéis
        public const int BackdropMica = 2;      // DWMSBT_MAINWINDOW: só na janela grande do Utilo Sound (PanelWindow mica: true)
        /// <summary>
        /// DWMWCP_ROUNDSMALL, em TODO popup do Utilo: é o arredondamento que escolhe a sombra que o Windows desenha. O
        /// pequeno traz a sombra quase nula dos menus (acaba em ~12 px, antes da barra de tarefas); o grande (2), uma de ~70 px.
        /// </summary>
        public const int Cantos = 3;
        /// <summary>DWMWCP_ROUND (8 px, com a sombra de janela do Windows): só na janela grande do Utilo Sound, a pedido do Kevin.</summary>
        public const int CantosGrandes = 2;
        public const double Largura = 460;
        public const double Distancia = 12;     // da borda da área de trabalho

        // ---- cartões e linhas ----
        public static readonly Color Cartao = Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF);
        public static readonly Color CartaoBorda = Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF);
        public static readonly Color CartaoHover = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);
        public static readonly Color Divisor = Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF);
        public static readonly Color Acento = Color.FromRgb(0x4C, 0xC2, 0xFF);
        public static readonly Color AcentoHover = Color.FromRgb(0x62, 0xCB, 0xFF);
        public static readonly Color Texto = Color.FromRgb(0xF2, 0xF2, 0xF2);
        public static readonly Color TextoFraco = Color.FromRgb(0xA8, 0xA8, 0xA8);
        public static readonly CornerRadius Raio = new(6);
        public static readonly Thickness CartaoPadding = new(14, 11, 14, 12);
        public static readonly Thickness CartaoMargem = new(0, 0, 0, 6);

        // ---- página ----
        /// <summary>A barra de cima das janelas grandes (Sound, Faixas, Docs e PDF): botões de 32 com 6 px em cima e embaixo, perto da barra de título do Windows 11.</summary>
        public const double BarraDoTopo = 44;
        public static readonly Thickness Cabecalho = new(18, 14, 14, 10);
        public static readonly Thickness Pagina = new(12, 0, 12, 24);
        /// <summary>
        /// Regra dos 8 px (CLAUDE.md): da borda de todo menu novo até os cartões, dos quatro lados, e entre um cartão e outro. É espaço:
        /// não tem a ver com o risco de 1 px das bordas nem com os raios.
        /// </summary>
        public const double Respiro = 8;
        /// <summary>A margem da página que rola numa tela de 8 px, com o estilo OverlayScroll8. A de baixo é refeita pelo RecorteArredondado.</summary>
        public static readonly Thickness Pagina8 = new(Respiro, 0, Respiro, Respiro);

        // ---- tempos ----
        public const double Hover = 150;        // cor de fundo no hover, ease-out (HoverBorder / Hover.Fundo)
        public const double Abrir = 230;        // sobe da barra (ease-out)
        public const double Fechar = 190;       // desce para a barra (ease-in)
        public const double TrocaDePagina = 200;

        public static SolidColorBrush Pincel(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    }
}
