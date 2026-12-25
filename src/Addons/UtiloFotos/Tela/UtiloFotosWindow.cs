using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// As duas janelas com a mesma tela dentro: a acoplada, que sobe no meio da barra de tarefas, e a solta, com botão próprio na barra. Nenhuma
    /// existe antes do primeiro uso. O tamanho não se arrasta: é sempre uma parte da área de trabalho do monitor em que ela está.
    /// </summary>
    sealed class UtiloFotosWindow
    {
        const double Largura = 0.76, Altura = 0.96;     // da área de trabalho do monitor; o que sobra na altura fica metade em cima, metade embaixo
        Janela _acoplada, _solta;
        UtiloFotosView _v;
        bool _encerrando;

        /// <summary>
        /// Cantos de 8 px, o tom do Mica e sombra nenhuma. O Windows não oferece os três juntos (o canto de 8 px dele traz a sombra pesada, que
        /// aparece na barra de tarefas), então a janela não usa a moldura dele: o fundo vem do <see cref="MicaProprio"/>.
        /// </summary>
        sealed class Janela : PanelWindow
        {
            readonly NaBarraDeTarefas _barra; readonly bool _livre;
            MicaProprio.Pronto _mica; ImageBrush _pincel; bool _claro, _pedindo, _denovo, _respondeu;
            readonly DispatcherTimer _parou = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
            /// <summary>Passou para um monitor de outra escala.</summary>
            public Action MudouEscala;

            public Janela(bool solta) : base(solta, semMoldura: true)
            {
                _livre = solta;
                // escondida até o papel de parede ter sido lido e o que está aberto ter sido desenhado
                Pronta = () => _respondeu && (Body as UtiloFotosView)?.Pronta != false;
                _parou.Tick += (_, __) => { _parou.Stop(); Pedir(); };
                IsVisibleChanged += (_, __) => { if (IsVisible) Pedir(); else _parou.Stop(); };
                // subindo da barra a janela muda de lugar a cada quadro, e o fundo não precisa ir junto; arrastada, ele acompanha
                LocationChanged += (_, __) => { if (!IsVisible) return; if (_livre) Acompanhar(); _parou.Stop(); _parou.Start(); }; SizeChanged += (_, __) => Acompanhar();
                SourceInitialized += (_, __) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool t) =>
                {
                    // papel de parede ou transparência trocados nas Configurações do Windows; monitor ligado, desligado ou com outra resolução
                    if (msg is 0x001A /*WM_SETTINGCHANGE*/ or 0x007E /*WM_DISPLAYCHANGE*/ && IsVisible) { _parou.Stop(); _parou.Start(); }
                    return IntPtr.Zero;
                });
                Title = NaBarraDeTarefas.Nome; Centralizado = true;
                _barra = new NaBarraDeTarefas(this);
                Resources[Cores.Marca] = new Action(() => { Cores.Conferir(); Retemar(); });
            }

            protected override Brush Material
            {
                get
                {
                    if (_mica == null) { _pincel = null; return null; }
                    if (_pincel == null || _claro != ThemeKit.Light) { _claro = ThemeKit.Light; _pincel = (ImageBrush)MicaProprio.Atras(_mica, _claro, Lugar()); }
                    return _pincel;
                }
            }
            Rect Lugar() { GetWindowRect(new WindowInteropHelper(this).Handle, out var r); return new Rect(r.L, r.T, Math.Max(1, r.R - r.L), Math.Max(1, r.B - r.T)); }
            void Acompanhar() { if (_pincel == null || WindowState != WindowState.Normal) return; var v = MicaProprio.Pedaco(_mica, Lugar()); if ((v.TopLeft - _pincel.Viewbox.TopLeft).Length > 0.5 || v.Size != _pincel.Viewbox.Size) _pincel.Viewbox = v; }

            /// <summary>Lê o papel de parede fora da linha da interface; se nada mudou, a resposta é a guardada.</summary>
            async void Pedir()
            {
                if (_pedindo) { _denovo = true; return; }
                _pedindo = true;
                try
                {
                    do
                    {
                        _denovo = false; if (WindowState != WindowState.Normal) continue;
                        var l = Lugar(); var p = await MicaProprio.De((int)(l.X + l.Width / 2), (int)(l.Y + l.Height / 2));
                        _respondeu = true; if (p == _mica) { Acompanhar(); continue; }
                        _mica = p; _pincel = null; MudouMaterial();
                    } while (_denovo);
                }
                catch (Exception ex) { Falha.Registrar(ex); }
                finally { _pedindo = false; }
            }

            protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
            {
                base.OnClosing(e);
                if (!e.Cancel) _barra.Dispose();
            }

            // as teclas valem com a janela em foco, onde quer que ele esteja; dentro de uma caixa de texto, só os atalhos com Ctrl e o Esc
            protected override void OnPreviewKeyDown(KeyEventArgs e)
            {
                base.OnPreviewKeyDown(e);
                if (!e.Handled && Body is UtiloFotosView v) e.Handled = v.Tecla(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, e.IsRepeat, Keyboard.FocusedElement is TextBoxBase);
            }

            protected override void OnPreviewKeyUp(KeyEventArgs e)
            {
                base.OnPreviewKeyUp(e);
                if (e.Key == Key.Space && Body is UtiloFotosView v) v.Espaco(false);
            }

            protected override void OnDeactivated(EventArgs e) { base.OnDeactivated(e); if (Body is UtiloFotosView v) v.Espaco(false); }

            protected override void OnDpiChanged(DpiScale antes, DpiScale agora) { base.OnDpiChanged(antes, agora); Dispatcher.BeginInvoke(MudouEscala, DispatcherPriority.Loaded); }

            protected override Color? SolidaPropria => ThemeKit.Light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x20, 0x20, 0x20);

            [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
            [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        }

        public bool Solta => UtiloFotosSettings.Valor.Solta;
        public PanelWindow Atual => Solta ? _solta : _acoplada;

        public void Abrir()
        {
            Cores.Conferir();
            // o papel de parede começa a ser lido já, enquanto a tela é montada: na primeira vez a janela aparece com o tom certo
            if (_v == null) { var c = System.Windows.Forms.Cursor.Position; _ = MicaProprio.De(c.X, c.Y); }
            _v ??= new UtiloFotosView(this);
            var w = Garantir(Solta);
            if (!Solta && w.IsOpen) { w.BringToFront(); return; }
            Mostrar(w);
        }

        Janela Garantir(bool solta)
        {
            var w = solta ? _solta : _acoplada;
            if (w == null)
            {
                w = new Janela(solta);
                if (solta)
                {
                    _solta = w;
                    // Alt+F4 e "Fechar" do botão da barra: esconde como o X, sem destruir a tela
                    w.Closing += (_, e) => { if (_encerrando) return; e.Cancel = true; _v?.FecharJanela(); };
                    w.LocationChanged += (_, __) => GuardarLugar();
                    w.MudouEscala = Redimensionar;
                }
                else
                {
                    _acoplada = w;
                    // clicar numa pasta do Explorador não fecha o painel: é de lá que se arrastam as fotos, com ou sem projeto aberto
                    w.Tolera = h => Classe(h) == "CabinetWClass";
                    w.MudouEscala = () => { };
                }
                w.Hidden += () => _v?.Escondida();
            }
            var outra = solta ? _acoplada : _solta;
            if (outra != null && outra.Body == _v) outra.Body = null;
            if (w.Body != _v) w.Body = _v;
            Fixar(UtiloFotosSettings.Valor.Fixado);
            _v.Janela();
            return w;
        }

        static (double, double) Medida(System.Drawing.Point p)
        {
            var area = System.Windows.Forms.Screen.FromPoint(p).WorkingArea;
            double sc = PanelWindow.Scale(new PanelWindow.POINT { X = p.X, Y = p.Y });
            return (Math.Round(area.Width * Largura / sc), Math.Round(area.Height * Altura / sc));
        }

        void Mostrar(Janela w)
        {
            var s = UtiloFotosSettings.Valor;
            var p = System.Windows.Forms.Cursor.Position;
            // a solta volta para o monitor em que estava, se ele ainda existe
            if (Solta && s.X is int x && s.Y is int y && System.Windows.Forms.Screen.FromPoint(new(x + 80, y + 20)).WorkingArea.Contains(x + 80, y + 20)) p = new(x + 80, y + 20);
            var (largo, alto) = Medida(p);
            _v.Ajustar(largo, alto);
            w.Width = largo; w.Vao = Math.Floor(alto * (1 - Altura) / 2 / Altura);
            if (Solta) w.ShowSolta(s.X, s.Y, alto); else w.ShowSliding(alto);
            _v.Mostrada();
        }

        /// <summary>A janela solta foi arrastada para um monitor de outra escala: a parte dele que ela ocupa é a mesma.</summary>
        void Redimensionar()
        {
            if (_solta is not { IsOpen: true } w || w.Canto is not { } c) return;
            var (largo, alto) = Medida(new(c.X + 80, c.Y + 20));
            if (Math.Abs(w.Width - largo) < 1 && Math.Abs(w.Height - alto) < 1) return;
            w.Width = largo; w.Height = alto;
            _v.Ajustar(largo, alto);
        }

        void GuardarLugar()
        {
            if (_solta?.Canto is not { } c || !_solta.IsOpen || c.X <= -30000) return;
            UtiloFotosSettings.Valor.X = c.X; UtiloFotosSettings.Valor.Y = c.Y;
            UtiloFotosSettings.Touch();
        }

        public void Fixar(bool sim)
        {
            if (_acoplada != null) _acoplada.Fixo = sim;
            if (_solta != null) _solta.Topmost = sim;
        }

        public void AlternarSolta()
        {
            Suspensa.Fechar();
            // as imagens ficam na troca: a tela é a mesma
            _v.Trocando = true;
            try { Atual?.HideNow(); }
            finally { _v.Trocando = false; }
            UtiloFotosSettings.Valor.Solta = !UtiloFotosSettings.Valor.Solta;
            UtiloFotosSettings.Touch();
            Mostrar(Garantir(Solta));
        }

        public void Minimizar() { if (Solta) _solta?.Minimizar(); else _acoplada?.HidePanel(); }
        /// <summary>Some da tela; quem pergunta pelas alterações antes é a <see cref="UtiloFotosView.FecharJanela"/>.</summary>
        public void Fechar() { if (Solta) _solta?.HideNow(); else _acoplada?.HidePanel(); }

        public void Encerrar()
        {
            _encerrando = true;
            _v?.Soltar();
            foreach (var w in new[] { _acoplada, _solta })
                try { w?.HideNow(); w?.Close(); } catch (InvalidOperationException ex) { Falha.Registrar(ex); }
            _acoplada = _solta = null; _v = null;
        }

        static string Classe(IntPtr h) { var s = new StringBuilder(64); return GetClassName(h, s, s.Capacity) > 0 ? s.ToString() : ""; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    }
}
