using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;
using Utilo.Addons;

namespace Utilo
{
    /// <summary>
    /// O Ditado: fala e o texto aparece na caixa que já tinha o foco, em qualquer programa. Não tem janela. Parado, não há microfone aberto nem motor
    /// na memória; ligado nas Configurações, só um aviso do Windows de troca de janela. Tudo aqui roda na linha da interface.
    /// </summary>
    sealed class DitadoService : IDisposable
    {
        public const string Id = "ditado", AtalhoPadrao = "3:68" /*Ctrl + Alt + D*/, SemCaixa = "Nenhuma caixa de texto está selecionada.";

        /// <summary>O Ditado como item do menu rápido. Não é uma extensão: não está no catálogo nem na Loja.</summary>
        public static readonly Addon Botao = new()
        {
            Id = Id, Title = "Ditado", ColorHex = "#2F80ED", Color = new SolidColorBrush(Color.FromRgb(0x2F, 0x80, 0xED)), Opens = true,
            Icon = new()
            {
                new[] { "M6.4,2.2 H13.6 A4,4 0 0 1 17.6,6.2 V10.4 A4,4 0 0 1 13.6,14.4 H10.6 L6.9,17.5 A0.6,0.6 0 0 1 5.9,17 V14.4 A4,4 0 0 1 2.4,10.4 V6.2 A4,4 0 0 1 6.4,2.2 Z", "g" },
                new[] { "S:M6.4,7.4 V9.2 M8.8,5.8 V10.8 M11.2,6.8 V9.8 M13.6,7.4 V9.2", "w" },
            },
        };

        sealed class Sessao { public IntPtr Janela; public bool Direto; public DitadoMicrofone Mic; }

        static readonly TimeSpan SemVoz = TimeSpan.FromSeconds(60), MotorParado = TimeSpan.FromSeconds(60);
        readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer _silencio = new() { Interval = SemVoz }, _dorme = new() { Interval = MotorParado };
        readonly Queue<Sessao> _sessoes = new();     // a que está ouvindo e as que o motor ainda está acabando, em ordem
        readonly Queue<(Sessao De, string Texto)> _falta = new();
        DitadoFocusDetector _foco;
        Motor _motor;
        Sessao _agora;
        bool _comecando, _tecla, _escrevendo;

        public bool Ouvindo => _agora != null;
        /// <summary>Começou ou parou de ouvir.</summary>
        public event Action Mudou;

        public DitadoService()
        {
            _silencio.Tick += (_, __) => Parar();
            _dorme.Tick += (_, __) => SoltarMotor();
        }

        /// <summary>Ligou ou desligou nas Configurações.</summary>
        public void Aplicar(bool ligado)
        {
            if (ligado == (_foco != null)) return;
            if (!ligado) { Dispose(); return; }
            _foco = new DitadoFocusDetector();
            _foco.Trocou += async _ =>
            {
                // foi para outro programa: o texto não tem mais para onde ir. Uma janela que só pisca na frente não conta
                if (_agora is not { } s) return;
                await Task.Delay(300);
                if (_agora == s && _foco != null && _foco.Ultima != s.Janela) Parar();
            };
        }

        public void Dispose()
        {
            Parar();
            SoltarMotor();
            _falta.Clear();
            _foco?.Dispose(); _foco = null;
        }

        // ---------------- quem pede ----------------

        /// <summary>O atalho. Segurando a tecla o Windows pode repeti-lo: até ela subir, vale um aperto só.</summary>
        public async void Atalho(int tecla, bool segurar)
        {
            if (_tecla) return;
            _tecla = true;
            try
            {
                if (Ouvindo) Parar(); else _ = Comecar(DitadoFocusDetector.NaFrente, () => !segurar || Teclado.Apertada(tecla));
                while (Teclado.Apertada(tecla)) await Task.Delay(30);
                if (segurar) Parar();
            }
            finally { _tecla = false; }
        }

        /// <summary>O clique no menu rápido, que tomou o foco: a janela de antes volta para a frente, e com ela a caixa de texto.</summary>
        public async void Clique()
        {
            if (_agora is { } s) { Parar(); await DitadoFocusDetector.Voltar(s.Janela); return; }
            var h = _foco?.Ultima ?? IntPtr.Zero;
            await DitadoFocusDetector.Voltar(h);
            await Comecar(h, () => true);
        }

        async Task Comecar(IntPtr janela, Func<bool> ainda)
        {
            if (_comecando || _foco == null) return;
            _comecando = true;
            try
            {
                if (!DitadoModelo.Instalado)
                {
                    Avisar(janela, DitadoModelo.Baixando ? $"O Ditado ainda está baixando ({DitadoModelo.Andamento:P0})." : "Falta baixar o Ditado, nas Configurações do Utilo.");
                    return;
                }
                if (!await DitadoFocusDetector.TemCaixa(janela)) { Avisar(janela, SemCaixa); return; }
                if (!ainda() || _foco == null) return;
                _dorme.Stop();
                _motor ??= new Motor(Chegou, Caiu);
                var motor = _motor;
                var s = new Sessao { Janela = janela, Direto = App.Config.DitadoDireto };
                _sessoes.Enqueue(s);
                _agora = s;
                s.Mic = DitadoMicrofone.Abrir(App.Config.DitadoMicrofone, motor.Mandar, erro => _ui.BeginInvoke(() => SemMicrofone(s, erro)));
                _silencio.Start();
                Mudou?.Invoke();
            }
            finally { _comecando = false; }
        }

