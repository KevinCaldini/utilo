using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Pdf;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>Configurações: modo, molduras, exportar, desfazer, onde a IA roda e a limpeza do que fica guardado.</summary>
    sealed class SettingsDrawer : Gaveta
    {
        readonly Button _pasta, _ia; readonly TextBlock _nomeDaPasta = Curto(), _nomeDaIA = Curto(); readonly Border _modo, _molduras, _formato; readonly Slider _jpg, _desfazer; readonly CheckBox _exif, _gps; readonly FrameworkElement _linhaGps; readonly BotaoDeCor _cor; readonly AvisoDoAparelho _aviso = new(); readonly StackPanel _modulos = new(), _limpeza = new();
        static TextBlock Curto() => new() { TextTrimming = TextTrimming.CharacterEllipsis }; static Preferencias P => UtiloFotosSettings.Valor;

        /// <summary>Abre a janela de escolher pasta (nulo: desistiu).</summary>
        public Func<string> EscolherPasta;
        public event Action MudouModo, MudaramMolduras, MudaramPadroes, MudouDesfazer, MudouIA, LimparMiniaturas;

        public SettingsDrawer() : base(esquerda: true)
        {
            _modo = Peca.Partes<bool>("Fotos.ModoInicial", 2, v => { Mudar(() => P.Avancado = v); MudouModo?.Invoke(); }, (false, "Simples", null), (true, "Avançado", null)); _molduras = Peca.Partes<bool>("Fotos.Molduras", 2, v => { Mudar(() => P.MoldurasEmLista = v); MudaramMolduras?.Invoke(); }, (false, "Grade", null), (true, "Lista", null));
            _pasta = Kit.Botao("Caixa", _nomeDaPasta, null, () => Suspensa.Abrir(_pasta, _pasta.ActualWidth, s =>
            {
                s.Item("A mesma da foto", P.Pasta == null, () => Mudar(() => P.Pasta = null)); if (P.Pasta != null) s.Item(P.Pasta, true, () => { });
                s.Item("Escolher pasta...", false, () => { if (EscolherPasta?.Invoke() is { } d) Mudar(() => P.Pasta = d); }, icone: Kit.Glifo(Icone.Pasta, 14));
            }));
            _formato = Peca.Partes<Formato>("Fotos.FormatoInicial", 3, v => Mudar(() => P.Formato = v), (Formato.Png, "PNG", null), (Formato.Webp, "WebP", null), (Formato.Jpg, "JPG", null)); _jpg = Peca.Barra("Qualidade do JPG", 1, 100, v => { P.Jpg = (int)Math.Round(v); UtiloFotosSettings.Touch(); }, out var jpg, v => Math.Round(v).ToString()); jpg.Margin = new Thickness(0, 12, 0, 0);
            _cor = new BotaoDeCor("Cor atrás do que é transparente", false, 28); _cor.Mudou += c => { P.FundoDoJpg = c; UtiloFotosSettings.Touch(); };
            _exif = Peca.Interruptor("Manter os dados da câmera (EXIF)", P.Exif, v => Mudar(() => P.Exif = v), out var exif); _gps = Peca.Interruptor("Manter o local da foto (GPS)", P.Gps, v => Mudar(() => P.Gps = v), out _linhaGps); Dicas.Exif(exif); Dicas.Gps(_linhaGps);
            _desfazer = Peca.Barra("Passos do desfazer", 10, 200, v => { P.MaxDesfazer = (int)Math.Round(v / 5) * 5; UtiloFotosSettings.Touch(); MudouDesfazer?.Invoke(); }, out var desfazer, v => ((int)Math.Round(v / 5) * 5).ToString());
            _ia = Kit.Botao("Caixa", _nomeDaIA, null, () => Suspensa.Abrir(_ia, _ia.ActualWidth, s =>
            {
                s.Item(Nome(OndeAIA.Automatico), P.IA == OndeAIA.Automatico, () => MudarIA(OndeAIA.Automatico), "A placa e, se ela falhar, o processador"); s.Item(Nome(OndeAIA.Placa), P.IA == OndeAIA.Placa, () => MudarIA(OndeAIA.Placa)); s.Item(Nome(OndeAIA.Processador), P.IA == OndeAIA.Processador, () => MudarIA(OndeAIA.Processador));
            }));
            var p = Peca.Pagina(
                Peca.Aparencia(),
                Peca.Cartao(Peca.Titulo("Modo"), _modo, Rotulo("Molduras"), _molduras),
                Peca.Cartao(Peca.Titulo("Exportar para"), _pasta, Rotulo("Formato"), _formato, jpg, Montar.Linha("Fundo do JPG", _cor), Montar.Com(exif, 8), _linhaGps),
                Peca.Cartao(desfazer),
                Peca.Cartao(Peca.Titulo("IA local"), _ia, Montar.Com(_aviso, 10), Montar.Com(_modulos, 12)),
                Peca.Cartao(Peca.Titulo("Limpeza"), _limpeza));
            var tudo = new Grid(); tudo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); tudo.RowDefinitions.Add(new RowDefinition());
            var topo = Topo("Configurações"); topo.Margin = new Thickness(16, 8, 8, 0); tudo.Children.Add(topo); tudo.Children.Add(Kit.Em(Rolavel.De(p), 0, 1)); Child = tudo; CornerRadius = new CornerRadius(0, 8, 0, 8); ModelDownloadService.Mudou += Modulos;
        }
        void Modulos() => Dispatcher.BeginInvoke(() => { if (Aberta) Atualizar(); });
        public void Soltar() => ModelDownloadService.Mudou -= Modulos;

        static string Nome(OndeAIA o) => o switch { OndeAIA.Placa => "Placa de vídeo (GPU)", OndeAIA.Processador => "Processador + RAM (CPU)", _ => "Automático (Recomendado)" };
        static TextBlock Rotulo(string t) { var x = Peca.Titulo(t); x.Margin = new Thickness(0, 12, 0, 8); return x; }
        void MudarIA(OndeAIA o) { Mudar(() => P.IA = o); _aviso.Atualizar(); MudouIA?.Invoke(); }
        void Mudar(Action a) { a(); UtiloFotosSettings.Touch(); Atualizar(); }

        /// <summary>O que a pessoa guardou ou baixou só some no segundo clique.</summary>
        static Grid Linha(string nome, string quantos, string acao, bool ha, bool confirma, Action faz)
        {
            var g = Kit.Colunas("*", "Auto"); g.Margin = new Thickness(0, 0, 0, 8); bool certeza = !confirma; var diz = Kit.Meio(acao); g.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = nome, FontSize = 12.5 }, Peca.Fraco(quantos) } });
            var b = Kit.Botao("BotaoLargo", diz, null, () => { if (!certeza) { certeza = true; diz.Text = "Confirmar"; return; } faz(); }); b.MinWidth = 78; b.IsEnabled = ha; b.MouseLeave += (_, __) => { if (confirma) { certeza = false; diz.Text = acao; } }; g.Children.Add(Kit.Em(b, 1)); return g;
        }

        protected override void Abrindo() => Atualizar();
        public override void Atualizar()
        {
            _nomeDaPasta.Text = P.Pasta ?? "A mesma da foto"; _pasta.ToolTip = P.Pasta; _nomeDaIA.Text = Nome(P.IA); Peca.Marcar(_modo, P.Avancado); Peca.Marcar(_molduras, P.MoldurasEmLista); Peca.Marcar(_formato, P.Formato); Peca.Por(_jpg, P.Jpg); Peca.Por(_desfazer, P.MaxDesfazer); _cor.Por(P.FundoDoJpg);
            _exif.IsChecked = P.Exif; _gps.IsChecked = P.Gps; _linhaGps.IsEnabled = P.Exif; _linhaGps.Opacity = P.Exif ? 1 : 0.45;
            _modulos.Children.Clear(); bool algum = false; foreach (var m in Modelo.Todos.Concat(Modelo.Velhos)) if (m.Instalado) { algum = true; _modulos.Children.Add(Linha(m.Nome, m.Peso, "Apagar", true, true, () => ModelDownloadService.Remover(m))); }
            _modulos.Children.Add(Peca.Fraco(algum ? "Módulos no disco: " + Montar.Tamanho(ModelDownloadService.EmDisco) : "Nenhum módulo baixado")); int n = PresetStore.Quantos; _limpeza.Children.Clear();
            _limpeza.Children.Add(Linha("Padrões salvos", n == 0 ? "Nenhum" : n.ToString(), "Limpar", n > 0, true, () => { PresetStore.ExcluirTodos(); Atualizar(); MudaramPadroes?.Invoke(); })); var x = Linha("Cache de miniaturas", "Refeitas quando precisar", "Limpar", true, false, () => LimparMiniaturas?.Invoke()); x.Margin = new Thickness(0); _limpeza.Children.Add(x);
        }
    }
}
