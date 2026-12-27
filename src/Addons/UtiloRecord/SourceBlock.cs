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
    /// <summary>Escolher de onde vem a imagem: uma tela inteira, uma janela ou uma região. A mesma peça no cartão "O que gravar" e em cada cena.</summary>
    sealed class SeletorDeFonte : StackPanel
    {
        readonly UtiloRecordView _v; readonly bool _soEsta; readonly Border _tipo; readonly Button _qual, _regiao; readonly TextBlock _aviso;
        static Ajustes A => Escolhas.A;

        /// <param name="soEsta">Muda só a cena de agora (aba Cenas), e não as três prontas juntas.</param>
        public SeletorDeFonte(UtiloRecordView v, bool soEsta)
        {
            _v = v; _soEsta = soEsta;
            _tipo = Pecas.Partes<string>("Fonte" + GetHashCode(), 3, Tipo, ("tela", "Tela inteira"), ("janela", "Janela"), ("regiao", "Região"));
            _qual = Pecas.Lista(s => { if (A.Fonte.Tipo == "janela") ListarJanelas(s); else ListarTelas(s); }); _qual.Margin = new Thickness(0, 8, 0, 0);
            _regiao = Kit.Botao("BotaoLargo", new TextBlock(), "Arraste na tela a área que quer gravar", Regiao); _regiao.Margin = new Thickness(0, 8, 0, 0);
            _aviso = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Tag = "atencao", Margin = new Thickness(0, 8, 0, 0) }, "Aviso");
            foreach (var x in new UIElement[] { _tipo, _qual, _regiao, _aviso }) Children.Add(x);
            // as janelas abertas são lidas antes de a lista abrir, fora da linha da interface: o clique só mostra o que já está pronto
            _qual.MouseEnter += (_, __) => { if (A.Fonte.Tipo == "janela") _ = Reler(null); };
        }

        void Regiao() => _v.EscolherRegiao(q => Cenas.Fonte(o => (o.Tipo, o.X, o.Y, o.W, o.H) = ("regiao", q.X, q.Y, q.Width, q.Height), _soEsta));

        void Tipo(string t)
        {
            if (t == "regiao" && A.Fonte.W < 16) { Regiao(); Atualizar(); return; }
            Cenas.Fonte(o => o.Tipo = t, _soEsta);
            if (t != "janela") return;
            Janelas.Garantir(A); Motor.Mandar();
            if (A.Fonte.Janela == 0) Dispatcher.BeginInvoke(() => _qual.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)), System.Windows.Threading.DispatcherPriority.Background);
        }

        void ListarTelas(Suspensa s)
        {
            var t = System.Windows.Forms.Screen.AllScreens; var f = A.Fonte;
            for (int i = 0; i < t.Length; i++)
            {
                var m = t[i]; bool esta = f.Monitor == m.DeviceName || (f.Monitor == null || t.All(x => x.DeviceName != f.Monitor)) && m.Primary;
                s.Item(Nomes.Monitor(m, i), esta, () => Cenas.Fonte(o => o.Monitor = m.Primary ? null : m.DeviceName, _soEsta), null, Kit.Glifo("\uE7F4", 15));
            }
        }

        void ListarJanelas(Suspensa s) { s.Comprida = true; Encher(s); _ = Reler(s); }

        void Encher(Suspensa s)
        {
            s.Limpar(); var js = Janelas.Ultimas;
            if (js is not { Count: > 0 }) { s.Nota(js == null ? "Procurando as janelas abertas…" : "Nenhuma janela aberta. Abra o programa que quer gravar e volte aqui."); return; }
            foreach (var j in js)
            {
                UIElement desenho = Janelas.Icone(j.Exe) is { } b ? new Image { Source = b, Width = 16, Height = 16 } : Kit.Glifo("\uE737", 14);
                s.Item(j.Titulo, A.Fonte.Janela == j.Id, () => Cenas.Fonte(o => (o.Janela, o.Programa, o.Titulo) = (j.Id, j.Programa, j.Titulo), _soEsta), j.Programa, new Border { Width = 16, Height = 16, Child = desenho });
            }
        }

        async Task Reler(Suspensa s)
        {
            try { if (await Janelas.Reler() && s is { Aberta: true }) Encher(s); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        public void Atualizar()
        {
            var f = A.Fonte; Peca.Marcar(_tipo, f.Tipo);
            _qual.Visibility = Peca.Se(f.Tipo is "tela" or "janela"); _regiao.Visibility = Peca.Se(f.Tipo == "regiao");
            if (f.Tipo == "janela") Pecas.Por(_qual, f.Programa == null ? "Escolher janela…" : f.Titulo ?? f.Programa); else if (f.Tipo == "tela") Pecas.Por(_qual, Nomes.DaTela(f));
            ((TextBlock)_regiao.Content).Text = f.W >= 16 ? $"{f.W} × {f.H} · Escolher de novo" : "Escolher região…";
            // sem a prévia à vista não há o que dizer; com ela, o motivo já aparece no meio da imagem
            _aviso.Text = Motor.Fonte; _aviso.Visibility = Peca.Se(Motor.Fonte.Length > 0 && f.Tipo == "janela" && f.Programa != null);
        }
    }

    /// <summary>O que gravar. O mesmo cartão no modo comum e na aba Captura.</summary>
    sealed class BlocoDaFonte : Bloco
    {
        readonly SeletorDeFonte _fonte;
        public BlocoDaFonte(UtiloRecordView v)
        {
            _fonte = new SeletorDeFonte(v, false);
            Cartao = Peca.Cartao(Pecas.Titulo("O que gravar", Pecas.Info("O que gravar", "Vale para as cenas Tela + Cam e Só Tela ao mesmo tempo. Uma cena criada por você guarda a fonte dela.", "Tela inteira: tudo o que aparece no monitor", "Janela: só um programa, mesmo com outros por cima", "Região: só a área que você marcar")), _fonte);
        }
        public override void Atualizar() => _fonte.Atualizar();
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
            var tudo = Pecas.Grupo(Pecas.Titulo(mic ? "Microfone" : "Som do PC", mic ? Pecas.Info("Microfone", "Grava a sua voz. O botão ao lado silencia só no vídeo, sem mexer no microfone do Windows.") : Pecas.Info("Som do PC", "Grava o que você ouve: jogo, música, chamadas e avisos.")), linha, _nivel, _aviso);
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
            Cartao = Peca.Cartao(Pecas.Titulo("Qualidade", Pecas.Info("Qualidade", "O Automático testa a sua placa de vídeo e escolhe a melhor imagem que ela grava sem pesar. As outras são fixas.")), _qual, _resumo);
        }

        static string Resumo(string q) { var antes = A.Qualidade; A.Qualidade = q; try { return Nomes.Plano(A).Resumo; } finally { A.Qualidade = antes; } }

        public override void Atualizar()
        {
            Pecas.Por(_qual, Nomes.DaQualidade(A.Qualidade));
            _resumo.Text = Motor.Fase != Fase.Parado && Motor.Plano.Length > 0 ? Motor.Plano : Motor.Maquina == null ? "Testando o que este PC grava melhor…" : Nomes.Plano(A).Resumo;
        }
    }

    /// <summary>O cursor, os cliques, o zoom e o ponto de gravação. A mesma peça no modo simples e dentro de cada cena.</summary>
    sealed class ParteDosEfeitos : StackPanel
    {
        readonly bool _soEsta; readonly CheckBox _cursor, _cliques, _zoom, _ponto; readonly FrameworkElement _daTela, _caixa; readonly Slider _forca;

        /// <param name="soEsta">Muda só a cena de agora e mostra também a intensidade do zoom; senão, vale para as três prontas juntas.</param>
        public ParteDosEfeitos(bool soEsta)
        {
            _soEsta = soEsta;
            _cursor = Pecas.Chave("Destacar cursor", x => Cenas.Efeito(c => c.DestacarCursor = x, _soEsta), out var l1, Pecas.Info("Destacar cursor", "Um círculo amarelo acompanha o mouse no vídeo, para quem assiste não perder onde ele está.")); l1.Margin = default;
            _cliques = Pecas.Chave("Efeito de clique", x => Cenas.Efeito(c => c.DestacarCliques = x, _soEsta), out var l2, Pecas.Info("Efeito de clique", "Uma onda azul aparece no vídeo em cada ponto em que você clica."));
            _zoom = Pecas.Chave("Zoom no clique", x => Cenas.Efeito(c => c.ZoomNoClique = x, _soEsta), out var l3, Pecas.Info("Zoom no clique", "A imagem se aproxima do ponto em que você clica e volta sozinha quando os cliques param."));
            _forca = Peca.Barra("Intensidade do zoom", 120, 300, x => Cenas.Efeito(c => c.ZoomForca = Math.Round(x / 10) / 10, _soEsta, false), out _caixa, x => (Math.Round(x / 10) / 10).ToString("0.0") + "x"); _caixa.Margin = new Thickness(0, 6, 0, 4);
            _ponto = Pecas.Chave("Mostrar ponto de gravação", x => Cenas.Efeito(c => c.PontoDeGravacao = x, _soEsta), out var l4, Pecas.Info("Ponto de gravação", "Um ponto vermelho pequeno fica no canto de cima do vídeo, à direita. Só aparece enquanto está gravando."));
            _daTela = Pecas.Grupo(l1, l2, l3, _caixa); Children.Add(_daTela); Children.Add(l4);
        }

        public void Atualizar()
        {
            var c = Escolhas.A.Atual; _cursor.IsChecked = c.DestacarCursor; _cliques.IsChecked = c.DestacarCliques; _zoom.IsChecked = c.ZoomNoClique; _ponto.IsChecked = c.PontoDeGravacao;
            // numa cena só com a webcam não há cursor nem clique para mostrar
            _daTela.Visibility = Peca.Se(!_soEsta || c.Tela); _caixa.Visibility = Peca.Se(_soEsta && c.ZoomNoClique); if (!_forca.IsMouseCaptureWithin) Peca.Por(_forca, c.ZoomForca * 100);
        }
    }

    /// <summary>Os efeitos no modo simples, iguais nas três cenas prontas.</summary>
    sealed class BlocoDosEfeitos : Bloco
    {
        readonly ParteDosEfeitos _efeitos = new(false);
        public BlocoDosEfeitos() => Cartao = Peca.Cartao(Peca.Titulo("Efeitos rápidos"), _efeitos);
        public override void Atualizar() => _efeitos.Atualizar();
    }
}
