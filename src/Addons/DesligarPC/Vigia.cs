using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>Um desligamento marcado: o instante e de quem é.</summary>
    /// <param name="Perfil">Nulo: é o timer.</param>
    sealed record Marcado(DateTimeOffset Quando, Perfil Perfil, bool Adiado = false)
    {
        public string Nome => Perfil == null ? "Timer" : Perfil.Nome.Length > 0 ? Perfil.Nome : "Agendamento";
    }

    /// <summary>O que vem a seguir, calculado do que está guardado. Sem relógio próprio: dá para testar com qualquer hora.</summary>
    static class Fila
    {
        /// <summary>
        /// Quanto um horário pode ter passado e ainda valer. Mais do que isso, o PC estava suspenso ou desligado: ligar o notebook de manhã não pode desligá-lo por
        /// causa do horário da noite anterior.
        /// </summary>
        public static readonly TimeSpan Tolerancia = TimeSpan.FromMinutes(1);

        public static Marcado Proximo(Config c, DateTimeOffset agora, TimeZoneInfo fuso)
        {
            var l = new List<Marcado>();
            if (c.Timer.Alvo is { } alvo && Vale(alvo, agora)) l.Add(new(alvo, null));
            if (c.Adiado is { } adiado && Vale(adiado, agora)) l.Add(new(adiado, c.Perfis.FirstOrDefault(p => p.Id == c.AdiadoDe) ?? new Perfil { Nome = "Adiado" }, true));
            var desde = agora - Tolerancia;
            if (c.Resolvido is { } r && r > desde) desde = r;
            foreach (var p in c.Perfis.Where(p => p.Ligado)) if (DoPerfil(p, desde, fuso) is { } q) l.Add(new(q, p));
            return l.OrderBy(m => m.Quando).FirstOrDefault();
        }

        static bool Vale(DateTimeOffset q, DateTimeOffset agora) => q >= agora - Tolerancia;

        /// <summary>O próximo do perfil depois deste instante.</summary>
        public static DateTimeOffset? DoPerfil(Perfil p, DateTimeOffset depois, TimeZoneInfo fuso)
            => Agenda.Proximo(p, TimeZoneInfo.ConvertTime(depois, fuso).DateTime) is { } d ? Instante(d, fuso) : null;

        /// <summary>A hora da parede vira um instante. A que não existe (o relógio adiantou) vale uma hora depois.</summary>
        static DateTimeOffset Instante(DateTime d, TimeZoneInfo fuso)
        {
            d = DateTime.SpecifyKind(d, DateTimeKind.Unspecified);
            if (fuso.IsInvalidTime(d)) d = d.AddHours(1);
            return new DateTimeOffset(d, fuso.GetUtcOffset(d));
        }

        /// <summary>Tira o timer e o adiado que passaram com o PC suspenso ou desligado. Verdadeiro se tirou algum.</summary>
        public static bool Vencidos(Config c, DateTimeOffset agora)
        {
            bool tirou = false;
            if (c.Timer.Alvo is { } t && !Vale(t, agora)) { c.Timer.Limpar(); tirou = true; }
            if (c.Adiado is { } a && !Vale(a, agora)) { c.Adiado = null; c.AdiadoDe = null; tirou = true; }
            return tirou;
        }

        /// <summary>Este horário já foi tratado: os que caem junto com ele (ou antes) também não voltam.</summary>
        public static void Resolver(Config c, Marcado m, DateTimeOffset agora)
        {
            var ate = m.Quando > agora ? m.Quando : agora;
            if (c.Timer.Alvo <= ate) c.Timer.Limpar();
            if (c.Adiado <= ate) { c.Adiado = null; c.AdiadoDe = null; }
            if (!(c.Resolvido >= ate)) c.Resolvido = ate;
        }
    }

    /// <summary>
    /// Quem espera a hora. Um relógio só, marcado para o próximo acontecimento (o aviso, um minuto antes); sem nada agendado, nem ele existe. Suspender o PC ou acertar
    /// o relógio do Windows refaz a conta.
    /// </summary>
    static class Vigia
    {
        public static readonly TimeSpan Antes = TimeSpan.FromSeconds(60);
        public const int MinutosDeAdiar = 10;
        // o relógio do WPF não passa de 24 dias, e um intervalo enorme atrasa: de tempos em tempos a conta é refeita
        static readonly TimeSpan Longe = TimeSpan.FromHours(6);

        static DispatcherTimer _relogio;
        static Dispatcher _ui;
        static Aviso _aviso;

        public static Config Atual { get; private set; } = new();
        static string Arquivo => Path.Combine(Disk.AppData("DesligarPC"), "config.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

        /// <summary>Mudou algum horário, o timer ou um perfil: quem mostra refaz.</summary>
        public static event Action Mudou;

        public static void Start()
        {
            _ui = Dispatcher.CurrentDispatcher;
            Atual = Disk.Load<Config>(Arquivo, Json) ?? new();
            Atual.Acertar();
            SystemEvents.PowerModeChanged += Energia;
            SystemEvents.TimeChanged += Relogio;
            Marcar();
        }

        public static void Stop()
        {
            SystemEvents.PowerModeChanged -= Energia;
            SystemEvents.TimeChanged -= Relogio;
            _relogio?.Stop(); _relogio = null;
            _aviso?.Fechar(); _aviso = null;
            Mudou = null;
        }

        static void Energia(object s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) _ui?.BeginInvoke(new Action(Marcar)); }
        static void Relogio(object s, EventArgs e) => _ui?.BeginInvoke(new Action(() => { TimeZoneInfo.ClearCachedData(); Marcar(); }));

        /// <summary>A conta de novo, agora. O aviso chama quando percebe que o PC dormiu no meio do minuto dele.</summary>
        public static void Conferir() { _aviso?.Fechar(); _aviso = null; Marcar(); }

        /// <summary>Guarda e refaz a conta do próximo.</summary>
        public static void Salvar() { Gravar(); Marcar(); }

        /// <summary>Só guarda: nada que mude um horário.</summary>
        public static void Gravar()
        {
            try { Disk.WriteAtomic(Arquivo, JsonSerializer.Serialize(Atual, Json)); }
            catch (Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        public static Marcado Proximo() => Fila.Proximo(Atual, DateTimeOffset.UtcNow, TimeZoneInfo.Local);

        /// <summary>O próximo de um perfil só, sem os que já foram cancelados.</summary>
        public static DateTimeOffset? Do(Perfil p)
        {
            var desde = DateTimeOffset.UtcNow;
            if (Atual.Resolvido is { } r && r > desde) desde = r;
            return Fila.DoPerfil(p, desde, TimeZoneInfo.Local);
        }

        static void Marcar()
        {
            if (_ui == null) return;
            var agora = DateTimeOffset.UtcNow;
            if (Fila.Vencidos(Atual, agora)) { Shell.Log("um horário passou com o PC suspenso ou desligado: não vale mais"); Gravar(); }
            var m = Proximo();
            _relogio?.Stop();
            if (m == null) { _relogio = null; _aviso?.Fechar(); _aviso = null; }
            else
            {
                var falta = m.Quando - agora - Antes;
                if (falta <= TimeSpan.Zero) Avisar(m);
                else
                {
                    _aviso?.Fechar(); _aviso = null;
                    _relogio ??= Novo();
                    _relogio.Interval = falta < Longe ? falta : Longe;
                    _relogio.Start();
                }
            }
            Mudou?.Invoke();
        }

        static DispatcherTimer Novo() { var t = new DispatcherTimer(DispatcherPriority.Normal); t.Tick += (_, __) => Marcar(); return t; }

        /// <summary>O cartão do último minuto. A hora que já passou há pouco (o PC acabou de voltar da suspensão) ganha o minuto inteiro.</summary>
        static void Avisar(Marcado m)
        {
            if (_aviso?.De is { } de && de.Quando == m.Quando) return;
            _aviso?.Fechar();
            var agora = DateTimeOffset.UtcNow;
            _aviso = new Aviso(m, m.Quando > agora ? m.Quando : agora + Antes);
            _aviso.Mostrar();
        }

        // ---------------- o que a pessoa faz no aviso ----------------

        public static void Cancelar(Marcado m) { Shell.Log("cancelado no aviso: " + (m.Perfil == null ? "timer" : "perfil")); Resolver(m); Salvar(); }

        public static void Adiar(Marcado m)
        {
            Resolver(m);
            var para = DateTimeOffset.UtcNow.AddMinutes(MinutosDeAdiar);
            if (m.Perfil == null) { Atual.Timer.Alvo = para; Atual.Timer.Total = MinutosDeAdiar * 60; }
            else { Atual.Adiado = para; Atual.AdiadoDe = m.Perfil.Id; }
            Shell.Log("adiado por 10 minutos");
            Salvar();
        }

        /// <summary>Chegou a hora. O horário é dado por resolvido e gravado antes: o PC que volta a ligar não desliga outra vez por ele.</summary>
        public static void Desligar(Marcado m)
        {
            Resolver(m); Salvar();
            Desligamento.Agora(Atual.Forcar);
        }

        static void Resolver(Marcado m) { _aviso?.Fechar(); _aviso = null; Fila.Resolver(Atual, m, DateTimeOffset.UtcNow); }

        // ---------------- timer ----------------

        public static void Iniciar(TimeSpan t)
        {
            if (t <= TimeSpan.Zero || t > Agenda.MaximoDoTimer) return;
            var c = Atual.Timer;
            c.Limpar(); c.Alvo = DateTimeOffset.UtcNow + t; c.Total = t.TotalSeconds;
            Salvar();
        }

        public static void Pausar()
        {
            var c = Atual.Timer;
            if (c.Alvo == null) return;
            c.Restante = Math.Max(1, c.Falta(DateTimeOffset.UtcNow).TotalSeconds); c.Alvo = null;
            Salvar();
        }

        public static void Retomar()
        {
            var c = Atual.Timer;
            if (c.Restante is not { } r) return;
            c.Alvo = DateTimeOffset.UtcNow.AddSeconds(r); c.Restante = null;
            Salvar();
        }

        public static void PararTimer() { Atual.Timer.Limpar(); Salvar(); }
        public static void PararAdiado() { Atual.Adiado = null; Atual.AdiadoDe = null; Salvar(); }

        // ---------------- perfis ----------------

        /// <summary>
        /// Perfil novo ou mudado. O horário dele que acabou de passar não vale: salvar às 18:02 um perfil das 18:00 marca o de amanhã.
        /// </summary>
        public static void Guardar(Perfil p)
        {
            p.Acertar();
            int i = Atual.Perfis.FindIndex(x => x.Id == p.Id);
            if (i < 0) Atual.Perfis.Add(p); else Atual.Perfis[i] = p;
            DaquiEmDiante();
            Salvar();
        }

        public static void Ligar(Perfil p, bool sim) { p.Ligado = sim; if (sim) DaquiEmDiante(); if (!sim) SoltarAdiado(p); Salvar(); }

        public static Perfil Duplicar(Perfil p)
        {
            var c = p.Copia(true);
            c.Nome = NomeLivre(p.Nome);
            // desligado: dois iguais no mesmo horário só confundem até o novo ser mudado
            c.Ligado = false;
            Atual.Perfis.Insert(Atual.Perfis.FindIndex(x => x.Id == p.Id) + 1, c);
            Salvar();
            return c;
        }

        public static void Excluir(Perfil p) { Atual.Perfis.RemoveAll(x => x.Id == p.Id); SoltarAdiado(p); Salvar(); }

        static void SoltarAdiado(Perfil p) { if (Atual.AdiadoDe == p.Id) { Atual.Adiado = null; Atual.AdiadoDe = null; } }

        static void DaquiEmDiante() { var a = DateTimeOffset.UtcNow; if (!(Atual.Resolvido >= a)) Atual.Resolvido = a; }

        static string NomeLivre(string nome)
        {
            nome = nome.Length == 0 ? "Perfil" : nome;
            for (int i = 1; ; i++)
            {
                var n = i == 1 ? $"{nome} (cópia)" : $"{nome} (cópia {i})";
                if (Atual.Perfis.All(p => !string.Equals(p.Nome, n, StringComparison.CurrentCultureIgnoreCase))) return n;
            }
        }
    }
}
