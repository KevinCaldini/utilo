using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.Dispositivos
{
    /// <summary>
    /// Os aparelhos abertos na tela: no máximo 4, sincronização de endereço e rolagem (sem eco de volta),
    /// lado a lado, fechar todos, e a ponte entre o cartão salvo e o aparelho aberto (mudou num, muda no outro).
    /// </summary>
    static class Gerente
    {
        public const int Limite = 4;
        static readonly List<DeviceWindow> _abertos = new();
        static DispatcherTimer _notify;
        static readonly HashSet<DeviceWindow> _escalaPendente = new();

        public static IReadOnlyList<DeviceWindow> Abertos => _abertos;
        public static int Count => _abertos.Count;

        /// <summary>Recado curto para o painel (limite, WebView2 ausente...). Some sozinho.</summary>
        public static string Aviso;

        /// <summary>Algo mudou (aparelho aberto, fechado, escala, endereço): o painel se atualiza.</summary>
        public static event Action Mudou;

        public static void Start()
        {
            Tema.Mudou += OnTema;
            SystemEvents.DisplaySettingsChanged += OnDisplay;
        }

        public static void Stop()
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplay;
            FecharTodos(false);
            Mudou = null;
        }

        /// <summary>Junta vários avisos seguidos num só (arrastar a escala não refaz o painel a cada pixel).</summary>
        public static void Notify()
        {
            if (_notify == null)
            {
                _notify = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(60) };
                _notify.Tick += (_, __) => { _notify.Stop(); foreach (var d in _abertos) d.AtualizarFlyout(); Mudou?.Invoke(); };
            }
            if (!_notify.IsEnabled) _notify.Start();
        }

        public static DeviceWindow De(Salvo s) => _abertos.FirstOrDefault(d => d.M == s);
        public static bool EstaAberto(Salvo s) => De(s) != null;

        /// <summary>Escala que o cartão mostra: a do aparelho aberto ou a que ele teria ao abrir.</summary>
        public static double EscalaDe(Salvo s)
        {
            var d = De(s);
            if (d != null) return d.EscalaAtual;
            if (!s.EscalaAuto) return s.Escala;
            var c = Native.Cursor();
            var m = Native.MonitorAt(c.X, c.Y);
            return Layout.Auto(s.Ficha, s.Paisagem, s.Desdobrado, new Size(m.Work.W / m.Scale, m.Work.H / m.Scale));
        }

        /// <summary>Abre o aparelho na tela. Devolve o motivo se não der.</summary>
        public static string Abrir(Salvo s)
        {
            var aberto = De(s);
            if (aberto != null) { if (!aberto.Visivel) { aberto.Reexibir(); Notify(); } return null; }
            if (_abertos.Count >= Limite) return Aviso = $"Já há {Limite} aparelhos na tela. Feche um para abrir outro.";
            if (Web.Versao() == null) return Aviso = "Falta o WebView2 Runtime da Microsoft para mostrar as páginas.";
            var d = new DeviceWindow(s);
            d.UrlMudou += OnUrl;
            d.Rolou += OnScroll;
            d.Mudou += _ => { Settings.Touch(); Notify(); };
            _abertos.Add(d);
            try { d.Abrir(_abertos.Count - 1); }
            catch (Exception ex)
            {
                Shell.Log("abrir aparelho: " + ex);
                _abertos.Remove(d);
                try { d.Fechar(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                Notify();
                return Aviso = "Não deu para abrir o aparelho.";
            }
            s.AbrirAoIniciar = true;
            Settings.Touch();
            Notify();
            return null;
        }

        /// <summary>Fecha o aparelho. Do usuário: não volta sozinho ao reiniciar o Utilo.</summary>
        public static void Fechar(Salvo s, bool doUsuario = true)
        {
            var d = De(s);
            if (d == null) return;
            _abertos.Remove(d);
            if (doUsuario) s.AbrirAoIniciar = false;
            d.Fechar();
            Settings.Touch();
            Notify();
        }

        public static void FecharTodos(bool doUsuario = true)
        {
            foreach (var d in _abertos.ToList()) Fechar(d.M, doUsuario);
        }

        /// <summary>Mostra ou esconde um aparelho aberto (a página continua carregada). Fechado: abre.</summary>
        public static void Alternar(Salvo s)
        {
            var d = De(s);
            if (d == null) { Abrir(s); return; }
            if (d.Visivel) d.Esconder(); else d.Reexibir();
            Notify();
        }

        public static void MostrarTodos(bool mostrar)
        {
            foreach (var d in _abertos) { if (mostrar) d.Reexibir(); else d.Esconder(); }
            Notify();
        }

        public static void RecarregarTodos() { foreach (var d in _abertos) d.Recarregar(); }

        /// <summary>Mudou uma opção do cartão: leva para o aparelho aberto e guarda.</summary>
        public static void Aplicar(Salvo s, string oque)
        {
            Settings.Touch();
            var d = De(s);
            if (d != null)
            {
                switch (oque)
                {
                    case "aparelho": d.AplicarAparelho(); break;
                    case "escala":
                        // arrastando a barra: junta os passos e redesenha no máximo uma vez por quadro
                        if (_escalaPendente.Add(d))
                            d.Dispatcher.BeginInvoke(new Action(() => { _escalaPendente.Remove(d); d.AplicarEscala(); }), DispatcherPriority.Render);
                        break;
                    case "fixo": d.AplicarFixo(); break;
                    case "porcima": d.AplicarPorCima(); break;
                }
            }
            Notify();
        }

        public static void MudarUrl(Salvo s, string url)
        {
            var d = De(s);
            if (d != null) d.Navegar(url, true);
            else { var u = Navegador.Normalizar(url); s.Url = u == "about:blank" ? "" : u; Settings.Touch(); }
            Notify();
        }

        // ---------------- sincronização ----------------

        static void OnUrl(DeviceWindow from, string url)
        {
            if (!Settings.Current.SyncUrl || _abertos.Count < 2) return;
            // só o que a pessoa fez neste aparelho vai para os outros; o que chegou por sincronização não volta
            if ((DateTime.Now - from.LastInput).TotalSeconds > 4) return;
            foreach (var d in _abertos) if (d != from) d.SyncNavegar(url);
        }

        static void OnScroll(DeviceWindow from, double ratio)
        {
            if (!Settings.Current.SyncRolagem || _abertos.Count < 2) return;
            if ((DateTime.Now - from.LastInput).TotalSeconds > 1.5) return;
            foreach (var d in _abertos) if (d != from) d.SyncRolar(ratio);
        }

        // ---------------- lado a lado ----------------

        /// <summary>Põe os aparelhos abertos lado a lado no monitor do mouse, diminuindo todos por igual se não couberem.</summary>
        public static void LadoALado()
        {
            var list = _abertos.Where(d => d.Visivel).ToList();
            if (list.Count == 0) return;
            var c = Native.Cursor();
            var m = Native.MonitorAt(c.X, c.Y);
            double k = m.Scale;
            for (int pass = 0; pass < 3; pass++)
            {
                double total = list.Sum(d => d.LarguraPx(k)), tall = list.Max(d => d.AlturaPx(k));
                double f = Math.Min(m.Work.W * 0.97 / total, m.Work.H * 0.96 / tall);
                if (f >= 0.999 && pass > 0) break;
                if (f >= 0.999) break;
                foreach (var d in list)
                {
                    d.M.EscalaAuto = false;
                    d.M.Escala = Math.Clamp(d.EscalaAtual * f * 0.995, Layout.Min, Layout.Max);
                    d.AplicarEscala();
                }
            }
            double sum = list.Sum(d => d.LarguraPx(k));
            double x = m.Work.L + (m.Work.W - sum) / 2;
            double cy = (m.Work.T + m.Work.B) / 2.0;
            foreach (var d in list)
            {
                double w = d.LarguraPx(k);
                d.PosicionarEm(x + w / 2, cy - d.CentroYOffsetPx(k));
                x += w;
            }
            Settings.Touch();
            Notify();
        }

        // ---------------- tema e monitores ----------------

        static void OnTema()
        {
            foreach (var d in _abertos) d.AplicarTema();
            Notify();
        }

        static void OnDisplay(object s, EventArgs e)
        {
            Application.Current?.Dispatcher.BeginInvoke(new Action(() => { foreach (var d in _abertos.ToList()) d.Telas(); }), DispatcherPriority.Background);
        }
    }
}
