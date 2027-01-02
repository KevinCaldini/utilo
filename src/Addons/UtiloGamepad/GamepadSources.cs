using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using N = Utilo.Addons.Gamepad.GamepadNative;

namespace Utilo.Addons.Gamepad
{
    /// <summary>Um controle ligado. Criado, lido e fechado só na linha do <see cref="GamepadInputService"/>.</summary>
    abstract class Fonte : IDisposable
    {
        public Identidade Quem { get; protected init; }
        /// <summary>Sendo lido. Parado, não gasta nada, mas ainda aceita vibração e luz.</summary>
        public abstract bool Lendo { get; set; }
        /// <summary>Falso: o controle saiu.</summary>
        public abstract bool Ler(out Leitura l, out Bateria b);
        public virtual void Vibrar(double forte, double fraco) { }
        /// <summary>O motor que para sozinho se ninguém repetir o pedido.</summary>
        public virtual bool RepeteVibracao => false;
        public virtual void Iluminar((byte R, byte G, byte B) cor) { }
        public virtual void Dispose() { }
    }

    /// <summary>Um dos quatro lugares do XInput: Xbox e todo controle que se apresenta como um.</summary>
    sealed class FonteXInput : Fonte
    {
        readonly int _i;
        long _olharBateria;
        Bateria _b;
        public override bool Lendo { get; set; }

        FonteXInput(int i) => _i = i;

        public static string IdDe(int i) => "xinput:" + i;

        public static FonteXInput Achar(int i, string[] aparelhos)
        {
            if (!N.XLer(i, out _)) return null;
            int vid = 0, pid = 0;
            if (N.XModelo(i, out var c)) { vid = c.Vid; pid = c.Pid; }
            bool semFio = N.XEnergia(i, out var b) ? b.Tipo is not (1 or 0) : (c.Opcoes & 2) != 0;
            var ligacao = !semFio ? Ligacao.Usb : aparelhos.Any(a => EhXInput(a) && PorBluetooth(a) && (vid == 0 || a.Contains(vid.ToString("X4"), StringComparison.OrdinalIgnoreCase) && a.Contains(pid.ToString("X4"), StringComparison.OrdinalIgnoreCase))) ? Ligacao.Bluetooth : Ligacao.SemFio;
            var (nome, familia) = Batismo(vid, pid);
            return new FonteXInput(i) { Quem = new(IdDe(i), vid == 0 ? "XINPUT" : Modelo(vid, pid), nome, familia, ligacao, true, false, false) };
        }

        public static string Modelo(int vid, int pid) => $"{vid:X4}:{pid:X4}";
        /// <summary>O Windows marca assim o HID de um controle que já aparece no XInput: contar os dois seria ver o mesmo duas vezes.</summary>
        public static bool EhXInput(string caminho) => caminho.Contains("IG_", StringComparison.OrdinalIgnoreCase);
        public static bool PorBluetooth(string caminho) => caminho.Contains("{00001124-", StringComparison.OrdinalIgnoreCase) || caminho.Contains("{00001812-", StringComparison.OrdinalIgnoreCase);

        static (string, Familia) Batismo(int vid, int pid) => (vid, pid) switch
        {
            (0x2DC8, _) => ("8BitDo", Familia.Bitdo),
            (0x045E, 0x028E or 0x028F or 0x0719 or 0x02A1) => ("Xbox 360", Familia.Xbox),
            (0x045E, 0x0B12 or 0x0B13) => ("Xbox Series", Familia.Xbox),
            (0x045E, 0x0B00 or 0x0B05 or 0x0B22 or 0x02E3) => ("Xbox Elite", Familia.Xbox),
            (0x045E, 0x02D1 or 0x02DD or 0x02E0 or 0x02EA or 0x02FD or 0x0B0A or 0x0B20) => ("Xbox One", Familia.Xbox),
            (0x045E or 0, _) => ("Controle Xbox", Familia.Xbox),
            (0x046D, _) => ("Logitech", Familia.Generico),
            (0x1532, _) => ("Razer", Familia.Xbox),
            (0x0E6F or 0x20D6 or 0x24C6 or 0x2E24, _) => ("Controle para Xbox", Familia.Xbox),
            _ => ("Controle XInput", Familia.Generico),
        };

        public override bool Ler(out Leitura l, out Bateria b)
        {
            l = default; b = _b;
            if (!N.XLer(_i, out var e)) return false;
            l = Traduzir(e);
            long agora = Environment.TickCount64;
            if (agora >= _olharBateria)
            {
                _olharBateria = agora + 20_000;
                // 2 alcalina, 3 recarregável; o XInput só conta quatro níveis
                _b = N.XEnergia(_i, out var x) && x.Tipo is 2 or 3 ? new(x.Nivel switch { 0 => 5, 1 => 30, 2 => 65, _ => 100 }, false) : default;
            }
            b = _b;
            return true;
        }

