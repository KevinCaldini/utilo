using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using N = Utilo.Addons.Gamepad.GamepadNative;

namespace Utilo.Addons.Gamepad
{
    /// <summary>
    /// Acha e lê os controles numa linha só dele. Ela existe enquanto a janela está à vista ou um perfil tem trabalho com ela fechada; sem isso, não
    /// sobra linha, relógio nem aviso registrado. Sem controle ligado, só dorme esperando o aviso do Windows.
    /// </summary>
    sealed class GamepadInputService
    {
        const int Passo = 8;      // ms entre uma leitura e outra

        /// <summary>A lista de controles mudou. Chega na linha do serviço.</summary>
        public event Action Mudou;

        sealed class Ligado
        {
            public Fonte Fonte; public Plano Plano; public readonly Remapper Remapper = new();
            public Leitura Leitura; public Bateria Bateria;
            public (byte, byte, byte)? Cor; public bool CorNova; public long ParaDeVibrar, UltimaLuz, Repete; public double Forca;
        }

        readonly object _trava = new();
        readonly Dictionary<string, Ligado> _ligados = [];
        readonly AutoResetEvent _sinal = new(false);
        readonly N.Aviso _aviso;      // guardado: o Windows chama depois de o método ter saído
        Thread _linha;
        volatile bool _visivel, _fundo, _suspenso;
        long _olhar;

        public GamepadInputService() => _aviso = (_, _, acao, _, _) => { if (acao is 0 or 1) Reler(); return 0; };

        /// <summary>A janela está à vista: lê tudo, com ou sem perfil.</summary>
        public bool Visivel { set { _visivel = value; Acertar(); } }
        /// <summary>Algum perfil tem o que fazer com a janela fechada.</summary>
        public bool Fundo { set { if (_fundo == value) return; _fundo = value; Acertar(); } }
        /// <summary>A própria janela está em uso: testar um botão não pode digitar nela.</summary>
        public bool Suspenso { set => _suspenso = value; }

        public void Reler() { Interlocked.Exchange(ref _olhar, 1); _sinal.Set(); }

        public Identidade[] Lista() { lock (_trava) return _ligados.Values.Select(l => l.Fonte.Quem).OrderBy(q => q.Id, StringComparer.Ordinal).ToArray(); }

        public bool Ler(string id, out Leitura l, out Bateria b)
        {
            lock (_trava)
            {
                if (id != null && _ligados.TryGetValue(id, out var x)) { l = x.Leitura; b = x.Bateria; return true; }
                l = default; b = default; return false;
            }
        }

        /// <summary>O que este controle envia ao Windows. Nulo: nada.</summary>
        public void Planejar(string id, Plano p) => Com(id, l => l.Plano = p);
        public void Iluminar(string id, (byte, byte, byte) cor) => Com(id, l => { l.Cor = cor; l.CorNova = true; });
        public void Vibrar(string id, double forca, int ms) => Com(id, l => { l.Forca = forca; l.ParaDeVibrar = Environment.TickCount64 + ms; l.Repete = 0; });

        void Com(string id, Action<Ligado> faz) { lock (_trava) { if (id == null || !_ligados.TryGetValue(id, out var l)) return; faz(l); } _sinal.Set(); }

        void Acertar()
        {
            lock (_trava)
                if ((_visivel || _fundo) && _linha == null) { _olhar = 1; _linha = new Thread(Laco) { IsBackground = true, Name = "Utilo Gamepad" }; _linha.Start(); }
            _sinal.Set();
        }

        /// <summary>A extensão vai parar: espera a linha soltar teclas, motores e aparelhos.</summary>
        public void Parar() { _visivel = _fundo = false; Thread l; lock (_trava) l = _linha; _sinal.Set(); l?.Join(3000); }

        unsafe void Laco()
        {
            IntPtr relogio = IntPtr.Zero, registro = IntPtr.Zero;
            try
            {
                registro = N.Avisar(_aviso);
                long segunda = 0;
                var espera = stackalloc IntPtr[2] { _sinal.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero };
                while (true)
                {
                    long agora = Environment.TickCount64;
                    if (Interlocked.Exchange(ref _olhar, 0) == 1) { Procurar(); segunda = agora + 1200; }
                    // o Windows avisa antes de o controle estar pronto para responder: uma segunda olhada depois
                    else if (segunda != 0 && agora >= segunda) { Procurar(); segunda = registro == IntPtr.Zero ? agora + 2500 : 0; }

                    lock (_trava) if (!_visivel && !_fundo) { _linha = null; break; }

                    bool lendo = Rodada(agora);
                    if (lendo && relogio == IntPtr.Zero) espera[1] = relogio = N.Relogio(Passo);
                    if (!lendo && relogio != IntPtr.Zero) { N.CloseHandle(relogio); relogio = IntPtr.Zero; }
                    int prazo = segunda == 0 ? -1 : (int)Math.Clamp(segunda - agora, 1, 5000);
                    if (!lendo) { N.WaitForMultipleObjects(1, espera, false, prazo); }
                    else if (relogio != IntPtr.Zero) N.WaitForMultipleObjects(2, espera, false, 200);
                    else _sinal.WaitOne(Passo);
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); lock (_trava) _linha = null; }
            finally
            {
                if (registro != IntPtr.Zero) N.CM_Unregister_Notification(registro);
                if (relogio != IntPtr.Zero) N.CloseHandle(relogio);
                // se outra linha já nasceu enquanto esta saía, os controles agora são dela
                Ligado[] todos; lock (_trava) { todos = _linha == null ? _ligados.Values.ToArray() : []; if (todos.Length > 0) _ligados.Clear(); }
                foreach (var l in todos) Fechar(l);
                if (todos.Length > 0) Mudou?.Invoke();
            }
        }

