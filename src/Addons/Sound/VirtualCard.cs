using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Sound
{
    /// <summary>Entrada Virtual (EV1, EV2...): som de um programa, de um arquivo de áudio ou de um cabo virtual, com equalizador.</summary>
    sealed class CartaoVirtual : Cartao
    {
        readonly RotaryDial _ganho, _graves, _medios, _agudos;
        readonly ToggleButton _mono, _solo, _mudo;
        ToggleButton _repetir;
        Button _taxa;
        readonly Button _tocar;
        readonly TextBlock _tempo = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(10, 0, 12, 1), MinWidth = 72 };
        readonly StackPanel _toca;
        readonly BotaoUtiloSound _som;

        public CartaoVirtual(SoundView v, Canal c) : base(v, c)
        {
            _ganho = DialGanho(150);
            RotaryDial Banda(double tam, Action<double> m) => Dial(tam, -Canal.EqMax, Canal.EqMax, RotaryDial.Liquido.Azul, 0.5, Sinal, null, m);
            _medios = Banda(76, x => C.Medios = x); _graves = Banda(56, x => C.Graves = x); _agudos = Banda(56, x => C.Agudos = x);
            _mono = Alternar("Mono", s => C.Mono = s);
            _solo = Alternar("Solo", s => C.Solo = s);
            _mudo = Alternar("Mudo", s => C.Mudo = s);

            var eq = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            eq.Children.Add(ComRotulo(_medios, "Médios"));
            var g = ComRotulo(_graves, "Graves"); g.Margin = new Thickness(0, 0, 6, 0);
            var baixo = Kit.Fila(g, ComRotulo(_agudos, "Agudos")); baixo.Margin = new Thickness(0, 2, 0, 0); baixo.HorizontalAlignment = HorizontalAlignment.Center;
            eq.Children.Add(baixo);

            var corpo = Kit.Colunas("Auto", "*", "84");
            corpo.Height = 172; corpo.Margin = new Thickness(0, 2, 0, 6);
            corpo.Children.Add(_ganho);
            corpo.Children.Add(Kit.Em(eq, 1));
            corpo.Children.Add(Kit.Em(Pilha(_mono, _solo, _mudo), 2));

            _som = new BotaoUtiloSound(this);
            _tocar = Kit.Botao("BotaoSeta", Icone.Tocar, "Tocar", () => V.Tocar(C, !C.Tocando));
            _tocar.Width = 38; _tocar.Height = 34; _tocar.Margin = new Thickness(0);
            _toca = Kit.Fila(_tocar, _tempo);
            var pe = Kit.Colunas("Auto", "*");
            pe.Children.Add(_toca); pe.Children.Add(Kit.Em(_som, 1));

            var tudo = new StackPanel();
            tudo.Children.Add(Cabecalho); tudo.Children.Add(corpo); tudo.Children.Add(pe);
            Content = tudo;

            AllowDrop = true;
            DragEnter += Arrastando; DragOver += Arrastando;
            DragLeave += (_, __) => Tag = null;
            Drop += (_, e) =>
            {
                Tag = null; e.Handled = true;
                var a = Audio(e);
                if (a != null) Carregar(a);
                else if (e.Data.GetDataPresent(DataFormats.FileDrop)) Recado("Só áudio: mp3, wav, flac, ogg ou m4a");
            };
            Atualizar();
        }

        protected override UIElement[] Extras()
        {
            _taxa = Kit.Botao("Caixa", "", "Taxa de amostragem", () => Suspensa.Abrir(_taxa, 130, s =>
            {
                foreach (var t in new[] { 44100, 48000 }) s.Item(TextoTaxa(t), C.Taxa == t, () => { C.Taxa = t; Mudou(); V.Sincronizar(null); });
            }));
            _taxa.Height = 28; _taxa.Margin = new Thickness(0, 0, 4, 0);
            _repetir = Kit.Chave("ChaveIcone", Kit.Glifo(Icone.Repetir), "Repetir", s => { C.Repetir = s; Mudou(); V.Sincronizar(this); });
            return new UIElement[] { _taxa, Kit.Botao("BotaoIcone", Icone.Abrir, "Escolher arquivo de áudio", EscolherArquivo), _repetir };
        }

        static string TextoTaxa(int t) => t == 44100 ? "44,1 kHz" : "48 kHz";

        // ---------------- arquivo ----------------

        static string Audio(DragEventArgs e) => (e.Data.GetData(DataFormats.FileDrop) as string[])?.FirstOrDefault(FonteArquivo.Aceita);

        void Arrastando(object s, DragEventArgs e)
        {
            bool ok = Audio(e) != null;
            e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            Tag = ok ? "soltar" : null;
            e.Handled = true;
        }

        void EscolherArquivo()
        {
            var f = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Escolher áudio para " + C.Id,
                Filter = "Áudio (mp3, wav, flac, ogg, m4a)|" + string.Join(";", FonteArquivo.Extensoes.Select(x => "*" + x)),
                CheckFileExists = true,
            };
            if (V.Dialogo(f) != true) return;
            // o nome pode ser digitado à mão na caixa do Windows, fora do filtro
            if (FonteArquivo.Aceita(f.FileName)) Carregar(f.FileName); else Recado("Só áudio: mp3, wav, flac, ogg ou m4a");
        }

        void Carregar(string arquivo)
        {
            C.Fonte = FonteVirtual.Arquivo; C.Arquivo = arquivo;
            C.Medidor.Posicao = C.Medidor.Duracao = 0;
            C.Medidor.Mudar(Sound.Situacao.Parado);
            V.Tocar(C, true);
        }

        // ---------------- de onde vem o som ----------------

        protected override void EscolherOrigem(FrameworkElement alvo) => Suspensa.Abrir(alvo, 300, s =>
        {
            Montar(s, null);
            // perguntar ao Windows quem está com som aberto pode demorar: a lista abre na hora e completa em seguida
            Task.Run(() => { try { return Catalogo.Programas(); } catch (Exception ex) { Falha.Registrar(ex); return new(); } })
                .ContinueWith(t => Dispatcher.BeginInvoke(() => { if (s.Aberta) { s.Limpar(); Montar(s, t.Result); } }));
        });

        void Montar(Suspensa s, System.Collections.Generic.List<Programa> programas)
        {
            s.Titulo("Programas com som");
            if (programas == null) s.Nota("Procurando…");
            else if (programas.Count == 0) s.Nota("Nenhum programa com som aberto agora.");
            else foreach (var p in programas)
                s.Item(p.Nome, C.Fonte == FonteVirtual.Programa && string.Equals(C.Programa, p.Exe, StringComparison.OrdinalIgnoreCase), () => Usar(() =>
                {
                    C.Fonte = FonteVirtual.Programa; C.Programa = p.Exe; C.ProgramaNome = p.Nome;
                }), null, IconeDe(p.Caminho));
            if (Motor.Catalogo.Cabos.Any(c => c.Saida != null))
            {
                s.Titulo("Cabos virtuais");
                foreach (var c in Motor.Catalogo.Cabos.Where(c => c.Saida != null))
                    s.Item(c.Nome, C.Fonte == FonteVirtual.Cabo && C.AparelhoId == c.Saida.Id, () => Usar(() =>
                    {
                        C.Fonte = FonteVirtual.Cabo; C.AparelhoId = c.Saida.Id; C.AparelhoNome = c.Saida.Nome;
                    }), null, Kit.Glifo(Icone.Cabo, 15));
            }
            s.Titulo("Arquivo");
            if (C.Arquivo != null) s.Item(Path.GetFileName(C.Arquivo), C.Fonte == FonteVirtual.Arquivo, () => Usar(() => C.Fonte = FonteVirtual.Arquivo), null, Kit.Glifo(Icone.Virtual, 15));
            s.Item("Escolher arquivo…", false, EscolherArquivo, null, Kit.Glifo(Icone.Abrir, 15));
            if (C.Fonte != FonteVirtual.Nenhuma) s.Item("Nenhum", false, () => Usar(() => C.Fonte = FonteVirtual.Nenhuma), null, Kit.Glifo(Icone.Nada, 15));
        }

        void Usar(Action troca)
        {
            C.Tocando = false;
            troca();
            C.Medidor.Mudar(Sound.Situacao.Parado);
            Mudou(); V.Sincronizar(null);
        }

        static FrameworkElement IconeDe(string caminho)
        {
            try
            {
                if (caminho != null && System.Drawing.Icon.ExtractAssociatedIcon(caminho) is { } i)
                    using (i)
                    {
                        var img = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                        img.Freeze();
                        var x = new Image { Source = img, Width = 16, Height = 16 };
                        RenderOptions.SetBitmapScalingMode(x, BitmapScalingMode.HighQuality);
                        return x;
                    }
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or System.Runtime.InteropServices.ExternalException) { Falha.Registrar(ex); }
            return Kit.Glifo(Icone.Programas, 15);
        }

        // ---------------- estado ----------------

        protected override string Nome() => C.Fonte switch
        {
            FonteVirtual.Programa => C.ProgramaNome ?? C.Programa,
            FonteVirtual.Arquivo => C.Arquivo == null ? null : Path.GetFileName(C.Arquivo),
            FonteVirtual.Cabo => Motor.Catalogo.Todos.FirstOrDefault(a => a.Id == C.AparelhoId)?.Cabo ?? C.AparelhoNome,
            _ => null,
        };

        protected override (string, bool) Situacao() => C.Medidor.Situacao switch
        {
            Sound.Situacao.Ativo when C.Medidor.Detalhe == "repetido" => ("Já toca neste aparelho de saída", false),
            Sound.Situacao.Aguardando => ("Esperando o programa abrir", false),
            Sound.Situacao.Desconectado => ("Desconectado", true),
            Sound.Situacao.SemFonte when C.Fonte == FonteVirtual.Arquivo => ("Arquivo não encontrado", true),
            Sound.Situacao.Erro => (C.Fonte == FonteVirtual.Arquivo ? "Não deu para ler este arquivo" : "O Windows não liberou este som", true),
            _ => (null, false),
        };

        public override void Atualizar()
        {
            base.Atualizar();
            _ganho.Valor = C.Ganho; _graves.Valor = C.Graves; _medios.Valor = C.Medios; _agudos.Valor = C.Agudos;
            _mono.IsChecked = C.Mono; _solo.IsChecked = C.Solo; _mudo.IsChecked = C.Mudo;
            _repetir.IsChecked = C.Repetir;
            _taxa.Content = TextoTaxa(C.Taxa);
            _som.Atualizar();
            _toca.Visibility = C.Fonte == FonteVirtual.Arquivo && C.Arquivo != null ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)_tocar.Content).Text = C.Tocando ? Icone.Pausar : Icone.Tocar;
            _tocar.ToolTip = C.Tocando ? "Pausar" : "Tocar";
            Tempo();
        }

        void Tempo()
        {
            if (_toca.Visibility != Visibility.Visible) return;
            var t = Relogio(C.Medidor.Posicao) + (C.Medidor.Duracao > 0 ? " / " + Relogio(C.Medidor.Duracao) : "");
            if (_tempo.Text != t) _tempo.Text = t;
        }

        internal static string Relogio(double s)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, s));
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
        }

        public override void Segundo() { base.Segundo(); Tempo(); }

        public override void Quadro(double dt)
        {
            var l = C.Medidor.Ler();
            _ganho.Alimentar(Kit.Altura(Math.Max(l.PicoE, l.PicoD)));
            _ganho.Quadro(dt); _graves.Quadro(dt); _medios.Quadro(dt); _agudos.Quadro(dt);
        }
    }
}
