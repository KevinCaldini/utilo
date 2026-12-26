using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>Configurações: onde e como salvar, medidas, páginas, rascunhos, desfazer e a limpeza do que fica guardado.</summary>
    sealed class SettingsDrawer : Gaveta
    {
        readonly Button _pasta, _compressao; readonly TextBlock _nomeDaPasta = Curto(), _nomeDaCompressao = Curto(); readonly Border _unidade, _paginas, _rascunhos; readonly Slider _raio, _desfazer;
        readonly StackPanel _limpeza = new();
        static TextBlock Curto() => new() { TextTrimming = TextTrimming.CharacterEllipsis };
        static Preferencias P => UtiloPdfSettings.Valor;

        /// <summary>Abre a janela de escolher pasta (nulo: desistiu).</summary>
        public Func<string> EscolherPasta;
        public event Action MudouUnidade, MudouPaginas, MudouRascunhos, MudaramPadroes, MudaramAssinaturas, LimparMiniaturas;

        public SettingsDrawer() : base(esquerda: true)
        {
            _pasta = Kit.Botao("Caixa", _nomeDaPasta, null, () => Suspensa.Abrir(_pasta, _pasta.ActualWidth, s =>
            {
                s.Item("A mesma do documento", P.Pasta == null, () => Mudar(() => P.Pasta = null)); if (P.Pasta != null) s.Item(P.Pasta, true, () => { });
                s.Item("Escolher pasta...", false, () => { if (EscolherPasta?.Invoke() is { } d) Mudar(() => P.Pasta = d); }, icone: Kit.Glifo(Icone.Pasta, 14));
            }));
            _compressao = Kit.Botao("Caixa", _nomeDaCompressao, null, () => Suspensa.Abrir(_compressao, _compressao.ActualWidth, s => { foreach (var n in Enum.GetValues<Nivel>()) s.Item(DrawersPanel.NomeDe(n), P.Compressao == n, () => Mudar(() => P.Compressao = n)); }));
            _unidade = Peca.Partes<Unidade>("Pdf.Unidade", 2, v => { Mudar(() => P.Unidade = v); MudouUnidade?.Invoke(); }, (Unidade.Pontos, "Pontos (pt)", null), (Unidade.Pixels, "Pixels (px)", null));
            _raio = Peca.Barra("Raio inicial do ret. arredondado", 0, 60, v => { P.Raio = Math.Round(v); UtiloPdfSettings.Touch(); }, out var raio, v => Medida.Escrever(Math.Round(v))); raio.Margin = new Thickness(0, 12, 0, 0);
            _paginas = Peca.Partes<bool>("Pdf.PaginasIniciais", 2, v => { Mudar(() => P.PaginasEmLista = v); MudouPaginas?.Invoke(); }, (false, "Grade", null), (true, "Lista", null));
            _rascunhos = Peca.Partes<bool>("Pdf.Rascunhos", 1, v => { Mudar(() => P.RascunhosNoDisco = v); MudouRascunhos?.Invoke(); }, (false, "Apenas nesta sessão", null), (true, "Salvar em disco até concluir", null));
            _desfazer = Peca.Barra("Passos do desfazer", 10, 200, v => { P.MaxDesfazer = (int)Math.Round(v / 5) * 5; UtiloPdfSettings.Touch(); }, out var desfazer, v => ((int)Math.Round(v / 5) * 5).ToString());

            var p = Peca.Pagina(
                Peca.Aparencia(),
                Peca.Cartao(Peca.Titulo("Pasta para salvar"), _pasta, Rotulo("Compressão ao abrir"), _compressao),
                Peca.Cartao(Peca.Titulo("Medidas em"), _unidade, raio),
                Peca.Cartao(Peca.Titulo("Páginas"), _paginas),
                Peca.Cartao(Peca.Titulo("Rascunhos"), _rascunhos),
                Peca.Cartao(desfazer),
                Peca.Cartao(Peca.Titulo("Limpeza"), _limpeza));
            var tudo = new Grid(); tudo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); tudo.RowDefinitions.Add(new RowDefinition());
            var topo = Topo("Configurações"); topo.Margin = new Thickness(16, 8, 8, 0); tudo.Children.Add(topo); tudo.Children.Add(Kit.Em(Rolavel.De(p), 0, 1)); Child = tudo; CornerRadius = new CornerRadius(0, 8, 0, 8);
        }

        static TextBlock Rotulo(string t) { var x = Peca.Titulo(t); x.Margin = new Thickness(0, 12, 0, 8); return x; }
        void Mudar(Action a) { a(); UtiloPdfSettings.Touch(); Atualizar(); }

        /// <summary>O que é guardado pela pessoa só some no segundo clique.</summary>
        static FrameworkElement Linha(string nome, string quantos, bool ha, bool confirma, Action faz)
        {
            var g = Kit.Colunas("*", "Auto"); g.Margin = new Thickness(0, 0, 0, 8); bool certeza = !confirma; var diz = Kit.Meio("Limpar");
            var sub = Peca.Fraco(quantos); g.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = nome, FontSize = 12.5 }, sub } });
            var b = Kit.Botao("BotaoLargo", diz, null, () => { if (!certeza) { certeza = true; diz.Text = "Apagar tudo?"; return; } faz(); }); b.MinWidth = 78; b.IsEnabled = ha; b.MouseLeave += (_, __) => { if (confirma) { certeza = false; diz.Text = "Limpar"; } };
            g.Children.Add(Kit.Em(b, 1)); return g;
        }

        protected override async void Abrindo() { Atualizar(); try { await SignatureService.Carregar(); Atualizar(); } catch (Exception ex) { Falha.Registrar(ex); } }

        public override void Atualizar()
        {
            _nomeDaPasta.Text = P.Pasta ?? "A mesma do documento"; _pasta.ToolTip = P.Pasta; _nomeDaCompressao.Text = DrawersPanel.NomeDe(P.Compressao);
            Peca.Marcar(_unidade, P.Unidade); Peca.Marcar(_paginas, P.PaginasEmLista); Peca.Marcar(_rascunhos, P.RascunhosNoDisco);
            // sair e voltar ao valor refaz também o texto, que depende da unidade
            Peca.Por(_raio, P.Raio + (P.Raio >= 60 ? -1 : 1)); Peca.Por(_raio, P.Raio); Peca.Por(_desfazer, P.MaxDesfazer);
            int a = SignatureService.Todas.Count(x => x.Guardada), n = PresetStore.Quantos; _limpeza.Children.Clear();
            _limpeza.Children.Add(Linha("Padrões salvos", n == 0 ? "Nenhum" : n.ToString(), n > 0, true, () => { PresetStore.ExcluirTodos(); Atualizar(); MudaramPadroes?.Invoke(); }));
            _limpeza.Children.Add(Linha("Assinaturas salvas", a == 0 ? "Nenhuma" : a + (a == 1 ? ", cifrada pelo Windows" : ", cifradas pelo Windows"), a > 0, true, () => { SignatureService.ExcluirGuardadas(); Atualizar(); MudaramAssinaturas?.Invoke(); }));
            var m = Linha("Miniaturas na memória", "Refeitas quando precisar", true, false, () => LimparMiniaturas?.Invoke()); m.Margin = new Thickness(0); _limpeza.Children.Add(m);
        }
    }
}
