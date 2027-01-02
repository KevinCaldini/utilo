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

        // Listar webcams carrega no motor os componentes de câmera de todo programa instalado (NVIDIA Broadcast, OBS…). Por isso só acontece ao acordar, quando o
        // Windows avisa que uma câmera entrou ou saiu e quando a pessoa abre a lista. A segunda leitura, 3 s depois, pega o aparelho que demora a ficar pronto.
        volatile int _lerCameras = 1;
        readonly CM_NOTIFY_CALLBACK _aviso; readonly List<IntPtr> _avisos = new();

        public Aparelhos()
        {
            _aviso = (_, _, acao, _, _) => { if (acao is 0 or 1) { _lerCameras = 2; _ja.Set(); } return 0; };
            foreach (var classe in new[] { new Guid("E5323777-F976-4f5b-9B55-B94699C46E44"), new Guid("65E8773D-8F56-11D0-A3B9-00A0C9223196") })
            {
                var f = new CM_NOTIFY_FILTER { Tam = Marshal.SizeOf<CM_NOTIFY_FILTER>(), Classe = classe };
                int r = CM_Register_Notification(ref f, IntPtr.Zero, _aviso, out var h);
                if (r == 0) _avisos.Add(h); else Fala.Registro("aviso de webcam: o Windows recusou (" + r + ")");
            }
            Iniciar();
        }

        void Iniciar() { var t = new Thread(Rodar) { IsBackground = true, Name = "aparelhos", Priority = ThreadPriority.BelowNormal }; t.SetApartmentState(ApartmentState.MTA); t.Start(); }

        public void Acordar(bool sim) { if (Acordado == sim) return; Acordado = sim; if (sim) { _lerCameras = Math.Max(_lerCameras, 1); _ja.Set(); } }
        public void Ja() { _antes = null; _lerCameras = 1; _ja.Set(); }

        void Rodar()
        {
            while (!_fim)
            {
                if (!Acordado) { _ja.WaitOne(); if (_fim) return; if (!Acordado) continue; }
                try
                {
                    using (var en = new MMDeviceEnumerator()) { Mics = Ler(en, DataFlow.Capture); Saidas = Ler(en, DataFlow.Render); }
                    if (_lerCameras > 0) { _lerCameras--; Cameras = Video.Cameras(); }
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

        public void Dispose()
        {
            foreach (var h in _avisos) CM_Unregister_Notification(h);
            _avisos.Clear(); _fim = true; _ja.Set();
        }

        delegate int CM_NOTIFY_CALLBACK(IntPtr aviso, IntPtr contexto, int acao, IntPtr dados, int tam);
        /// <summary>O filtro por classe de aparelho. O Windows confere o tamanho inteiro (416), que é o da maior das variantes.</summary>
        [StructLayout(LayoutKind.Sequential, Size = 416)] struct CM_NOTIFY_FILTER { public int Tam, Opcoes, Tipo, Reservado; public Guid Classe; }
        [DllImport("cfgmgr32.dll")] static extern int CM_Register_Notification(ref CM_NOTIFY_FILTER f, IntPtr contexto, CM_NOTIFY_CALLBACK aviso, out IntPtr h);
        [DllImport("cfgmgr32.dll")] static extern int CM_Unregister_Notification(IntPtr h);
    }
}
