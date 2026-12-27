using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>O que gravar: uma tela inteira, uma janela ou uma região. O mesmo cartão no modo comum e na aba Captura.</summary>
    sealed class BlocoDaFonte : Bloco
    {
        readonly UtiloRecordView _v; readonly Border _tipo; readonly Button _qual, _regiao;
        readonly TextBlock _aviso;

        public BlocoDaFonte(UtiloRecordView v)
        {
            _v = v;
            _tipo = Pecas.Partes<string>("Fonte" + GetHashCode(), 3, Tipo, ("tela", "Tela inteira"), ("janela", "Janela"), ("regiao", "Região"));
            _qual = Pecas.Lista(s => { if (A.Fonte == "janela") ListarJanelas(s); else ListarTelas(s); }); _qual.Margin = new Thickness(0, 8, 0, 0);
            _regiao = Kit.Botao("BotaoLargo", new TextBlock(), "Arraste na tela a área que quer gravar", _v.EscolherRegiao); _regiao.Margin = new Thickness(0, 8, 0, 0);
            _aviso = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Tag = "atencao", Margin = new Thickness(0, 8, 0, 0) }, "Aviso");
            Cartao = Peca.Cartao(Peca.Titulo("O que gravar"), _tipo, _qual, _regiao, _aviso);
        }

        void Tipo(string t)
        {
            if (Motor.Fase != Fase.Parado && t != A.Fonte) { _v.Dizer("Pare a gravação para trocar o que é gravado.", true); Atualizar(); return; }
            if (t == "regiao" && A.RW < 16) { _v.EscolherRegiao(); Atualizar(); return; }
            if (t == "janela") Janelas.Garantir(A);
            Escolhas.Mudar(a => a.Fonte = t);
            if (t == "janela" && A.Janela == 0) _qual.Dispatcher.BeginInvoke(() => _qual.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)), System.Windows.Threading.DispatcherPriority.Background);
        }

        bool Travado() { if (Motor.Fase == Fase.Parado) return false; _v.Dizer("Pare a gravação para trocar o que é gravado.", true); return true; }

        void ListarTelas(Suspensa s)
        {
            var t = System.Windows.Forms.Screen.AllScreens;
            for (int i = 0; i < t.Length; i++)
            {
                var m = t[i]; bool esta = A.Monitor == m.DeviceName || (A.Monitor == null || t.All(x => x.DeviceName != A.Monitor)) && m.Primary;
                s.Item(Nomes.Monitor(m, i), esta, () => { if (!Travado()) Escolhas.Mudar(a => a.Monitor = m.Primary ? null : m.DeviceName); }, null, Kit.Glifo("\uE7F4", 15));
            }
        }

        void ListarJanelas(Suspensa s)
        {
            var js = Janelas.Listar(); s.Comprida = js.Count > 7;
            if (js.Count == 0) { s.Nota("Nenhuma janela aberta. Abra o programa que quer gravar e volte aqui."); return; }
            var faltam = js.Where(j => j.Exe != null && Janelas.Icone(j.Exe) == null).ToList();
            foreach (var j in js)
            {
                var lugar = new Border { Width = 16, Height = 16, Child = Desenho(j.Exe) };
                s.Item(j.Titulo, A.Janela == j.Id, () => { if (!Travado()) Escolhas.Mudar(a => { a.Janela = j.Id; a.JanelaPrograma = j.Programa; a.JanelaTitulo = j.Titulo; }); }, j.Programa, lugar);
                if (faltam.Contains(j)) _ = Trazer(j, lugar);
            }
        }

        static UIElement Desenho(string exe) => Janelas.Icone(exe) is { } b ? new Image { Source = b, Width = 16, Height = 16 } : Kit.Glifo("\uE737", 14);

        static async Task Trazer(JanelaAberta j, Border lugar)
        {
            try { await Task.Run(() => Janelas.LerIcones(new[] { j })); lugar.Child = Desenho(j.Exe); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        public override void Atualizar()
        {
            Peca.Marcar(_tipo, A.Fonte);
            _qual.Visibility = Peca.Se(A.Fonte is "tela" or "janela"); _regiao.Visibility = Peca.Se(A.Fonte == "regiao");
            if (A.Fonte == "janela") Pecas.Por(_qual, A.Janela == 0 ? "Escolher janela…" : A.JanelaTitulo); else if (A.Fonte == "tela") Pecas.Por(_qual, Nomes.DaTela(A));
            ((TextBlock)_regiao.Content).Text = A.RW >= 16 ? $"{A.RW} × {A.RH} · Escolher de novo" : "Escolher região…";
            // sem a prévia à vista não há o que dizer; com ela, o motivo já aparece no meio da imagem
            _aviso.Text = Motor.Fonte; _aviso.Visibility = Peca.Se(Motor.Fonte.Length > 0 && A.Fonte == "janela" && A.Janela != 0);
        }
    }

    /// <summary>Microfone e som do PC: o aparelho, o mudo e o nível ao vivo. Na aba Áudio, também o ganho e o corte de ruído.</summary>
    sealed class BlocoDoSom : Bloco
    {
        readonly UtiloRecordView _v; readonly bool _mic; readonly Button _qual; readonly System.Windows.Controls.Primitives.ToggleButton _mudo;
        readonly Medidor _nivel = new() { Margin = new Thickness(0, 9, 0, 0) }; readonly TextBlock _aviso; readonly Slider _ganho, _porta;

        public BlocoDoSom(UtiloRecordView v, bool mic, bool completo)
        {
            _v = v; _mic = mic;
            _mudo = Kit.Chave("Chave", Kit.Glifo(mic ? Icone.Microfone : Icone.Som, 14), null, sim => Escolhas.Mudar(a => { if (mic) a.MicMudo = !sim; else a.SaidaMuda = !sim; }));
            _mudo.Width = _mudo.Height = 32;
            _qual = Pecas.Lista(Listar);
            var linha = Kit.Colunas("32", "8", "*"); linha.Children.Add(_mudo); linha.Children.Add(Kit.Em(_qual, 2));
            _aviso = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) }, "Aviso");
            var tudo = Pecas.Grupo(Peca.Titulo(mic ? "Microfone" : "Som do PC"), linha, _nivel, _aviso);
            if (completo)
            {
                _ganho = Peca.Barra("Ganho", -20, 20, x => Escolhas.Mudar(a => { if (mic) a.GanhoMic = Math.Round(x); else a.GanhoSaida = Math.Round(x); }, false), out var g, x => Math.Round(x).ToString("+0;-0;0") + " dB");
                ((FrameworkElement)g).Margin = new Thickness(0, 12, 0, 0); tudo.Children.Add(g);
                if (mic)
                {
                    _porta = Peca.Barra("Corte de ruído", -80, -10, x => Escolhas.Mudar(a => a.Porta = x <= -79 ? -80 : Math.Round(x), false), out var p, x => x <= -79 ? "Desligado" : "abaixo de " + Math.Round(x) + " dB");
                    ((FrameworkElement)p).Margin = new Thickness(0, 12, 0, 0); tudo.Children.Add(Kit.Dica(p, "Corte de ruído", "Quando você para de falar e o som fica abaixo deste volume, o microfone se cala. Fale normalmente e suba a barra até o ventilador sumir, sem cortar o fim das palavras."));
                }
            }
            Cartao = Peca.Cartao(tudo);
        }

        void Listar(Suspensa s)
        {
            var todos = _mic ? Motor.Mics : Motor.Saidas; string id = _mic ? A.Mic : A.Saida; var padrao = todos.FirstOrDefault(x => x.Padrao);
            void Por(string novo, string nome) => Escolhas.Mudar(a => { if (_mic) { a.Mic = novo; a.MicNome = nome; if (novo != "") a.MicMudo = false; } else { a.Saida = novo; a.SaidaNome = nome; if (novo != "") a.SaidaMuda = false; } });
            if (todos.Count == 0) s.Nota(_mic ? "Nenhum microfone encontrado." : "Nenhuma saída de som encontrada.");
            else s.Item("Padrão do Windows", id == null, () => Por(null, null), padrao?.Nome);
            foreach (var x in todos) s.Item(x.Nome, id == x.Id, () => Por(x.Id, x.Nome));
            s.Item("Nenhum", id == "", () => Por("", null));
        }

        public override void Atualizar()
        {
            var todos = _mic ? Motor.Mics : Motor.Saidas; string id = _mic ? A.Mic : A.Saida; bool mudo = _mic ? A.MicMudo : A.SaidaMuda;
            var este = id == null ? todos.FirstOrDefault(x => x.Padrao) : todos.FirstOrDefault(x => x.Id == id);
            Pecas.Por(_qual, id == "" ? "Nenhum" : este?.Nome ?? (_mic ? A.MicNome : A.SaidaNome) ?? (Motor.Webcams == null ? "Procurando…" : "Nenhum encontrado"));
            _mudo.IsChecked = !mudo && id != ""; _mudo.IsEnabled = id != ""; _mudo.ToolTip = mudo ? "Ligar" : "Silenciar";
            _mudo.Content = Kit.Glifo(mudo || id == "" ? (_mic ? "\uF781" : Icone.Mudo) : _mic ? Icone.Microfone : Icone.Som, 14);
            _nivel.Opacity = mudo || id == "" ? 0.4 : 1;
            var aviso = _mic ? Motor.AvisoDoMic : Motor.AvisoDaSaida;
            // abrir um microfone Bluetooth muda o fone para o som de chamada: ele só abre ao gravar
            bool bt = _mic && este?.Bluetooth == true && id != "" && Motor.Fase == Fase.Parado && !Motor.Replay;
            _aviso.Tag = aviso.Length > 0 ? "atencao" : null; _aviso.Text = aviso.Length > 0 ? aviso : bt ? "Microfone Bluetooth: o nível aparece quando a gravação começa." : "";
            _aviso.Visibility = Peca.Se(_aviso.Text.Length > 0);
            if (_ganho != null && !_ganho.IsMouseCaptureWithin) Peca.Por(_ganho, _mic ? A.GanhoMic : A.GanhoSaida);
            if (_porta != null && !_porta.IsMouseCaptureWithin) Peca.Por(_porta, A.Porta);
        }

        public override void Medir() => _nivel.Por(_mic ? Quadros.NivelMic : Quadros.NivelSaida);
    }

    /// <summary>A qualidade pronta. O automático diz, embaixo, o que escolheu para este PC.</summary>
    sealed class BlocoDaQualidade : Bloco
    {
        static readonly string[] Todas = { "auto", "leve", "equilibrado", "alta" };
        readonly Button _qual; readonly TextBlock _resumo = Peca.Fraco();

        public BlocoDaQualidade()
        {
            _qual = Pecas.Lista(s =>
            {
                foreach (var q in Todas) s.Item(Nomes.DaQualidade(q), A.Qualidade == q, () => Escolhas.Mudar(a => a.Qualidade = q), Resumo(q));
                if (A.Qualidade == "manual") s.Item(Nomes.DaQualidade("manual"), true, () => { }, Resumo("manual"));
            });
            _resumo.Margin = new Thickness(0, 8, 0, 0);
            Cartao = Peca.Cartao(Peca.Titulo("Qualidade"), _qual, _resumo);
        }

        static string Resumo(string q) { var antes = A.Qualidade; A.Qualidade = q; try { return Nomes.Plano(A).Resumo; } finally { A.Qualidade = antes; } }

        public override void Atualizar()
        {
            Pecas.Por(_qual, Nomes.DaQualidade(A.Qualidade));
            _resumo.Text = Motor.Fase != Fase.Parado && Motor.Plano.Length > 0 ? Motor.Plano : Motor.Maquina == null ? "Testando o que este PC grava melhor…" : Nomes.Plano(A).Resumo;
        }
    }

    /// <summary>Destacar o cursor, os cliques e o zoom.</summary>
    sealed class BlocoDosEfeitos : Bloco
    {
        readonly CheckBox _cursor, _cliques, _zoom;
        public BlocoDosEfeitos()
        {
            _cursor = Pecas.Chave("Destacar cursor", x => Escolhas.Mudar(a => a.DestacarCursor = x), out var l1); l1.Margin = default;
            _cliques = Pecas.Chave("Destacar cliques", x => Escolhas.Mudar(a => a.DestacarCliques = x), out var l2);
            _zoom = Pecas.Chave("Zoom no clique", x => Escolhas.Mudar(a => a.ZoomNoClique = x), out var l3, Pecas.Info("Zoom no clique", "A imagem se aproxima do ponto em que você clica e volta sozinha quando os cliques param."));
            Cartao = Peca.Cartao(Peca.Titulo("Efeitos rápidos"), l1, l2, l3);
        }
        public override void Atualizar() { _cursor.IsChecked = A.DestacarCursor; _cliques.IsChecked = A.DestacarCliques; _zoom.IsChecked = A.ZoomNoClique; }
    }
}
