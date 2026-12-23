using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// A travessia do cabo: quando a saída padrão do Windows é o VB-CABLE ("Utilo Sound - Saída"), o som do computador entra no
    /// cabo e não toca em lugar nenhum. O motor o leva sozinho ao primeiro Dispositivo de Saída (S1) com um aparelho de
    /// verdade, e aos que marcaram "Todo o áudio do PC", com o volume, o equalizador e o limitador dele, também com o painel fechado.
    ///
    /// É a rede de segurança de quem não tem o HI-FI Cable e escolheu o VB-CABLE como saída. Com o HI-FI Cable não há travessia: o
    /// som do PC vem dele, para as saídas que marcaram "Saída do PC (HI-FI Cable)".
    ///
    /// Dois caminhos, para nunca haver eco nem som dobrado:
    /// - o Utilo não toca nada no cabo: ouve a outra ponta dele (CABLE Output), que é exatamente o que entrou;
    /// - o Utilo também toca no cabo (um microfone com "Utilo Sound" ligado): a outra ponta traria a voz da pessoa de volta
    ///   ao fone. Aí ouve um por um os programas que estão tocando no cabo.
    /// </summary>
    public static partial class Motor
    {
        const string IdDaTravessia = "travessia";
        /// <summary>As fontes da travessia e quais delas vão a cada cartão de saída.</summary>
        sealed record Travessia(List<(PedidoFonte Fonte, Origem Origem)> Fontes, Dictionary<string, List<string>> Saidas);

        static readonly Dictionary<string, Medidor> _medidoresDaTravessia = new();
        /// <summary>Por cartão de saída: os programas que tocam no cabo e ainda não se ouvem nele.</summary>
        static readonly Dictionary<string, HashSet<uint>> _programasNoCabo = new();
        static long _programasLidos, _utiloNoCaboAte;
        static bool _porPrograma, _capturaRecusada, _escoando;
        static VolumeDoCabo _volumeDoCabo;

        /// <summary>O Windows está tocando no cabo e há uma saída escolhida (mesmo desligada agora: ela pode voltar).</summary>
        static bool WindowsNoCabo(Plano p) => _catalogo.PadraoDoWindows(false) is { Cabo: not null, HiFi: false } && p.Saidas.Any(s => s.AparelhoId != null);

        /// <summary>O som desta fonte chega ao cabo pelo Utilo? (Um programa que já toca lá não é mandado de novo: dobraria.)</summary>
        static bool VaiAoCabo(PedidoFonte f, Origem o, Cabo c) =>
            f.UtiloSound && o.Chave != null && c != null && c.Nome != o.Cabo && o.TocaEm?.Contains(c.Entrada.Id) != true;

        static Travessia Atravessar(MMDeviceEnumerator en, Catalogo cat, PedidoFonte[] fontes, PedidoSaida[] saidas, Dictionary<string, Origem> origem)
        {
            _escoando = false;
            var r = Preparar();
            _porPrograma = r != null && r.Fontes.All(f => f.Origem.Chave != null && f.Fonte.Fonte == FonteVirtual.Programa);
            if (!_porPrograma) { _volumeDoCabo?.Dispose(); _volumeDoCabo = null; _programasNoCabo.Clear(); _programasLidos = 0; }
            return r;

            Travessia Preparar()
            {
                var padrao = cat.PadraoDoWindows(false);
                if (padrao?.Cabo == null || padrao.HiFi) return null;      // o HI-FI Cable só vai a quem marcou
                var aparelhos = saidas.Select(s => (Saida: s, Aparelho: cat.Resolver(s.AparelhoId, s.AparelhoNome, false))).ToList();
                bool Vivo(string id) => origem.TryGetValue(id, out var o) && o.Chave != null;
                bool JaLeva(PedidoSaida s) => s.Monitora.Any(id => Vivo(id) && origem[id].Cabo == padrao.Cabo);
                // nunca para uma ponta do próprio cabo (nem de outro): o som daria a volta
                var reais = aparelhos.Where(x => x.Aparelho != null && x.Aparelho.Cabo == null).ToList();
                // a primeira saída recebe sozinha, a não ser que a pessoa já leve este som a alguma por um cartão ("Todo o áudio do
                // computador" ou o próprio cabo). As que marcaram "Todo o áudio do PC" recebem sempre
                bool sozinha = !reais.Any(x => JaLeva(x.Saida));
                var alvos = reais.Where((x, i) => (i == 0 && sozinha) || (x.Saida.OuvirPc && !JaLeva(x.Saida))).ToList();
                if (alvos.Count == 0) return null;

                var cabo = cat.ResolverCabo(padrao.Cabo);
                var pontas = cat.Saidas.Where(a => a.Cabo == padrao.Cabo).Select(a => a.Id).ToHashSet();    // a comum e a de 16 canais
                // programas que o alvo já toca por um cartão, com o volume de lá
                HashSet<string> Proprios(PedidoSaida s) => fontes.Where(f => s.Monitora.Contains(f.Id) && f.Programa != null && Vivo(f.Id) && origem[f.Id].TocaEm?.Overlaps(pontas) == true)
                    .Select(f => f.Programa).ToHashSet(StringComparer.OrdinalIgnoreCase);
                bool utiloNoCabo = fontes.Any(f => VaiAoCabo(f, origem[f.Id], cat.ResolverCabo(f.Cabo)) && cat.ResolverCabo(f.Cabo).Nome == padrao.Cabo)
                    || aparelhos.Any(x => x.Aparelho?.Cabo == padrao.Cabo && x.Saida.Monitora.Any(Vivo));
                // o cabo guarda um pedacinho do som: logo depois de o Utilo parar de tocar nele, a outra ponta ainda traria o fim da voz
                long agora = Environment.TickCount64;
                if (utiloNoCabo) _utiloNoCaboAte = agora + 600;
                else if (agora < _utiloNoCaboAte) utiloNoCabo = _escoando = true;

                if (!utiloNoCabo && alvos.All(x => Proprios(x.Saida).Count == 0))
                {
                    var m = MedidorDe(IdDaTravessia);
                    // sem a permissão de microfone do Windows a outra ponta não abre: ouve a saída pelo lado de quem toca
                    var o = cabo?.Saida is { } ponta && !_capturaRecusada
                        ? new Origem("cabo|" + ponta.Id, () => new FonteCaptura(ponta.Id) { Chave = IdDaTravessia, Medidor = m }, padrao.Cabo)
                        : new Origem("volta|" + padrao.Id, () => new FonteSistema(padrao.Id, 48000) { Chave = IdDaTravessia, Medidor = m }, padrao.Cabo);
                    return new Travessia(new() { (Pedido(IdDaTravessia, FonteVirtual.Cabo, 1, m), o) }, alvos.ToDictionary(x => x.Saida.Id, _ => new List<string> { IdDaTravessia }));
                }

                if (_programasLidos == 0 || agora - _programasLidos > 600 || alvos.Any(x => !_programasNoCabo.ContainsKey(x.Saida.Id)))
                {
                    foreach (var (s, fone) in alvos)
                        _programasNoCabo[s.Id] = Sound.Catalogo.ProgramasEm(en, pontas, fone.Id, Proprios(s), _programasNoCabo.TryGetValue(s.Id, out var antes) ? antes : new());
                    _programasLidos = agora;
                }
                if (_volumeDoCabo?.Aparelho != padrao.Id) { _volumeDoCabo?.Dispose(); _volumeDoCabo = new VolumeDoCabo(padrao.Id, () => _sinal.Set()); }
                float ganho = _volumeDoCabo.Ler();
                static string Id(uint pid) => IdDaTravessia + pid;
                return new Travessia(alvos.SelectMany(x => _programasNoCabo[x.Saida.Id]).Distinct().OrderBy(x => x).Select(pid =>
                {
                    string id = Id(pid);
                    var m = MedidorDe(id);
                    return (Pedido(id, FonteVirtual.Programa, ganho, m), new Origem("prog|" + pid, () => new FontePrograma(pid, 48000) { Chave = id, Medidor = m }));
                }).ToList(), alvos.ToDictionary(x => x.Saida.Id, x => _programasNoCabo[x.Saida.Id].OrderBy(p => p).Select(Id).ToList()));
            }
        }

        static Medidor MedidorDe(string id)
        {
            if (_medidoresDaTravessia.TryGetValue(id, out var m)) return m;
            if (_medidoresDaTravessia.Count > 64) _medidoresDaTravessia.Clear();     // programas que já fecharam
            return _medidoresDaTravessia[id] = new Medidor();
        }

        static PedidoFonte Pedido(string id, FonteVirtual fonte, float ganho, Medidor m) =>
            new(id, TipoCanal.Virtual, null, null, fonte, null, null, null, 0, false, false, 48000, false, null, new AjusteFonte(ganho, false, 0, 0, 0, 0, 0), m);

        /// <summary>
        /// O volume do Windows com o cabo como saída padrão. Ouvindo programa por programa, o som vem de antes dele: sem isto as
        /// teclas de volume do teclado não fariam nada.
        /// </summary>
        sealed class VolumeDoCabo : IDisposable
        {
            public readonly string Aparelho;
            readonly MMDevice _d;
            readonly AudioEndpointVolume _v;

            public VolumeDoCabo(string id, Action mudou)
            {
                Aparelho = id;
                try
                {
                    using var en = new MMDeviceEnumerator();
                    _d = en.GetDevice(id);
                    _v = _d.AudioEndpointVolume;
                    _v.OnVolumeNotification += _ => mudou();
                }
                catch (Exception ex) when (ex is COMException or InvalidCastException) { Falha.Registrar(ex); }
            }

            public float Ler()
            {
                if (_v == null) return 1;
                try { return _v.Mute ? 0 : Math.Min(1, Db.Linear(_v.MasterVolumeLevel)); }
                catch (COMException ex) { Falha.Registrar(ex); return 1; }
            }

            public void Dispose()
            {
                try { _v?.Dispose(); _d?.Dispose(); } catch (COMException ex) { Falha.Registrar(ex); }
            }
        }

        // ---------------- vigia ----------------

        static MMDeviceEnumerator _enVigia;
        static MMDeviceNotificationClient _vigia;
        static volatile bool _conferir;
        static readonly object _travaDoVigia = new();

        /// <summary>
        /// Com a mesa parada não há linha nenhuma, mas a pessoa pode trocar a saída padrão do Windows para o cabo a qualquer hora.
        /// Fica só o aviso do Windows registrado: nada roda até ele chegar, e então o motor acorda, confere e volta a dormir se
        /// não for o caso.
        /// </summary>
        static void Vigiar()
        {
            _conferir = true;
            Task.Run(() =>
            {
                try
                {
                    lock (_travaDoVigia)
                    {
                        if (_parar || _vigia != null) return;
                        _enVigia = new MMDeviceEnumerator();
                        _vigia = _enVigia.CreateNotificationClient(false);
                        _vigia.DefaultDeviceChanged += (_, e) => { if (e.Flow == DataFlow.Render) { _conferir = true; Reler(); } };
                    }
                }
                catch (Exception ex) { Falha.Registrar(ex); }
            });
        }

        static void PararVigia()
        {
            lock (_travaDoVigia)
            {
                try { _vigia?.Dispose(); _enVigia?.Dispose(); } catch (Exception ex) { Falha.Registrar(ex); }
                _vigia = null; _enVigia = null;
            }
        }
    }
}
