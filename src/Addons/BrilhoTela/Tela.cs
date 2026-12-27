using System;
using System.Collections.Generic;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>Uma tela no painel: os dados dela, o que se sabe do monitor agora e a fila que fala com ele. Só na linha da interface.</summary>
    sealed class Tela
    {
        public DadosDaTela Dados;
        public Fila Fila;
        public string Id => Dados.Id;
        public string Nome => Dados.Nome;
        public ConfigDaTela Config => Settings.Atual.De(Id);

        /// <summary>O monitor responde por DDC/CI? null enquanto não se perguntou.</summary>
        public bool? Responde;
        /// <summary>O brilho do próprio monitor (0 a 100); null: é o Windows que escurece.</summary>
        public int? BrilhoDoMonitor, Contraste, Volume;
        public uint MaxBrilho = 100, MaxContraste = 100, MaxVolume = 100;
        public byte? EntradaAtual;
        /// <summary>null enquanto o monitor não contou o que sabe fazer.</summary>
        public Capacidades Capacidades;
        /// <summary>Sobe a cada ajuste da pessoa: uma leitura pedida antes dele não passa por cima.</summary>
        public int Toques;

        public int Brilho => BrilhoDoMonitor ?? Config.BrilhoPeloWindows;
        public IReadOnlyList<Entrada> Entradas => Capacidades?.Entradas ?? Array.Empty<Entrada>();
        public Tipo Tipo => Enum.TryParse<Tipo>(Config.Tipo, out var t) ? t : Dados.Tipo;
        public int BrilhoPadrao => BrilhoDoMonitor == null ? 100 : Config.BrilhoDeAntes ?? 100;

        public event Action Mudou;
        public void Avisar() => Mudou?.Invoke();
    }
}
