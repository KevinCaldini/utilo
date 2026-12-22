using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    // =========================================================== Mídia Tocando

    /// <summary>
    /// O que está tocando agora (Spotify, navegador, player do Windows...), lido do controle de mídia do sistema
    /// (o mesmo do painel de volume). Capa pequena, título, artista e uma barra fina de progresso. Some sozinho quando
    /// nada está tocando (na prévia mostra um exemplo). Só consulta o sistema enquanto a Tela de Descanso está aberta.
    /// </summary>
    sealed class MidiaWidget : IMesaWidget, IMesaPausavel
    {
        public string Id => "midia";
        public string Nome => "Mídia Tocando";
        public string Glyph => "\uE8D6";
        public string LadoPadrao => "direita";

        int _geracao;
        DispatcherTimer _barra;
        readonly ManualResetEventSlim _livre = new(true);   // fechado: a linha de leitura dorme

        public FrameworkElement Criar(DateTime idleSince, bool preview)
        {
            Parar();
            var host = new StackPanel { Width = 360 };

            var capa = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(8), ClipToBounds = true, Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), VerticalAlignment = VerticalAlignment.Center };
            var nota = new TextBlock { Text = "\uE8D6", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 20, Foreground = Brushes.White, Opacity = 0.75, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            capa.Child = nota;

            var titulo = W.T("", 15, 1, FontWeights.SemiBold); titulo.TextTrimming = TextTrimming.CharacterEllipsis;
            var artista = W.T("", 13, 0.75); artista.TextTrimming = TextTrimming.CharacterEllipsis; artista.Margin = new Thickness(0, 2, 0, 0);
            var track = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(0, 10, 0, 0) };
            var bar = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            track.Child = bar;

            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
            txt.Children.Add(titulo); txt.Children.Add(artista); txt.Children.Add(track);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(capa);
            Grid.SetColumn(txt, 1); g.Children.Add(txt);
            var card = W.Glass(g);
            card.Padding = new Thickness(14, 12, 18, 12);
            host.Children.Add(card);

            Gsmtc.Info atual = null;
            DateTime lido = DateTime.UtcNow;
            string chaveCapa = null;

            void Mostrar(Gsmtc.Info i)
            {
                atual = i; lido = DateTime.UtcNow;
                if (i == null && preview) i = atual = Gsmtc.Info.Exemplo();
                host.Visibility = i == null ? Visibility.Collapsed : Visibility.Visible;
                if (i == null) return;
                titulo.Text = i.Titulo;
                artista.Text = i.Artista ?? "";
                artista.Visibility = string.IsNullOrEmpty(i.Artista) ? Visibility.Collapsed : Visibility.Visible;
                track.Visibility = i.Duracao > TimeSpan.FromSeconds(1) ? Visibility.Visible : Visibility.Collapsed;
                if (i.ChaveCapa != chaveCapa)
                {
                    chaveCapa = i.ChaveCapa;
                    var img = Imagem(i.Capa);
                    capa.Child = img != null ? new Image { Source = img, Stretch = Stretch.UniformToFill } : nota;
                }
                Barra();
            }

            void Barra()
            {
                var i = atual;
                if (i == null || i.Duracao <= TimeSpan.Zero || track.ActualWidth <= 0) return;
                var pos = i.Posicao + (i.Tocando ? DateTime.UtcNow - lido : TimeSpan.Zero);
                bar.Width = track.ActualWidth * Math.Clamp(pos.TotalSeconds / i.Duracao.TotalSeconds, 0, 1);
            }

            host.Visibility = Visibility.Collapsed;
            if (preview) Mostrar(null);
            track.SizeChanged += (_, __) => Barra();
            _barra = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _barra.Tick += (_, __) => Barra();
            _barra.Start();

            // a leitura fica numa linha própria (o sistema responde de forma assíncrona e pode demorar)
            int minha = Interlocked.Increment(ref _geracao);
            bool Parado() => Volatile.Read(ref _geracao) != minha;
            var disp = host.Dispatcher;
            var th = new Thread(() =>
            {
                Gsmtc.Iniciar();
                try
                {
                    while (!Parado())
                    {
                        _livre.Wait();
                        if (Parado()) break;
                        Gsmtc.Info i = null;
                        try { i = Gsmtc.Ler(chaveCapaAtual: Volatile.Read(ref chaveCapa)); }
                        catch (Exception ex) when (ex is COMException or InvalidCastException or EntryPointNotFoundException or DllNotFoundException) { global::Utilo.Addons.Falha.Registrar(ex); }
                        if (Parado()) break;
                        disp.BeginInvoke(new Action(() => { if (!Parado()) Mostrar(i); }));
                        for (int k = 0; k < 10 && !Parado(); k++) Thread.Sleep(100);
                    }
                }
                finally { Gsmtc.Soltar(); }
            }) { IsBackground = true, Name = "Utilo.TelaDeDescanso.Midia" };
            th.SetApartmentState(ApartmentState.MTA);
            th.Start();
            return host;
        }

        public void Pausar(bool pausar)
        {
            if (_barra == null) return;
            if (pausar) { _livre.Reset(); _barra.Stop(); }
            else { _livre.Set(); _barra.Start(); }
        }

        public void Parar()
        {
            Interlocked.Increment(ref _geracao);
            _livre.Set();
            _barra?.Stop(); _barra = null;
        }

        static BitmapSource Imagem(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.DecodePixelWidth = 112;
                b.StreamSource = new MemoryStream(bytes);
                b.EndInit();
                b.Freeze();
                return b;
            }
            catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or IOException) { global::Utilo.Addons.Falha.Registrar(ex); return null; }
        }
    }

    /// <summary>
    /// Leitura direta do GlobalSystemMediaTransportControlsSessionManager pelas interfaces WinRT (sem a projeção
    /// inteira do SDK do Windows, que pesa 25 MB). Chamadas só pela linha de leitura (MTA).
    /// </summary>
    static unsafe class Gsmtc
    {
        public sealed class Info
        {
            public string Titulo, Artista, ChaveCapa;
            public bool Tocando;
            public TimeSpan Posicao, Duracao;
            public byte[] Capa;

            public static Info Exemplo() => new() { Titulo = "Nome da música", Artista = "Artista", Tocando = true, Posicao = TimeSpan.FromSeconds(74), Duracao = TimeSpan.FromSeconds(212), ChaveCapa = "exemplo" };
        }

        static Guid IID_Statics = new("2050c4ee-11a0-57de-aed7-c97c70338245");
        static Guid IID_AsyncInfo = new("00000036-0000-0000-c000-000000000046");
        static Guid IID_IStream = new("0000000c-0000-0000-c000-000000000046");

        [ThreadStatic] static IntPtr _manager;

        public static void Iniciar() => RoInitialize(1); // MTA; já iniciada: tudo bem

        public static void Soltar()
        {
            if (_manager != IntPtr.Zero) { Release(_manager); _manager = IntPtr.Zero; }
        }

        /// <summary>O que toca agora, ou null (nada tocando, pausado ou sessão fechada).</summary>
        public static Info Ler(string chaveCapaAtual)
        {
            if (!Gerente()) return null;

            IntPtr sessao;
            if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(_manager)[6])(_manager, &sessao) < 0 || sessao == IntPtr.Zero) return null;
            try
            {
                // estado: 4 tocando (pausado, parado ou fechado: o widget some)
                int estado = 0;
                IntPtr play;
                if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(sessao)[9])(sessao, &play) >= 0 && play != IntPtr.Zero)
                {
                    ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)V(play)[7])(play, &estado);
                    Release(play);
                }
                if (estado != 4) return null;

                IntPtr opProps;
                if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(sessao)[7])(sessao, &opProps) < 0) return null;
                IntPtr props = Esperar(opProps, 2000);
                if (props == IntPtr.Zero) return null;
                var info = new Info { Tocando = estado == 4 };
                try
                {
                    info.Titulo = Texto(props, 6);
                    info.Artista = Texto(props, 9);
                    if (string.IsNullOrWhiteSpace(info.Artista)) info.Artista = Texto(props, 8);
                    if (string.IsNullOrWhiteSpace(info.Titulo)) return null;
                    info.ChaveCapa = info.Titulo + "\u0001" + info.Artista;
                    if (info.ChaveCapa != chaveCapaAtual)
                    {
                        IntPtr refCapa;
                        if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(props)[15])(props, &refCapa) >= 0 && refCapa != IntPtr.Zero)
                        {
                            try { info.Capa = LerCapa(refCapa); }
                            finally { Release(refCapa); }
                        }
                    }
                }
                finally { Release(props); }

                IntPtr linha;
                if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(sessao)[8])(sessao, &linha) >= 0 && linha != IntPtr.Zero)
                {
                    try
                    {
                        long ini = 0, fim = 0, pos = 0, quando = 0;
                        ((delegate* unmanaged[Stdcall]<IntPtr, long*, int>)V(linha)[6])(linha, &ini);
                        ((delegate* unmanaged[Stdcall]<IntPtr, long*, int>)V(linha)[7])(linha, &fim);
                        ((delegate* unmanaged[Stdcall]<IntPtr, long*, int>)V(linha)[10])(linha, &pos);
                        ((delegate* unmanaged[Stdcall]<IntPtr, long*, int>)V(linha)[11])(linha, &quando);
                        info.Duracao = TimeSpan.FromTicks(Math.Max(0, fim - ini));
                        var p = TimeSpan.FromTicks(Math.Max(0, pos - ini));
                        // a posição vale para o instante em que o app a informou: soma o tempo que passou desde então
                        if (info.Tocando && quando > 0)
                        {
                            var desde = DateTime.UtcNow - DateTime.FromFileTimeUtc(quando);
                            if (desde > TimeSpan.Zero && desde < TimeSpan.FromHours(6)) p += desde;
                        }
                        info.Posicao = info.Duracao > TimeSpan.Zero && p > info.Duracao ? info.Duracao : p;
                    }
                    finally { Release(linha); }
                }
                return info;
            }
            finally { Release(sessao); }
        }

        /// <summary>Uma sessão de mídia do Windows: o app (AUMID), o estado (4 = tocando) e o tipo (0 ?, 1 música, 2 vídeo).</summary>
        public readonly record struct Sessao(string App, int Estado, int Tipo);

        /// <summary>
        /// TODAS as sessões de mídia abertas (GetSessions), não só a "atual": um Spotify pausado pode ser a atual enquanto
        /// uma aba do navegador toca vídeo. Leitura síncrona e barata (sem as propriedades assíncronas nem a capa).
        /// Cada referência COM é solta na hora.
        /// </summary>
        public static System.Collections.Generic.List<Sessao> Sessoes()
        {
            var lista = new System.Collections.Generic.List<Sessao>();
            if (!Gerente()) return lista;
            IntPtr vetor;
            // IGlobalSystemMediaTransportControlsSessionManager::GetSessions (slot 7) -> IVectorView<Session>
            if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(_manager)[7])(_manager, &vetor) < 0 || vetor == IntPtr.Zero) return lista;
            try
            {
                uint n = 0;
                ((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)V(vetor)[7])(vetor, &n); // get_Size
                for (uint i = 0; i < n && i < 32; i++)
                {
                    IntPtr sessao;
                    if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)V(vetor)[6])(vetor, i, &sessao) < 0 || sessao == IntPtr.Zero) continue; // GetAt
                    try
                    {
                        string app = Texto(sessao, 6); // SourceAppUserModelId
                        int estado = 0, tipo = 0;
                        IntPtr play;
                        if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(sessao)[9])(sessao, &play) >= 0 && play != IntPtr.Zero)
                        {
                            try
                            {
                                ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)V(play)[7])(play, &estado); // PlaybackStatus
                                IntPtr refTipo; // PlaybackType: IReference<MediaPlaybackType> (pode vir nulo)
                                if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(play)[8])(play, &refTipo) >= 0 && refTipo != IntPtr.Zero)
                                {
                                    try { ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)V(refTipo)[6])(refTipo, &tipo); }
                                    finally { Release(refTipo); }
                                }
                            }
                            finally { Release(play); }
                        }
                        lista.Add(new Sessao(app ?? "", estado, tipo));
                    }
                    finally { Release(sessao); }
                }
            }
            finally { Release(vetor); }
            return lista;
        }

        /// <summary>Pega (uma vez por linha) o gerente de sessões de mídia do Windows.</summary>
        static bool Gerente()
        {
            if (_manager != IntPtr.Zero) return true;
            IntPtr statics = Fabrica("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager", ref IID_Statics);
            if (statics == IntPtr.Zero) return false;
            try
            {
                IntPtr op;
                if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(statics)[6])(statics, &op) < 0) return false;
                _manager = Esperar(op, 3000);
            }
            finally { Release(statics); }
            return _manager != IntPtr.Zero;
        }

        static byte[] LerCapa(IntPtr refCapa)
        {
            IntPtr op;
            if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(refCapa)[6])(refCapa, &op) < 0) return null;
            IntPtr stream = Esperar(op, 2000);
            if (stream == IntPtr.Zero) return null;
            try
            {
                if (CreateStreamOverRandomAccessStream(stream, ref IID_IStream, out var ist) < 0 || ist == IntPtr.Zero) return null;
                try
                {
                    var ms = new MemoryStream();
                    var buf = new byte[64 * 1024];
                    fixed (byte* b = buf)
                    {
                        while (ms.Length < 8 * 1024 * 1024)
                        {
                            uint lidos = 0;
                            // IStream::Read (slot 3)
                            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte*, uint, uint*, int>)V(ist)[3])(ist, b, (uint)buf.Length, &lidos);
                            if (hr < 0 || lidos == 0) break;
                            ms.Write(buf, 0, (int)lidos);
                        }
                    }
                    return ms.Length > 0 ? ms.ToArray() : null;
                }
                finally { Release(ist); }
            }
            finally { Release(stream); }
        }

        /// <summary>Espera uma operação assíncrona do WinRT terminar e devolve o resultado (ou zero).</summary>
        static IntPtr Esperar(IntPtr op, int ms)
        {
            if (op == IntPtr.Zero) return IntPtr.Zero;
            try
            {
                IntPtr info;
                Guid iid = IID_AsyncInfo;
                if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)V(op)[0])(op, &iid, &info) < 0) return IntPtr.Zero;
                try
                {
                    int status = 0;
                    var fimEm = Environment.TickCount64 + ms;
                    while (true)
                    {
                        if (((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)V(info)[7])(info, &status) < 0) return IntPtr.Zero;
                        if (status != 0) break;
                        if (Environment.TickCount64 > fimEm)
                        {
                            ((delegate* unmanaged[Stdcall]<IntPtr, int>)V(info)[9])(info); // Cancel
                            return IntPtr.Zero;
                        }
                        Thread.Sleep(10);
                    }
                    if (status != 1) return IntPtr.Zero; // cancelada ou com erro
                    IntPtr res;
                    // IAsyncOperation<T>::GetResults (slot 8)
                    if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(op)[8])(op, &res) < 0) return IntPtr.Zero;
                    return res;
                }
                finally { Release(info); }
            }
            finally { Release(op); }
        }

        static string Texto(IntPtr obj, int slot)
        {
            IntPtr h;
            if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)V(obj)[slot])(obj, &h) < 0 || h == IntPtr.Zero) return null;
            try
            {
                uint len;
                char* p = WindowsGetStringRawBuffer(h, &len);
                return p == null ? null : new string(p, 0, (int)len);
            }
            finally { WindowsDeleteString(h); }
        }

        static IntPtr Fabrica(string classe, ref Guid iid)
        {
            if (WindowsCreateString(classe, classe.Length, out var h) < 0) return IntPtr.Zero;
            try { return RoGetActivationFactory(h, ref iid, out var f) < 0 ? IntPtr.Zero : f; }
            finally { WindowsDeleteString(h); }
        }

        static void** V(IntPtr p) => *(void***)p;
        static void Release(IntPtr p) { if (p != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, uint>)V(p)[2])(p); }

        [DllImport("combase.dll")] static extern int RoInitialize(int type);
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int len, out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [DllImport("combase.dll")] static extern char* WindowsGetStringRawBuffer(IntPtr h, uint* len);
        [DllImport("shcore.dll")] static extern int CreateStreamOverRandomAccessStream(IntPtr randomAccessStream, ref Guid riid, out IntPtr stream);
    }
}
