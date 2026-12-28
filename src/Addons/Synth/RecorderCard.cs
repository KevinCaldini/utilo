using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Gravador: um clique começa, outro para. Cada gravação leva o som e as teclas e fica guardada na lista, para ouvir, salvar em WAV, MP3 ou
    /// MIDI, ou apagar.
    /// </summary>
    sealed class RecorderCard : Card
    {
        const int PorVez = 30;
        static readonly Color Vermelho = Color.FromRgb(0xE8, 0x48, 0x3F);
        readonly Button _gravar, _mais;
        readonly Border _ponto;
        readonly TextBlock _tempo, _frase, _vazio;
        readonly StackPanel _linhas = new();
        List<Gravacao> _lista = new();
        Linha _tocando;
        int _mostra = PorVez; bool _parando;

        public RecorderCard(UtiloSynthView v) : base(v, Icone.Gravar, "Gravador", out var corpo)
        {
            // o círculo vermelho vira um quadrado enquanto grava
            _ponto = Cores.Pintar(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11) }, BackgroundProperty, Vermelho);
            _gravar = Kit.Botao("BotaoLargo", _ponto, null, Alternar); _gravar.Width = _gravar.Height = 56;
            _tempo = Kit.Fixos(new TextBlock { Text = "0:00", FontSize = 26, FontWeight = FontWeights.SemiBold });
            _frase = Peca.Fraco();
            var textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), Children = { _tempo, _frase } };
            var topo = Kit.Colunas("Auto", "*"); topo.Children.Add(_gravar); topo.Children.Add(Kit.Em(textos, 1));

            _vazio = Peca.Fraco("As gravações aparecem aqui."); _vazio.HorizontalAlignment = HorizontalAlignment.Center; _vazio.VerticalAlignment = VerticalAlignment.Center;
            _mais = Peca.Botao("BotaoLargo", "Mostrar mais", null, () => { _mostra += PorVez; Montar(); });
            // a lista encosta nas beiradas do cartão, com os mesmos 8 px dos dois lados, e a barra fina flutua nessa folga
            var pagina = new StackPanel { Margin = new Thickness(Tokens.Respiro), Children = { _linhas, _mais } }; RecorteArredondado.SetEmCima(pagina, true);
            var rolagem = Peca.Rolagem(pagina); rolagem.Margin = new Thickness(-12, 4, -12, -12);
            corpo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); corpo.RowDefinitions.Add(new RowDefinition());
            corpo.Children.Add(topo); corpo.Children.Add(Kit.Em(_vazio, 0, 1)); corpo.Children.Add(Kit.Em(rolagem, 0, 1));
        }

        // ---------------- gravar ----------------

        async void Alternar()
        {
            if (_parando) return;
            try
            {
                if (!V.Motor.Gravando)
                {
                    PararDeOuvir();
                    if (!V.Motor.Gravar()) V.Dizer("Sem uma saída de som aberta não dá para gravar.", true);
                    V.Atualizar();
                    return;
                }
                _parando = true;
                var g = await V.Motor.PararDeGravar();
                _parando = false;
                if (g != null) Parou(g); else V.Atualizar();
            }
            catch (Exception ex) { _parando = false; Falha.Registrar(ex); V.Dizer("A gravação não foi guardada.", true); }
        }

        /// <summary>A gravação terminou e está no disco.</summary>
        public void Parou(Gravacao g)
        {
            _lista.Insert(0, g); Montar();
            V.Atualizar();
        }

        public async void Abrindo()
        {
            try { _lista = await Task.Run(MidiRecorderService.Listar); _mostra = PorVez; Montar(); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        public void Escondendo() { _tocando = null; foreach (Linha l in _linhas.Children) l.Fechar(); }

        public override void Atualizar()
        {
            bool grava = V.Motor.Gravando;
            _ponto.CornerRadius = new CornerRadius(grava ? 4 : 11); _ponto.Width = _ponto.Height = grava ? 18 : 22;
            _gravar.ToolTip = grava ? "Parar" : "Gravar";
            _frase.Text = grava ? "Gravando. Clique de novo para parar." : "Um clique começa a gravar.";
            _gravar.IsEnabled = grava || V.Motor.Estado.Taxa > 0;
            // a saída trocou no meio da reprodução: ela parou sem ninguém clicar
            if (_tocando != null && V.Motor.Reprodutor == null) { _tocando.Fechar(); _tocando = null; }
            if (!grava) _tempo.Text = "0:00";
        }

        /// <summary>O relógio da gravação e a barra do que está tocando.</summary>
        public void Andar()
        {
            if (V.Motor.Gravando) _tempo.Text = Kit.Relogio(V.Motor.SegundosGravados);
            if (_tocando == null || V.Motor.Reprodutor is not { } r) return;
            _tocando.Andar(r);
            if (r.Acabou) PararDeOuvir();
        }

        // ---------------- lista ----------------

        void Montar()
        {
            string aberta = _tocando?.G.Wav; _tocando = null; _linhas.Children.Clear();
            foreach (var g in _lista.Take(_mostra)) { var l = new Linha(this, g); _linhas.Children.Add(l); if (g.Wav == aberta && V.Motor.Reprodutor != null) { _tocando = l; l.Abrir(); } }
            _mais.Visibility = Peca.Se(_lista.Count > _mostra); _vazio.Visibility = Peca.Se(_lista.Count == 0);
        }

        void PararDeOuvir()
        {
            V.Motor.PararDeOuvir();
            _tocando?.Fechar(); _tocando = null;
            V.Compassar();
        }

        void Ouvir(Linha l)
        {
            if (_tocando == l) { PararDeOuvir(); return; }
            PararDeOuvir();
            if (V.Motor.Gravando) { V.Dizer("Pare de gravar para ouvir.", true); return; }
            if (!File.Exists(l.G.Wav)) { V.Dizer("O arquivo desta gravação não está mais no PC.", true); Tirar(l.G); return; }
            if (V.Motor.Ouvir(l.G) == null) { V.Dizer("Nenhuma saída de som aberta.", true); return; }
            _tocando = l; l.Abrir();
            V.Compassar();
        }

        void Tirar(Gravacao g) { _lista.Remove(g); Montar(); }

        async void Apagar(Linha l)
        {
            try { if (_tocando == l) PararDeOuvir(); Tirar(l.G); await Task.Run(() => MidiRecorderService.Apagar(l.G)); V.Dizer("A gravação foi para a Lixeira."); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        void Salvar(FrameworkElement onde, Gravacao g) => Suspensa.Abrir(onde, 236, s =>
        {
            s.Item("WAV", false, () => Exportar(g, "wav", "Áudio WAV"), "Som sem perda, arquivo maior");
            s.Item("MP3", false, () => Exportar(g, "mp3", "Áudio MP3"), "Arquivo leve, para mandar a alguém");
            if (g.TemMid) s.Item("MIDI", false, () => Exportar(g, "mid", "Notas MIDI"), "As notas, para editar em outro programa");
        }, true);

        async void Exportar(Gravacao g, string tipo, string nome)
        {
            var d = new Microsoft.Win32.SaveFileDialog { Title = "Salvar gravação", Filter = $"{nome} (*.{tipo})|*.{tipo}", DefaultExt = tipo, AddExtension = true, FileName = g.Nome, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) };
            if (!V.Dialogo(d)) return;
            try
            {
                await Task.Run(() => MidiRecorderService.Exportar(g, d.FileName));
                V.Dizer("Salvo: " + System.IO.Path.GetFileName(d.FileName), false, "Mostrar na pasta", () => Externo.Mostrar(d.FileName));
            }
            catch (MidiRecorderService.SemMp3 ex) { Falha.Registrar(ex.InnerException ?? ex); V.Dizer(ex.Message, true); }
            catch (Exception ex) { Falha.Registrar(ex); V.Dizer("Não deu para salvar neste lugar.", true); }
        }

        /// <summary>Uma gravação: ouvir, quando foi, duração, salvar e apagar. Tocando, a barra de tempo aparece embaixo.</summary>
        sealed class Linha : ContentControl
        {
            public Gravacao G { get; }
            readonly Button _ouvir;
            readonly TextBlock _dura;
            readonly BarraDeTempo _barra = new() { Margin = new Thickness(4, 4, 8, 2), Visibility = Visibility.Collapsed };
            readonly RecorderCard _c;

            public Linha(RecorderCard c, Gravacao g)
            {
                _c = c; G = g; Focusable = false; Kit.Estilo(this, "LinhaGravacao");
                _ouvir = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Tocar, 13), "Ouvir", () => c.Ouvir(this)); _ouvir.Margin = new Thickness(-6, 0, 8, 0);
                var nome = new TextBlock { Text = Quando(g.Quando), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                _dura = Kit.Fixos(Peca.Fraco(Kit.Relogio(g.Segundos))); _dura.VerticalAlignment = VerticalAlignment.Center; _dura.Margin = new Thickness(8, 0, 6, 0);
                Button salvar = null; salvar = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Salvar, 13), "Salvar em WAV, MP3 ou MIDI", () => c.Salvar(salvar, g));
                var t = Kit.Colunas("Auto", "*", "Auto", "Auto", "Auto");
                int i = 0; foreach (var el in new UIElement[] { _ouvir, nome, _dura, salvar, Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Lixeira, 13), "Apagar", () => c.Apagar(this)) }) t.Children.Add(Kit.Em(el, i++));
                _barra.Ir += s => _c.V.Motor.Reprodutor?.Ir(s);
                Content = new StackPanel { Children = { t, _barra } };
            }

            static string Quando(DateTime d)
            {
                int dias = (DateTime.Today - d.Date).Days;
                return (dias switch { 0 => "Hoje", 1 => "Ontem", _ => d.ToString(d.Year == DateTime.Today.Year ? "dd/MM" : "dd/MM/yyyy") }) + " às " + d.ToString("HH:mm");
            }

            public void Abrir() { _ouvir.Content = Kit.Glifo(Icone.Parar, 13); _ouvir.ToolTip = "Parar"; _barra.Visibility = Visibility.Visible; _barra.Andar(0, G.Segundos); }
            public void Fechar() { if (_barra.Visibility != Visibility.Visible) return; _ouvir.Content = Kit.Glifo(Icone.Tocar, 13); _ouvir.ToolTip = "Ouvir"; _barra.Visibility = Visibility.Collapsed; _dura.Text = Kit.Relogio(G.Segundos); }
            public void Andar(Reprodutor r) { _barra.Andar(r.Posicao, G.Segundos); _dura.Text = Kit.Relogio(_barra.Ponto); }
        }
    }
}
