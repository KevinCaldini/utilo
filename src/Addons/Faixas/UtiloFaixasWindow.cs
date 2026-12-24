using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>
    /// As duas janelas com a mesma tela dentro: a acoplada, que sobe no meio da barra de tarefas, e a solta, com botão próprio na barra.
    /// Nenhuma existe antes do primeiro uso.
    /// </summary>
    sealed class UtiloFaixasWindow
    {
        const double Largura = 0.66, Altura = 0.75;     // da área de trabalho do monitor
        Janela _acoplada, _solta;
        FaixasView _v;
        bool _encerrando;

        /// <summary>
        /// Mica como a do Utilo Sound, mas com os cantos pequenos: no Windows a sombra vem junto com o arredondamento, e o pequeno é o que
        /// tem a sombra quase nula dos menus (Tokens.Cantos).
        /// </summary>
        sealed class Janela : PanelWindow
        {
            readonly NaBarraDeTarefas _barra;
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

            // as teclas valem com a janela em foco, onde quer que ele esteja, menos dentro de uma caixa de texto
            protected override void OnPreviewKeyDown(KeyEventArgs e)
            {
                base.OnPreviewKeyDown(e);
                if (!e.Handled && Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement is not TextBoxBase && Body is FaixasView v) e.Handled = v.Tecla(e.Key, e.IsRepeat);
            }

            protected override Color? SolidaPropria => Cores.NoTema(Tokens.SuperficieSolida);
        }

        public bool Solta => FaixasSettings.Valor.Solta;
        public PanelWindow Atual => Solta ? _solta : _acoplada;

        public void Abrir()
        {
            Cores.Conferir();
            _v ??= new FaixasView(this);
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
                    w.Closing += (_, e) => { if (_encerrando) return; e.Cancel = true; Fechar(); };
                    w.LocationChanged += (_, __) => GuardarLugar();
                }
                else
                {
                    _acoplada = w;
                    // sem música aberta, clicar numa pasta do Explorador não fecha o painel: é de lá que se arrasta o arquivo
                    w.Tolera = h => _v is { EsperandoArquivo: true } && Classe(h) == "CabinetWClass";
                }
                w.Hidden += () => _v?.Escondida();
            }
            var outra = solta ? _acoplada : _solta;
            if (outra != null && outra.Body == _v) outra.Body = null;
            if (w.Body != _v) w.Body = _v;
            Fixar(FaixasSettings.Valor.Fixado);
            _v.Janela();
            return w;
        }

        void Mostrar(Janela w)
        {
            var p = System.Windows.Forms.Cursor.Position;
            var area = System.Windows.Forms.Screen.FromPoint(p).WorkingArea;
            double sc = PanelWindow.Scale(new PanelWindow.POINT { X = p.X, Y = p.Y });
            double largo = Math.Round(area.Width * Largura / sc), alto = Math.Round(area.Height * Altura / sc);
            _v.Ajustar(largo, alto);
            w.Width = largo;
            var s = FaixasSettings.Valor;
            if (Solta) w.ShowSolta(s.X, s.Y, alto); else w.ShowSliding(alto);
        }

        void GuardarLugar()
        {
            if (_solta?.Canto is not { } c || !_solta.IsOpen || c.X <= -30000) return;
            FaixasSettings.Valor.X = c.X; FaixasSettings.Valor.Y = c.Y;
            FaixasSettings.Touch();
        }

        public void Fixar(bool sim)
        {
            if (_acoplada != null) _acoplada.Fixo = sim;
            if (_solta != null) _solta.Topmost = sim;
        }

        public void AlternarSolta()
        {
            Suspensa.Fechar();
            // o som não para na troca: a tela é a mesma
            _v.Trocando = true;
            try { Atual?.HideNow(); }
            finally { _v.Trocando = false; }
            FaixasSettings.Valor.Solta = !FaixasSettings.Valor.Solta;
            FaixasSettings.Touch();
            Mostrar(Garantir(Solta));
        }

        public void Minimizar() { if (Solta) _solta.WindowState = WindowState.Minimized; else _acoplada?.HidePanel(); }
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
