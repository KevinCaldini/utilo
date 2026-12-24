using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// O nível que sai de verdade em cada aparelho dos cartões de saída (IAudioMeterInformation do próprio aparelho): vídeo,
    /// jogo e música do Windows mexem o medidor do S1 mesmo sem passar pelo mixer.
    ///
    /// Só existe com a tela aberta: uma linha própria (nunca a da interface nem a do áudio) lê ~30 vezes por segundo e, ao
    /// fechar o painel, solta os objetos COM e termina. Trocar de saída, tirar o fone ou mudar o padrão do Windows solta o
    /// medidor antigo e abre o do aparelho novo; se o aparelho recusar, tenta de novo a cada segundo.
    /// </summary>
    static class MedidorFisico
    {
        const int Intervalo = 33, Espera = 1000;

        sealed class Aparelho : IDisposable
        {
            readonly MMDevice _d;
            readonly AudioMeterInformation _m;
            readonly int _canais;

            public Aparelho(MMDeviceEnumerator en, string id)
            {
                _d = en.GetDevice(id);
                try { _m = _d.AudioMeterInformation; _canais = _m.PeakValues.Count; }
                catch { Dispose(); throw; }
            }

            public (float E, float D) Ler()
            {
                if (_canais < 2) { float p = _m.MasterPeakValue; return (p, p); }
                return (_m.PeakValues[0], _m.PeakValues[1]);
            }

            public void Dispose() { _m?.Dispose(); _d?.Dispose(); }
        }

        static readonly object _trava = new();
        static ManualResetEventSlim _fim;

        public static void Ligar()
        {
            lock (_trava)
            {
                if (_fim != null) return;
                var fim = _fim = new ManualResetEventSlim(false);
                var t = new Thread(() => Medir(fim)) { IsBackground = true, Name = "Utilo Sound medidor" };
                t.SetApartmentState(ApartmentState.MTA);
                t.Start();
            }
        }

        public static void Desligar() { lock (_trava) { _fim?.Set(); _fim = null; } }

        static void Medir(ManualResetEventSlim fim)
        {
            MMDeviceEnumerator en = null;
            var abertos = new Dictionary<string, Aparelho>();
            var castigo = new Dictionary<string, long>();      // aparelho que recusou: quando tentar de novo
            var lidos = new Dictionary<string, (float E, float D)>();
            var alvos = new List<(string Aparelho, Medidor Medidor)>();
            (object, object) versao = default;
            void Soltar(string id)
            {
                if (!abertos.Remove(id, out var a)) return;
                try { a.Dispose(); } catch (COMException ex) { Falha.Registrar(ex); }
            }
            try
            {
                en = new MMDeviceEnumerator();
                do
                {
                    // o plano ou os aparelhos mudaram: solta o que ninguém mais olha
                    var agora = Motor.VersaoDasSaidas;
                    if (!ReferenceEquals(agora.Item1, versao.Item1) || !ReferenceEquals(agora.Item2, versao.Item2))
                    {
                        if (!ReferenceEquals(agora.Item2, versao.Item2)) castigo.Clear();
                        versao = agora;
                        var novos = Motor.SaidasFisicas();
                        foreach (var a in alvos) if (!novos.Any(n => n.Medidor == a.Medidor && n.Aparelho == a.Aparelho)) a.Medidor.Fisico(0, 0);
                        alvos = novos;
                        foreach (var id in abertos.Keys.Where(k => !alvos.Any(a => a.Aparelho == k)).ToList()) Soltar(id);
                    }
                    lidos.Clear();
                    foreach (var (id, medidor) in alvos)
                    {
                        if (id == null) continue;
                        if (!lidos.TryGetValue(id, out var n)) lidos[id] = n = Ler(id);
                        medidor.Fisico(n.E, n.D);
                    }
                }
                while (!fim.Wait(Intervalo));
            }
            catch (Exception ex) { Falha.Registrar(ex); }
            finally
            {
                foreach (var id in abertos.Keys.ToList()) Soltar(id);
                en?.Dispose();
                foreach (var a in alvos) a.Medidor.Fisico(0, 0);
                // a linha caiu sozinha (serviço de áudio reiniciado): a próxima mudança a recria
                lock (_trava) if (_fim == fim) _fim = null;
            }

            (float, float) Ler(string id)
            {
                if (castigo.TryGetValue(id, out long ate)) { if (Environment.TickCount64 < ate) return default; castigo.Remove(id); }
                try
                {
                    if (!abertos.TryGetValue(id, out var a)) abertos[id] = a = new Aparelho(en, id);
                    var (e, d) = a.Ler();
                    return (float.IsFinite(e) ? Math.Clamp(e, 0, 1) : 0, float.IsFinite(d) ? Math.Clamp(d, 0, 1) : 0);
                }
                catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidOperationException)
                {
                    // saiu do lugar no meio da leitura (fone tirado, driver reiniciado)
                    Falha.Registrar(ex);
                    Soltar(id);
                    castigo[id] = Environment.TickCount64 + Espera;
                    return default;
                }
            }
        }
    }
}
