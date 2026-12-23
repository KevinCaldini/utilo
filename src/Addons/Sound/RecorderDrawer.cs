using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NAudio.Wave;

namespace Utilo.Addons.Sound
{
    /// <summary>Gravador: gaveta que entra pela direita. Escolhe o que gravar, WAV ou MP3, e lista as últimas gravações.</summary>
    sealed class RecorderDrawer : Border
    {
        const double Largo = 316;
        readonly SoundView _v;
        readonly TextBlock _tempo = new() { Text = "0:00", FontSize = 34, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), HorizontalAlignment = HorizontalAlignment.Center };
        readonly TextBlock _aviso;
        readonly BarrasDeNivel _nivel = new(true) { Height = 14, Margin = new Thickness(0, 8, 0, 12) };
        readonly Button _gravar, _pausar, _parar, _fontes;
        readonly RadioButton _wav, _mp3;
        readonly StackPanel _lista = new();
        readonly TranslateTransform _t = new(Largo, 0);
        bool _aberta, _fechando;
        int _pedido;

        public event Action Fechou;
        static string Pasta => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Utilo Sound");

        public RecorderDrawer(SoundView v)
        {
            _v = v;
            Width = Largo; HorizontalAlignment = HorizontalAlignment.Right; Visibility = Visibility.Collapsed;
            Cores.Pintar(this, BackgroundProperty, Tokens.SuperficieSolida); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            BorderThickness = new Thickness(1, 1, 0, 0); CornerRadius = new CornerRadius(8, 0, 0, 0);
            RenderTransform = _t;

            var g = new Grid();
            for (int i = 0; i < 3; i++) g.RowDefinitions.Add(new RowDefinition { Height = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

            var topo = Kit.Colunas("*", "Auto"); topo.Margin = new Thickness(16, 10, 10, 4);
            topo.Children.Add(new TextBlock { Text = "Gravador", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            topo.Children.Add(Kit.Em(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 11), "Fechar", () => { Mostrar(false); Fechou?.Invoke(); }), 1));
            g.Children.Add(topo);

            var p = new StackPanel { Margin = new Thickness(12, 0, 12, 0) };
            var cartao = Kit.Estilo(new Border(), "Card");
            var c = new StackPanel(); cartao.Child = c;
            c.Children.Add(_tempo); c.Children.Add(_nivel);
            _gravar = Kit.Botao("AccentPill", "Gravar", null, Gravar);
            _gravar.Content = Kit.Meio("Gravar"); _gravar.Height = 34;
            _pausar = Kit.Botao("Pill", "x", null, Pausar); _pausar.Content = Kit.Meio("Pausar"); _pausar.Height = 34; _pausar.Margin = new Thickness(0, 0, 6, 0);
            _parar = Kit.Botao("AccentPill", "x", null, Parar); _parar.Content = Kit.Meio("Parar"); _parar.Height = 34;
            var botoes = Kit.Colunas("*", "*");
            Grid.SetColumnSpan(_gravar, 2);
            botoes.Children.Add(_gravar); botoes.Children.Add(_pausar); botoes.Children.Add(Kit.Em(_parar, 1));
            c.Children.Add(botoes);
            _aviso = Kit.Texto("", "Aviso"); _aviso.Tag = "atencao"; _aviso.TextWrapping = TextWrapping.Wrap; _aviso.Margin = new Thickness(0, 8, 0, 0); _aviso.Visibility = Visibility.Collapsed;
            c.Children.Add(_aviso);

            var escolha = Kit.Colunas("*", "Auto", "Auto"); escolha.Margin = new Thickness(0, 12, 0, 0);
            _fontes = Kit.Botao("Caixa", "x", "O que gravar", () => Suspensa.Abrir(_fontes, 250, s =>
            {
                foreach (var t in new[] { TipoCanal.Entrada, TipoCanal.Virtual })
                {
                    var ativos = Store.Mesa.De(t).Where(f => f.TemFonte || Store.Mesa.Gravar.Contains(f.Id)).ToList();
                    if (ativos.Count > 0) s.Titulo(Pagina.Rotulo(t).Nome);
                    foreach (var f in ativos) s.Marcar(f.Id, _v.NomeDe(f), Store.Mesa.Gravar.Contains(f.Id), sim =>
                    {
                        Store.Mesa.Gravar.Remove(f.Id);
                        if (sim) Store.Mesa.Gravar.Add(f.Id);
                        _v.Mudou(); Atualizar();
                    });
                }
            }));
            _fontes.Margin = new Thickness(0, 0, 6, 0); _fontes.Height = 28;
            RadioButton Formato(string nome, string id)
            {
                var r = Kit.Estilo(new RadioButton { Content = nome, GroupName = "Utilo.Sound.Formato", IsChecked = Store.Mesa.FormatoGravacao == id }, "Chip");
                r.Click += (_, __) => { Store.Mesa.FormatoGravacao = id; Store.Touch(); };
                return r;
            }
            _wav = Formato("WAV", "wav"); _mp3 = Formato("MP3", "mp3"); _wav.Margin = new Thickness(0, 0, 4, 0); _mp3.Margin = new Thickness(0);
            escolha.Children.Add(_fontes); escolha.Children.Add(Kit.Em(_wav, 1)); escolha.Children.Add(Kit.Em(_mp3, 2));
            c.Children.Add(escolha);
            p.Children.Add(cartao);
            var tit = Kit.Colunas("*", "Auto"); tit.Margin = new Thickness(4, 6, 0, 6);
            var nome = Kit.Texto("Gravações", "Section"); nome.Margin = new Thickness(0); nome.VerticalAlignment = VerticalAlignment.Center;
            tit.Children.Add(nome);
            tit.Children.Add(Kit.Em(Kit.Botao("BotaoIcone", Icone.Pasta, "Abrir a pasta", () => { Directory.CreateDirectory(Pasta); Externo.Abrir(Pasta); }), 1));
            p.Children.Add(tit);
            g.Children.Add(Kit.Em(p, 0, 1));

            _lista.Margin = new Thickness(12, 0, 12, 0);
            g.Children.Add(Kit.Em(Kit.Estilo(new ScrollViewer { Content = _lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }, "OverlayScroll"), 0, 2));
            Child = g;
            Motor.GravacaoParou += ParouSozinha;
            Atualizar();
        }

        public void Soltar() => Motor.GravacaoParou -= ParouSozinha;

        public void Mostrar(bool sim)
        {
            if (sim == _aberta) return;
            _aberta = sim;
            Suspensa.Fechar();
            if (sim) { Visibility = Visibility.Visible; Atualizar(); Listar(); }
            var a = new DoubleAnimation(sim ? 0 : Largo, TimeSpan.FromMilliseconds(sim ? Tokens.Abrir : Tokens.Fechar)) { EasingFunction = new CubicEase { EasingMode = sim ? EasingMode.EaseOut : EasingMode.EaseIn } };
            if (!sim) a.Completed += (_, __) => { if (!_aberta) Visibility = Visibility.Collapsed; };
            _t.BeginAnimation(TranslateTransform.XProperty, a);
        }

        public void Quadro(double dt)
        {
            if (!_aberta) return;
            var l = Motor.NivelGravacao.Ler();
            bool g = Motor.Gravando && !Motor.GravacaoPausada;
            _nivel.Quadro(dt, g ? Kit.Altura(l.PicoE) : 0, g ? Kit.Altura(l.PicoD) : 0);
            if (!Motor.Gravando) return;
            var t = MiniPlayer.Relogio(Motor.SegundosGravados);
            if (_tempo.Text != t) _tempo.Text = t;
        }

        public void Atualizar()
        {
            bool g = Motor.Gravando;
            _gravar.Visibility = g || _fechando ? Visibility.Collapsed : Visibility.Visible;
            _pausar.Visibility = _parar.Visibility = g ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)_pausar.Content).Text = Motor.GravacaoPausada ? "Continuar" : "Pausar";
            _wav.IsEnabled = _mp3.IsEnabled = !g;
            var f = Store.Mesa.Gravar;
            _fontes.Content = new TextBlock { Text = f.Count == 0 ? "Escolher o que gravar" : string.Join(", ", f.OrderBy(x => x.StartsWith("EV")).ThenBy(x => x.Length).ThenBy(x => x)), TextTrimming = TextTrimming.CharacterEllipsis };
        }