        public static Leitura Traduzir(N.XEstado e)
        {
            static float E(short v) => v >= 0 ? v / 32767f : v / 32768f;
            var l = new Leitura { Lx = E(e.Lx), Ly = E(e.Ly), Rx = E(e.Rx), Ry = E(e.Ry), Lt = e.Lt / 255f, Rt = e.Rt / 255f };
            void B(Botao b, int bit) => l.Por(b, (e.Botoes & bit) != 0);
            B(Botao.Cima, 0x0001); B(Botao.Baixo, 0x0002); B(Botao.Esquerda, 0x0004); B(Botao.Direita, 0x0008); B(Botao.Menu, 0x0010); B(Botao.Ver, 0x0020);
            B(Botao.L3, 0x0040); B(Botao.R3, 0x0080); B(Botao.LB, 0x0100); B(Botao.RB, 0x0200); B(Botao.Guia, 0x0400);
            B(Botao.A, 0x1000); B(Botao.B, 0x2000); B(Botao.X, 0x4000); B(Botao.Y, 0x8000);
            return l;
        }

        public override void Vibrar(double forte, double fraco) => N.XVibrar(_i, forte, fraco);
    }

    /// <summary>
    /// Um controle lido direto pelo HID: PlayStation, Switch e os comuns. Uma linha dorme esperando o próximo relatório; não há nada rodando em
    /// volta. Aberto em modo compartilhado: o jogo e o Steam continuam lendo o mesmo controle.
    /// </summary>
    sealed unsafe class FonteHid : Fonte
    {
        enum Tipo { Ds4, Ds5, Switch, Comum }
        readonly Tipo _tipo;
        readonly SafeFileHandle _h;
        readonly IntPtr _previa;            // a descrição do relatório, do Windows; só nos comuns
        readonly N.HidCaps _caps;
        readonly MapaGenerico _mapa;
        readonly Action _caiu;
        readonly object _trava = new();
        Leitura _l; Bateria _b;
        Thread _linha; ManualResetEvent _parar;
        volatile bool _vivo = true;
        int _vez; bool _acordou, _soltouLuz;

        // dos comuns
        readonly (ushort Uso, int Min, int Max, int Bits)[] _eixos = [], _cruzes = [];
        readonly bool[] _botoes = new bool[64]; readonly float[] _valores = []; readonly int[] _sentidos = [];

        /// <summary>Nulo: não é um controle, ou outro programa o prendeu.</summary>
        public static FonteHid Abrir(string caminho, Action caiu)
        {
            if (FonteXInput.EhXInput(caminho)) return null;
            using (var so = N.Espiar(caminho))
            {
                if (so.IsInvalid || !EhControle(so)) return null;
            }
            var h = N.Abrir(caminho, true);
            bool escreve = !h.IsInvalid;
            if (!escreve) { h.Dispose(); h = N.Abrir(caminho, false); }
            if (h.IsInvalid) { h.Dispose(); return null; }
            try { return new FonteHid(caminho, h, escreve, caiu); }
            catch (Exception) { h.Dispose(); throw; }
        }

        static bool EhControle(SafeFileHandle h)
        {
            if (!N.HidD_GetPreparsedData(h, out var p)) return false;
            try { return N.HidP_GetCaps(p, out var c) == N.HidOk && c.Pagina == 1 && c.Uso is 4 or 5; }
            finally { N.HidD_FreePreparsedData(p); }
        }

        FonteHid(string caminho, SafeFileHandle h, bool escreve, Action caiu)
        {
            _h = h; _caiu = caiu;
            var a = new N.HidAtributos { Tamanho = sizeof(N.HidAtributos) };
            N.HidD_GetAttributes(h, ref a);
            if (!N.HidD_GetPreparsedData(h, out _previa)) throw new InvalidOperationException("controle sem descrição");
            N.HidP_GetCaps(_previa, out _caps);
            bool bt = FonteXInput.PorBluetooth(caminho), sony = a.Vid == PlayStation.Sony;
            _tipo = sony && PlayStation.EhDs5(a.Pid) ? Tipo.Ds5 : sony && PlayStation.EhDs4(a.Pid) ? Tipo.Ds4 : a.Vid == SwitchPro.Nintendo && a.Pid == SwitchPro.Pid ? Tipo.Switch : Tipo.Comum;
            bool ps = _tipo is Tipo.Ds4 or Tipo.Ds5, edge = _tipo == Tipo.Ds5 && PlayStation.EhEdge(a.Pid);
            if (_tipo == Tipo.Comum)
            {
                _mapa = MapaGenerico.De(a.Vid, a.Pid);
                (_eixos, _cruzes) = Valores();
                _valores = new float[_eixos.Length]; _sentidos = new int[_cruzes.Length];
            }
            string nome = _tipo switch { Tipo.Ds5 => edge ? "DualSense Edge" : "DualSense", Tipo.Ds4 => "DualShock 4", Tipo.Switch => "Switch Pro", _ => _mapa.Nome ?? N.Produto(h) };
            if (string.IsNullOrWhiteSpace(nome)) nome = "Controle USB";
            Quem = new("hid:" + caminho, FonteXInput.Modelo(a.Vid, a.Pid), nome, _tipo switch { Tipo.Ds5 => Familia.DualSense, Tipo.Ds4 => Familia.DualShock4, Tipo.Switch => Familia.Switch, _ => a.Vid == 0x2DC8 ? Familia.Bitdo : Familia.Generico },
                bt ? Ligacao.Bluetooth : Ligacao.Usb, escreve && _tipo != Tipo.Comum, escreve && ps, edge);
        }

