using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>
    /// As telas ligadas e tudo o que se pede a elas. O estado vive na linha da interface; o que fala com o monitor vai para a <see cref="Fila"/> dele.
    /// Nada é perguntado de tempos em tempos: só ao abrir o painel, no toque da pessoa, num atalho ou quando o Windows avisa que as telas mudaram.
    /// </summary>
    static class Central
    {
        // as chaves da fila: as escritas usam o código do monitor; as leituras, números acima deles
        const int LerPrincipal = 0x100, LerCapacidades = 0x101, LerResto = 0x102, Sempre = -1;

        static Dispatcher _ui;
        static DispatcherTimer _mudaram;
        static bool _aberto, _suja;
        static int _vez;

        public static List<Tela> Ligadas { get; private set; } = new();
        /// <summary>Entrou ou saiu uma tela.</summary>
        public static event Action Mudaram;

        public static void Start()
        {
            _ui = Dispatcher.CurrentDispatcher;
            _suja = Settings.Atual.RampaMudada;
            _ = Procurar();
        }

        public static void Stop()
        {
            _vez++;
            _mudaram?.Stop(); _mudaram = null; _aberto = false;
            Soltar();
            PorSoftware.Soltar();
            if (Settings.Atual.RampaMudada) { Settings.Atual.RampaMudada = false; Settings.Mudou(); }
            Ligadas = new(); Mudaram = null;
        }

        // o que a pessoa acabou de pedir ainda chega ao monitor; ninguém espera mais que meio segundo por um que travou
        static void Soltar()
        {
            var ate = Environment.TickCount64 + 500;
            foreach (var linha in Ligadas.Select(t => t.Fila.Fechar()).ToList())
                linha?.Join((int)Math.Max(0, ate - Environment.TickCount64));
        }

        // ---------------- as telas ----------------

        /// <summary>O Windows avisou que as telas mudaram, ou o PC voltou da suspensão: refaz tudo quando a poeira baixar.</summary>
        public static void TelasMudaram(int ms = 900)
        {
            _mudaram ??= Relogio();
            _mudaram.Stop(); _mudaram.Interval = TimeSpan.FromMilliseconds(ms); _mudaram.Start();
        }

        static DispatcherTimer Relogio()
        {
            var r = new DispatcherTimer();
            r.Tick += (_, __) => { r.Stop(); _ = Procurar(); };
            return r;
        }

        /// <summary>O PC vai dormir: nenhum monitor fica aberto.</summary>
        public static void Dormir() { foreach (var t in Ligadas) t.Fila.Fechar(); }

        static async Task Procurar()
        {
            int vez = ++_vez;
            List<DadosDaTela> achadas;
            try { achadas = await Task.Run(() => Telas.Listar()); }
            catch (Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return; }
            if (vez != _vez) return;
            var antes = Ligadas;
            foreach (var t in antes) t.Fila.Fechar();
            PorSoftware.Esquecer();
            Ligadas = achadas.Select(d =>
            {
                var t = new Tela { Dados = d, Fila = new Fila(d.Device, () => Telas.Ligar(d)) };
                t.Config.Nome = d.Nome;
                if (t.Config.Capacidades != null) t.Capacidades = Capacidades.Ler(t.Config.Capacidades);
                // a mesma tela de antes: o que já se sabia dela continua na vista até a leitura nova
                if (antes.FirstOrDefault(a => a.Id == d.Id) is { } v)
                {
                    t.Responde = v.Responde; t.EntradaAtual = v.EntradaAtual; t.BrilhoDoMonitor = v.BrilhoDoMonitor; t.MaxBrilho = v.MaxBrilho;
                    t.Contraste = v.Contraste; t.MaxContraste = v.MaxContraste; t.Volume = v.Volume; t.MaxVolume = v.MaxVolume; t.Capacidades ??= v.Capacidades;
                }
                return t;
            }).ToList();
            foreach (var t in Ligadas)
                if (_suja || t.Config.CorPeloWindows || t.Config.BrilhoPeloWindows < 100) Cor(t);
            Mudaram?.Invoke();
            if (_aberto) foreach (var t in Ligadas) Ler(t);
        }

        /// <summary>O painel abriu: pergunta a cada monitor como ele está.</summary>
        public static void Abriu() { _aberto = true; foreach (var t in Ligadas) Ler(t); }
        public static void Fechou() => _aberto = false;

        static void NaTela(Tela t, Action a) => _ui.BeginInvoke(new Action(() => { if (!Ligadas.Contains(t)) return; a(); t.Avisar(); }));

        static void Ler(Tela t, bool deNovo = false)
        {
            int toques = t.Toques;
            bool interna = t.Dados.Interna;
            t.Fila.Pedir(LerPrincipal, d =>
            {
                uint a = 0, m = 0, e = 0;
                bool brilho = d != null && d.Ler(Vcp.Brilho, out a, out m) && m > 0;
                bool entrada = d != null && !interna && d.Ler(Vcp.Entrada, out e, out _);
                NaTela(t, () =>
                {
                    t.Responde = brilho || entrada;
                    if (entrada && toques == t.Toques) t.EntradaAtual = (byte)e;
                    if (!brilho) { t.BrilhoDoMonitor = null; return; }
                    int v = (int)Math.Round(a * 100.0 / m);
                    t.MaxBrilho = m;
                    if (toques == t.Toques || t.BrilhoDoMonitor == null) t.BrilhoDoMonitor = v;
                    if (t.Config.BrilhoDeAntes == null) { t.Config.BrilhoDeAntes = v; Settings.Mudou(); }
                    // o monitor passou a responder (a opção DDC/CI foi ligada no menu dele): o Windows para de escurecer
                    if (t.Config.BrilhoPeloWindows < 100) { t.Config.BrilhoPeloWindows = 100; Settings.Mudou(); Cor(t); }
                });
            }, false);
            if (interna) return;
            var sabe = deNovo ? null : t.Capacidades;
            t.Fila.Pedir(LerCapacidades, d =>
            {
                if (sabe != null || d == null) return;
                var texto = d.Capacidades();
                sabe = Capacidades.Ler(texto);
                NaTela(t, () =>
                {
                    if (texto == null) { t.Capacidades ??= sabe; return; }      // não respondeu: pergunta de novo na próxima vez que o painel abrir
                    t.Capacidades = sabe; t.Responde = true; t.Config.Capacidades = texto; Settings.Mudou();
                    Shell.Log($"{t.Nome}: {sabe.Entradas.Count} entradas ({string.Join(", ", sabe.Entradas.Select(x => x.Nome))})");
                });
            }, false);
            t.Fila.Pedir(LerResto, d =>
            {
                if (d == null || sabe == null) return;
                uint c = 0, mc = 0, v = 0, mv = 0, k = 0;
                bool contraste = sabe.Tem(Vcp.Contraste) && d.Ler(Vcp.Contraste, out c, out mc) && mc > 0;
                bool volume = sabe.Tem(Vcp.Volume) && d.Ler(Vcp.Volume, out v, out mv) && mv > 0;
                bool cor = sabe.Tem(Vcp.Cor) && d.Ler(Vcp.Cor, out k, out _);
                NaTela(t, () =>
                {
                    if (toques == t.Toques || t.Contraste == null) t.Contraste = contraste ? (int)Math.Round(c * 100.0 / mc) : null;
                    if (toques == t.Toques || t.Volume == null) t.Volume = volume ? (int)Math.Round(v * 100.0 / mv) : null;
                    if (contraste) { t.MaxContraste = mc; t.Config.ContrasteDeAntes ??= t.Contraste; }
                    if (volume) t.MaxVolume = mv;
                    if (cor && t.Config.CorDeAntes == null && t.Config.Temperatura == "neutro") t.Config.CorDeAntes = (byte)k;
                    Settings.Mudou();
                });
            }, false);
        }

        // ---------------- o que a pessoa pede ----------------

        static IEnumerable<Tela> Alvos(Tela t) => t.Config.Vinculada ? Ligadas : new List<Tela> { t };

        public static void Brilho(Tela t, int v) { foreach (var x in Alvos(t)) PorBrilho(x, v); }

        static void PorBrilho(Tela t, int v)
        {
            if (t.Responde == null) return;     // ainda não respondeu se o brilho é dela ou do Windows
            v = Math.Clamp(v, 0, 100); t.Toques++;
            if (t.BrilhoDoMonitor != null)
            {
                t.BrilhoDoMonitor = v;
                Escrever(t, Vcp.Brilho, v, t.MaxBrilho);
            }
            else { t.Config.BrilhoPeloWindows = v; Settings.Mudou(); Cor(t); }
            t.Avisar();
        }

        public static void Contraste(Tela t, int v) { t.Toques++; t.Contraste = v; Escrever(t, Vcp.Contraste, v, t.MaxContraste); }
        public static void Volume(Tela t, int v) { t.Toques++; t.Volume = v; Escrever(t, Vcp.Volume, v, t.MaxVolume); }

        static void Escrever(Tela t, byte codigo, int porcento, uint maximo) =>
            t.Fila.Pedir(codigo, d => d?.Escrever(codigo, (uint)Math.Round(porcento * maximo / 100.0)), true);

        public static void PorTemperatura(Tela t, string id)
        {
            foreach (var x in Alvos(t)) { x.Toques++; x.Config.Temperatura = id; Cor(x); x.Avisar(); }
            Settings.Mudou();
        }

        /// <summary>
        /// A cor da tela: a temperatura pelo ajuste do monitor, se ele tem aquele e aceita mesmo (lê de volta), e o que faltar pelo Windows, junto com o
        /// brilho de quem não responde.
        /// </summary>
        static void Cor(Tela t)
        {
            var temp = Temperatura.De(t.Config.Temperatura);
            var sabe = t.Capacidades; int? antes = t.Config.CorDeAntes; bool suja = _suja;
            byte doMonitor = temp.DoMonitor.FirstOrDefault(c => sabe?.Tem(Vcp.Cor, c) == true);
            double brilho = t.BrilhoDoMonitor == null ? PorSoftware.DoBrilho(t.Config.BrilhoPeloWindows) : 1;
            var dados = t.Dados;
            t.Fila.Pedir(Vcp.Cor, d =>
            {
                bool feito = false;
                if (d != null && sabe?.Tem(Vcp.Cor) == true)
                {
                    if (antes == null && d.Ler(Vcp.Cor, out uint atual, out _)) antes = (byte)atual;
                    uint alvo = doMonitor != 0 ? doMonitor : (uint)(antes ?? 0);
                    if (alvo != 0 && antes != null && d.Escrever(Vcp.Cor, alvo))
                    {
                        System.Threading.Thread.Sleep(60);
                        feito = doMonitor != 0 && d.Ler(Vcp.Cor, out uint ficou, out _) && (byte)ficou == doMonitor;
                    }
                }
                var f = (feito ? Filtro.Nenhum : temp.Filtro).Vezes(brilho);
                var resto = PorSoftware.Rampa(dados.Device, f, suja);
                NaTela(t, () =>
                {
                    PorSoftware.PorVeu(t.Id, dados.Area, resto);
                    t.Config.CorDeAntes ??= antes;
                    t.Config.CorPeloWindows = !feito && temp.Id != "neutro";
                    if (suja) _suja = false;
                    Settings.Atual.RampaMudada = PorSoftware.Mexida;
                    Settings.Mudou();
                });
            }, true);
        }

        public static void Entrar(Tela t, byte codigo)
        {
            t.Toques++; var antes = t.EntradaAtual; t.EntradaAtual = codigo; t.Avisar();
            t.Fila.Pedir(Vcp.Entrada, d =>
            {
                if (d?.Escrever(Vcp.Entrada, codigo) != true) NaTela(t, () => { if (t.EntradaAtual == codigo) t.EntradaAtual = antes; });
            }, true);
        }

        /// <summary>
        /// Avança (1) ou volta (-1) uma na lista do monitor, a partir da que está na tela agora (a pessoa pode ter trocado pelo botão dele). Depois da
        /// última vem a primeira, e antes da primeira, a última.
        /// </summary>
        static void Andar(Tela t, int passo)
        {
            var l = t.Entradas;
            if (l.Count < 2) return;
            int na = l.ToList().FindIndex(e => e.Codigo == t.EntradaAtual);
            t.Fila.Pedir(Sempre, d =>
            {
                if (d == null) return;
                if (d.Ler(Vcp.Entrada, out uint e, out _) && l.ToList().FindIndex(x => x.Codigo == (byte)e) is >= 0 and var i) na = i;
                if (na < 0 && passo < 0) na = 0;     // não se sabe qual está na tela: avançar começa pela primeira, e voltar, pela última
                var nova = l[(na + passo + l.Count) % l.Count].Codigo;
                if (d.Escrever(Vcp.Entrada, nova)) NaTela(t, () => { t.Toques++; t.EntradaAtual = nova; });
            }, true);
        }

        /// <summary>Um atalho: troca a entrada mesmo com o painel fechado e com outro aparelho aparecendo na tela.</summary>
        public static void Atalho(string id, string acao)
        {
            var t = Ligadas.FirstOrDefault(x => x.Id == id);
            if (t == null) { Shell.Log("atalho: a tela não está ligada ao PC agora"); return; }
            if (acao is Atalhos.Proxima or Atalhos.Anterior) Andar(t, acao == Atalhos.Proxima ? 1 : -1);
            else if (byte.TryParse(acao, out byte c)) Entrar(t, c);
        }

        // ---------------- padrões ----------------

        /// <summary>O brilho e a cor voltam ao que eram antes do Utilo; atalhos, vínculo e tipo escolhido somem.</summary>
        public static void Restaurar(Tela t)
        {
            Zerar(t.Config);
            PorBrilho(t, t.BrilhoPadrao);
            if (t.Contraste != null && t.Config.ContrasteDeAntes is { } c && c != t.Contraste) Contraste(t, c);
            Cor(t);
            Settings.Mudou();
            Atalhos.Registrar();
            // e pergunta de novo o que o monitor sabe fazer, para uma lista de entradas que veio errada ter conserto
            if (t.Responde == true && !t.Dados.Interna) Ler(t, true);
            t.Avisar();
        }

        public static void RestaurarTodas()
        {
            foreach (var c in Settings.Atual.Telas.Values) Zerar(c);
            foreach (var t in Ligadas) Restaurar(t);
            Settings.Mudou();
            Atalhos.Registrar();
        }

        static void Zerar(ConfigDaTela c) { c.Temperatura = "neutro"; c.Vinculada = false; c.Tipo = "auto"; c.Atalhos.Clear(); c.BrilhoPeloWindows = 100; }
    }
}