        /// <summary>Solta o microfone na hora. O que já foi dito ainda vira texto.</summary>
        public void Parar()
        {
            if (_agora is not { } s) return;
            _agora = null;
            _silencio.Stop();
            var motor = _motor;
            // o microfone fecha primeiro, com o último pedaço já na fila; só depois vai o pedido do que falta
            Task.Run(() => { s.Mic.Dispose(); motor?.Mandar(Array.Empty<float>()); });
            Mudou?.Invoke();
        }

        void SemMicrofone(Sessao s, int erro)
        {
            if (_agora != s) return;
            Parar();
            Avisar(s.Janela, erro == SomDoWindows.E_ACCESSDENIED ? "O Windows está bloqueando o microfone para os aplicativos." : "Não consegui abrir o microfone.");
        }

        static void Avisar(IntPtr janela, string texto)
        {
            var tela = System.Windows.Forms.Screen.FromHandle(janela).WorkingArea;
            ScreenToast.Show(texto, new System.Drawing.Point(tela.Left + tela.Width / 2, tela.Bottom - 72), "\uE720", "#4CC2FF");
        }

        // ---------------- o texto que volta ----------------

        void Chegou(Motor de, char que, string texto)
        {
            if (de != _motor || !_sessoes.TryPeek(out var s)) return;
            if (que is 'V' or 'T' && _agora != null) { _silencio.Stop(); _silencio.Start(); }
            if (que == 'T' && DitadoTextInjector.Arrumar(texto, s.Direto) is { Length: > 0 } pronto) { _falta.Enqueue((s, pronto + " ")); _ = Escrever(); }
            if (que == 'F') { _sessoes.Dequeue(); if (_sessoes.Count == 0) { _dorme.Stop(); _dorme.Start(); } }
        }

        /// <summary>Um trecho por vez, na ordem em que foram ditos.</summary>
        async Task Escrever()
        {
            if (_escrevendo) return;
            _escrevendo = true;
            try
            {
                while (_falta.TryDequeue(out var t))
                {
                    if (await DitadoTextInjector.Escrever(t.De.Janela, t.Texto)) continue;
                    // a caixa não voltou: nada do que foi dito se perde
                    while (_falta.TryPeek(out var mais) && mais.De == t.De) t.Texto += _falta.Dequeue().Texto;
                    System.Windows.Clipboard.SetDataObject(t.Texto.Trim(), true);
                    Avisar(t.De.Janela, "A caixa de texto não está mais aberta. O que você ditou foi copiado.");
                }
            }
            catch (ExternalException ex) { Falha.Registrar(ex); }       // outro programa segurando a área de transferência
            finally { _escrevendo = false; }
        }

        // ---------------- o motor ----------------

        void Caiu(Motor de)
        {
            if (de != _motor) return;
            var onde = _sessoes.TryPeek(out var s) ? s.Janela : IntPtr.Zero;
            bool emUso = _sessoes.Count > 0;
            Parar();
            SoltarMotor();
            if (emUso) Avisar(onde, "O Ditado parou de responder. Tente de novo.");
        }

        void SoltarMotor()
        {
            _dorme.Stop();
            _sessoes.Clear();
            _motor?.Dispose(); _motor = null;
        }

        /// <summary>O processo que escuta (DitadoMotor). O som entra numa fila: o que foi dito enquanto o modelo abre não se perde.</summary>
        sealed class Motor : IDisposable
        {
            readonly Process _p;
            readonly BlockingCollection<float[]> _fila = new();

            public Motor(Action<Motor, char, string> chegou, Action<Motor> caiu)
            {
                var ui = Dispatcher.CurrentDispatcher;
                _p = Process.Start(new ProcessStartInfo(Environment.ProcessPath, DitadoMotor.Argumento)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
                });
                new Thread(() =>
                {
                    try
                    {
                        var para = _p.StandardInput.BaseStream;
                        foreach (var som in _fila.GetConsumingEnumerable())
                        {
                            para.Write(BitConverter.GetBytes(som.Length));
                            para.Write(MemoryMarshal.AsBytes(som.AsSpan()));
                            para.Flush();
                        }
                    }
                    catch (System.IO.IOException) { }       // o motor fechou: quem avisa é a outra linha
                }) { IsBackground = true, Name = "Utilo.Ditado.Som" }.Start();
                new Thread(() =>
                {
                    while (_p.StandardOutput.ReadLine() is { } l)
                        if (l.Length > 0) ui.BeginInvoke(() => chegou(this, l[0], l[1..]));
                    _p.WaitForExit();
                    if (_p.ExitCode != 0) Log.Write("ditado: o motor saiu com " + _p.ExitCode);
                    ui.BeginInvoke(() => caiu(this));
                }) { IsBackground = true, Name = "Utilo.Ditado.Texto" }.Start();
            }

            public void Mandar(float[] som) => _fila.Add(som);

            public void Dispose()
            {
                // só há modelo na memória dele, nada a salvar. A fila fica para o coletor: o microfone ainda pode estar entregando o último pedaço
                try { _p.Kill(); }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Falha.Registrar(ex); }
            }
        }
    }
}
