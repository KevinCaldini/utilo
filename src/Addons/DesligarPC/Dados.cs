using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>A escala de trabalho de um perfil. Os números das duas unidades ficam guardados: trocar de Horas para Dias e voltar não perde nada.</summary>
    sealed class Escala
    {
        public bool Ativa { get; set; }
        /// <summary>"horas" ou "dias".</summary>
        public string Unidade { get; set; } = "horas";
        public int HorasTrabalho { get; set; } = 12;
        public int HorasDescanso { get; set; } = 36;
        public int DiasTrabalho { get; set; } = 7;
        public int DiasDescanso { get; set; } = 14;
        /// <summary>O primeiro dia de trabalho, "aaaa-mm-dd": é daqui que o ciclo é contado.</summary>
        public string Data { get; set; }
        /// <summary>O começo do turno, em minutos desde a meia-noite.</summary>
        public int Comeca { get; set; } = 7 * 60;
        public int Desliga { get; set; } = 19 * 60;

        [JsonIgnore] public bool PorHoras => Unidade != "dias";
        [JsonIgnore] public DateTime Inicio
        {
            get => DateTime.TryParseExact(Data, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : DateTime.Today;
            set => Data = value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        /// <summary>Nunca zero, nunca acima de 30 dias (ou 720 horas).</summary>
        [JsonIgnore] public bool Valida => PorHoras ? Cabe(HorasTrabalho, Agenda.MaximoDeHoras) && Cabe(HorasDescanso, Agenda.MaximoDeHoras) : Cabe(DiasTrabalho, Agenda.MaximoDeDias) && Cabe(DiasDescanso, Agenda.MaximoDeDias);
        static bool Cabe(int v, int maximo) => v >= 1 && v <= maximo;

        public void Acertar()
        {
            if (Unidade != "dias") Unidade = "horas";
            HorasTrabalho = Math.Clamp(HorasTrabalho, 1, Agenda.MaximoDeHoras); HorasDescanso = Math.Clamp(HorasDescanso, 1, Agenda.MaximoDeHoras);
            DiasTrabalho = Math.Clamp(DiasTrabalho, 1, Agenda.MaximoDeDias); DiasDescanso = Math.Clamp(DiasDescanso, 1, Agenda.MaximoDeDias);
            Comeca = Math.Clamp(Comeca, 0, Agenda.MinutosDoDia - 1); Desliga = Math.Clamp(Desliga, 0, Agenda.MinutosDoDia - 1);
            Inicio = Inicio;
        }
    }

    /// <summary>Um agendamento da pessoa: o nome, o desenho e quando o PC desliga.</summary>
    sealed class Perfil
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Nome { get; set; } = "";
        public string Icone { get; set; } = Desenhos.Padrao;
        /// <summary>"#RRGGBB": uma das nove prontas ou a que a pessoa montou.</summary>
        public string Cor { get; set; } = Paleta.Padrao;
        public bool Ligado { get; set; } = true;
        /// <summary>O horário da semana, em minutos desde a meia-noite.</summary>
        public int Minuto { get; set; } = 18 * 60;
        /// <summary>Um bit por dia, a segunda-feira em primeiro.</summary>
        public int Dias { get; set; } = Agenda.SegASex;
        public Escala Escala { get; set; } = new();

        /// <summary>Uma cópia para editar: a guardada só muda no Salvar.</summary>
        public Perfil Copia(bool outro = false)
        {
            var p = JsonSerializer.Deserialize<Perfil>(JsonSerializer.Serialize(this));
            if (outro) p.Id = Guid.NewGuid().ToString("N");
            return p;
        }

        public bool Igual(Perfil o) => JsonSerializer.Serialize(this) == JsonSerializer.Serialize(o);

        public void Acertar()
        {
            if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N");
            Nome = (Nome ?? "").Trim();
            if (!Desenhos.Tem(Icone)) Icone = Desenhos.Padrao;
            if (Paleta.Ler(Cor) == null) Cor = Paleta.Padrao;
            Minuto = Math.Clamp(Minuto, 0, Agenda.MinutosDoDia - 1); Dias &= Agenda.Todos;
            (Escala ??= new()).Acertar();
        }
    }

    /// <summary>O timer de uma vez só. Andando, guarda o instante de desligar (UTC): suspender ou reiniciar não o atrasa. Pausado, guarda o que falta.</summary>
    sealed class Contagem
    {
        public DateTimeOffset? Alvo { get; set; }
        public double? Restante { get; set; }
        /// <summary>O tempo pedido, em segundos: a barra do andamento.</summary>
        public double Total { get; set; }

        // o que estava nos campos da última vez
        public int Dias { get; set; }
        public int Horas { get; set; } = 1;
        public int Minutos { get; set; }
        public int Segundos { get; set; }

        [JsonIgnore] public bool Ativa => Alvo != null || Restante != null;
        [JsonIgnore] public bool Pausada => Restante != null;
        public TimeSpan Falta(DateTimeOffset agora)
        {
            var t = Restante is { } r ? TimeSpan.FromSeconds(r) : Alvo is { } a ? a - agora : TimeSpan.Zero;
            return t < TimeSpan.Zero ? TimeSpan.Zero : t;
        }
        public void Limpar() { Alvo = null; Restante = null; Total = 0; }
    }

    /// <summary>Gravado em %APPDATA%\Utilo\DesligarPC\config.json.</summary>
    sealed class Config
    {
        public int Versao { get; set; } = 1;
        public List<Perfil> Perfis { get; set; } = new();
        public Contagem Timer { get; set; } = new();
        /// <summary>O "Adiar 10 min" de um perfil.</summary>
        public DateTimeOffset? Adiado { get; set; }
        /// <summary>De qual perfil é o adiado.</summary>
        public string AdiadoDe { get; set; }
        /// <summary>Os horários de perfil até aqui já foram resolvidos: desligou, foi adiado ou a pessoa cancelou.</summary>
        public DateTimeOffset? Resolvido { get; set; }
        /// <summary>Fecha à força o programa que segurar o desligamento.</summary>
        public bool Forcar { get; set; }
        /// <summary>A aba da última vez: "agendado" ou "timer".</summary>
        public string Aba { get; set; } = "agendado";

        public void Acertar()
        {
            Versao = 1;
            Perfis = (Perfis ?? new()).Where(p => p != null).ToList();
            foreach (var p in Perfis) p.Acertar();
            // um arquivo copiado à mão pode repetir a identidade
            foreach (var g in Perfis.GroupBy(p => p.Id)) foreach (var p in g.Skip(1)) p.Id = Guid.NewGuid().ToString("N");
            var t = Timer ??= new();
            (t.Dias, t.Horas, t.Minutos, t.Segundos) = Agenda.Limitar(t.Dias, t.Horas, t.Minutos, t.Segundos);
            if (t.Restante is { } r) { t.Alvo = null; if (!(r > 0 && r <= Agenda.MaximoDoTimer.TotalSeconds)) t.Limpar(); }
            // o relógio do PC voltou no tempo
            var agora = DateTimeOffset.UtcNow;
            if (t.Alvo is { } a && a - agora > Agenda.MaximoDoTimer) t.Limpar();
            if (Resolvido - agora > TimeSpan.FromMinutes(5)) Resolvido = null;
            if (Adiado - agora > TimeSpan.FromMinutes(Vigia.MinutosDeAdiar)) { Adiado = null; AdiadoDe = null; }
            if (Aba != "timer") Aba = "agendado";
        }
    }
}
