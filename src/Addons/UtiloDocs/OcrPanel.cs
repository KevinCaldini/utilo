using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>OCR: o idioma, ler esta página ou todas, e o que mostrar por cima do resultado.</summary>
    sealed class OcrPanel : Grid, IPainel
    {
        readonly UtiloDocsViewModel _m;
        readonly Button _idioma, _ler, _todas, _cancelar;
        readonly TextBlock _nome, _estado = Peca.Fraco(), _erro;
        readonly Border _falta;
        readonly CheckBox _caixas, _tabelas;
        IReadOnlyList<IdiomaDeOcr> _ha = Array.Empty<IdiomaDeOcr>();

        public string Titulo => "OCR";
        public double Largura => 292;
        public event Action<bool> MostrarCaixas, MostrarTabelas;
        public bool Caixas => _caixas.IsChecked == true;

        static Preferencias P => UtiloDocsSettings.Valor;

        public OcrPanel(UtiloDocsViewModel m)
        {
            _m = m;
            _nome = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            _idioma = Kit.Botao("Caixa", _nome, null, Idiomas);
            _ler = Peca.Botao("BotaoPrincipal", "Executar OCR", null, () => Ler(false)); _ler.Margin = new Thickness(0, 12, 0, 0);
            _todas = Peca.Botao("BotaoLargo", "Executar em todas as páginas", null, () => Ler(true)); _todas.Margin = new Thickness(0, 8, 0, 0);
            _cancelar = Peca.Botao("BotaoLargo", "Cancelar", null, () => _m.PararLeitura()); _cancelar.Margin = new Thickness(0, 12, 0, 0);
            _estado.Margin = new Thickness(0, 10, 0, 0);
            _erro = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Tag = "atencao", Margin = new Thickness(0, 8, 0, 0) }, "Aviso");
            _caixas = Peca.Interruptor("Mostrar caixas de texto", false, v => MostrarCaixas?.Invoke(v), out var l1);
            _tabelas = Peca.Interruptor("Detectar tabelas", P.DetectarTabelas, v => { P.DetectarTabelas = v; UtiloDocsSettings.Touch(); MostrarTabelas?.Invoke(v); Atualizar(); }, out var l2); l2.Margin = new Thickness(0, 6, 0, 0);
            UtiloDocsTooltips.Caixas(l1); UtiloDocsTooltips.Tabelas(l2);

            // o aviso não atrapalha nada: o OCR segue no idioma que houver, e ele some para sempre no X
            var como = Peca.Fraco(WindowsOcrService.ComoInstalar); como.Margin = new Thickness(0, 6, 0, 10);
            var topo = Kit.Colunas("*", "Auto"); topo.Children.Add(new TextBlock { Text = "Falta o OCR em português", FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            topo.Children.Add(Kit.Em(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 9), "Não mostrar mais", () => { P.AvisoDeIdiomaVisto = true; UtiloDocsSettings.Touch(); _falta.Visibility = Visibility.Collapsed; }), 1));
            _falta = Peca.Cartao(topo, como, Peca.Botao("BotaoLargo", "Abrir Configurações do Windows", null, AbrirConfiguracoes));

            Children.Add(Peca.Rolagem(Peca.Pagina(
                _falta,
                Peca.Cartao(Peca.Titulo("Idioma do documento"), _idioma, _ler, _todas, _cancelar, _estado, _erro),
                Peca.Cartao(l1, l2))));
            _m.LeituraMudou += Atualizar;
            Idioma();
        }

        static void AbrirConfiguracoes()
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:regionlanguage") { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Falha.Registrar(ex); }
        }

        // ---------------- idioma ----------------

        /// <summary>O pacote pode ter sido instalado com a janela aberta: a lista é relida a cada vez que o painel aparece.</summary>
        void Idioma()
        {
            _ha = Docs.Ocr.Motor.Idiomas;
            var i = Docs.Ocr.Escolher(_ha, P.Idioma);
            _nome.Text = i?.Nome ?? "Nenhum idioma instalado";
            _falta.Visibility = Peca.Se(!_ha.Any(x => Docs.Ocr.Portugues(x.Codigo)) && (!P.AvisoDeIdiomaVisto || _ha.Count == 0));
        }

        /// <summary>O código do idioma a usar agora (nulo: o Windows não tem nenhum).</summary>
        public string Escolhido { get { if (_ha.Count == 0) Idioma(); return Docs.Ocr.Escolher(_ha, P.Idioma)?.Codigo; } }

        void Idiomas() => Suspensa.Abrir(_idioma, _idioma.ActualWidth, s => MontarIdiomas(s, _ha, () => { Idioma(); Atualizar(); }));

        /// <summary>A lista de idiomas instalados, a mesma aqui e em Configurações.</summary>
        public static void MontarIdiomas(Suspensa s, IReadOnlyList<IdiomaDeOcr> ha, Action depois)
        {
            s.Titulo("Instalados no Windows");
            if (ha.Count == 0) s.Nota("Nenhum pacote de OCR instalado.");
            var atual = Docs.Ocr.Escolher(ha, P.Idioma);
            foreach (var i in ha) s.Item(i.Nome, i == atual, () => { P.Idioma = i.Codigo; UtiloDocsSettings.Touch(); depois(); });
        }

        // ---------------- ler ----------------

        async void Ler(bool todas)
        {
            if (Escolhido is not { } idioma) { Erro("O Windows não tem nenhum pacote de OCR instalado."); return; }
            var quais = todas ? _m.Paginas.ToList() : _m.Atual == null ? new List<Pagina>() : new List<Pagina> { _m.Atual };
            var mudadas = quais.Count(p => p.TextoEditado != null);
            if (mudadas > 0)
            {
                Suspensa.Abrir(todas ? _todas : _ler, 260, s =>
                {
                    s.Titulo("O texto corrigido à mão será trocado");
                    s.Item("Ler de novo", false, () => _ = Correr(quais, idioma));
                    if (todas && mudadas < quais.Count) s.Item("Ler só as que não corrigi", false, () => _ = Correr(quais.Where(p => p.TextoEditado == null).ToList(), idioma));
                    s.Item("Manter como está", false, () => { });
                });
                return;
            }
            await Correr(quais, idioma);
        }

        async System.Threading.Tasks.Task Correr(List<Pagina> quais, string idioma)
        {
            Erro(null);
            try { Erro(await _m.Ler(quais, idioma)); }
            catch (Exception ex) { Falha.Registrar(ex); Erro("Não deu para ler o texto."); }
        }

        void Erro(string t) { _erro.Text = t ?? ""; _erro.Visibility = Peca.Se(t != null); }

        Pagina _de;
        public void Atualizar()
        {
            var p = _m.Atual; bool lendo = _m.Lendo;
            if (p != _de) { _de = p; if (!lendo) Erro(null); }
            if (!lendo) Idioma();
            _ler.IsEnabled = p is { Erro: null } && _ha.Count > 0;
            _ler.Visibility = Peca.Se(!lendo); _cancelar.Visibility = Peca.Se(lendo);
            _todas.Visibility = Peca.Se(!lendo && _m.Paginas.Count > 1); _todas.IsEnabled = _ha.Count > 0;
            var (f, t) = _m.Andamento;
            _estado.Text = lendo ? t > 1 ? $"Lendo a página {Math.Min(f + 1, t)} de {t}..." : "Lendo..."
                : p?.Leitura is not { } l ? "Esta página ainda não foi lida."
                : l.Palavras == 0 ? "Nenhum texto encontrado nesta página."
                : Conta(l.Palavras, "palavra", "palavras") + " em " + Conta(l.Linhas.Count, "linha", "linhas") + (P.DetectarTabelas && l.Tabelas.Count > 0 ? ", " + Conta(l.Tabelas.Count, "tabela", "tabelas") : "") + ".";
        }

        static string Conta(int n, string um, string varios) => n.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + " " + (n == 1 ? um : varios);
    }
}
