using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// A saúde dos dois cabos. Nenhum caminho de som pode ficar mudo calado: o que o Windows não abriu, o que está mudo e a voz
    /// que não chega ao microfone virtual viram aviso no cartão e linha no registro (%LocalAppData%\Utilo\logs, "sound").
    ///
    /// Roda na linha de controle, a cada ~1,5 s, e só com alguma rota usando um cabo; sem rota, solta tudo.
    /// </summary>
    public static partial class Motor
    {
        static readonly ConcurrentDictionary<string, Medidor> _doCabo = new();
        /// <summary>O nível e a situação de quem leva a voz ao microfone virtual deste cabo.</summary>
        public static Medidor MedidorDoCabo(string cabo) => _doCabo.GetOrAdd(cabo ?? "", _ => new Medidor());

        /// <summary>"Utilo Sound - Entrada" está mudo ou em 0% no Windows: quem mexeu foi a pessoa, então só avisa.</summary>
        public static bool MicrofoneVirtualMudo => _micMudo;
        /// <summary>"Utilo Sound - Saída" está mudo ou em 0%: é o volume do Windows.</summary>
        public static bool SaidaDoPcMuda => _saidaMuda;
        /// <summary>O Utilo toca a voz no cabo, mas o Windows não a deixa passar (o Utilo mudo no misturador de volume, por exemplo).</summary>
        public static bool VozRetida => _vozRetida;
        static volatile bool _micMudo, _saidaMuda, _vozRetida;

        static readonly Dictionary<string, Ponta> _pontas = new();
        static long _saudeEm;
        static int _semSinal;

        /// <summary>Uma ponta de cabo aberta só para ler (e, nas internas, devolver) o volume e o nível.</summary>
        sealed class Ponta : IDisposable
        {
            public readonly MMDevice D;
            public readonly AudioEndpointVolume V;
            readonly AudioMeterInformation _m;
            public Ponta(MMDeviceEnumerator en, string id)
            {
                D = en.GetDevice(id);
                try { V = D.AudioEndpointVolume; _m = D.AudioMeterInformation; } catch { Dispose(); throw; }
            }
            public bool Muda => V.Mute || V.MasterVolumeLevelScalar < 0.005f;
            public float Pico => _m.MasterPeakValue;
            public void Dispose() { _m?.Dispose(); V?.Dispose(); D?.Dispose(); }
        }

        static void ConferirSaude(MMDeviceEnumerator en, Catalogo cat, Plano p)
        {
            var cabo = _destinos.FirstOrDefault(d => d.Key.StartsWith("cabo|", StringComparison.Ordinal) && d.Value.Taxa > 0);
            bool hifi = cat.HiFi != null && _fontes.Keys.Any(k => k.StartsWith(IdDoHiFi + "|", StringComparison.Ordinal));
            if (p == null || cabo.Value == null && !hifi)
            {
                Soltar(); _semSinal = 0;
                Marcar(false, false, false);
                return;
            }
            if (Environment.TickCount64 - _saudeEm < 1300) return;
            _saudeEm = Environment.TickCount64;

            var destino = cabo.Value as DestinoAparelho;
            var dele = destino == null ? null : cat.Cabos.FirstOrDefault(c => c.Entrada.Id == destino.IdAparelho);
            var quer = new[] { dele?.Entrada, dele?.Saida, hifi ? cat.HiFi.Entrada : null, hifi ? cat.HiFi.Saida : null }.Where(a => a != null).ToList();
            foreach (var id in _pontas.Keys.Where(k => !quer.Any(a => a.Id == k)).ToList()) { _pontas.Remove(id, out var velha); Descartar(velha); }

            bool mic = false, saida = false, retida = false;
            foreach (var a in quer)
                try
                {
                    if (!_pontas.TryGetValue(a.Id, out var x)) _pontas[a.Id] = x = new Ponta(en, a.Id);
                    bool muda = x.Muda;
                    // as duas pontas internas ("Não usar") não são o volume de ninguém: mudas, calariam o caminho inteiro. Com o VB-CABLE
                    // como saída padrão, o volume dele é o do teclado, e aí é da pessoa
                    if (muda && (a.HiFi ? a.Captura : !a.Captura) && !a.Padrao && !a.PadraoDeChamada)
                    {
                        x.V.Mute = false; x.V.MasterVolumeLevelScalar = 1;
                        Shell.Log($"cabos: {a.Nome} estava mudo ou em 0% no Windows; voltou para 100%");
                    }
                    else if (muda) { if (a.Captura) mic = true; else if (a.HiFi) saida = true; }
                    if (a == dele?.Entrada) retida = Retida(destino, x, muda);
                }
                catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidOperationException)
                {
                    Falha.Registrar(ex);
                    if (_pontas.Remove(a.Id, out var x)) Descartar(x);
                }
            Marcar(mic, saida, retida);
        }

        /// <summary>
        /// O que o Utilo toca no cabo aparece no medidor do próprio cabo? Três leituras seguidas com voz aqui e zero lá: o Windows está
        /// calando o Utilo. Primeiro solta a trava que é só nossa, o volume do Utilo no misturador para o cabo.
        /// </summary>
        static bool Retida(DestinoAparelho d, Ponta x, bool muda)
        {
            var l = d.Medidor?.Ler() ?? default;
            if (Math.Max(l.PicoE, l.PicoD) < 0.02f) return _vozRetida;       // ninguém falando: não dá para saber
            _semSinal = x.Pico > 1e-6f || muda ? 0 : _semSinal + 1;
            if (_semSinal < 3) return false;
            if (_semSinal == 3) Shell.Log("cabos: há voz saindo do Utilo e nada chega a " + d.IdAparelho + "; sessão: " + d.Sessao());
            d.SoltarSessao();
            return true;
        }

        static void Marcar(bool mic, bool saida, bool retida)
        {
            if (mic == _micMudo && saida == _saidaMuda && retida == _vozRetida) return;
            if (mic && !_micMudo) Shell.Log("cabos: o microfone virtual está mudo ou em 0% no Windows");
            (_micMudo, _saidaMuda, _vozRetida) = (mic, saida, retida);
            Avisar();
        }

        static void Soltar()
        {
            foreach (var x in _pontas.Values) Descartar(x);
            _pontas.Clear();
        }
        static void Descartar(Ponta x) { try { x.Dispose(); } catch (COMException ex) { Falha.Registrar(ex); } }

        // ---------------- diagnóstico ----------------

        static List<string> _registrado = new();

        /// <summary>
        /// Escreve no registro como cada ponta dos cabos está no Windows: na primeira leitura e quando algo nelas muda. Só lê, e
        /// nada disso sai do PC.
        /// </summary>
        static void Diagnosticar(MMDeviceEnumerator en, Catalogo cat)
        {
            // um registro nunca pode parar o som
            try { Descrever(en, cat); } catch (Exception ex) { Falha.Registrar(ex); }
        }

        static void Descrever(MMDeviceEnumerator en, Catalogo cat)
        {
            var linhas = new List<string>();
            foreach (var fluxo in new[] { DataFlow.Render, DataFlow.Capture })
                try
                {
                    using var lista = en.EnumerateAudioEndPoints(fluxo, DeviceState.Active | DeviceState.Disabled);
                    for (int i = 0; i < lista.Count; i++)
                    {
                        using var d = lista[i];
                        string placa = Texto(d, SomDoWindows.Placa);
                        if (Catalogo.NomeDoCabo(d.FriendlyName, placa) is { } cabo) linhas.Add(Descrever(d, fluxo, placa, cabo));
                    }
                }
                catch (Exception ex) when (ex is COMException or InvalidCastException) { Falha.Registrar(ex); }
            var c = cat.ResolverCabo(null);
            linhas.Add($"voz: Utilo -> {c?.Entrada.Id ?? "nenhum"} -> {c?.Saida?.Id ?? "nenhum"}");
            linhas.Add($"PC: Windows -> {cat.HiFi?.Entrada.Id ?? "nenhum"} -> {cat.HiFi?.Saida?.Id ?? "nenhum"} -> Utilo; taxas {cat.HiFi?.Entrada.Taxa ?? 0} Hz e {cat.HiFi?.Saida?.Taxa ?? 0} Hz");
            linhas.Add($"padrão do Windows: saída {cat.PadraoDoWindows(false)?.Id ?? "nenhuma"}, chamadas {cat.PadraoDeChamadas(false)?.Id ?? "nenhuma"}; microfone {cat.PadraoDoWindows(true)?.Id ?? "nenhum"}, chamadas {cat.PadraoDeChamadas(true)?.Id ?? "nenhum"}");
            // só o que mudou desde a última vez
            foreach (var l in linhas.Where(l => !_registrado.Contains(l))) Shell.Log("cabos: " + l);
            _registrado = linhas;
        }

        static string Descrever(MMDevice d, DataFlow fluxo, string placa, string cabo)
        {
            string id = d.ID, nome = Texto(d, SomDoWindows.Nome), tipo = Texto(d, SomDoWindows.Tipo);
            bool dezesseis = fluxo == DataFlow.Render && cabo == Catalogo.NomeDoVbCable && NomesDoCabo.Eh16(id, nome, tipo);
            string papel = dezesseis ? "extra de 16 canais, fora de uso" : (cabo == Catalogo.NomeHiFi, fluxo) switch
            {
                (true, DataFlow.Render) => "saída do Windows",
                (true, _) => "de onde o Utilo ouve o PC",
                (_, DataFlow.Render) => "onde o Utilo toca a voz",
                _ => "microfone virtual",
            };
            int hr = 0; string mistura = "?", volume = "?";
            var estado = d.State;
            if (estado == DeviceState.Active)
                try
                {
                    using (var cli = d.CreateAudioClient()) { var f = cli.MixFormat; mistura = $"{f.SampleRate} Hz/{f.Channels} canais/{f.BitsPerSample} bits"; }
                    using var v = d.AudioEndpointVolume;
                    volume = $"{(v.Mute ? "MUDO" : "sem mudo")}, {v.MasterVolumeLevelScalar * 100:0}%";
                }
                catch (Exception ex) when (ex is COMException or InvalidCastException) { hr = ex.HResult; }
            return $"{papel} | {fluxo} {estado} | {id} | placa \"{placa}\" | DeviceDesc \"{nome}\" | FriendlyName \"{d.FriendlyName}\" | tipo {tipo ?? "?"} | mistura {mistura} | {volume} | 0x{hr:X8}";
        }

        /// <summary>Uma propriedade de texto (nulo: não tem). O MMDevice guarda e solta as propriedades: não as solte aqui.</summary>
        internal static string Texto(MMDevice d, SomDoWindows.PROPERTYKEY k)
        {
            var p = d.Properties;
            return p.TryGetValue(new PropertyKey(k.fmtid, (int)k.pid), out string t) ? t : null;
        }
    }
}