        void Avisar(string t) { _aviso.Text = t ?? ""; _aviso.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible; }

        // ---------------- gravar ----------------

        void Gravar()
        {
            if (Store.Mesa.Gravar.Count == 0) { Avisar("Escolha o que gravar."); return; }
            Avisar(null);
            _tempo.Text = "0:00";
            string nome = "Gravação " + DateTime.Now.ToString("dd-MM-yyyy HH'h'mm'min'ss");
            Motor.Gravar(Path.Combine(Pasta, nome + ".wav"));
            _arquivo = Path.Combine(Pasta, nome + ".wav");
            Atualizar();
        }

        string _arquivo;

        void Pausar() { Motor.PausarGravacao(!Motor.GravacaoPausada); Atualizar(); }

        void Parar()
        {
            _fechando = true;
            var a = _arquivo;
            Motor.PararGravacao(() => Pronta(a));
            Atualizar();
        }

        /// <summary>O arquivo está fechado: converte para MP3 se foi pedido (o WAV só sai depois que o MP3 ficou pronto).</summary>
        async void Pronta(string wav)
        {
            _fechando = false;
            Atualizar();
            if (Store.Mesa.FormatoGravacao == "mp3" && File.Exists(wav))
            {
                bool ok = await Task.Run(() =>
                {
                    string mp3 = Path.ChangeExtension(wav, ".mp3");
                    try
                    {
                        using (var r = new WaveFileReader(wav)) MediaFoundationEncoder.EncodeToMp3(r, mp3, 256000);
                        File.Delete(wav);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        // Windows sem os codecs de mídia (edições N): fica o WAV, que está inteiro
                        Falha.Registrar(ex);
                        try { File.Delete(mp3); } catch (IOException e2) { Falha.Registrar(e2); }
                        return false;
                    }
                });
                if (!ok) Avisar("Não deu para converter para MP3. A gravação ficou em WAV.");
            }
            Listar();
        }

