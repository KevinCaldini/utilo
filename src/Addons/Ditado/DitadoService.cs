using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Ditado
{
    /// <summary>
    /// O Ditado: a pessoa fala e o texto vai aparecendo na caixa que já tinha o foco, em qualquer programa. Ouvindo, só o círculo do microfone no alto da
    /// tela (DitadoIndicador). Parado, não há microfone aberto nem motor na memória, só um aviso do Windows de troca de janela. Tudo aqui roda na linha da
    /// interface.
    /// </summary>
    sealed class DitadoService : IDisposable
    {
        const string SemCaixa = "Nenhuma caixa de texto está selecionada.";

        sealed class Sessao { public IntPtr Janela; public bool Direto, Comeco; public DitadoMicrofone Mic; }

        static readonly TimeSpan SemVoz = TimeSpan.FromSeconds(60), MotorParado = TimeSpan.FromSeconds(60);
        readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer _silencio = new() { Interval = SemVoz }, _dorme = new() { Interval = MotorParado }, _olha = new() { Interval = TimeSpan.FromMilliseconds(400) };
        readonly Queue<Sessao> _sessoes = new();     // a que está ouvindo e as que o motor ainda está acabando, em ordem
        readonly Queue<(Sessao De, string Texto)> _falta = new();
        readonly DitadoFocusDetector _foco = new();
        DitadoIndicador _indicador;
        Motor _motor;
        Sessao _agora;
        bool _comecando, _tecla, _escrevendo, _olhando, _fim;
        int _semCaixa;

        bool Ouvindo => _agora != null;

        public DitadoService()
        {
            _silencio.Tick += (_, __) => Parar();
            _dorme.Tick += (_, __) => SoltarMotor();
            _olha.Tick += (_, __) => Olhar();
            _foco.Trocou += async _ =>
            {
                // foi para outro programa: o texto não tem mais para onde ir. Uma janela que só pisca na frente não conta
                if (_agora is not { } s) return;
                await Task.Delay(300);
                if (_agora == s && _foco.Ultima != s.Janela) Parar();
            };
        }

        /// <summary>Só enquanto ouve: a pessoa clicou fora da caixa de texto, na mesma janela. Duas vezes seguidas, para um piscar do foco não contar.</summary>
        async void Olhar()
        {
            if (_olhando || _agora is not { } s) return;
            _olhando = true;
            try
            {
                bool tem = await DitadoFocusDetector.TemCaixa(s.Janela, deNovo: true) || DitadoFocusDetector.NaFrente != s.Janela;
                _semCaixa = tem ? 0 : _semCaixa + 1;
                if (_semCaixa >= 2 && _agora == s) Parar();
            }
            finally { _olhando = false; }
        }

        public void Dispose()
        {
            _fim = true;
            Parar();
            SoltarMotor();
            _falta.Clear();
            _foco.Dispose();
        }

        // ---------------- quem pede ----------------

        /// <summary>O atalho. Segurando a tecla o Windows pode repeti-lo: até ela subir, vale um aperto só.</summary>
        public async void Atalho(Func<bool> apertada)
        {
            if (_tecla) return;
            _tecla = true;
            bool segurar = Config.Agora.Segurar;
            try
            {
                if (Ouvindo) Parar(); else _ = Comecar(DitadoFocusDetector.NaFrente, () => !segurar || apertada());
                while (apertada()) await Task.Delay(30);
                if (segurar) Parar();
            }
            finally { _tecla = false; }
        }

        /// <summary>O clique no menu rápido, que tomou o foco: a janela de antes volta para a frente, e com ela a caixa de texto.</summary>
        public async void Clique()
        {
            if (_agora is { } s) { Parar(); await DitadoFocusDetector.Voltar(s.Janela); return; }
            var h = _foco.Ultima;
            await DitadoFocusDetector.Voltar(h);
            // o menu rápido ainda está descendo, e ao fechar ele pode levar o foco da caixa junto
            await DitadoFocusDetector.SemMenu();
            if (DitadoFocusDetector.NaFrente != h) await DitadoFocusDetector.Voltar(h);
            await Comecar(h, () => true);
        }

        async Task Comecar(IntPtr janela, Func<bool> ainda)
        {
            if (_comecando || _fim) return;
            _comecando = true;
            try
            {
                if (!DitadoModelo.Instalado)
                {
                    Avisar(janela, DitadoModelo.Baixando ? $"O Ditado ainda está baixando ({DitadoModelo.Andamento:P0})." : "Falta baixar o motor de voz, em Meus Apps > Ditado.");
                    return;
                }
                if (!await DitadoFocusDetector.TemCaixa(janela)) { Avisar(janela, SemCaixa); return; }
                if (!ainda() || _fim) return;
                _dorme.Stop();
                _motor ??= new Motor(Chegou, Caiu);
                var motor = _motor;
                var s = new Sessao { Janela = janela, Direto = Config.Agora.Direto };
                _sessoes.Enqueue(s);
                _agora = s;
                s.Mic = DitadoMicrofone.Abrir(Config.Agora.Microfone, motor.Mandar, erro => _ui.BeginInvoke(() => SemMicrofone(s, erro)));
                _silencio.Start();
                _semCaixa = 0; _olha.Start();
                _indicador = new DitadoIndicador(janela, Parar);
                _indicador.Show();
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                // o programa do motor sumiu da pasta ou o antivírus não o deixou abrir
                Falha.Registrar(ex);
                Avisar(janela, "O motor de voz não abriu. Exclua o Ditado em Meus Apps e instale de novo pela Loja.");
            }
            finally { _comecando = false; }
        }

        /// <summary>Solta o microfone na hora. O que já foi dito ainda vira texto.</summary>
        public void Parar()
        {
            if (_agora is not { } s) return;
            _agora = null;
            _silencio.Stop(); _olha.Stop();
            _indicador?.Sair(); _indicador = null;
            var motor = _motor;
            // o microfone fecha primeiro, com o último pedaço já na fila; só depois vai o pedido do que falta
            Task.Run(() => { s.Mic.Dispose(); motor?.Mandar(Array.Empty<float>()); });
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
            if (que is 'V' or 'S' && _agora == s)
            {
                _indicador?.Falando(que == 'V');
                _silencio.Stop(); if (que == 'S') _silencio.Start();
            }
            if (que == 'T') s.Comeco = true;
            if (que is 'T' or 'C' && DitadoTextInjector.Arrumar(texto, s.Direto, ref s.Comeco) is { Length: > 0 } pronto) { _falta.Enqueue((s, pronto + " ")); _ = Escrever(); }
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
                    t.Texto = await DitadoTextInjector.Escrever(t.De.Janela, t.Texto, () => _agora == t.De);
                    if (t.Texto.Length == 0) continue;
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
                _p = Process.Start(new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(typeof(Motor).Assembly.Location), "Utilo.Ditado.Motor.exe"))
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
                    catch (IOException) { }       // o motor fechou: quem avisa é a outra linha
                }) { IsBackground = true, Name = "Utilo.Ditado.Som" }.Start();
                new Thread(() =>
                {
                    while (_p.StandardOutput.ReadLine() is { } l)
                        if (l.StartsWith('L')) Shell.Log("motor: " + l[1..]);
                        else if (l.Length > 0) ui.BeginInvoke(() => chegou(this, l[0], l[1..]));
                    _p.WaitForExit();
                    if (_p.ExitCode != 0) Shell.Log("o motor saiu com " + _p.ExitCode);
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