        bool Bt => Quem.Ligacao == Ligacao.Bluetooth;

        ((ushort, int, int, int)[], (ushort, int, int, int)[]) Valores()
        {
            ushort n = _caps.ValoresEntrada;
            var v = new N.HidValor[n];
            if (n == 0 || N.HidP_GetValueCaps(0, v, ref n, _previa) != N.HidOk) return ([], []);
            var todos = new SortedDictionary<ushort, (ushort, int, int, int)>();
            for (int i = 0; i < n; i++)
            {
                if (v[i].Pagina != 1) continue;
                int max = v[i].Max;
                // muito descritor escreve o máximo sem sinal num campo com sinal: 255 chega como -1
                if (max <= v[i].Min) max = v[i].Bits >= 31 ? int.MaxValue : (1 << v[i].Bits) - 1;
                for (int u = v[i].De; u <= Math.Max(v[i].De, v[i].EhFaixa != 0 ? v[i].Ate : v[i].De); u++) todos.TryAdd((ushort)u, ((ushort)u, v[i].Min, max, v[i].Bits));
            }
            return (todos.Where(x => x.Key is >= 0x30 and <= 0x37).Select(x => x.Value).ToArray(), todos.Where(x => x.Key == 0x39).Select(x => x.Value).ToArray());
        }

        // ---------------- leitura ----------------

        public override bool Lendo
        {
            get => _linha != null;
            set
            {
                if (value == Lendo) return;
                if (value)
                {
                    if (_tipo == Tipo.Switch) Acordar();
                    _parar = new ManualResetEvent(false);
                    _linha = new Thread(Laco) { IsBackground = true, Name = "Utilo Gamepad HID" };
                    _linha.Start(_parar);
                }
                else { _parar.Set(); _linha.Join(); _linha = null; _parar.Dispose(); _parar = null; lock (_trava) _l = default; }
            }
        }

        public override bool Ler(out Leitura l, out Bateria b) { lock (_trava) { l = _l; b = _b; } return _vivo; }

        void Laco(object parar)
        {
            using var pronto = new ManualResetEvent(false);
            var o = (N.NativeOverlapped2*)NativeMemory.AllocZeroed((nuint)sizeof(N.NativeOverlapped2));
            int tam = Math.Max(64, (int)_caps.Entrada);
            var b = (byte*)NativeMemory.AllocZeroed((nuint)tam);
            try
            {
                var espera = stackalloc IntPtr[2] { ((ManualResetEvent)parar).SafeWaitHandle.DangerousGetHandle(), pronto.SafeWaitHandle.DangerousGetHandle() };
                while (true)
                {
                    *o = new N.NativeOverlapped2 { Evento = espera[1] };
                    pronto.Reset();
                    if (!N.ReadFile(_h, b, _caps.Entrada, null, o) && Marshal.GetLastWin32Error() != 997 /*ERROR_IO_PENDING*/) { Cair(); return; }
                    bool sair = N.WaitForMultipleObjects(2, espera, false, -1) != 1;
                    // a leitura usa esta memória até terminar: cancelada, ainda é preciso esperar por ela
                    if (sair) N.CancelIoEx(_h, o);
                    bool foi = N.GetOverlappedResult(_h, o, out int n, true);
                    if (sair) return;
                    if (!foi) { Cair(); return; }
                    Chegou(b, n);
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); Cair(); }
            finally { NativeMemory.Free(o); NativeMemory.Free(b); }
        }

        void Cair() { _vivo = false; _caiu(); }

        void Chegou(byte* r, int n)
        {
            if (n <= 0) return;
            var t = new ReadOnlySpan<byte>(r, n);
            lock (_trava)
                switch (_tipo)
                {
                    case Tipo.Ds4: PlayStation.Ler(t, false, Bt, ref _l, ref _b); break;
                    case Tipo.Ds5: PlayStation.Ler(t, true, Bt, ref _l, ref _b); break;
                    case Tipo.Switch: SwitchPro.Ler(t, ref _l, ref _b); break;
                    default: LerComum(r, n); break;
                }
        }