        void ParouSozinha(string arquivo, string erro)
        {
            Avisar(erro == "lotou" ? "A gravação chegou ao tamanho máximo de um WAV e foi guardada." : "A gravação parou: não deu para escrever no disco.");
            Pronta(arquivo);
        }

        // ---------------- gravações guardadas ----------------

        void Listar()
        {
            int n = ++_pedido;
            Task.Run(() =>
            {
                try
                {
                    var d = new DirectoryInfo(Pasta);
                    if (!d.Exists) return new List<FileInfo>();
                    return d.GetFiles().Where(f => f.Extension is ".wav" or ".mp3").OrderByDescending(f => f.LastWriteTimeUtc).Take(20).ToList();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); return new List<FileInfo>(); }
            }).ContinueWith(t => Dispatcher.BeginInvoke(() => { if (n == _pedido) Encher(t.Result); }));
        }

        void Encher(List<FileInfo> fs)
        {
            _lista.Children.Clear();
            foreach (var f in fs)
            {
                if (Motor.Gravando && f.FullName == _arquivo) continue;
                var g = Kit.Colunas("*", "Auto");
                var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                t.Children.Add(new TextBlock { Text = Path.GetFileNameWithoutExtension(f.Name), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = f.Name });
                t.Children.Add(new TextBlock { Text = f.Extension[1..].ToUpperInvariant() + "  •  " + Tamanho(f.Length), FontSize = 11, Opacity = 0.7 });
                g.Children.Add(t);
                string c = f.FullName;
                g.Children.Add(Kit.Em(Kit.Fila(
                    Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Tocar, 12), "Ouvir", () => Externo.Abrir(c)),
                    Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Pasta, 13), "Mostrar na pasta", () => Externo.Abrir("explorer.exe", "/select,\"" + c + "\"")),
                    Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Lixeira, 13), "Mover para a Lixeira", () => Apagar(c))), 1));
                _lista.Children.Add(Kit.Estilo(new ContentControl { Content = g }, "LinhaGravacao"));
            }
        }

        static string Tamanho(long b) => b < 1 << 20 ? Math.Max(1, b >> 10) + " KB" : (b / 1048576.0).ToString("0.0", RotaryDial.PtBr) + " MB";

        void Apagar(string arquivo) => Task.Run(() =>
        {
            // para a Lixeira, sem perguntar (dá para desfazer lá); falha vira aviso na lista que continua igual
            var op = new SHFILEOPSTRUCT { wFunc = 3, pFrom = arquivo + "\0\0", fFlags = 0x40 | 0x10 | 0x400 | 0x4 };
            int r = SHFileOperationW(ref op);
            if (r != 0) Shell.Log("som: apagar gravação devolveu " + r);
        }).ContinueWith(_ => Dispatcher.BeginInvoke(Listar));

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd; public uint wFunc; public string pFrom, pTo; public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref SHFILEOPSTRUCT op);
    }
}
