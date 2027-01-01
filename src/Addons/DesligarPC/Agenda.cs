using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>
    /// As contas de quando desligar, sem tela e sem relógio próprio: quem chama diz que horas são. Tudo na hora do relógio da parede (sem fuso); só o
    /// <see cref="Vigia"/> converte para o instante de verdade.
    /// </summary>
    static class Agenda
    {
        public const int MaximoDeDias = 30, MaximoDeHoras = 30 * 24, MinutosDoDia = 24 * 60;

        /// <summary>O primeiro desligamento do perfil depois deste momento; nulo se ele não tem nenhum (sem dia marcado, por exemplo).</summary>
        public static DateTime? Proximo(Perfil p, DateTime depois)
            => p.Escala.Ativa ? DaEscala(p.Escala, depois) : DaSemana(p.Dias, p.Minuto, depois);

        /// <summary>Os próximos, em ordem.</summary>
        public static List<DateTime> Proximos(Perfil p, DateTime depois, int quantos)
        {
            var l = new List<DateTime>();
            while (l.Count < quantos && Proximo(p, depois) is { } d) { l.Add(d); depois = d; }
            return l;
        }

        // ---------------- dias da semana ----------------

        static DateTime? DaSemana(int dias, int minuto, DateTime depois)
        {
            for (int i = 0; i <= 7; i++)
            {
                var d = depois.Date.AddDays(i).AddMinutes(minuto);
                if (d > depois && (dias & Bit(d.DayOfWeek)) != 0) return d;
            }
            return null;
        }

        /// <summary>O bit do dia, com a segunda-feira em primeiro: a ordem dos botões na tela.</summary>
        public static int Bit(DayOfWeek d) => 1 << ((int)d + 6) % 7;
        public const int SegASex = 0b0011111, Todos = 0b1111111;

        // ---------------- escala ----------------

        /// <summary>
        /// A escala é um ciclo de trabalho e descanso que se repete a partir da data de início. Por horas, cada turno começa um ciclo inteiro depois do anterior,
        /// e o PC desliga sempre à mesma distância do começo. Por dias, ele desliga em todo dia de trabalho, no horário escolhido.
        /// </summary>
        static DateTime? DaEscala(Escala e, DateTime depois)
        {
            if (!e.Valida) return null;
            var inicio = e.Inicio.Date.AddMinutes(e.Comeca);
            if (e.PorHoras)
            {
                double ciclo = (e.HorasTrabalho + e.HorasDescanso) * 60.0;
                var primeiro = inicio.AddMinutes(MinutosAteDesligar(e));
                double voltas = depois < primeiro ? 0 : Math.Floor((depois - primeiro).TotalMinutes / ciclo) + 1;
                return primeiro.AddMinutes(voltas * ciclo);
            }
            // turno que vira a noite (das 22:00 às 06:00): desliga no dia seguinte ao do trabalho
            int desliga = e.Desliga + (e.Desliga <= e.Comeca ? MinutosDoDia : 0), dias = e.DiasTrabalho + e.DiasDescanso;
            // o último dia de trabalho que pode ter ficado para trás, e daí em diante; nunca antes do começo
            var dia = depois.Date.AddDays(-1);
            if (dia < e.Inicio.Date) dia = e.Inicio.Date;
            for (int i = 0; i <= dias + 1; i++, dia = dia.AddDays(1))
            {
                if ((dia - e.Inicio.Date).Days % dias >= e.DiasTrabalho) continue;
                var d = dia.AddMinutes(desliga);
                if (d > depois) return d;
            }
            return null;
        }

        /// <summary>
        /// Escala por horas: do começo do turno até desligar. O horário escolhido vale para o primeiro turno e é entendido como o mais perto do fim dele: num turno
        /// de 12 horas das 07:00, 19:00 são 12 horas e 19:30 são 12 horas e meia.
        /// </summary>
        public static int MinutosAteDesligar(Escala e)
        {
            int fim = e.HorasTrabalho * 60, resto = (e.Desliga - e.Comeca + MinutosDoDia) % MinutosDoDia;
            int perto = (int)Math.Round((fim - resto) / (double)MinutosDoDia, MidpointRounding.AwayFromZero) * MinutosDoDia + resto;
            return perto <= 0 ? perto + MinutosDoDia : perto;
        }

        /// <summary>O horário em que o primeiro turno de uma escala por horas termina.</summary>
        public static int FimDoTurno(int comeca, int horas) => (comeca + horas * 60) % MinutosDoDia;

        // ---------------- timer ----------------

        public static readonly TimeSpan MaximoDoTimer = TimeSpan.FromDays(MaximoDeDias);

        /// <summary>
        /// Os quatro campos do timer dentro do limite: até 29 dias, 23:59:59; com 30 dias, exatamente 30, e o resto vira zero.
        /// </summary>
        public static (int D, int H, int M, int S) Limitar(int d, int h, int m, int s)
        {
            d = Math.Clamp(d, 0, MaximoDeDias);
            return d == MaximoDeDias ? (d, 0, 0, 0) : (d, Math.Clamp(h, 0, 23), Math.Clamp(m, 0, 59), Math.Clamp(s, 0, 59));
        }

        // ---------------- textos ----------------

        public static readonly string[] Semana = { "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb", "Dom" };
        public static string Dia(DateTime d) => Semana[((int)d.DayOfWeek + 6) % 7];
        public static string Hora(int minuto) => $"{minuto / 60:00}:{minuto % 60:00}";

        /// <summary>"Ter, 29/12 às 18:00" (com o ano, se não for o de agora).</summary>
        public static string Quando(DateTime d, DateTime agora, bool segundos = false)
            => $"{Dia(d)}, {d.ToString(d.Year == agora.Year ? "dd/MM" : "dd/MM/yyyy", CultureInfo.InvariantCulture)} às {d.ToString(segundos ? "HH:mm:ss" : "HH:mm", CultureInfo.InvariantCulture)}";

        /// <summary>"Seg, 28/12/2026".</summary>
        public static string Data(DateTime d) => $"{Dia(d)}, {d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";

        /// <summary>O que o perfil faz, numa linha: "Seg a Sex às 18:00", "Escala de 12 x 36 horas".</summary>
        public static string Resumo(Perfil p)
        {
            var e = p.Escala;
            if (e.Ativa) return e.PorHoras ? $"Escala de {e.HorasTrabalho} x {e.HorasDescanso} horas" : $"Escala de {e.DiasTrabalho} x {e.DiasDescanso} dias, às {Hora(e.Desliga)}";
            return p.Dias == 0 ? "Nenhum dia escolhido" : $"{Dias(p.Dias)} às {Hora(p.Minuto)}";
        }

        public static string Dias(int dias)
        {
            if (dias == Todos) return "Todos os dias";
            if (dias == SegASex) return "Seg a Sex";
            var l = Enumerable.Range(0, 7).Where(i => (dias & 1 << i) != 0).Select(i => Semana[i]).ToList();
            return l.Count < 2 ? string.Concat(l) : string.Join(", ", l.Take(l.Count - 1)) + " e " + l[^1];
        }

        /// <summary>Quanto falta, em duas partes: "2 dias e 3 h", "3 h e 20 min", "menos de 1 min".</summary>
        public static string Falta(TimeSpan t)
        {
            if (t < TimeSpan.FromMinutes(1)) return "menos de 1 min";
            int d = (int)t.TotalDays;
            string dias = d == 1 ? "1 dia" : d + " dias", horas = t.Hours + " h", min = t.Minutes + " min";
            return d > 0 ? t.Hours > 0 ? $"{dias} e {horas}" : dias : t.Hours > 0 ? t.Minutes > 0 ? $"{horas} e {min}" : horas : min;
        }
    }
}
