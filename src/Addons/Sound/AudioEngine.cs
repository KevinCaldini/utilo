using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NAudio.CoreAudioApi;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// O maestro: recebe da interface uma fotografia do que se quer (<see cref="Plano"/>) e, numa linha própria, abre e
    /// fecha só o necessário para chegar lá. Dormente de verdade: sem painel aberto e sem nenhuma rota tocando, não existe
    /// linha, aparelho aberto nem aviso do Windows registrado.
    /// </summary>
    public static partial class Motor
    {
        /// <summary>O que cada cartão pede, sem nenhuma ligação com os objetos da interface.</summary>
        sealed record PedidoFonte(string Id, TipoCanal Tipo, string AparelhoId, string AparelhoNome, FonteVirtual Fonte, string Programa, string Caminho,
                                  string Arquivo, int Vez, bool Tocando, bool Repetir, int Taxa, bool UtiloSound, string Cabo, AjusteFonte Ajuste, Medidor Medidor);
        sealed record PedidoSaida(string Id, string AparelhoId, string AparelhoNome, string[] Monitora, bool OuvirPc, bool OuvirHiFi, AjusteSaida Ajuste, Medidor Medidor);
        sealed record Plano(PedidoFonte[] Fontes, PedidoSaida[] Saidas, string[] Gravar, bool Visivel, Medidor[] Desligados);

        const string ChaveGravacao = "gravacao";
        static readonly AutoResetEvent _sinal = new(false);
        static readonly object _trava = new();
        static Thread _controle;
        static volatile Plano _plano;
        static volatile bool _parar, _reler;
        static volatile Catalogo _catalogo = Sound.Catalogo.Vazio;
        static volatile string _gravarEm;             // arquivo pedido (nulo: não gravar)
        static volatile bool _gravacaoPausada;
        static volatile DestinoGravacao _gravacao;

        public static Catalogo Catalogo => _catalogo;
        /// <summary>O Windows já foi consultado ao menos uma vez (antes disso, "sem cabo" não quer dizer nada).</summary>
        public static bool CatalogoLido => !ReferenceEquals(_catalogo, Sound.Catalogo.Vazio);
        /// <summary>Confere os aparelhos do Windows de novo agora.</summary>
        public static void Reler() { _reler = true; Acordar(); }
        public static bool Visivel { get; set; }

        /// <summary>Aparelhos ou situação de algum cartão mudaram. Chega na linha da interface.</summary>
        public static event Action Mudou;
        /// <summary>O arquivo do cartão (id) chegou ao fim, na vez informada (<see cref="Canal.Vez"/>).</summary>
        public static event Action<string, int> Terminou;
        /// <summary>A gravação parou sozinha (disco cheio, limite de tamanho).</summary>
        public static event Action<string, string> GravacaoParou;

        static System.Windows.Threading.Dispatcher _tela;
        static bool _avisado;

        // ---------------- lado da interface ----------------

        /// <summary>Leva o estado atual da mesa ao motor. Barato: pode ser chamado a cada passo de um dial.</summary>
        public static void Aplicar(Mesa m)
        {
            _tela ??= System.Windows.Threading.Dispatcher.CurrentDispatcher;
            // cartão desligado pelo Modo Simples nem chega ao motor: sem aparelho aberto, sem cabo e sem Solo
            var fontes = m.Canais.Where(c => c.Tipo != TipoCanal.Saida && m.Ativo(c)).ToList();
            bool solo = fontes.Any(c => c.Solo);
            _plano = new Plano(
                fontes.Select(c =>
                {
                    bool mic = c.Tipo == TipoCanal.Entrada, cala = c.Mudo || (solo && !c.Solo);
                    return new PedidoFonte(c.Id, c.Tipo, c.AparelhoId, c.AparelhoNome, c.Fonte, c.Programa, c.ProgramaCaminho, c.Arquivo, c.Vez, c.Tocando, c.Repetir && c.Lista.Count < 2, c.Taxa,
                        c.UtiloSound, c.CaboId,
                        new AjusteFonte(cala ? 0 : Db.Linear(c.Ganho), c.Mono, mic ? c.Gate : 0, mic ? c.Comp : 0,
                            mic ? 0 : c.Graves, mic ? 0 : c.Medios, mic ? 0 : c.Agudos, mic ? c.Supressor : 0), c.Medidor);
                }).ToArray(),
                m.Ativos(TipoCanal.Saida).Select(c => new PedidoSaida(c.Id, c.AparelhoId, c.AparelhoNome, c.Monitora.ToArray(), c.OuvirPc, c.OuvirHiFi,
                    new AjusteSaida(c.Mudo ? 0 : Db.Linear(c.Ganho), c.Mono, c.Eq, c.Graves, c.Medios, c.Agudos, c.Modo, Db.Linear(c.Teto)), c.Medidor)).ToArray(),
                m.Gravar.ToArray(), Visivel, m.Canais.Where(c => !m.Ativo(c)).Select(c => c.Medidor).ToArray());
            // "Utilo Sound" desligado cala na hora, sem esperar a linha de controle (que pode estar esperando um aparelho fechar)
            Calar(_plano);
            Acordar();
            if (Visivel) MedidorFisico.Ligar(); else MedidorFisico.Desligar();
        }

        static void Calar(Plano p)
        {
            foreach (var (id, elo) in _noCabo) if (p == null || !p.Fontes.Any(f => f.Id == id && f.UtiloSound)) elo.Fechar();
        }

        /// <summary>O aparelho físico de cada cartão de saída agora Qualquer linha pode chamar.</summary>
        internal static List<(string Aparelho, Medidor Medidor)> SaidasFisicas()
        {
            var cat = _catalogo;
            var r = new List<(string, Medidor)>();
            foreach (var s in _plano?.Saidas ?? Array.Empty<PedidoSaida>())
                r.Add((cat.Resolver(s.AparelhoId, s.AparelhoNome, false)?.Id, s.Medidor));
            return r;
        }
        internal static (object, object) VersaoDasSaidas => (_plano, _catalogo);

        /// <summary>Algo na mesa precisa do motor mesmo com o painel fechado?</summary>
        static bool Precisa(Plano p)
        {
            if (p == null) return false;
            if (p.Visivel || _gravarEm != null || WindowsNoCabo(p)) return true;
            bool Tem(string id) => p.Fontes.Any(f => f.Id == id && TemOrigem(f));
            return p.Fontes.Any(f => f.UtiloSound && TemOrigem(f)) || p.Saidas.Any(s => s.AparelhoId != null && (s.Monitora.Any(Tem) || QuerOPc(_catalogo, s) || QuerOHiFi(_catalogo, s)));
        }

        static bool TemOrigem(PedidoFonte f) => f.Tipo == TipoCanal.Entrada || f.Fonte == FonteVirtual.Cabo ? f.AparelhoId != null
            : f.Fonte == FonteVirtual.Sistema || f.Fonte == FonteVirtual.Programa ? f.Fonte == FonteVirtual.Sistema || f.Programa != null : f.Fonte == FonteVirtual.Arquivo && f.Arquivo != null && f.Tocando;

        static void Acordar()
        {
            lock (_trava)
            {
                if (_controle == null && _plano != null && (_conferir || Precisa(_plano)) && !_parar)
                {
                    _controle = new Thread(Controle) { IsBackground = true, Name = "Utilo Sound controle" };
                    _controle.SetApartmentState(ApartmentState.MTA);
                    _controle.Start();
                }
            }
            _sinal.Set();
        }

        public static void Ligar() { _parar = false; Vigiar(); }

        /// <summary>Solta tudo (a extensão parou). Uma gravação em andamento é fechada direito.</summary>
        public static void Parar()
        {
            MedidorFisico.Desligar();
            Thread t;
            lock (_trava) { _parar = true; t = _controle; }
            _sinal.Set();
            PararVigia();
            if (t != null && !t.Join(8000)) Shell.Log("som: o controle não parou a tempo");
            _gravarEm = null; _plano = null;
        }

        // ---------------- gravação ----------------

        public static bool Gravando => _gravarEm != null;
        public static double SegundosGravados => _gravacao?.Segundos ?? 0;
        public static readonly Medidor NivelGravacao = new();
        public static void Gravar(string arquivo) { _gravacaoPausada = false; NivelGravacao.Zerar(); _gravarEm = arquivo; Acordar(); }
        public static void PausarGravacao(bool sim) { _gravacaoPausada = sim; if (_gravacao is { } g) g.Pausado = sim; }
        public static bool GravacaoPausada => _gravacaoPausada;

        /// <summary>Termina a gravação; "pronto" chega na linha da interface com o arquivo fechado.</summary>
        public static void PararGravacao(Action pronto) { _aoFechar = pronto; _gravarEm = null; _sinal.Set(); }
        static volatile Action _aoFechar;

        // ---------------- linha de controle ----------------

        static readonly Dictionary<string, Fonte> _fontes = new();
        static readonly Dictionary<string, Destino> _destinos = new();
        /// <summary>Quem falhou há pouco: quando tentar de novo e quanto esperar da próxima vez.</summary>
        static readonly Dictionary<string, (long Quando, int Espera)> _castigo = new();
        static readonly Dictionary<string, (uint Pid, HashSet<string> Onde, long Lido)> _programas = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>As ligações de cada canal com o cabo agora (a lista é trocada inteira: a linha da interface também lê).</summary>
        static volatile (string Id, Elo Elo)[] _noCabo = Array.Empty<(string, Elo)>();

        static readonly object _execucao = new();

        static void Controle()
        {
            // uma linha de controle por vez: a que está saindo termina de soltar tudo antes da próxima começar
            lock (_execucao) Comandar();
        }

        static void Comandar()
        {
            MMDeviceEnumerator en = null;
            MMDeviceNotificationClient avisos = null;
            try
            {
                en = new MMDeviceEnumerator();
                avisos = en.CreateNotificationClient(false);
                void Reler() { _reler = true; _sinal.Set(); }
                avisos.DeviceStateChanged += (_, __) => Reler();
                avisos.DeviceAdded += (_, __) => Reler();
                avisos.DeviceRemoved += (_, __) => Reler();
                avisos.DefaultDeviceChanged += (_, __) => Reler();
                avisos.PropertyValueChanged += (_, e) => { if (e.PropertyKey.formatId == FormatoDoAparelho) Reler(); };     // mudaram a taxa nas propriedades
                _reler = true;
                long ocioso = 0;
                while (!_parar)
                {
                    var p = _plano;
                    if (_reler)
                    {
                        _reler = _conferir = false;
                        var novo = Sound.Catalogo.Ler(en);
                        _castigo.Clear(); _capturaRecusada = false;    // algo mudou: vale tentar já
                        if (!CatalogoLido || !novo.Igual(_catalogo)) { _catalogo = novo; Avisar(); Diagnosticar(en, novo); }
                    }
                    try { Conciliar(en, p); } catch (Exception ex) { Falha.Registrar(ex); }
                    try { ConferirSaude(en, _catalogo, p); } catch (Exception ex) { Falha.Registrar(ex); }

                    if (Precisa(p) || _gravacao != null || _aoFechar != null) ocioso = 0;
                    else if (ocioso == 0) ocioso = Environment.TickCount64;
                    else if (Environment.TickCount64 - ocioso > 4000)
                    {
                        // ninguém precisa de nada há 4 s: a linha termina (a próxima mudança a recria)
                        lock (_trava) if (!_conferir && !Precisa(_plano)) { _controle = null; return; }
                    }
                    _sinal.WaitOne(ocioso != 0 ? 1000 : _porPrograma || _escoando ? 700 : p is { Visivel: true } || Faltando || _programas.Count > 0 ? 1500 : 3000);
                    // junta as mudanças que chegam em rajada (aparelho entrando, dial girando)
                    if (_reler) Thread.Sleep(120);
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally
            {
                try { Conciliar(en, null); } catch (Exception ex) { Falha.Registrar(ex); }
                try { ConferirSaude(en, _catalogo, null); } catch (Exception ex) { Falha.Registrar(ex); }
                avisos?.Dispose();
                en?.Dispose();
                _castigo.Clear(); _programas.Clear(); _noCabo = Array.Empty<(string, Elo)>();
                lock (_trava) if (_controle == Thread.CurrentThread) _controle = null;
            }
        }

        /// <summary>PKEY_AudioEngine_DeviceFormat: o "Formato padrão" da aba Avançado.</summary>
        static readonly Guid FormatoDoAparelho = new("f19f064d-082c-4e27-bc73-6882a1bb8e4c");

        static bool Faltando => _castigo.Count > 0;

        static void Avisar()
        {
            if (_avisado) return;
            _avisado = true;
            _tela?.BeginInvoke(() => { _avisado = false; Mudou?.Invoke(); }, System.Windows.Threading.DispatcherPriority.Background);
        }

        /// <summary>Aberto e trabalhando nesta taxa. Mudou de taxa (o fone entrou no modo de chamada): os avisos mudam junto.</summary>
        static void Aberto(Medidor m, int taxa, string detalhe = null)
        {
            if (m != null && m.Taxa != taxa) { m.Taxa = taxa; Avisar(); }
            Situar(m, Situacao.Ativo, detalhe);
        }

        static void Situar(Medidor m, Situacao s, string detalhe = null)
        {
            if (m != null && s != Situacao.Ativo) m.Taxa = 0;
            if (m == null || (m.Situacao == s && m.Detalhe == detalhe)) return;
            m.Mudar(s, detalhe);
            if (s != Situacao.Ativo) m.Zerar();
            Avisar();
        }

        /// <summary>Compara o que se quer com o que está aberto e acerta a diferença.</summary>
        static void Conciliar(MMDeviceEnumerator en, Plano p)
        {
            var cat = _catalogo;
            var saidas = SemRepetir(cat, p?.Saidas ?? Array.Empty<PedidoSaida>());
            foreach (var m in p?.Desligados ?? Array.Empty<Medidor>()) Situar(m, Situacao.Parado);
            var fontes = p?.Fontes ?? Array.Empty<PedidoFonte>();

            // 1. de onde vem cada fonte agora (chave do aparelho, processo ou arquivo)
            var origem = new Dictionary<string, Origem>();
            foreach (var f in fontes.Where(f => f.Fonte != FonteVirtual.Sistema || f.Tipo != TipoCanal.Virtual)) origem[f.Id] = Descobrir(en, cat, f, p);
            var padrao = cat.PadraoDoWindows(false);
            bool tocaNoPadrao = TocaNoPadrao(cat, padrao, fontes, saidas, origem);
            foreach (var f in fontes.Where(f => !origem.ContainsKey(f.Id))) origem[f.Id] = OuvirTudo(f, padrao, tocaNoPadrao);
            foreach (var k in _programas.Keys.Where(k => !fontes.Any(f => f.Fonte == FonteVirtual.Programa && k == (f.Caminho ?? f.Programa))).ToList()) _programas.Remove(k);
            // "Todo o áudio do PC" marcado numa saída: uma escuta só, dividida por todas as que marcaram
            var ouvemPc = saidas.Where(s => LevaOPc(cat, s, padrao, origem)).Select(s => s.Id).ToHashSet();
            if (ouvemPc.Count > 0)
            {
                var pc = Pedido(IdDoPc, FonteVirtual.Sistema, 1, MedidorDoPc);
                origem[pc.Id] = OuvirTudo(pc, padrao, tocaNoPadrao);
                fontes = fontes.Append(pc).ToArray();
            }
            else Situar(MedidorDoPc, Situacao.Parado);
            // "Saída do PC (HI-FI Cable)": também uma captura só, seja uma saída ou sejam dez
            var ouvemHiFi = saidas.Where(s => LevaOHiFi(cat, s, origem)).Select(s => s.Id).ToHashSet();
            if (ouvemHiFi.Count > 0)
            {
                string ponta = cat.HiFi.Saida.Id;
                // a taxa faz parte da chave: trocada nas propriedades (ou pelo botão de 48000 Hz), a captura é refeita na nova
                origem[IdDoHiFi] = new Origem("hifi|" + ponta + "|" + cat.HiFi.Saida.Taxa, () => new FonteCaptura(ponta) { Chave = IdDoHiFi, Medidor = MedidorDoHiFi }, Sound.Catalogo.NomeHiFi, new HashSet<string> { cat.HiFi.Entrada.Id });
                fontes = fontes.Append(Pedido(IdDoHiFi, FonteVirtual.Cabo, 1, MedidorDoHiFi)).ToArray();
            }
            else Situar(MedidorDoHiFi, Situacao.Parado);
            // o Windows tocando no VB-CABLE (sem o HI-FI Cable): esse som vai para o primeiro cartão de saída
            var travessia = p == null ? null : Atravessar(en, cat, fontes, saidas, origem);
            if (travessia != null)
            {
                fontes = fontes.Concat(travessia.Fontes.Select(x => x.Fonte)).ToArray();
                foreach (var (f, o) in travessia.Fontes) origem[f.Id] = o;
            }

            // 2. destinos querendo som e as ligações de cada um
            var rotas = new Dictionary<string, List<(string Fonte, int Ordem)>>();
            var cria = new Dictionary<string, Func<Destino>>();
            var ajuste = new Dictionary<string, AjusteSaida>();
            var repetido = new HashSet<string>();
            foreach (var s in saidas)
            {
                var a = cat.Resolver(s.AparelhoId, s.AparelhoNome, false);
                if (a == null) { Situar(s.Medidor, s.AparelhoId == null ? Situacao.SemFonte : Situacao.Desconectado); continue; }
                var lista = new List<(string, int)>();
                for (int i = 0; i < s.Monitora.Length; i++)
                {
                    if (!origem.TryGetValue(s.Monitora[i], out var o) || o.Chave == null) continue;
                    if (a.Cabo != null && a.Cabo == o.Cabo) continue;                    // o cabo ouviria a si mesmo
                    if (o.TocaEm != null && o.TocaEm.Contains(a.Id)) { repetido.Add(s.Monitora[i]); continue; }  // já se ouve ali: dobraria o som
                    if (ouvemHiFi.Contains(s.Id) && (o.Cabo == Sound.Catalogo.NomeHiFi || o.TocaEm?.Contains(cat.HiFi.Entrada.Id) == true)) { repetido.Add(s.Monitora[i]); continue; }   // já vem na saída do PC
                    if (ouvemPc.Contains(s.Id) && o.TocaEm?.Contains(padrao.Id) == true) { repetido.Add(s.Monitora[i]); continue; }   // já vem no áudio do PC
                    lista.Add((s.Monitora[i], i));
                }
                if (ouvemPc.Contains(s.Id)) lista.Add((IdDoPc, s.Monitora.Length));
                if (ouvemHiFi.Contains(s.Id)) lista.Add((IdDoHiFi, s.Monitora.Length));
                if (travessia != null && travessia.Saidas.TryGetValue(s.Id, out var dela)) foreach (var id in dela) lista.Add((id, s.Monitora.Length));
                if (lista.Count == 0) { Situar(s.Medidor, Situacao.Parado); continue; }
                string k = "saida|" + s.Id + "|" + a.Id;
                rotas[k] = lista; ajuste[k] = s.Ajuste;
                cria[k] = () => new DestinoAparelho(a.Id, a.Bluetooth) { Chave = k, Medidor = s.Medidor };
            }
            foreach (var f in fontes)
            {
                var c = f.UtiloSound ? cat.ResolverCabo(f.Cabo) : null;
                if (!VaiAoCabo(f, origem[f.Id], c)) continue;
                string k = "cabo|" + c.Entrada.Id;
                if (!rotas.TryGetValue(k, out var l)) { rotas[k] = l = new(); ajuste[k] = AjusteSaida.Neutro; cria[k] = () => new DestinoAparelho(c.Entrada.Id) { Chave = k, Medidor = MedidorDoCabo(c.Nome), Ponte = true }; }
                l.Add((f.Id, l.Count));
            }
            foreach (var c in cat.Cabos) if (!rotas.ContainsKey("cabo|" + c.Entrada.Id)) Situar(MedidorDoCabo(c.Nome), Situacao.Parado);
            string gravar = _parar ? null : _gravarEm;
            if (gravar != null && p != null)
            {
                var l = new List<(string, int)>();
                foreach (var id in p.Gravar) if (origem.TryGetValue(id, out var o) && o.Chave != null) l.Add((id, l.Count));
                string k = ChaveGravacao + "|" + gravar;
                rotas[k] = l; ajuste[k] = AjusteSaida.Neutro;
                cria[k] = () => _gravacao = new DestinoGravacao(gravar) { Chave = k, Medidor = NivelGravacao, Pausado = _gravacaoPausada };
            }

            // 3. fontes necessárias: com o painel aberto, todas (os medidores vivem); senão, só as que chegam a algum lugar
            var usadas = rotas.Values.SelectMany(l => l).Select(r => r.Fonte).ToHashSet();
            var quer = new Dictionary<string, PedidoFonte>();
            foreach (var f in fontes)
            {
                var o = origem[f.Id];
                if (o.Chave == null) continue;
                if (usadas.Contains(f.Id) || p.Visivel && !o.Reservada) quer[f.Id + "|" + o.Chave] = f;
                else if (o.Reservada) Situar(f.Medidor, Situacao.Parado, "reservado");
            }

            foreach (var (k, fo) in _fontes.ToList())
                if (!quer.ContainsKey(k)) Tirar(k, fo);
                else if (fo.Morreu) Enterrar(k, fo);
            foreach (var (k, de) in _destinos.ToList())
                if (!rotas.ContainsKey(k) || de.Morreu) Tirar(k, de);

            foreach (var (k, f) in quer)
            {
                if (_fontes.TryGetValue(k, out var viva))
                {
                    viva.Ajustar(f.Ajuste);
                    if (viva is FonteArquivo fa) fa.Repetir = f.Repetir;
                    if (viva.Taxa > 0) { _castigo.Remove(k); Aberto(f.Medidor, viva.Taxa, repetido.Contains(f.Id) ? "repetido" : null); }
                    continue;
                }
                if (DeCastigo(k)) continue;
                var nova = origem[f.Id].Criar();
                nova.Ajuste = f.Ajuste; nova.Avisar = () => _sinal.Set();
                _fontes[k] = nova;
                nova.Iniciar(f.Id);
            }
            foreach (var (k, fazer) in cria)
            {
                if (_destinos.TryGetValue(k, out var vivo)) { vivo.Ajuste = ajuste[k]; if (vivo.Taxa > 0) { _castigo.Remove(k); Aberto(vivo.Medidor, vivo.Taxa); } continue; }
                if (DeCastigo(k)) continue;
                var novo = fazer();
                novo.Ajuste = ajuste[k]; novo.Avisar = () => _sinal.Set();
                _destinos[k] = novo;
                novo.Iniciar(k.Split('|')[0]);
            }

            // 4. ligações
            foreach (var (k, de) in _destinos)
            {
                if (de.Taxa == 0) continue;
                var tem = _elosDe.TryGetValue(k, out var e) ? e : _elosDe[k] = new();
                var certas = new HashSet<Fonte>();
                foreach (var (id, ordem) in rotas[k])
                {
                    if (!quer.ContainsKey(id + "|" + origem[id].Chave) || !_fontes.TryGetValue(id + "|" + origem[id].Chave, out var fo) || fo.Taxa == 0) continue;
                    certas.Add(fo);
                    if (tem.TryGetValue(fo, out var ja) && ja.Ordem == ordem && !ja.Fechando) continue;
                    ja?.Fechar();
                    var elo = de is DestinoGravacao ? new Elo(fo.Taxa, de.Taxa, ordem, 0.08) : new Elo(fo.Taxa, de.Taxa, ordem);
                    tem[fo] = elo;
                    // primeiro quem lê, depois quem escreve
                    de.Elos = de.Elos.Where(x => !x.Morto).Append(elo).ToArray();
                    fo.Elos = fo.Elos.Where(x => x != ja).Append(elo).ToArray();
                }
                foreach (var (fo, elo) in tem.ToList())
                    if (!certas.Contains(fo)) { elo.Fechar(); tem.Remove(fo); fo.Elos = fo.Elos.Where(x => x != elo).ToArray(); }
                if (de.Elos.Any(x => x.Morto)) de.Elos = de.Elos.Where(x => !x.Morto).ToArray();
            }

            _noCabo = _elosDe.Where(x => x.Key.StartsWith("cabo|", StringComparison.Ordinal)).SelectMany(x => x.Value).Select(x => (x.Key.Chave, x.Value)).ToArray();
            Calar(_plano);      // desligaram enquanto esta volta corria

            foreach (var k in _castigo.Keys.Where(k => !quer.ContainsKey(k) && !cria.ContainsKey(k)).ToList()) _castigo.Remove(k);
            if (gravar == null && _aoFechar is { } pronto) { _aoFechar = null; _tela?.BeginInvoke(pronto); }
        }

        static readonly Dictionary<string, Dictionary<Fonte, Elo>> _elosDe = new();

        /// <summary>
        /// Dois cartões nunca tocam no mesmo aparelho. A escolha já impede; aqui é o caso do aparelho achado pelo nome (o id mudou, ou
        /// há dois iguais e um saiu): vale quem tem o id dele, depois o primeiro. O outro fica como desconectado.
        /// </summary>
        static PedidoSaida[] SemRepetir(Catalogo cat, PedidoSaida[] saidas)
        {
            var donos = new HashSet<string>();
            string Fica(PedidoSaida s) => cat.Resolver(s.AparelhoId, s.AparelhoNome, false)?.Id;
            var certas = saidas.Where(s => s.AparelhoId != null && Fica(s) == s.AparelhoId && donos.Add(s.AparelhoId)).ToHashSet();
            return saidas.Select(s => certas.Contains(s) || Fica(s) is not { } a || donos.Add(a) ? s : s with { AparelhoId = "em outro cartão", AparelhoNome = null }).ToArray();
        }

        /// <summary>De onde a fonte vem agora. Chave nula: não dá para abrir (a situação já foi avisada).</summary>
        sealed record Origem(string Chave, Func<Fonte> Criar = null, string Cabo = null, HashSet<string> TocaEm = null)
        {
            /// <summary>
            /// Só abre quando o som vai para algum lugar, nunca só para mexer o medidor. É o microfone de fone Bluetooth: abri-lo
            /// faz o Windows trocar o fone do som estéreo para o de chamada (mono, 8 ou 16 kHz).
            /// </summary>
            public bool Reservada { get; init; }
        }
        static readonly Origem Nenhuma = new(null);

        /// <summary>
        /// Algum cartão (fora os de "Todo o áudio do computador") faz o Utilo tocar na saída padrão do Windows? Na dúvida, diz
        /// que sim: o caminho sem o Utilo nunca dá eco.
        /// </summary>
        static bool TocaNoPadrao(Catalogo cat, Aparelho padrao, PedidoFonte[] fontes, PedidoSaida[] saidas, Dictionary<string, Origem> origem)
        {
            if (padrao == null) return false;
            bool Vivo(string id) => origem.TryGetValue(id, out var o) && o.Chave != null;
            return saidas.Any(s => cat.Resolver(s.AparelhoId, s.AparelhoNome, false)?.Id == padrao.Id && (s.Monitora.Any(Vivo) || QuerOHiFi(cat, s)))
                || fontes.Any(f => f.UtiloSound && Vivo(f.Id) && cat.ResolverCabo(f.Cabo)?.Entrada.Id == padrao.Id);
        }

        /// <summary>
        /// "Todo o áudio do computador". O som já sai na saída padrão, então ele nunca é mandado de volta para ela (nem para o
        /// cabo, se o cabo for a saída padrão): daria eco.
        /// </summary>
        static Origem OuvirTudo(PedidoFonte f, Aparelho padrao, bool semUtilo)
        {
            if (padrao == null) { Situar(f.Medidor, Situacao.Desconectado); return Nenhuma; }
            string saida = semUtilo ? null : padrao.Id;
            return new Origem("tudo|" + (saida ?? "sem o Utilo") + "|" + f.Taxa, () => new FonteSistema(saida, f.Taxa) { Chave = f.Id, Medidor = f.Medidor },
                padrao.Cabo, new HashSet<string> { padrao.Id });
        }

        // ---------------- "Todo o áudio do PC" direto numa saída ----------------

        const string IdDoPc = "pc";
        /// <summary>O nível e a situação da escuta do PC, uma só para todas as saídas.</summary>
        public static readonly Medidor MedidorDoPc = new();

        /// <summary>
        /// Marcado, e com onde tocar? Nunca na própria saída padrão do Windows (o som já está lá: voltaria nela, em eco). Com o cabo
        /// como saída padrão, quem leva o som é a travessia, que não deixa a voz do microfone entrar.
        /// </summary>
        static bool QuerOPc(Catalogo cat, PedidoSaida s) => s.OuvirPc && (!CatalogoLido || cat.PadraoDoWindows(false) is not { } p || cat.Resolver(s.AparelhoId, s.AparelhoNome, false)?.Id != p.Id);

        static bool LevaOPc(Catalogo cat, PedidoSaida s, Aparelho padrao, Dictionary<string, Origem> origem) =>
            padrao is { Cabo: null } && QuerOPc(cat, s) && cat.Resolver(s.AparelhoId, s.AparelhoNome, false) != null
            && !JaLevaTudo(s, origem);

        /// <summary>Um cartão "Todo o áudio do computador" já leva o mesmo som a esta saída, com os ajustes dele.</summary>
        static bool JaLevaTudo(PedidoSaida s, Dictionary<string, Origem> origem) =>
            s.Monitora.Any(id => origem.TryGetValue(id, out var o) && o.Chave?.StartsWith("tudo|", StringComparison.Ordinal) == true);

        // ---------------- "Saída do PC (HI-FI Cable)" ----------------

        const string IdDoHiFi = "hifi";
        /// <summary>O nível e a situação da captura do HI-FI Cable, uma só para todas as saídas.</summary>
        public static readonly Medidor MedidorDoHiFi = new();

        /// <summary>
        /// Marcado? Com o Windows tocando no HI-FI Cable, "Todo o áudio do PC" é este mesmo som e vem por aqui, sem uma segunda
        /// escuta. Só vale para aparelho de verdade: mandado a uma ponta de cabo, o som voltaria ao PC ou entraria no microfone.
        /// </summary>
        static bool QuerOHiFi(Catalogo cat, PedidoSaida s)
        {
            if (!(s.OuvirHiFi || s.OuvirPc && cat.WindowsNoHiFi) || s.AparelhoId == null) return false;
            return !CatalogoLido || cat.HiFi?.Saida != null && cat.Resolver(s.AparelhoId, s.AparelhoNome, false) is not { Cabo: not null };
        }

        static bool LevaOHiFi(Catalogo cat, PedidoSaida s, Dictionary<string, Origem> origem) =>
            cat.HiFi?.Saida != null && QuerOHiFi(cat, s) && cat.Resolver(s.AparelhoId, s.AparelhoNome, false) != null
            && !(cat.WindowsNoHiFi && JaLevaTudo(s, origem));

        static Origem Descobrir(MMDeviceEnumerator en, Catalogo cat, PedidoFonte f, Plano p)
        {
            var m = f.Medidor;
            if (f.Tipo == TipoCanal.Entrada || f.Fonte == FonteVirtual.Cabo)
            {
                var a = cat.Resolver(f.AparelhoId, f.AparelhoNome, true);
                if (a == null) { Situar(m, f.AparelhoId == null ? Situacao.SemFonte : Situacao.Desconectado); return Nenhuma; }
                return new Origem("mic|" + a.Id, () => new FonteCaptura(a.Id) { Chave = f.Id, Medidor = m }, a.Cabo) { Reservada = a.Bluetooth };
            }
            if (f.Fonte == FonteVirtual.Programa && f.Programa != null)
            {
                bool alguemOuve = p.Visivel || f.UtiloSound || _gravarEm != null || p.Saidas.Any(s => s.Monitora.Contains(f.Id));
                if (!alguemOuve) return Nenhuma;
                long agora = Environment.TickCount64;
                string qual = f.Caminho ?? f.Programa;
                if (!_programas.TryGetValue(qual, out var pr) || agora - pr.Lido > 1400)
                {
                    uint pid = Sound.Catalogo.RaizDoPrograma(en, f.Programa, f.Caminho, pr.Pid, out var onde);
                    _programas[qual] = pr = (pid, onde, agora);
                }
                if (pr.Pid == 0) { Situar(m, Situacao.Aguardando); return Nenhuma; }
                if (pr.Pid == Sound.Catalogo.ComOUtilo) { Situar(m, Situacao.Erro, "utilo"); return Nenhuma; }
                uint alvo = pr.Pid;
                return new Origem("prog|" + alvo + "|" + f.Taxa, () => new FontePrograma(alvo, f.Taxa) { Chave = f.Id, Medidor = m }, null, pr.Onde);
            }
            if (f.Fonte == FonteVirtual.Arquivo && f.Arquivo != null)
            {
                // arquivo que falhou continua mostrando o motivo até a pessoa tocar de novo ou trocar
                if (!f.Tocando) { if (m.Situacao is not (Situacao.Erro or Situacao.SemFonte)) Situar(m, Situacao.Parado); return Nenhuma; }
                return new Origem("arq|" + f.Taxa + "|" + f.Vez + "|" + f.Arquivo, () =>
                {
                    // continua de onde parou só se for a mesma vez: a faixa anterior ainda pode ter escrito a posição dela
                    bool mesma = _vezes.TryGetValue(f.Id, out int v) && v == f.Vez;
                    _vezes[f.Id] = f.Vez;
                    if (!mesma) m.Posicao = 0;
                    return new FonteArquivo(f.Arquivo, f.Taxa, f.Repetir, m.Posicao) { Chave = f.Id, Medidor = m, Vez = f.Vez };
                });
            }
            Situar(m, Situacao.SemFonte);
            return Nenhuma;
        }

        static readonly Dictionary<string, int> _vezes = new();

        static bool DeCastigo(string k) => _castigo.TryGetValue(k, out var c) && Environment.TickCount64 < c.Quando;

        static void Punir(string k)
        {
            int espera = _castigo.TryGetValue(k, out var c) ? Math.Min(15000, c.Espera * 2) : 1000;
            _castigo[k] = (Environment.TickCount64 + espera, espera);
        }

        static void Tirar(string k, Fonte fo)
        {
            fo.Elos = Array.Empty<Elo>();
            foreach (var t in _elosDe.Values) if (t.Remove(fo, out var elo)) elo.Fechar();
            _fontes.Remove(k);
            fo.Encerrar();
            fo.Medidor.Zerar();
        }

        /// <summary>A fonte morreu sozinha: fim do arquivo, aparelho desplugado ou erro.</summary>
        static void Enterrar(string k, Fonte fo)
        {
            Tirar(k, fo);
            Punir(k);
            if (fo is FonteCaptura and not FonteSistema && fo.Chave == IdDaTravessia && fo.Motivo == Situacao.Erro) _capturaRecusada = true;
            Situar(fo.Medidor, fo.Motivo);
            // arquivo não tenta de novo sozinho: acabou, sumiu ou está ilegível
            if (fo is FonteArquivo a) _tela?.BeginInvoke(() => Terminou?.Invoke(a.Chave, a.Vez));
        }

        static void Tirar(string k, Destino de)
        {
            if (_elosDe.Remove(k, out var t))
                foreach (var (fo, elo) in t) fo.Elos = fo.Elos.Where(x => x != elo).ToArray();
            _destinos.Remove(k);
            bool morto = de.Morreu;
            if (morto) { Punir(k); Situar(de.Medidor, de.Motivo); }
            de.Encerrar();
            de.Medidor?.Zerar();
            if (de is DestinoGravacao g)
            {
                _gravacao = null;
                if (morto && _gravarEm != null)
                {
                    _gravarEm = null;
                    string erro = g.Lotou ? "lotou" : g.Erro ?? "erro";
                    _tela?.BeginInvoke(() => GravacaoParou?.Invoke(g.Arquivo, erro));
                }
            }
        }
    }
}
