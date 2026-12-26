using System;
using System.Linq;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>Uma <see cref="Luz"/> pronta para ser desenhada quadro a quadro: as cores já lidas e as contas feitas. Desenhar não cria nada.</summary>
    abstract class Tocador
    {
        public double Brilho { get; private init; }
        /// <summary>Uma luz que não muda nunca: um quadro basta.</summary>
        public virtual bool Parada => false;
        /// <param name="rascunho">Do tamanho de "sai", para misturar duas etapas.</param>
        public abstract void Pintar(ReadOnlySpan<Ponto> leds, Span<uint> sai, Span<uint> rascunho, double ms);

        public static uint[] Ler(System.Collections.Generic.IEnumerable<string> cores) =>
            cores.Select(CorDoBotao.Ler).Where(c => c != null).Select(c => RgbEffects.De(c.Value.R, c.Value.G, c.Value.B)).DefaultIfEmpty(0u).ToArray();

        static readonly uint[] Roda = Ler(RgbPresets.Etapas[1].Cores);

        public static Tocador De(Luz l)
        {
            double b = Math.Clamp(l.Brilho, 0, 100) / 100.0;
            if (l.Tipo == TipoDeLuz.Sequencia && l.Etapas.Count > 0) return new CustomSequencePlayer(l) { Brilho = b };
            if (l.Tipo == TipoDeLuz.Efeito) return new DeUmEfeito(RgbPresets.Achar(l.Efeito).Movimento, l.Ciclo, Ler(l.Cores)) { Brilho = b };
            if (l.Tipo == TipoDeLuz.Sequencia) return new DeUmEfeito(Movimento.Fixa, 1000, Ler(l.Cores)) { Brilho = b };
            // o modo da peça, imitado: na prévia, e quando ela está dividida e cada parte mostra uma coisa
            var m = RgbPresets.Parecido(l.Modo);
            int ciclo = RgbPresets.CicloDa(l.Velocidade);
            return new DeUmEfeito(m, m == Movimento.Fundir ? ciclo / 2 : ciclo, l.Modo == "Off" ? [0u] : SemCor(l) ? Roda : m == Movimento.Fixa ? [Ler(l.Cores)[0]] : Ler(l.Cores)) { Brilho = b };
        }

        /// <summary>O modo da peça escolhe as cores sozinho; as guardadas nele não valem.</summary>
        public static bool SemCor(Luz l) => l.Aleatoria || RgbPresets.Parecido(l.Modo) == Movimento.ArcoIris || l.Modo is "Color Cycle" or "Spectrum Cycle" or "Cycle";

        sealed class DeUmEfeito(Movimento m, double ciclo, uint[] cores) : Tocador
        {
            public override bool Parada => m == Movimento.Fixa;
            public override void Pintar(ReadOnlySpan<Ponto> leds, Span<uint> sai, Span<uint> rascunho, double ms) => RgbEffects.Pintar(m, leds, sai, ms, ciclo, cores);
        }
    }

    /// <summary>
    /// A sequência do Modo Personalizado: uma etapa atrás da outra, cada uma com o próprio efeito, cores, duração, ciclo e passo da animação, e
    /// de volta ao começo quando se repete.
    /// </summary>
    sealed class CustomSequencePlayer : Tocador
    {
        readonly record struct Parte(Movimento Movimento, uint[] Cores, double Inicio, double Duracao, double Ciclo, double Passo);
        readonly Parte[] _partes;
        readonly bool _repete, _suave;
        /// <summary>A sequência inteira, em ms.</summary>
        public double Total { get; }

        public CustomSequencePlayer(Luz l)
        {
            _repete = l.Repetir; _suave = l.Suavizar; _partes = new Parte[l.Etapas.Count];
            for (int i = 0; i < _partes.Length; i++) { var e = l.Etapas[i]; _partes[i] = new(e.Movimento, Ler(e.Cores), Total, e.Duracao, e.Ciclo, e.Passo); Total += e.Duracao; }
        }

        public override bool Parada => _partes.Length == 1 && _partes[0].Movimento == Movimento.Fixa;

        /// <summary>Que etapa está tocando, e em que ponto dela (0 a 1).</summary>
        public (int Etapa, double Ponto) Onde(double ms)
        {
            double t = _repete ? ms % Total : Math.Min(ms, Total - 1);
            int i = 0; while (i < _partes.Length - 1 && t >= _partes[i].Inicio + _partes[i].Duracao) i++;
            return (i, (t - _partes[i].Inicio) / _partes[i].Duracao);
        }

        public override void Pintar(ReadOnlySpan<Ponto> leds, Span<uint> sai, Span<uint> rascunho, double ms)
        {
            // sem repetir, a última etapa continua para sempre
            bool acabou = !_repete && ms >= Total;
            var (i, _) = Onde(ms); ref readonly var p = ref _partes[i];
            double dentro = acabou ? ms - p.Inicio : (_repete ? ms % Total : ms) - p.Inicio;
            Uma(p, leds, sai, dentro);
            double entrada = Math.Min(500, p.Duracao / 3);
            if (!_suave || acabou || dentro >= entrada || _partes.Length == 1 || i == 0 && (!_repete || ms < Total)) return;
            ref readonly var antes = ref _partes[i == 0 ? _partes.Length - 1 : i - 1];
            Uma(antes, leds, rascunho, antes.Duracao + dentro);
            float k = (float)(dentro / entrada);
            for (int n = 0; n < sai.Length; n++) sai[n] = RgbEffects.Mistura(rascunho[n], sai[n], k);
        }

        static void Uma(in Parte p, ReadOnlySpan<Ponto> leds, Span<uint> sai, double t) =>
            RgbEffects.Pintar(p.Movimento, leds, sai, p.Passo > 0 ? Math.Floor(t / p.Passo) * p.Passo : t, p.Ciclo, p.Cores);
    }
}
