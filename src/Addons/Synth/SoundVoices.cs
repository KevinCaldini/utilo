using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MeltySynth;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Quem transforma notas em som. Midi e Gerar são só da linha do áudio e não criam nada; o resto acontece antes, na linha de fundo.
    /// </summary>
    abstract class Som : IDisposable
    {
        public int Taxa { get; protected init; }
        public string Nome { get; init; }
        public abstract void Midi(uint msg);
        /// <summary>Preenche os dois lados com os próximos quadros.</summary>
        public abstract void Gerar(Span<float> esquerda, Span<float> direita);
        public virtual void Dispose() { }
    }

    /// <summary>
    /// SoundFont (.sf2) tocado pelo MeltySynth, dentro do próprio Utilo: o piano de fábrica e os arquivos da pessoa. Todas as notas e o eco
    /// são reservados na criação.
    /// </summary>
    sealed class SoundFontVoice : Som
    {
        /// <summary>O MeltySynth calcula de 64 em 64 quadros (1,3 ms), e a mensagem que chega vale a partir do próximo pedaço.</summary>
        const int Pedaco = 64, Notas = 128;
        /// <summary>O volume de fábrica dele é baixo: uma nota só mal passava de 5% da escala.</summary>
        const float Ganho = 1.25f;
        readonly Synthesizer _s;

        public SoundFontVoice(SoundFont sf, int banco, int timbre, int taxa)
        {
            Taxa = taxa;
            // o MeltySynth vai de 16 a 192 kHz; as poucas placas fora disso não têm como tocar
            _s = new Synthesizer(sf, new SynthesizerSettings(taxa) { BlockSize = Pedaco, MaximumPolyphony = Notas, EnableReverbAndChorus = true }) { MasterVolume = Ganho };
            _s.ProcessMidiMessage(0, 0xB0, 0, Math.Clamp(banco, 0, 127));
            _s.ProcessMidiMessage(0, 0xC0, timbre, 0);
            // a primeira passagem compila o caminho inteiro: sem isto a primeira nota da pessoa sairia engasgada
            Span<float> e = stackalloc float[256], d = stackalloc float[256];
            _s.NoteOn(0, 60, 1);
            for (int i = 0; i < 8; i++) _s.Render(e, d);
            _s.NoteOffAll(true);
            for (int i = 0; i < 4; i++) _s.Render(e, d);
        }

        public override void Midi(uint m)
        {
            int tipo = Mensagem.Tipo(m), a = Mensagem.Um(m), b = Mensagem.Dois(m);
            if (m == Mensagem.Silencio) { _s.ProcessMidiMessage(0, 0xB0, 64, 0); _s.NoteOffAll(false); return; }
            // o banco e os ajustes de fábrica do timbre não são do teclado
            if (tipo == 0xB0 && a is (0 or 32 or 120 or 121 or 123)) return;
            _s.ProcessMidiMessage(0, tipo, a, b);
        }

        public override void Gerar(Span<float> e, Span<float> d) => _s.Render(e, d);
    }

    /// <summary>Um SoundFont na memória, com os nomes dos timbres.</summary>
    sealed class ArquivoSf2
    {
        /// <summary>O arquivo fica inteiro na memória enquanto toca. Passando disso, o Utilo ficaria grande demais.</summary>
        public const long Maximo = 1L << 30;
        public sealed record Timbre(int Banco, int Numero, string Nome);

        public string Caminho { get; private init; }
        public SoundFont Dados { get; private init; }
        public IReadOnlyList<Timbre> Timbres { get; private init; }

        public static string DeFabrica => Path.Combine(Path.GetDirectoryName(typeof(ArquivoSf2).Assembly.Location) ?? "", "utilo-piano.sf2");

        /// <summary>Lê o arquivo (linha de fundo). Um problema vira <see cref="SemSom"/>, com o texto para a pessoa.</summary>
        public static ArquivoSf2 Ler(string caminho)
        {
            try
            {
                var f = new FileInfo(caminho);
                if (!f.Exists) throw new SemSom("O arquivo do SoundFont não está mais lá.");
                if (f.Length > Maximo) throw new SemSom("Este SoundFont tem mais de 1 GB. Escolha um menor.");
                using var s = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
                var sf = new SoundFont(s);
                var t = sf.Presets.Where(p => p.BankNumber < 128).OrderBy(p => p.BankNumber).ThenBy(p => p.PatchNumber).Select(p => new Timbre(p.BankNumber, p.PatchNumber, p.Name.Trim())).ToList();
                if (t.Count == 0) t = sf.Presets.Select(p => new Timbre(p.BankNumber, p.PatchNumber, p.Name.Trim())).ToList();
                if (t.Count == 0) throw new SemSom("Este SoundFont não tem nenhum timbre.");
                return new ArquivoSf2 { Caminho = caminho, Dados = sf, Timbres = t };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); throw new SemSom("Não deu para ler o SoundFont."); }
            catch (Exception ex) when (ex is not SemSom and not OutOfMemoryException) { Falha.Registrar(ex); throw new SemSom("O arquivo não é um SoundFont (.sf2) que dê para tocar."); }
            catch (OutOfMemoryException ex) { Falha.Registrar(ex); throw new SemSom("Não há memória livre para este SoundFont."); }
        }
    }

    /// <summary>O instrumento não abriu. O texto é o que a pessoa lê.</summary>
    sealed class SemSom : Exception { public SemSom(string texto) : base(texto) { } }
}