        /// <summary>Lê cada controle, envia o que o perfil manda e cuida da vibração e da luz. Falso: não há o que repetir.</summary>
        bool Rodada(long agora)
        {
            Ligado[] todos; lock (_trava) todos = _ligados.Values.ToArray();
            bool lendo = false, saiu = false;
            foreach (var l in todos)
            {
                Plano plano; lock (_trava) plano = l.Plano;
                bool quer = _visivel || plano is { Envia: true };
                if (l.Fonte.Lendo != quer) { l.Fonte.Lendo = quer; if (!quer) l.Remapper.Soltar(); }
                if (quer)
                {
                    if (!l.Fonte.Ler(out var r, out var b)) { saiu = true; Tirar(l); continue; }
                    lock (_trava) { l.Leitura = r; l.Bateria = b; }
                    if (plano is { Envia: true } && !_suspenso) l.Remapper.Executar(r, plano, agora); else l.Remapper.Soltar();
                    lendo = true;
                }
                lendo |= Motores(l, agora);
            }
            if (saiu) { Mudou?.Invoke(); Reler(); }
            return lendo;
        }

        bool Motores(Ligado l, long agora)
        {
            (byte, byte, byte)? cor = null; double? forca = null; bool anda = false;
            lock (_trava)
            {
                if (l.CorNova && agora - l.UltimaLuz >= 30) { cor = l.Cor; l.CorNova = false; l.UltimaLuz = agora; }
                anda = l.CorNova;
                if (l.ParaDeVibrar != 0)
                {
                    if (agora >= l.ParaDeVibrar || !_visivel) { forca = 0; l.ParaDeVibrar = 0; }
                    else { anda = true; if (l.Repete == 0 || l.Fonte.RepeteVibracao && agora >= l.Repete) { forca = l.Forca; l.Repete = agora + 40; } }
                }
            }
            if (cor is { } c) l.Fonte.Iluminar(c);
            if (forca is { } f) l.Fonte.Vibrar(f, f);
            return anda;
        }

        void Procurar()
        {
            bool mudou = false;
            var aparelhos = N.Aparelhos();
            HashSet<string> conhecidos; lock (_trava) conhecidos = [.. _ligados.Keys];
            void Entrar(Fonte f) { if (f == null) return; lock (_trava) _ligados[f.Quem.Id] = new Ligado { Fonte = f }; mudou = true; }
            for (int i = 0; i < 4; i++)
                try
                {
                    string id = FonteXInput.IdDe(i);
                    if (!conhecidos.Contains(id)) Entrar(FonteXInput.Achar(i, aparelhos));
                    else if (!N.XLer(i, out _)) { Ligado l; lock (_trava) l = _ligados[id]; Tirar(l); mudou = true; }
                }
                catch (DllNotFoundException) { break; }      // Windows N sem o pacote de mídia: fica só o HID
            foreach (var a in aparelhos)
                if (!conhecidos.Contains("hid:" + a))
                    try { Entrar(FonteHid.Abrir(a, Reler)); } catch (Exception ex) { Falha.Registrar(ex); }
            Ligado[] sairam; lock (_trava) sairam = _ligados.Values.Where(l => l.Fonte is FonteHid && (!aparelhos.Contains(l.Fonte.Quem.Id[4..]))).ToArray();
            foreach (var l in sairam) { Tirar(l); mudou = true; }
            if (mudou) Mudou?.Invoke();
        }

        void Tirar(Ligado l) { lock (_trava) _ligados.Remove(l.Fonte.Quem.Id); Fechar(l); }

        static void Fechar(Ligado l)
        {
            try { l.Remapper.Soltar(); if (l.ParaDeVibrar != 0) l.Fonte.Vibrar(0, 0); l.Fonte.Dispose(); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }
    }
}
