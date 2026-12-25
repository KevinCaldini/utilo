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

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// As duas janelas com a mesma tela dentro: a acoplada, que sobe no meio da barra de tarefas, e a solta, com botão próprio na barra. Nenhuma
    /// existe antes do primeiro uso. O tamanho não se arrasta: é sempre uma parte da área de trabalho do monitor em que ela está.
    /// </summary>
    sealed class UtiloPdfWindow
    {
        const double Largura = 0.76;     // da área de trabalho do monitor; na altura sobra só o vão da PanelWindow, igual em cima e embaixo
        Janela _acoplada, _solta;
        UtiloPdfView _v;
        bool _encerrando;

        /// <summary>
        /// O Mica do Utilo Sound com os cantos dos painéis da barra (Tokens.Cantos, 4 px), acoplada e solta: o canto de 8 px traz a sombra pesada de
        /// janela, que passa por baixo da barra de tarefas e aparece nela. Nada dentro dela tem sombra.
        /// </summary>
        sealed class Janela : PanelWindow
        {
            readonly NaBarraDeTarefas _barra;
            /// <summary>Passou para um monitor de outra escala.</summary>
            public Action MudouEscala;

            public Janela(bool solta) : base(solta, mica: true, cantos: Tokens.Cantos)
            {
                Title = NaBarraDeTarefas.Nome; Centralizado = true;
                _barra = new NaBarraDeTarefas(this);
                Resources[Cores.Marca] = new Action(() => { Cores.Conferir(); Retemar(); });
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
                if (!e.Handled && Body is UtiloPdfView v) e.Handled = v.Tecla(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, e.IsRepeat, Keyboard.FocusedElement is TextBoxBase);
            }

            protected override void OnPreviewKeyUp(KeyEventArgs e)
            {
                base.OnPreviewKeyUp(e);
                if (e.Key == Key.Space && Body is UtiloPdfView v) v.Espaco(false);
            }

            protected override void OnDeactivated(EventArgs e) { base.OnDeactivated(e); if (Body is UtiloPdfView v) v.Espaco(false); }

            protected override void OnDpiChanged(DpiScale antes, DpiScale agora) { base.OnDpiChanged(antes, agora); Dispatcher.BeginInvoke(MudouEscala, DispatcherPriority.Loaded); }

            protected override Color? SolidaPropria => Cores.NoTema(Tokens.SuperficieSolida);
        }

        public bool Solta => UtiloPdfSettings.Valor.Solta;
        public PanelWindow Atual => Solta ? _solta : _acoplada;

        public void Abrir()
        {
            Cores.Conferir();
            _v ??= new UtiloPdfView(this);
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
                    // sem documento aberto, clicar numa pasta do Explorador não fecha o painel: é de lá que se arrasta o arquivo
                    w.Tolera = h => _v is { EsperandoArquivo: true } && Classe(h) == "CabinetWClass";
                    w.MudouEscala = () => { };
                }
                w.Hidden += () => _v?.Escondida();
            }
            var outra = solta ? _acoplada : _solta;
            if (outra != null && outra.Body == _v) outra.Body = null;
            if (w.Body != _v) w.Body = _v;
            Fixar(UtiloPdfSettings.Valor.Fixado);
            _v.Janela();
            return w;
        }

        static (double, double) Medida(System.Drawing.Point p)
        {
            var area = System.Windows.Forms.Screen.FromPoint(p).WorkingArea;
            double sc = PanelWindow.Scale(new PanelWindow.POINT { X = p.X, Y = p.Y });
            return (Math.Round(area.Width * Largura / sc), Math.Floor(area.Height / sc - 2 * PanelWindow.Gap));
        }

        void Mostrar(Janela w)
        {
            var s = UtiloPdfSettings.Valor;
            var p = System.Windows.Forms.Cursor.Position;
            // a solta volta para o monitor em que estava, se ele ainda existe
            if (Solta && s.X is int x && s.Y is int y && System.Windows.Forms.Screen.FromPoint(new(x + 80, y + 20)).WorkingArea.Contains(x + 80, y + 20)) p = new(x + 80, y + 20);
            var (largo, alto) = Medida(p);
            _v.Ajustar(largo, alto);
            w.Width = largo;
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
            UtiloPdfSettings.Valor.X = c.X; UtiloPdfSettings.Valor.Y = c.Y;
            UtiloPdfSettings.Touch();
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
            UtiloPdfSettings.Valor.Solta = !UtiloPdfSettings.Valor.Solta;
            UtiloPdfSettings.Touch();
            Mostrar(Garantir(Solta));
        }

        public void Minimizar() { if (Solta) _solta.WindowState = WindowState.Minimized; else _acoplada?.HidePanel(); }
        /// <summary>Some da tela; quem pergunta pelas alterações antes é a <see cref="UtiloPdfView.FecharJanela"/>.</summary>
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
