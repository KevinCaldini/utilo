using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Supressor de ruído com IA: o RNNoise 0.2, da Xiph.Org (BSD de 3 cláusulas, terceiros/rnnoise), uma rede neural pequena que roda
    /// só no processador. Tira chiado, ventoinha e teclado também enquanto a pessoa fala; o Noise Gate só cala as pausas.
    ///
    /// O modelo trabalha em blocos de 480 quadros a 48000 Hz e devolve o som com 960 quadros de atraso. Aqui:
    /// - microfone em outra taxa sobe para 48000 Hz antes e desce depois, por uma fração exata (<see cref="Racional"/>);
    /// - a mistura é feita a 48000 Hz com o som original atrasado nos mesmos 960 quadros e passado no mesmo corte de graves do modelo,
    ///   então os dois lados estão sempre alinhados e a mistura nunca fica oca;
    /// - dois lados iguais (microfone mono) usam um modelo só; no primeiro quadro diferente, o segundo lado nasce como cópia do primeiro.
    ///
    /// <see cref="Processar"/> roda na linha de áudio: não aloca nem trava. Quem cria é a linha de controle. Em 0 % ele nem é chamado.
    /// </summary>
    public sealed unsafe class Supressor : IDisposable
    {
        const int Bloco = 480, Taxa = 48000;
        internal const int Atraso = 960;
        const float Escala = 32768f;                     // o modelo espera a amplitude de 16 bits
        const int Aquecer = Taxa / 5, Troca = Taxa / 50; // 200 ms calado aprendendo o ruído, 20 ms de passagem

        readonly Estado _e, _d;
        readonly Racional _sobe, _desce;                 // nulos: o microfone já está em 48000 Hz
        readonly int _taxa;
        readonly float[] _entra = new float[(Bloco + Maximo) * 2];         // a 48000 Hz, esperando completar um bloco
        readonly float[] _sai;                                             // na taxa do microfone, pronto para entregar
        readonly float[] _atrasado = new float[Atraso * 2];
        readonly float[] _x = new float[Bloco], _ye = new float[Bloco], _yd = new float[Bloco], _bloco = new float[Bloco * 2];
        const int Maximo = 4096 * 6;                     // o maior bloco da fonte, vindo de 8000 Hz
        int _temEntra, _temSai, _posAtraso;
        double _he0, _he1, _hd0, _hd1;                   // o corte de graves do som original
        bool _dois, _ligado, _estreia;
        int _aquecendo;
        float _passa, _mistura, _agindo;

        Supressor(int taxa, bool desdeOComeco)
        {
            _taxa = taxa;
            _e = new Estado(); _d = new Estado();
            if (taxa != Taxa) { _sobe = new Racional(taxa, Taxa); _desce = new Racional(Taxa, taxa); }
            _sai = new float[(2 * 4096 + 4 * Math.Max(Bloco, taxa / 100)) * 2];
            _estreia = desdeOComeco;
        }

        /// <summary>Nulo: não há como neste PC ou nesta taxa (já registrado); o microfone segue sem o supressor.</summary>
        /// <param name="desdeOComeco">O microfone está abrindo agora: o ruído não escapa nem no primeiro instante.</param>
        public static Supressor Criar(int taxa, bool desdeOComeco)
        {
            if (!Biblioteca.Pronta || taxa < 8000 || !Racional.Serve(taxa, Taxa)) return null;
            try { return new Supressor(taxa, desdeOComeco); }
            catch (Exception ex) when (ex is OutOfMemoryException or InvalidOperationException) { Falha.Registrar(ex); return null; }
        }

        /// <summary>O modelo não carregou neste PC.</summary>
        public static bool Falhou => Biblioteca.Falhou;

        /// <summary>Limpa o bloco estéreo no lugar. "Quanto" vai de 0 (desliga, com uma passagem suave) a 1. Devolve quanto do som ele tirou agora, de 0 a 1.</summary>
        public float Processar(float[] b, int quadros, float quanto)
        {
            if (quanto <= 0 && !_ligado) return 0;
            if (!_ligado) Zerar();
            bool parando = quanto <= 0;
            if (!parando && _mistura == 0) _mistura = quanto;     // a passagem já faz a entrada

            // 1. para 48000 Hz e para o modelo, de 480 em 480
            for (int i = 0, n = quadros * 2; i < n; i++) if (!float.IsFinite(b[i])) b[i] = 0;    // um valor inválido ficaria na memória do modelo para sempre
            if (_sobe == null) { Array.Copy(b, 0, _entra, _temEntra * 2, quadros * 2); _temEntra += quadros; }
            else _temEntra += _sobe.Converter(b, quadros, _entra, _temEntra);
            int feito = 0;
            for (; _temEntra - feito >= Bloco; feito += Bloco) Limpar(feito, parando ? _mistura : quanto);
            if (feito > 0) { _temEntra -= feito; Array.Copy(_entra, feito * 2, _entra, 0, _temEntra * 2); }

            // 2. de volta, na mesma quantidade que entrou. O que faltar no começo vira a espera fixa do supressor
            int falta = Math.Max(0, quadros - _temSai);
            if (falta > 0) { Array.Copy(_sai, 0, _sai, falta * 2, _temSai * 2); Array.Clear(_sai, 0, falta * 2); _temSai += falta; }
            float passo = 1f / Math.Max(1, _taxa / (Taxa / Troca));
            for (int q = 0, k = 0; q < quadros; q++, k += 2)
            {
                if (parando) _passa = Math.Max(0, _passa - passo);
                else if (_aquecendo > 0) _aquecendo--;
                else if (_passa < 1) _passa = Math.Min(1, _passa + passo);
                b[k] += (_sai[k] - b[k]) * _passa; b[k + 1] += (_sai[k + 1] - b[k + 1]) * _passa;
            }
            _temSai -= quadros; Array.Copy(_sai, quadros * 2, _sai, 0, _temSai * 2);
            if (parando && _passa <= 0) { _ligado = false; _agindo = 0; }
            return _agindo * _passa;
        }

        void Zerar()
        {
            _e.Zerar(); _dois = false;
            _sobe?.Zerar(); _desce?.Zerar();
            Array.Clear(_atrasado); _posAtraso = _temEntra = _temSai = 0;
            _he0 = _he1 = _hd0 = _hd1 = 0;
            _mistura = _agindo = 0;
            // ligado no meio da conversa, o som original continua até o modelo estar pronto
            _passa = _estreia ? 1 : 0; _aquecendo = _estreia ? 0 : (int)((long)Aquecer * _taxa / Taxa);
            _estreia = false; _ligado = true;
        }

        /// <summary>Um bloco de 480 quadros de <see cref="_entra"/>: modelo, mistura alinhada e volta à taxa do microfone.</summary>
        void Limpar(int de, float quanto)
        {
            int o = de * 2;
            if (!_dois)
                for (int i = 0; i < Bloco; i++) if (_entra[o + i * 2] != _entra[o + i * 2 + 1]) { _d.Copiar(_e); _dois = true; break; }
            bool bom = Modelo(_e, o, _ye);
            if (_dois) bom &= Modelo(_d, o + 1, _yd);
            var yd = _dois ? _yd : _ye;

            float passo = (quanto - _mistura) / Bloco; double antes = 0, depois = 0;
            for (int i = 0; i < Bloco; i++)
            {
                _mistura += passo;
                float e = Graves(_entra[o + i * 2], ref _he0, ref _he1), d = Graves(_entra[o + i * 2 + 1], ref _hd0, ref _hd1);
                int p = _posAtraso * 2;
                float se = _atrasado[p], sd = _atrasado[p + 1];
                _atrasado[p] = e; _atrasado[p + 1] = d;
                if (++_posAtraso == Atraso) _posAtraso = 0;
                float re = bom ? se + (_ye[i] / Escala - se) * _mistura : se, rd = bom ? sd + (yd[i] / Escala - sd) * _mistura : sd;
                _bloco[i * 2] = re; _bloco[i * 2 + 1] = rd;
                antes += se * se + sd * sd; depois += re * re + rd * rd;
            }
            _mistura = quanto;
            _agindo = antes < 1e-7 ? 0 : Math.Clamp(1 - (float)Math.Sqrt(depois / antes), 0, 1);

            if (_desce == null) { Array.Copy(_bloco, 0, _sai, _temSai * 2, Bloco * 2); _temSai += Bloco; }
            else _temSai += _desce.Converter(_bloco, Bloco, _sai, _temSai);
        }

        bool Modelo(Estado m, int o, float[] y)
        {
            for (int i = 0; i < Bloco; i++) _x[i] = _entra[o + i * 2] * Escala;
            m.Passar(_x, y);
            for (int i = 0; i < Bloco; i++) if (!float.IsFinite(y[i])) { m.Zerar(); return false; }
            return true;
        }

        /// <summary>O mesmo corte abaixo de ~20 Hz que o modelo aplica na entrada (rnnoise_process_frame).</summary>
        static float Graves(float x, ref double m0, ref double m1)
        {
            double y = x + m0;
            m0 = m1 + (-2 * (double)x + 1.99599 * y);
            m1 = x - 0.99600 * y;
            return (float)y;
        }

        public void Dispose() { _e.Dispose(); _d.Dispose(); }

        // ---------------- a biblioteca ----------------

        /// <summary>A memória do modelo para um lado. Solta sozinha, mesmo que a fonte morra enquanto ela nasce.</summary>
        sealed class Estado : SafeHandle
        {
            public Estado() : base(IntPtr.Zero, true)
            {
                SetHandle(Biblioteca.Criar(IntPtr.Zero));
                if (IsInvalid) throw new InvalidOperationException("o modelo do supressor não foi criado");
            }
            public override bool IsInvalid => handle == IntPtr.Zero;
            protected override bool ReleaseHandle() { Biblioteca.Soltar(handle); return true; }

            public void Zerar() => Biblioteca.Iniciar(handle, IntPtr.Zero);
            public void Copiar(Estado de) => Buffer.MemoryCopy((void*)de.handle, (void*)handle, Biblioteca.Tamanho, Biblioteca.Tamanho);
            public void Passar(float[] x, float[] y) { fixed (float* px = x, py = y) Biblioteca.Passar(handle, py, px); }
        }

        /// <summary>rnnoise.dll, ao lado da DLL da extensão. Sem ela (ou num PC em que não carrega), tudo segue sem o supressor.</summary>
        static class Biblioteca
        {
            public static readonly delegate* unmanaged[Cdecl]<IntPtr, IntPtr> Criar;
            public static readonly delegate* unmanaged[Cdecl]<IntPtr, void> Soltar;
            public static readonly delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int> Iniciar;
            public static readonly delegate* unmanaged[Cdecl]<IntPtr, float*, float*, float> Passar;
            public static readonly int Tamanho;
            public static readonly bool Pronta;
            static volatile bool _falhou;
            public static bool Falhou => _falhou;

            static Biblioteca()
            {
                try
                {
                    var l = NativeLibrary.Load(Path.Combine(Path.GetDirectoryName(typeof(Supressor).Assembly.Location) ?? "", "rnnoise.dll"));
                    Criar = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)NativeLibrary.GetExport(l, "rnnoise_create");
                    Soltar = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(l, "rnnoise_destroy");
                    Iniciar = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int>)NativeLibrary.GetExport(l, "rnnoise_init");
                    Passar = (delegate* unmanaged[Cdecl]<IntPtr, float*, float*, float>)NativeLibrary.GetExport(l, "rnnoise_process_frame");
                    Tamanho = ((delegate* unmanaged[Cdecl]<int>)NativeLibrary.GetExport(l, "rnnoise_get_size"))();
                    Pronta = ((delegate* unmanaged[Cdecl]<int>)NativeLibrary.GetExport(l, "rnnoise_get_frame_size"))() == Bloco;
                }
                catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or IOException) { Falha.Registrar(ex); }
                _falhou = !Pronta;
            }
        }
    }

    /// <summary>
    /// Troca de taxa por uma fração exata (44100 para 48000 é 160/147), com filtro simétrico: não muda o tom, não acumula erro e
    /// atrasa todas as frequências igual. Estéreo intercalado, sem alocar depois de criado.
    /// </summary>
    sealed class Racional
    {
        const int MaxFases = 4096;
        readonly int _l, _m, _n;
        readonly float[] _t;
        readonly float[] _b;
        int _tem, _fase;

        static int Mdc(int a, int b) { while (b != 0) (a, b) = (b, a % b); return a; }
        public static bool Serve(int a, int b) { int g = Mdc(a, b); return a / g <= MaxFases && b / g <= MaxFases; }

        public Racional(int de, int para)
        {
            int g = Mdc(de, para);
            _l = para / g; _m = de / g;
            double razao = Math.Min(1.0, (double)para / de), corte = 0.93 * razao, beta = 7.5;
            _n = (int)Math.Ceiling(32 / razao / 4) * 4;
            _t = new float[_l * _n];
            double meio = _n / 2.0;
            for (int f = 0; f < _l; f++)
            {
                double soma = 0;
                for (int k = 0; k < _n; k++)
                {
                    double x = k - (meio - 1) - (double)f / _l, u = x / meio;
                    double jan = Math.Abs(u) >= 1 ? 0 : Bessel(beta * Math.Sqrt(1 - u * u)) / Bessel(beta);
                    double s = (Math.Abs(x) < 1e-9 ? corte : Math.Sin(Math.PI * corte * x) / (Math.PI * x)) * jan;
                    _t[f * _n + k] = (float)s; soma += s;
                }
                for (int k = 0; k < _n; k++) _t[f * _n + k] /= (float)soma;
            }
            _b = new float[(_n + 4096 + _m + 8) * 2];
            Zerar();
        }

        static double Bessel(double x)
        {
            double s = 1, t = 1;
            for (int k = 1; k < 40; k++) { t *= x / (2 * k) * (x / (2 * k)); s += t; if (t < s * 1e-12) break; }
            return s;
        }

        public void Zerar() { Array.Clear(_b); _tem = _n - 1; _fase = 0; }

        /// <summary>Converte e escreve em "saida" a partir do quadro "onde". Devolve quantos quadros escreveu.</summary>
        public int Converter(float[] x, int quadros, float[] saida, int onde)
        {
            Array.Copy(x, 0, _b, _tem * 2, quadros * 2); _tem += quadros;
            int pos = 0, fez = 0;
            for (; pos + _n <= _tem; fez++)
            {
                float e = 0, d = 0;
                var t = _t.AsSpan(_fase * _n, _n); var b = _b.AsSpan(pos * 2, _n * 2);
                for (int k = 0; k < t.Length; k++) { e += b[k * 2] * t[k]; d += b[k * 2 + 1] * t[k]; }
                saida[(onde + fez) * 2] = e; saida[(onde + fez) * 2 + 1] = d;
                _fase += _m; pos += _fase / _l; _fase %= _l;
            }
            // o passo pode ir além do que chegou: a sobra negativa não existe, porque _n é sempre maior que um passo
            _tem -= pos; Array.Copy(_b, pos * 2, _b, 0, _tem * 2);
            return fez;
        }
    }
}
