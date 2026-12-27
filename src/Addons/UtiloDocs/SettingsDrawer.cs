using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>Configurações: idioma do OCR, o que acontece ao abrir, onde e como exportar, e as assinaturas guardadas.</summary>
    sealed class SettingsDrawer : Gaveta
    {
        readonly Button _idioma, _pasta, _formato, _apagar;
        readonly TextBlock _nomeDoIdioma = Curto(), _nomeDaPasta = Curto(), _nomeDoFormato = Curto(), _guardadas = Peca.Fraco();
        readonly Border _filtros;
        readonly StackPanel _confirma = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };

        /// <summary>Abre a janela de escolher pasta (nulo: desistiu).</summary>
        public Func<string> EscolherPasta;
        public event Action MudouIdioma, MudaramAssinaturas;

        static Preferencias P => UtiloDocsSettings.Valor;
        static TextBlock Curto() => new() { TextTrimming = TextTrimming.CharacterEllipsis };

        public SettingsDrawer() : base(esquerda: true)
        {
            _idioma = Kit.Botao("Caixa", _nomeDoIdioma, null, () => Suspensa.Abrir(_idioma, _idioma.ActualWidth, s => OcrPanel.MontarIdiomas(s, Ocr.Motor.Idiomas, () => { Atualizar(); MudouIdioma?.Invoke(); })));
            _filtros = Peca.Partes<Filtro>("Padrao", 2, f => { P.FiltroDasFotos = f; UtiloDocsSettings.Touch(); }, (Filtro.Original, "Original", UtiloDocsTooltips.FiltroOriginal), (Filtro.Documento, "Documento", UtiloDocsTooltips.FiltroDocumento), (Filtro.Cinza, "Cinza", UtiloDocsTooltips.FiltroCinza), (Filtro.AltoContraste, "Alto contraste", UtiloDocsTooltips.FiltroContraste));
            Peca.Interruptor("Achar as bordas ao abrir", P.AcharBordas, v => { P.AcharBordas = v; UtiloDocsSettings.Touch(); }, out var bordas); bordas.Margin = new Thickness(0, 10, 0, 0);

            _pasta = Kit.Botao("Caixa", _nomeDaPasta, null, () => Suspensa.Abrir(_pasta, _pasta.ActualWidth, s =>
            {
                s.Item("A mesma do documento", P.Pasta == null, () => Pasta(null));
                if (P.Pasta != null) s.Item(P.Pasta, true, () => { });
                s.Item("Escolher pasta...", false, () => { if (EscolherPasta?.Invoke() is { } d) Pasta(d); }, icone: Kit.Glifo(Icone.Pasta, 14));
            }));
            _formato = Kit.Botao("Caixa", _nomeDoFormato, null, () => Suspensa.Abrir(_formato, _formato.ActualWidth, s =>
            {
                foreach (var f in Enum.GetValues<FormatoDeSaida>()) s.Item(ExportService.Nome(f), P.Formato == f, () => { P.Formato = f; UtiloDocsSettings.Touch(); Atualizar(); });
            }));
            var rotulo = Peca.Titulo("Formato do Ctrl+S"); rotulo.Margin = new Thickness(0, 12, 0, 8);

            Peca.Interruptor("Juntar as tabelas numa planilha só", P.TabelasJuntas, v => { P.TabelasJuntas = v; UtiloDocsSettings.Touch(); }, out var juntas); juntas.Margin = new Thickness(0, 10, 0, 0);
            UtiloDocsTooltips.Juntas(juntas);

            _guardadas.VerticalAlignment = VerticalAlignment.Center;
            _apagar = Peca.Botao("BotaoLargo", "Apagar", null, () => { _confirma.Visibility = Visibility.Visible; _apagar.Visibility = Visibility.Collapsed; }); _apagar.MinWidth = 78;
            var a = Kit.Colunas("*", "Auto"); a.Children.Add(_guardadas); a.Children.Add(Kit.Em(_apagar, 1));
            var sim = Peca.Botao("BotaoLargo", "Apagar todas", null, () => { SignatureService.ExcluirGuardadas(); Atualizar(); MudaramAssinaturas?.Invoke(); });
            var nao = Peca.Botao("BotaoLargo", "Cancelar", null, Atualizar);
            var g = Kit.Colunas("*", "8", "*"); g.Children.Add(sim); g.Children.Add(Kit.Em(nao, 2)); g.Margin = new Thickness(0, 8, 0, 0);
            _confirma.Children.Add(new TextBlock { Text = "Apagar todas as assinaturas guardadas? As que já estão nas páginas abertas ficam.", TextWrapping = TextWrapping.Wrap, FontSize = 12 }); _confirma.Children.Add(g);

            var p = Peca.Pagina(
                Peca.Aparencia(),
                Peca.Cartao(Peca.Titulo("Idioma do OCR"), _idioma),
                Peca.Cartao(Peca.Titulo("Filtro das fotos ao abrir"), _filtros, bordas),
                Peca.Cartao(Peca.Titulo("Pasta para exportar"), _pasta, rotulo, _formato, juntas),
                Peca.Cartao(Peca.Titulo("Assinaturas guardadas"), a, _confirma),
                Peca.Cartao(Peca.Titulo("Arquivos temporários"), Peca.Fraco("O Utilo Docs não guarda cópias dos seus documentos: as páginas abertas ficam só na memória e somem quando ele fecha.")));
            var tudo = new Grid(); tudo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); tudo.RowDefinitions.Add(new RowDefinition());
            var topo = Topo("Configurações"); topo.Margin = new Thickness(16, 8, 8, 8);
            tudo.Children.Add(topo); tudo.Children.Add(Kit.Em(Peca.Rolagem(p), 0, 1));
            Child = tudo;
        }

        void Pasta(string d) { P.Pasta = d; UtiloDocsSettings.Touch(); Atualizar(); }

        protected override async void Abrindo()
        {
            Atualizar();
            try { await SignatureService.Carregar(); Atualizar(); } catch (Exception ex) { Falha.Registrar(ex); }
        }

        public override void Atualizar()
        {
            _nomeDoIdioma.Text = Ocr.Escolher(Ocr.Motor.Idiomas, P.Idioma)?.Nome ?? "Nenhum idioma instalado";
            Peca.Marcar(_filtros, P.FiltroDasFotos);
            _nomeDaPasta.Text = P.Pasta ?? "A mesma do documento"; _pasta.ToolTip = P.Pasta;
            _nomeDoFormato.Text = ExportService.Nome(P.Formato);
            int n = SignatureService.Todas.Count(x => x.Guardada);
            _guardadas.Text = n == 0 ? "Nenhuma" : n == 1 ? "1 assinatura, cifrada pelo Windows" : n + " assinaturas, cifradas pelo Windows";
            _confirma.Visibility = Visibility.Collapsed; _apagar.Visibility = Peca.Se(n > 0);
        }
    }
}
