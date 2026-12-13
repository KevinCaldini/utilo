using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Utilo.Addons.Lembretes
{
    /// <summary>
    /// Um lembrete. Toca no horário (Start) do dia certo; se o PC estava desligado nessa hora, ainda toca quando ele
    /// ligar, desde que seja antes do "tocar até" (Until). Sem "tocar até", só vale o minuto marcado.
    /// </summary>
    public sealed class Reminder
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Title { get; set; } = "";
        public string Message { get; set; } = "";
        /// <summary>"nunca" (só na data), "diario" ou "semana" (nos dias marcados).</summary>
        public string Repeat { get; set; } = "nunca";
        public DateTime Date { get; set; } = DateTime.Today;
        /// <summary>Dias da semana (0 = domingo ... 6 = sábado), quando Repeat = "semana".</summary>
        public List<int> Days { get; set; } = new() { 1, 2, 3, 4, 5 };
        /// <summary>"HH:mm".</summary>
        public string Start { get; set; } = "09:00";
        /// <summary>"HH:mm" ou vazio.</summary>
        public string Until { get; set; } = "";
        public bool Voice { get; set; }
        /// <summary>Voz natural (Piper): "faber", "cadu" ou "jeff".</summary>
        public string VoiceName { get; set; } = "faber";
        /// <summary>Nome da saída de som para a voz (vazio = a padrão do Windows).</summary>
        public string Device { get; set; } = "";
        public bool Enabled { get; set; } = true;
        /// <summary>Quando tocou pela última vez (para não tocar duas vezes na mesma ocorrência).</summary>
        public DateTime? LastFired { get; set; }
        /// <summary>Adiado até essa hora.</summary>
        public DateTime? SnoozeUntil { get; set; }
        public DateTime Created { get; set; } = DateTime.Now;

        public static bool TryTime(string s, out TimeSpan t)
        {
            t = default;
            if (string.IsNullOrWhiteSpace(s)) return false;
            var p = s.Trim().Split(':');
            if (p.Length != 2 || !int.TryParse(p[0], out int h) || !int.TryParse(p[1], out int m) || h < 0 || h > 23 || m < 0 || m > 59) return false;
            t = new TimeSpan(h, m, 0);
            return true;
        }

        bool OnDay(DateTime day) => Repeat switch
        {
            "diario" => true,
            "semana" => Days.Contains((int)day.DayOfWeek),
            _ => day.Date == Date.Date,
        };

        /// <summary>Janela de uma ocorrência no dia (início e fim), ou null se não toca nesse dia.</summary>
        public (DateTime from, DateTime to)? Window(DateTime day)
        {
            if (!OnDay(day) || !TryTime(Start, out var st)) return null;
            var from = day.Date + st;
            var to = from.AddSeconds(59);
            if (TryTime(Until, out var un))
            {
                var u = day.Date + un;
                if (u <= from) u = u.AddDays(1); // "até" depois da meia-noite
                to = u;
            }
            return (from, to);
        }

        /// <summary>Ocorrência que está valendo agora e ainda não tocou.</summary>
        public bool Due(DateTime now)
        {
            if (!Enabled) return false;
            if (SnoozeUntil is DateTime sn) return now >= sn;
            foreach (var day in new[] { now.Date, now.Date.AddDays(-1) })
            {
                if (Window(day) is not var (from, to)) continue;
                if (now >= from && now <= to && (LastFired == null || LastFired < from)) return true;
            }
            return false;
        }

        /// <summary>Próxima vez que vai tocar (para a lista).</summary>
        public DateTime? Next(DateTime now)
        {
            if (!Enabled) return null;
            if (SnoozeUntil is DateTime sn) return sn;
            for (int i = -1; i < 370; i++)
            {
                var day = now.Date.AddDays(i);
                if (Window(day) is not var (from, to)) continue;
                if (to < now || (LastFired != null && LastFired >= from)) continue;
                return from;
            }
            return null;
        }

        static readonly CultureInfo Br = new("pt-BR");
        static readonly string[] Short = { "Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb" };

        /// <summary>"Hoje às 14:30", "Todo dia às 08:00", "Seg, Qua e Sex às 08:00"...</summary>
        public string When()
        {
            string at = " às " + Start;
            switch (Repeat)
            {
                case "diario": return "Todo dia" + at;
                case "semana":
                    var d = Days.OrderBy(x => x).ToList();
                    if (d.Count == 7) return "Todo dia" + at;
                    if (d.SequenceEqual(new[] { 1, 2, 3, 4, 5 })) return "Segunda a sexta" + at;
                    if (d.SequenceEqual(new[] { 0, 6 })) return "Fim de semana" + at;
                    var names = d.Select(x => Short[x]).ToList();
                    return (names.Count > 1 ? string.Join(", ", names.Take(names.Count - 1)) + " e " + names[^1] : names.FirstOrDefault() ?? "Nenhum dia") + at;
                default:
                    return Day(Date) + at;
            }
        }

        public static string Day(DateTime d)
        {
            var t = DateTime.Today;
            if (d.Date == t) return "Hoje";
            if (d.Date == t.AddDays(1)) return "Amanhã";
            if (d.Date == t.AddDays(-1)) return "Ontem";
            var s = d.ToString(d.Year == t.Year ? "ddd, d 'de' MMM" : "d 'de' MMM 'de' yyyy", Br).Replace(".", "");
            return char.ToUpper(s[0]) + s[1..];
        }

        public Reminder Clone() => (Reminder)MemberwiseClone() is var r ? Fix(r) : null;
        Reminder Fix(Reminder r) { r.Days = new List<int>(Days); return r; }
    }

    public sealed class Settings
    {
        public double PanelHeight { get; set; }
    }

    public static class Store
    {
        public static string Root => Disk.AppData("Lembretes");
        static string ListPath => Path.Combine(Root, "lembretes.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

        public static List<Reminder> Items { get; private set; } = new();
        public static event Action Changed;

        public static void Load()
        {
            try { if (File.Exists(ListPath)) Items = JsonSerializer.Deserialize<List<Reminder>>(File.ReadAllText(ListPath), Json) ?? new(); }
            catch (Exception ex) { Shell.Log("ler lembretes: " + ex.Message); Items = new(); }
        }

        public static void Save(bool notify = true)
        {
            try { Disk.WriteAtomic(ListPath, JsonSerializer.Serialize(Items, Json)); }
            catch (Exception ex) { Shell.Log("gravar lembretes: " + ex.Message); }
            if (notify) Changed?.Invoke();
        }

        public static void Put(Reminder r)
        {
            int i = Items.FindIndex(x => x.Id == r.Id);
            if (i >= 0) Items[i] = r; else Items.Add(r);
            Save();
        }

        public static void Remove(string id)
        {
            Items.RemoveAll(x => x.Id == id);
            Save();
        }
    }
}
