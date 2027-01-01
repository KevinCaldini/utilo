using System;
using System.Threading;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Um timbre dentro do <see cref="Conjunto"/>: o som e o que é só dele na mistura. A interface muda os números a qualquer hora, e a linha do
    /// áudio anda até eles em 10 ms, sem estalo.
    /// </summary>
    sealed class Voz
    {
        public Som Som { get; }
        public Voz(Som som) => Som = som;

        volatile float _ganho = 1, _lado = 0.5f, _forca = 0.5f;
        /// <summary>De 0 a 1; no meio, o volume de fábrica.</summary>
        public double Ganho { set => _ganho = (float)(4 * value * value); }
        /// <summary>De 0 (esquerda) a 1 (direita).</summary>
        public double Lado { set => _lado = (float)value; }
        /// <summary>Quanto a tecla pesa, de 0 a 1; no meio, como ela vem.</summary>
        public double Forca { set => _forca = (float)value; }
        /// <summary>Ainda não é hora de ser ouvido: o som certo está sendo aberto dentro do plugin.</summary>
        public volatile bool Calado;
        /// <summary>A pessoa o calou: some e volta em 10 ms. Ele continua recebendo as notas e o pedal, para voltar no ponto certo.</summary>
        public volatile bool Mudo;
        /// <summary>Vai embora: some em 10 ms, e aí a linha do áudio não olha mais para ele.</summary>
        public volatile bool Sai;
        public volatile bool Saiu;

        volatile float _pedal; volatile bool _segura;
        /// <summary>Com o pedal ativo, quanto a nota ainda soa depois de a tecla subir (<see cref="Instrumento.SegundosDoPedal"/>).</summary>
        public double Pedal { set => _pedal = (float)Instrumento.SegundosDoPedal(value); }
        /// <summary>O pedal fica sempre por conta daqui: só assim uma nota sozinha pode acabar com ele apertado (<see cref="Mensagem.DeVez"/>).</summary>
        public bool Segura { set => _segura = value; }

        // ---- só da linha do áudio ----
        internal bool Conhecida, Andando; float _e, _d;
        // o pedal por conta do Utilo: o instrumento não sabe dele, e cada tecla que sobe espera aqui a hora do soltar dela
        bool _daqui, _pisado; uint _doPedal = Mensagem.Controle(Mensagem.Sustentar, 0); readonly long[] _falta = new long[128]; readonly uint[] _solta = new uint[128];

        void Soltar(int n) { if (_falta[n] == 0) return; _falta[n] = 0; Som.Midi(_solta[n]); }

        /// <summary>
        /// Passa o tempo das notas presas pelo pedal, antes de cada bloco. Quem acaba recebe um soltar comum, e o fim é o do próprio instrumento:
        /// serve igual ao plugin e ao SoundFont, e não toca nas notas que ainda estão no prazo.
        /// </summary>
        internal void Passar(int quadros)
        {
            float s = _pedal; bool quer = s > 0 || _segura;
            if (quer != _daqui)
            {
                _daqui = quer;
                if (quer) { if (_pisado) Som.Midi(Mensagem.Controle(Mensagem.Sustentar, 0)); }
                else { Som.Midi(_doPedal); for (int n = 0; n < 128; n++) Soltar(n); }
            }
            if (!_daqui) return;
            long teto = s > 0 ? (long)(s * Som.Taxa) : long.MaxValue;
            for (int n = 0; n < 128; n++) if (_falta[n] > 0 && (_falta[n] = Math.Min(_falta[n], teto) - quadros) <= 0) { _falta[n] = 0; Som.Midi(_solta[n]); }
        }

        /// <param name="semNoticia">O teclado ainda não contou do pedal: com um tempo escolhido, ele vale assim mesmo.</param>
        internal void Midi(uint m, bool semNoticia = false)
        {
            int nota = Mensagem.Um(m); bool deVez = (m & Mensagem.DeVez) != 0; m &= ~Mensagem.DeVez;
            if (Mensagem.EhPedal(m))
            {
                _doPedal = m; _pisado = Mensagem.Dois(m) >= 64;
                if (_daqui) { if (!_pisado) for (int n = 0; n < 128; n++) Soltar(n); return; }
            }
            else if (m == Mensagem.Silencio) { _pisado = false; _doPedal = Mensagem.Controle(Mensagem.Sustentar, 0); Array.Clear(_falta); }
            // a mesma tecla de novo: a nota de antes solta, e a nova começa do zero
            else if (Mensagem.Aperta(m)) Soltar(nota);
            else if (_daqui && (_pisado || semNoticia && _pedal > 0) && !deVez && Mensagem.Solta(m)) { _falta[nota] = _pedal > 0 ? (long)(_pedal * Som.Taxa) : long.MaxValue; _solta[nota] = m; return; }
            if (_forca != 0.5f && Mensagem.Aperta(m)) m = Mensagem.Nota(Mensagem.Um(m), Math.Clamp((int)MathF.Round(Mensagem.Dois(m) * (0.5f + _forca)), 1, 127)) | m & 0xF;
            Som.Midi(m);
        }

        internal void Somar(ReadOnlySpan<float> e, ReadOnlySpan<float> d, Span<float> paraE, Span<float> paraD)
        {
            float g = Sai || Calado || Mudo ? 0 : _ganho, passo = 1f / (0.01f * Som.Taxa), ae = g * MathF.Min(1, 2 * (1 - _lado)), ad = g * MathF.Min(1, 2 * _lado);
            for (int i = 0; i < e.Length; i++)
            {
                _e = _e < ae ? MathF.Min(ae, _e + passo) : MathF.Max(ae, _e - passo); _d = _d < ad ? MathF.Min(ad, _d + passo) : MathF.Max(ad, _d - passo);
                paraE[i] += e[i] * _e; paraD[i] += d[i] * _d;
            }
            if (Sai && _e == 0 && _d == 0) Saiu = true;
        }
    }

    /// <summary>
    /// Vários timbres ao mesmo tempo, tocados pelas mesmas teclas. Os plugins fazem a conta deles em paralelo, cada um no seu programa: todos são
    /// avisados primeiro, e só depois o som de cada um é esperado. A linha do áudio lê uma lista que nunca muda; entrar ou sair troca a lista inteira.
    /// </summary>
    sealed class Conjunto : Som
    {
        volatile Voz[] _vozes = Array.Empty<Voz>();
        readonly float[] _e = new float[LinhaDeSom.Maior], _d = new float[LinhaDeSom.Maior];
        readonly bool _semPressa;
        int _pedal; volatile int _voltas;
        /// <summary>Só da linha do áudio: as teclas que chegam agora vêm de um teclado que ainda não contou do pedal.</summary>
        public bool SemNoticia;

        /// <param name="semPressa">Fora do tempo real (vídeo): espera cada plugin o quanto ele precisar.</param>
        public Conjunto(int taxa, bool semPressa = false) { Taxa = taxa; _semPressa = semPressa; }

        // ---------------- linha de fundo ----------------

        /// <summary>A música que vai tocar tem notas que acabam com o pedal apertado.</summary>
        public bool Segura { set { foreach (var v in _vozes) v.Segura = value; } }

        public void Entrar(Voz v) { var l = _vozes; Array.Resize(ref l, l.Length + 1); l[^1] = v; _vozes = l; }

        /// <summary>Some com um timbre sem estalo e volta quando a linha do áudio já o largou.</summary>
        public void Tirar(Voz v, bool tocando)
        {
            v.Sai = true;
            for (int i = 0; tocando && !v.Saiu && i < 60; i++) Thread.Sleep(5);
            _vozes = Array.FindAll(_vozes, x => x != v);
            int volta = _voltas;
            for (int i = 0; tocando && _voltas - volta < 2 && i < 40; i++) Thread.Sleep(2);
        }

        // ---------------- linha do áudio ----------------

        public override void Midi(uint m)
        {
            if (Mensagem.EhPedal(m)) _pedal = Mensagem.Dois(m); else if (m == Mensagem.Silencio) _pedal = 0;
            foreach (var v in _vozes) if (v.Conhecida) v.Midi(m, SemNoticia);
        }

        public override void Gerar(Span<float> e, Span<float> d)
        {
            _voltas++;
            var l = _vozes;
            e.Clear(); d.Clear();
            // quem acabou de entrar não viu o pedal descer
            foreach (var v in l) if (!v.Conhecida) { v.Conhecida = true; if (_pedal > 0) v.Midi(Mensagem.Controle(Mensagem.Sustentar, _pedal)); }
            foreach (var v in l) v.Passar(e.Length);
            foreach (var v in l) v.Andando = !v.Saiu && (v.Som is not VstVoice p || p.Pedir(e.Length));
            // o prazo é um só para todos: a duração do bloco. Passando disso o som já falhou
            long prazo = _semPressa ? long.MaxValue : System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency * Math.Max(3, 1000L * e.Length / Taxa) / 1000;
            var be = _e.AsSpan(0, e.Length); var bd = _d.AsSpan(0, d.Length);
            foreach (var v in l)
            {
                // um plugin que caiu não faz a rampa: sai na hora
                if (!v.Andando) { if (v.Sai) v.Saiu = true; continue; }
                if (v.Som is VstVoice p) { if (!p.Receber(be, bd, prazo)) { if (v.Sai) v.Saiu = true; continue; } } else v.Som.Gerar(be, bd);
                v.Somar(be, bd, e, d);
            }
        }
    }
}
