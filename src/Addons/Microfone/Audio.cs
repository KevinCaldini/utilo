using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Microfone
{
    public sealed class MicDevice
    {
        public string Id, Name;
        public bool IsDefault;
    }

    /// <summary>Microfones do Windows pela Core Audio API: lista, volume, mudo e entrada padrão.</summary>
    public static class Audio
    {
        const int eCapture = 1, eConsole = 0, eMultimedia = 1, eCommunications = 2, DEVICE_STATE_ACTIVE = 1, CLSCTX_ALL = 23;
        static Guid _ctx = Guid.Empty;

        static IMMDeviceEnumerator Enumerator() => (IMMDeviceEnumerator)Criar("BCDE0395-E52F-467C-8E3D-C4579291692E");
        // nunca por "new" de uma classe [ComImport]: o enumerador é um só por processo, e com a classe de outra extensão viva a conversão estoura
        static object Criar(string clsid) => Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(clsid), true));

        public static List<MicDevice> List()
        {
            var list = new List<MicDevice>();
            var en = Enumerator();
            string def = DefaultId(en);
            if (en.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, out var col) != 0) return list;
            col.GetCount(out int n);
            for (int i = 0; i < n; i++)
            {
                if (col.Item(i, out var dev) != 0) continue;
                dev.GetId(out string id);
                list.Add(new MicDevice { Id = id, Name = FriendlyName(dev) ?? "Microfone", IsDefault = id == def });
                Marshal.ReleaseComObject(dev);
            }
            Marshal.ReleaseComObject(col);
            Marshal.ReleaseComObject(en);
            return list;
        }

        static string DefaultId(IMMDeviceEnumerator en)
        {
            if (en.GetDefaultAudioEndpoint(eCapture, eConsole, out var d) != 0 || d == null) return null;
            d.GetId(out string id);
            Marshal.ReleaseComObject(d);
            return id;
        }

        public static string DefaultId() { var en = Enumerator(); try { return DefaultId(en); } finally { Marshal.ReleaseComObject(en); } }

        static string FriendlyName(IMMDevice dev)
        {
            if (dev.OpenPropertyStore(0, out var store) != 0) return null;
            try
            {
                var key = new PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
                if (store.GetValue(ref key, out var pv) != 0) return null;
                try { return pv.vt == 31 ? Marshal.PtrToStringUni(pv.p) : null; }
                finally { PropVariantClear(ref pv); }
            }
            finally { Marshal.ReleaseComObject(store); }
        }

        static IAudioEndpointVolume DefaultVolume()
        {
            var en = Enumerator();
            try
            {
                if (en.GetDefaultAudioEndpoint(eCapture, eConsole, out var d) != 0 || d == null) return null;
                var iid = typeof(IAudioEndpointVolume).GUID;
                d.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out object o);
                Marshal.ReleaseComObject(d);
                return o as IAudioEndpointVolume;
            }
            finally { Marshal.ReleaseComObject(en); }
        }

        /// <summary>Volume (0 a 1) e mudo do microfone padrão. false se não tem microfone.</summary>
        public static bool Get(out float volume, out bool mute)
        {
            volume = 0; mute = false;
            var v = DefaultVolume();
            if (v == null) return false;
            try { v.GetMasterVolumeLevelScalar(out volume); v.GetMute(out mute); return true; }
            finally { Marshal.ReleaseComObject(v); }
        }

        public static void SetVolume(float value)
        {
            var v = DefaultVolume();
            if (v == null) return;
            try { v.SetMasterVolumeLevelScalar(Math.Clamp(value, 0f, 1f), ref _ctx); }
            finally { Marshal.ReleaseComObject(v); }
        }

        public static void SetMute(bool mute)
        {
            var v = DefaultVolume();
            if (v == null) return;
            try { v.SetMute(mute, ref _ctx); }
            finally { Marshal.ReleaseComObject(v); }
        }

        /// <summary>Troca a entrada padrão do Windows (para todos os usos, inclusive chamadas).</summary>
        public static void SetDefault(string id)
        {
            var pc = (IPolicyConfig)Criar("870af99c-171d-4f9e-af0d-e63df40c2bc9");
            try
            {
                pc.SetDefaultEndpoint(id, eConsole);
                pc.SetDefaultEndpoint(id, eMultimedia);
                pc.SetDefaultEndpoint(id, eCommunications);
            }
            finally { Marshal.ReleaseComObject(pc); }
        }

        // ---------------- nível da voz ----------------
        // O medidor do Windows só mostra o sinal com alguém gravando, então enquanto o painel está aberto
        // abrimos uma captura vazia (igual às Configurações de som) e lemos o pico.

        static IAudioClient _client;
        static IAudioMeterInformation _meter;

        public static void StartMeter()
        {
            StopMeter();
            var en = Enumerator();
            try
            {
                if (en.GetDefaultAudioEndpoint(eCapture, eConsole, out var d) != 0 || d == null) return;
                try
                {
                    var mi = typeof(IAudioMeterInformation).GUID;
                    if (d.Activate(ref mi, CLSCTX_ALL, IntPtr.Zero, out object m) == 0) _meter = m as IAudioMeterInformation;
                    var ci = typeof(IAudioClient).GUID;
                    if (d.Activate(ref ci, CLSCTX_ALL, IntPtr.Zero, out object c) == 0 && c is IAudioClient client)
                    {
                        if (client.GetMixFormat(out IntPtr fmt) == 0)
                        {
                            try
                            {
                                var g = Guid.Empty;
                                if (client.Initialize(0, 0, 10_000_000, 0, fmt, ref g) == 0 && client.Start() == 0) _client = client;
                                else Marshal.ReleaseComObject(client);
                            }
                            finally { Marshal.FreeCoTaskMem(fmt); }
                        }
                        else Marshal.ReleaseComObject(client);
                    }
                }
                finally { Marshal.ReleaseComObject(d); }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); StopMeter(); }
            finally { Marshal.ReleaseComObject(en); }
        }

        public static void StopMeter()
        {
            try { if (_client != null) { _client.Stop(); Marshal.ReleaseComObject(_client); } } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try { if (_meter != null) Marshal.ReleaseComObject(_meter); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _client = null; _meter = null;
        }

        /// <summary>Pico do sinal agora, de 0 a 1.</summary>
        public static float Peak()
        {
            try { return _meter != null && _meter.GetPeakValue(out float v) == 0 ? v : 0; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return 0; }
        }

        // ---------------- interop ----------------

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float peak);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig] int Initialize(int shareMode, int flags, long bufferDuration, long periodicity, IntPtr format, ref Guid session);
            [PreserveSig] int GetBufferSize(out uint frames);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint frames);
            [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
            [PreserveSig] int GetMixFormat(out IntPtr format);
            [PreserveSig] int GetDevicePeriod(out long def, out long min);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr h);
            [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int Item(int index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public int pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public short vt, r1, r2, r3; public IntPtr p, p2; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT pv);

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetAt(int index, out PROPERTYKEY key);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int GetChannelCount(out int count);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(int ch, float db, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(int ch, float level, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(int ch, out float db);
            [PreserveSig] int GetChannelVolumeLevelScalar(int ch, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        // interface não documentada, usada há anos por várias ferramentas para trocar o dispositivo padrão
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat();
            [PreserveSig] int GetDeviceFormat();
            [PreserveSig] int ResetDeviceFormat();
            [PreserveSig] int SetDeviceFormat();
            [PreserveSig] int GetProcessingPeriod();
            [PreserveSig] int SetProcessingPeriod();
            [PreserveSig] int GetShareMode();
            [PreserveSig] int SetShareMode();
            [PreserveSig] int GetPropertyValue();
            [PreserveSig] int SetPropertyValue();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
            [PreserveSig] int SetEndpointVisibility();
        }
    }
}
