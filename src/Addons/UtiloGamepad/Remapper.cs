using System;
using System.Collections.Generic;
using N = Utilo.Addons.Gamepad.GamepadNative;

namespace Utilo.Addons.Gamepad
{
    /// <summary>A parte do perfil que o serviço usa, tirada na linha da interface. Nunca muda: mudou o perfil, entra outro.</summary>
    sealed class Plano
    {
        public readonly Acao[] Mapa = new Acao[Enum.GetValues<Botao>().Length];
        public readonly Analogico Esquerdo, Direito;
        public readonly int FolgaLt, FolgaRt;
        public readonly bool Envia;

        public Plano(Perfil p)
        {
            foreach (var b in Enum.GetValues<Botao>()) Mapa[(int)b] = p.Da(b);
            Esquerdo = p.Esquerdo; Direito = p.Direito; FolgaLt = p.FolgaLt; FolgaRt = p.FolgaRt; Envia = p.Remapeia;
        }
    }

    /// <summary>
    /// Transforma botões e analógicos em teclas, cliques e movimento do mouse, pelo SendInput. Toda tecla que desce aqui sobe aqui: ao soltar o
    /// botão, trocar de perfil, desligar o controle ou parar.
    /// </summary>
    sealed class Remapper
    {
        const int Ctrl = 0xA2, Shift = 0xA0, Alt = 0xA4, Windows = 0x5B;
        readonly Acao[] _seguras = new Acao[Enum.GetValues<Botao>().Length];
        readonly Dictionary<int, int> _teclas = [];      // tecla e quantos botões a seguram
        readonly bool[] _sentidos = new bool[8];          // cima, baixo, esquerda e direita de cada analógico
        readonly UsoDoAnalogico[] _usos = new UsoDoAnalogico[2];
        double _dx, _dy, _rx, _ry;
        long _antes;
        bool _algo;

        public void Executar(in Leitura l, Plano p, long agora)
        {
            double dt = Math.Clamp(agora - _antes, 1, 50) / 1000.0; _antes = agora;
            for (int i = 0; i < p.Mapa.Length; i++)
            {
                var b = (Botao)i;
                // o gatilho vale como botão assim que passa da folga, e só volta um pouco abaixo dela: parado na beirada não fica piscando
                bool apertado = b switch
                {
                    Botao.LT => l.Lt > Limite(p.FolgaLt, _seguras[i] != null), Botao.RT => l.Rt > Limite(p.FolgaRt, _seguras[i] != null), _ => l.Tem(b),
                };
                var quer = apertado && p.Mapa[i].Envia ? p.Mapa[i] : null;
                if (quer == _seguras[i]) continue;
                if (_seguras[i] is { } velha) Agir(velha, false);
                _seguras[i] = quer;
                if (quer != null) Agir(quer, true);
            }
            Mover(0, l.Lx, l.Ly, p.Esquerdo, dt); Mover(1, l.Rx, l.Ry, p.Direito, dt);
        }

        static float Limite(int folga, bool seguro) => Math.Max(0.02f, folga / 100f - (seguro ? 0.03f : 0));

        public void Soltar()
        {
            if (!_algo) return;
            _algo = false;
            for (int i = 0; i < _seguras.Length; i++) if (_seguras[i] is { } a) { _seguras[i] = null; Agir(a, false); }
            for (int i = 0; i < _sentidos.Length; i++) if (_sentidos[i]) { _sentidos[i] = false; Tecla(Seta(_usos[i / 4], i % 4), false); }
            _algo = false; _dx = _dy = _rx = _ry = 0;
        }