        void LerComum(byte* r, int n)
        {
            var usos = stackalloc ushort[64]; int quantos = 64;
            if (N.HidP_GetUsages(0, 9, 0, usos, ref quantos, _previa, r, n) == N.HidOk)
            {
                Array.Clear(_botoes);
                for (int i = 0; i < quantos; i++) if (usos[i] is >= 1 and <= 64) _botoes[usos[i] - 1] = true;
            }
            for (int i = 0; i < _eixos.Length; i++)
                if (Valor(_eixos[i], r, n) is { } v) _valores[i] = Math.Clamp((float)((v - (double)_eixos[i].Min) / ((double)_eixos[i].Max - _eixos[i].Min) * 2 - 1), -1, 1);
            for (int i = 0; i < _cruzes.Length; i++)
                if (Valor(_cruzes[i], r, n) is { } v)
                {
                    int lados = _cruzes[i].Max - _cruzes[i].Min + 1, s = v - _cruzes[i].Min;
                    var l = new Leitura();
                    PlayStation.Cruz(s < 0 || s >= lados ? 8 : lados == 4 ? s * 2 : s, ref l);
                    _sentidos[i] = (l.Tem(Botao.Cima) ? 1 : 0) | (l.Tem(Botao.Direita) ? 2 : 0) | (l.Tem(Botao.Baixo) ? 4 : 0) | (l.Tem(Botao.Esquerda) ? 8 : 0);
                }
            _l = _mapa.Traduzir(_botoes, _valores, _sentidos);
        }

        int? Valor((ushort Uso, int Min, int Max, int Bits) e, byte* r, int n)
        {
            if (N.HidP_GetUsageValue(0, 1, 0, e.Uso, out int v, _previa, r, n) != N.HidOk) return null;
            return e.Min < 0 && e.Bits is > 0 and < 32 ? v << 32 - e.Bits >> 32 - e.Bits : v;
        }

        // ---------------- vibração e luz ----------------

        public override bool RepeteVibracao => _tipo == Tipo.Switch;

        /// <summary>No cabo, o Pro Controller só fala depois destes comandos; nos dois jeitos, pede o relatório completo e liga o motor.</summary>
        void Acordar()
        {
            if (_acordou) return;
            _acordou = true;
            if (!Bt) foreach (byte c in new byte[] { 2, 3, 2, 4 }) { Mandar([0x80, c]); Thread.Sleep(20); }
            Mandar(SwitchPro.Comando(_vez++, 0x03, 0x30)); Thread.Sleep(20);
            Mandar(SwitchPro.Comando(_vez++, 0x48, 0x01));
        }

        public override void Vibrar(double forte, double fraco)
        {
            static byte B(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
            if (_tipo == Tipo.Switch) { Acordar(); Mandar(SwitchPro.Vibrar(_vez++, Math.Max(forte, fraco))); }
            else if (_tipo != Tipo.Comum) Mandar(PlayStation.Saida(_tipo == Tipo.Ds5, Bt, B(forte), B(fraco), _tipo == Tipo.Ds4 ? _cor : null, _vez++, true));
        }

        (byte, byte, byte)? _cor;       // o DualShock 4 recebe as duas coisas juntas: sem repetir a cor, vibrar apagaria a luz

        public override void Iluminar((byte R, byte G, byte B) cor)
        {
            if (!Quem.Luz) return;
            _cor = cor;
            bool ds5 = _tipo == Tipo.Ds5;
            if (ds5 && !_soltouLuz) { _soltouLuz = true; Mandar(PlayStation.Saida(true, Bt, 0, 0, null, _vez++, false, true)); }
            Mandar(PlayStation.Saida(ds5, Bt, 0, 0, cor, _vez++, false));
        }

        void Mandar(byte[] r)
        {
            // o Windows só aceita o tamanho do maior relatório de saída do aparelho; o que passa do fim vai em zero
            var t = new byte[Math.Max(r.Length, (int)_caps.Saida)]; r.CopyTo(t, 0);
            using var pronto = new ManualResetEvent(false);
            var o = new N.NativeOverlapped2 { Evento = pronto.SafeWaitHandle.DangerousGetHandle() };
            fixed (byte* b = t)
            {
                if (!N.WriteFile(_h, b, t.Length, null, &o) && Marshal.GetLastWin32Error() != 997) return;
                if (!pronto.WaitOne(300)) N.CancelIoEx(_h, &o);
                N.GetOverlappedResult(_h, &o, out _, true);
            }
        }

        public override void Dispose()
        {
            Lendo = false;
            if (_previa != IntPtr.Zero) N.HidD_FreePreparsedData(_previa);
            _h.Dispose();
        }
    }
}
