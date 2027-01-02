using System.Windows;
using System.Windows.Controls;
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
        /// <summary>Véu escuro por cima do desfoque dos painéis (Vidro.cs).</summary>
        public static readonly Color Superficie = Color.FromArgb(0xD6, 0x24, 0x24, 0x24);
        /// <summary>Sem o desfoque (transparência do Windows desligada, economia de bateria): fundo sólido.</summary>
        public static readonly Color SuperficieSolida = Color.FromRgb(0x2B, 0x2B, 0x2B);
        public const int BackdropMica = 2;      // DWMSBT_MAINWINDOW: só nas janelas grandes com Mica (PanelWindow mica: true)
        /// <summary>
        /// DWMWCP_DONOTROUND, em todo painel e popup do Utilo: é o arredondamento do Windows que traz a sombra. A curva de 8 px é desenhada pela
        /// própria janela (SemMoldura.cs), e sombra não há.
        /// </summary>
        public const int Cantos = 1;
        /// <summary>DWMWCP_ROUND (8 px, com a sombra de janela do Windows): só nas janelas grandes com Mica, a pedido do Kevin.</summary>
        public const int CantosGrandes = 2;
        public const double Largura = 460;
        /// <summary>A altura padrão, fixa, do painel da direita (a da Prévia de Dispositivos). Não depende do monitor nem do conteúdo: o que passa rola.</summary>
        public const double AlturaDoPainel = 680;
        public const double Distancia = 12;     // da borda da área de trabalho

        // ---- cartões e linhas (as bordas e os divisores ficam em Bordas.cs: acompanham a troca de tema) ----
        public static readonly Color Cartao = Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF);
        public static readonly Color CartaoHover = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);
        public static readonly Color Acento = Color.FromRgb(0x4C, 0xC2, 0xFF);
        public static readonly Color AcentoHover = Color.FromRgb(0x62, 0xCB, 0xFF);
        public static readonly Color Texto = Color.FromRgb(0xF2, 0xF2, 0xF2);
        public static readonly Color TextoFraco = Color.FromRgb(0xA8, 0xA8, 0xA8);
        public static readonly CornerRadius Raio = new(8);
        public static readonly Thickness CartaoPadding = new(14, 11, 14, 12);
        public static readonly Thickness CartaoMargem = new(0, 0, 0, Respiro);

        // ---- página ----
        /// <summary>A barra de cima das janelas grandes (Sound, Faixas, Docs e PDF): botões de 32 com 6 px em cima e embaixo, perto da barra de título do Windows 11.</summary>
        public const double BarraDoTopo = 44;
        public static readonly Thickness Cabecalho = new(14, 14, 10, 10);
        /// <summary>Todo botão só de ícone dos painéis e popups (engrenagem, voltar, resetar, recarregar, mais, menos…): o desenho, num botão de 28 (32 na barra de cima das janelas grandes).</summary>
        public const double Icone = 14;
        /// <summary>O botão da ponta direita do cabeçalho: o fundo dele no hover termina na linha dos cartões, a 8 px da borda.</summary>
        public static readonly Thickness BotaoDaPonta = new(2, -4, -2, -4);
        public static readonly Thickness Pagina = new(Respiro, 0, Respiro, 24);
        /// <summary>
        /// Regra dos 8 px (CLAUDE.md): da borda de todo menu até os cartões, dos quatro lados, e entre um cartão e outro. É espaço:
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

    /// <summary>
    /// Os ícones de ação, um desenho só para cada ação em todo o Utilo (Segoe Fluent Icons, a mesma fonte do Windows 11). Nenhuma tela desenha de novo
    /// uma engrenagem (a daqui tem 6 dentes), um lápis ou uma lixeira com traços próprios. Ícone que é do assunto da tela (microfone, neve, LED) não entra aqui.
    /// </summary>
    public static class Simbolo
    {
        public const string Engrenagem = "\uE713", Voltar = "\uE72B", Fixar = "\uE718", Fixado = "\uE840", Soltar = "\uE8A7", Minimizar = "\uE921", FecharJanela = "\uE8BB", Tirar = "\uE711";
        public const string Mais = "\uE710", Menos = "\uE738", MaisOpcoes = "\uE712", Lapis = "\uE70F", Lixeira = "\uE74D", Recarregar = "\uE72C", Desfazer = "\uE7A7", Buscar = "\uE721";
        public const string Copiar = "\uE8C8", Abrir = "\uE8A7", PastaAberta = "\uE838", Calendario = "\uE787", Relogio = "\uE823", Feito = "\uE73E", Nota = "\uE70B", Imagem = "\uE8B9", Escudo = "\uEA18";
        public const string Cima = "\uE70E", Baixo = "\uE70D", Antes = "\uE76B", Depois = "\uE76C";
        /// <summary>A cor parada e a do mouse em cima de todo ícone de ação, no escuro (o claro sai da conversão do tema). São as do estilo IconButton.</summary>
        public const string Cor = "#D0D0D0", CorNoMouse = "#FFFFFF";
    }

    /// <summary>Um ícone de ação dentro de um botão: 14 px, no meio, e na cor do botão (parada, com o mouse e apagada). No XAML: &lt;u:IconeDeAcao Text="{x:Static u:Simbolo.Engrenagem}"/&gt;.</summary>
    public sealed class IconeDeAcao : TextBlock
    {
        // por um estilo, e não valor por valor: o que é escrito no construtor vence o que um modelo do XAML pede (a lupa da pesquisa ia parar no meio da caixa)
        static readonly Style Padrao = new(typeof(IconeDeAcao))
        {
            Setters =
            {
                new Setter(FontFamilyProperty, new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets")), new Setter(FontSizeProperty, Tokens.Icone), new Setter(IsHitTestVisibleProperty, false),
                new Setter(HorizontalAlignmentProperty, HorizontalAlignment.Center), new Setter(VerticalAlignmentProperty, VerticalAlignment.Center),
            },
        };

        public IconeDeAcao() => Style = Padrao;

        /// <summary>Fechar e Minimizar têm 10 px, como os do Windows; todos os outros, 14.</summary>
        public IconeDeAcao(string simbolo) : this() { Text = simbolo; if (simbolo is Simbolo.FecharJanela or Simbolo.Minimizar) FontSize = 10; }
    }
}