        void Mover(int qual, float x, float y, Analogico a, double dt)
        {
            bool eraTecla = _usos[qual] is UsoDoAnalogico.Wasd or UsoDoAnalogico.Setas;
            if (_usos[qual] != a.Uso && eraTecla)
                for (int i = 0; i < 4; i++) if (_sentidos[qual * 4 + i]) { _sentidos[qual * 4 + i] = false; Tecla(Seta(_usos[qual], i), false); }
            _usos[qual] = a.Uso;
            if (a.Uso == UsoDoAnalogico.Jogo) return;
            var (tx, ty) = StickMath.Tratar(x, y, a);
            switch (a.Uso)
            {
                case UsoDoAnalogico.Mouse:
                    // 1500 pontos por segundo no fim do curso; a fração fica para a próxima, senão o movimento lento não sai do lugar
                    _dx += tx * 1500 * dt; _dy -= ty * 1500 * dt;
                    int ix = (int)_dx, iy = (int)_dy; _dx -= ix; _dy -= iy;
                    if (ix != 0 || iy != 0) Mouse(0x0001, ix, iy, 0);
                    break;
                case UsoDoAnalogico.Rolagem:
                    _ry += ty * 2400 * dt; _rx += tx * 2400 * dt;
                    int ry = (int)(_ry / 40) * 40, rx = (int)(_rx / 40) * 40; _ry -= ry; _rx -= rx;
                    if (ry != 0) Mouse(0x0800, 0, 0, ry);
                    if (rx != 0) Mouse(0x1000, 0, 0, rx);
                    break;
                default:
                    Sentido(0, ty > 0.35f); Sentido(1, ty < -0.35f); Sentido(2, tx < -0.35f); Sentido(3, tx > 0.35f);
                    break;
            }
            void Sentido(int i, bool sim)
            {
                int k = qual * 4 + i;
                if (_sentidos[k] == sim) return;
                _sentidos[k] = sim; Tecla(Seta(a.Uso, i), sim);
            }
        }

        static int Seta(UsoDoAnalogico uso, int i) => uso == UsoDoAnalogico.Setas ? new[] { 0x26, 0x28, 0x25, 0x27 }[i] : "WSAD"[i];

        void Agir(Acao a, bool desce)
        {
            switch (a.Tipo)
            {
                case TipoDeAcao.Mouse:
                    var (opcao, dado) = a.Mouse switch
                    {
                        AcaoDoMouse.Esquerdo => (desce ? 0x0002 : 0x0004, 0), AcaoDoMouse.Direito => (desce ? 0x0008 : 0x0010, 0), AcaoDoMouse.Meio => (desce ? 0x0020 : 0x0040, 0),
                        AcaoDoMouse.Voltar => (desce ? 0x0080 : 0x0100, 1), AcaoDoMouse.Avancar => (desce ? 0x0080 : 0x0100, 2),
                        AcaoDoMouse.RodaCima => (desce ? 0x0800 : 0, 120), _ => (desce ? 0x0800 : 0, -120),
                    };
                    if (opcao != 0) Mouse(opcao, 0, 0, dado);
                    break;
                case TipoDeAcao.Midia: Tecla(a.Tecla, desce); break;
                case TipoDeAcao.Tecla:
                    if (!desce && a.Tecla > 0) Tecla(a.Tecla, false);
                    if ((a.Junto & 1) != 0) Tecla(Ctrl, desce);
                    if ((a.Junto & 2) != 0) Tecla(Shift, desce);
                    if ((a.Junto & 4) != 0) Tecla(Alt, desce);
                    if ((a.Junto & 8) != 0) Tecla(Windows, desce);
                    if (desce && a.Tecla > 0) Tecla(a.Tecla, true);
                    break;
            }
        }

        /// <summary>Dois botões na mesma tecla: ela desce com o primeiro e só sobe quando o último a solta.</summary>
        unsafe void Tecla(int vk, bool desce)
        {
            _teclas.TryGetValue(vk, out int n);
            _teclas[vk] = n = Math.Max(0, n + (desce ? 1 : -1));
            if (desce ? n != 1 : n != 0) return;
            _algo = true;
            var (scan, estendida) = N.Fisica(vk);
            var e = new N.Entrada { Tipo = 1, Vk = (ushort)vk, Scan = scan, OpcoesDoTeclado = (estendida ? 1 : 0) | (desce ? 0 : 2) };
            N.SendInput(1, &e, sizeof(N.Entrada));
        }

        unsafe void Mouse(int opcoes, int dx, int dy, int dado)
        {
            _algo = true;
            var e = new N.Entrada { Dx = dx, Dy = dy, Dado = dado, OpcoesDoMouse = opcoes };
            N.SendInput(1, &e, sizeof(N.Entrada));
        }
    }
}
