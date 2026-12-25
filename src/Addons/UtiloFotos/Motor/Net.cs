using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Utilo.Addons.Faixas;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Um modelo aberto: na placa de vídeo (DirectML) e, se ela não abrir, falhar no meio ou devolver ruído, no processador. "Rodou na placa" não
    /// prova nada: cada resultado passa por uma conferência antes de valer.
    /// </summary>
    sealed class Rede : IDisposable
    {
        readonly byte[] _modelo; readonly string _motor; readonly bool _meio; InferenceSession _s; Placa _placa; bool _naPlaca;
        /// <param name="meio">O modelo é de 16 bits: na placa vai como está, e no processador passa antes para 32 (<see cref="FloatModel"/>).</param>
        public Rede(byte[] modelo, string motor, bool meio = false)
        {
            _modelo = modelo; _motor = motor; _meio = meio; Nativas.Preparar(); if (motor == "cpu") { Abrir(false); return; }
            _placa = Placa.Melhor(); if (_placa == null) { Passar("nenhuma placa de vídeo com DirectX 12", null); return; }
            Program.Registro($"placa de vídeo: {_placa.Nome}, {_placa.MegaBytes} MB próprios"); try { Abrir(true); } catch (Exception ex) when (Recusa(ex)) { Passar(Motivo(ex), ex); }
        }
        static bool Recusa(Exception ex) => ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or SEHException or NotSupportedException;
        static string Motivo(Exception ex) { bool T(string c) => ex.Message.Contains(c, StringComparison.OrdinalIgnoreCase); return T("8007000E") ? "memória recusada pela placa" : T("887A0005") || T("887A0006") || T("887A0007") || T("887A0020") ? "o driver da placa parou ou reiniciou" : "operação que a placa não aceitou"; }

        void Passar(string motivo, Exception ex)
        {
            if (ex != null) Program.Registro("placa: " + ex.Message); if (_motor == "gpu") throw new PlacaFalhou(motivo, ex);
            Program.Registro("passando para o processador: " + motivo); Program.Etapa("cpu"); Abrir(false);
        }
        void Abrir(bool placa)
        {
            _s?.Dispose(); _s = null; var t = Stopwatch.StartNew(); using var o = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_FATAL };
            o.AddFreeDimensionOverrideByName("batch", 1);     // uma foto por vez: as contas de tamanho da LaMa são resolvidas ao abrir
            // sem a fusão de operações: com ela a DirectML já devolveu ruído sem acusar erro
            if (placa) { o.EnableMemoryPattern = false; o.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL; o.AddSessionConfigEntry("ep.dml.disable_graph_fusion", "1"); o.AppendExecutionProvider_DML(_placa.Numero); }
            else { o.IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2); o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); }
            if (!placa && _meio) { FloatModel.CabeNaMemoria(); o.EnableCpuMemArena = false; o.EnableMemoryPattern = false; }
            _s = new InferenceSession(!placa && _meio ? FloatModel.De(_modelo) : _modelo, o); _naPlaca = placa; Program.Registro($"{(placa ? "placa de vídeo (DirectML)" : "processador")}: modelo aberto em {t.ElapsedMilliseconds} ms");
        }

        /// <param name="serve">Confere os números; falso na placa refaz no processador.</param>
        public float[] Rodar(Func<float[], bool> serve, params (string Nome, float[] V, int[] Forma)[] entradas)
        {
            while (true)
            {
                Exception erro = null; string motivo = "a placa devolveu números errados";
                try
                {
                    var l = entradas.Select(e => NamedOnnxValue.CreateFromTensor(e.Nome, new DenseTensor<float>(e.V, e.Forma))).ToList(); using var r = _s.Run(l); var v = r.First().AsTensor<float>().ToArray(); bool sao = true; foreach (var x in v) if (!float.IsFinite(x)) { sao = false; break; }
                    if (sao && serve(v)) return v; if (!_naPlaca) throw new InvalidOperationException("o modelo devolveu números errados no processador");
                }
                catch (Exception ex) when (_naPlaca && Recusa(ex)) { erro = ex; motivo = Motivo(ex); }
                Passar(motivo, erro);
            }
        }
        public void Dispose() => _s?.Dispose();
    }
}
