using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;

namespace Utilo.Addons.Record
{
    public sealed record Aparelho(string id, string nome, bool padrao, bool bt);

    /// <summary>Os microfones, as saídas e as webcams do PC, lidos numa linha à parte enquanto o motor está acordado. Só lê propriedades: não abre nenhum.</summary>
    sealed class Aparelhos : IDisposable
    {
        static readonly PropertyKey Barramento = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);
        public volatile List<Aparelho> Mics = new(), Saidas = new();
        public volatile List<string> Cameras = new();
        public volatile bool Acordado, Lido;
        readonly AutoResetEvent _ja = new(false);
        volatile bool _fim; string _antes;

        public Aparelhos() { var t = new Thread(Rodar) { IsBackground = true, Name = "aparelhos", Priority = ThreadPriority.BelowNormal }; t.SetApartmentState(ApartmentState.MTA); t.Start(); }

        public void Acordar(bool sim) { if (Acordado == sim) return; Acordado = sim; if (sim) _ja.Set(); }
        public void Ja() { _antes = null; _ja.Set(); }

        void Rodar()
        {
            for (int n = 0; !_fim; n++)
            {
                if (!Acordado) { _ja.WaitOne(); n = -1; if (_fim) return; if (!Acordado) continue; }
                try
                {
                    using (var en = new MMDeviceEnumerator()) { Mics = Ler(en, DataFlow.Capture); Saidas = Ler(en, DataFlow.Render); }
                    if (n % 4 == 0 || _antes == null || n < 0) Cameras = Video.Cameras();
                    Lido = true;
                    var agora = string.Join("|", Mics.Concat(Saidas)) + string.Join("|", Cameras);
                    if (agora != _antes) { _antes = agora; Fala.Dizer(new { e = "aparelhos", mics = Mics, saidas = Saidas, webcams = Cameras }); }
                }
                catch (Exception ex) when (ex is COMException or InvalidCastException or DllNotFoundException) { Fala.Falha("aparelhos", ex); }
                _ja.WaitOne(3000);
            }
        }

        static List<Aparelho> Ler(MMDeviceEnumerator en, DataFlow fluxo)
        {
            var r = new List<Aparelho>(); string padrao = null;
            if (en.TryGetDefaultAudioEndpoint(fluxo, Role.Multimedia, out var p)) using (p) padrao = p.ID;
            using var lista = en.EnumerateAudioEndPoints(fluxo, DeviceState.Active);
            for (int i = 0; i < lista.Count; i++)
                try
                {
                    using var d = lista[i]; string nome = d.FriendlyName, id = d.ID;
                    // as pontas internas dos cabos do Utilo Sound não são para escolher; a padrão aparece sempre
                    if (id != padrao && nome.Contains("Não usar", StringComparison.OrdinalIgnoreCase)) continue;
                    using var pr = d.Properties; pr.TryGetValue(Barramento, out string por);
                    r.Add(new(id, nome, id == padrao, por?.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) == true));
                }
                catch (Exception ex) when (ex is COMException or InvalidCastException or NotSupportedException) { Fala.Falha("aparelho de som", ex); }
            return r;
        }

        /// <summary>O microfone escolhido é Bluetooth? Abri-lo muda o fone para o som de chamada, então isso só acontece gravando.</summary>
        public bool Bluetooth(string id) => (id == null ? Mics.FirstOrDefault(m => m.padrao) : Mics.FirstOrDefault(m => m.id == id))?.bt == true;

        public void Dispose() { _fim = true; _ja.Set(); }
    }
}
