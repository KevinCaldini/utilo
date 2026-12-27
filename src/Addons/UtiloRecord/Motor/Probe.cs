using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using FFmpeg.AutoGen;
using Vortice.DXGI;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// Descobre o que grava neste PC gravando de verdade: cada codificador possível recebe alguns quadros, e só fica na lista o que devolveu vídeo.
    /// O nome da placa não basta, porque driver antigo, notebook com duas placas e área de trabalho remota enganam. O resultado fica guardado até a
    /// placa, o driver ou o FFmpeg mudarem.
    /// </summary>
    static unsafe class Sonda
    {
        static readonly JsonSerializerOptions _json = new() { WriteIndented = true };

        static string Chave(out List<string> placas, out HashSet<string> marcas)
        {
            placas = new(); marcas = new() { "software" }; var partes = new List<string>();
            using var fab = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            for (uint i = 0; fab.EnumAdapters1(i, out var ad).Success; i++) using (ad)
            {
                var d = ad.Description1; if ((d.Flags & AdapterFlags.Software) != 0) continue;
                long versao = 0; if (ad.CheckInterfaceSupport(typeof(IDXGIDevice).GUID, out long v).Success) versao = v;
                placas.Add(d.Description); partes.Add($"{d.VendorId:X}:{d.DeviceId:X}:{versao}");
                switch ((uint)d.VendorId) { case Gpu.Nvidia: marcas.Add("nvenc"); break; case Gpu.Amd: marcas.Add("amf"); break; case Gpu.Intel: marcas.Add("qsv"); break; }
            }
            partes.Sort();
            return string.Join("|", partes) + "|" + ffmpeg.avcodec_version() + (ffmpeg.avcodec_find_encoder_by_name("libx264") != null ? "+x264" : "") + "|2";
        }

        public static Maquina Fazer(string guardado, Gpu g, bool denovo)
        {
            var chave = Chave(out var placas, out var marcas);
            if (!denovo && File.Exists(guardado))
                try { if (JsonSerializer.Deserialize<Maquina>(File.ReadAllText(guardado)) is { } m && m.Chave == chave && m.Codificadores.Count > 0) { m.RamGB = Ram(); return m; } }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { Fala.Falha("codificadores guardados", ex); }

            var r = new Maquina { Chave = chave, Placas = placas, Nucleos = Environment.ProcessorCount, RamGB = Ram() };
            foreach (var codec in new[] { "h264", "hevc", "av1" })
                foreach (var marca in new[] { "nvenc", "amf", "qsv", "software" })
                {
                    if (!marcas.Contains(marca)) continue;
                    foreach (var nome in marca != "software" ? new[] { codec + "_" + marca } : codec switch { "h264" => new[] { "libx264", "h264_mf", "libopenh264" }, "hevc" => new[] { "libx265" }, _ => new[] { "libsvtav1" } })
                    {
                        // a imagem só segue direto na placa em que ela foi desenhada
                        bool mesma = marca == "nvenc" && g.Marca == Gpu.Nvidia || marca == "amf" && g.Marca == Gpu.Amd;
                        var bom = (mesma ? Tentar(g, new(marca, codec, nome, true)) : null) ?? Tentar(g, new(marca, codec, nome, false));
                        if (bom == null) continue;
                        r.Codificadores.Add(bom); break;
                    }
                }
            Fala.Registro("codificadores: " + string.Join(", ", r.Codificadores.Select(c => c.Nome + (c.NaPlaca ? " (direto)" : ""))));
            if (r.Codificadores.Count > 0)
                try { Directory.CreateDirectory(Path.GetDirectoryName(guardado)); File.WriteAllText(guardado, JsonSerializer.Serialize(r, _json)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Fala.Falha("guardar codificadores", ex); }
            return r;
        }

        /// <summary>Grava 12 quadros de verdade, com um quadro-chave pedido no meio, e confere o que saiu.</summary>
        static Testado Tentar(Gpu g, Testado com)
        {
            if (ffmpeg.avcodec_find_encoder_by_name(com.Nome) == null) return null;
            int pacotes = 0; bool chave = false, ordem = true; long antes = -1;
            try
            {
                using var im = g.Nova(640, 360);
                using (var c = new CodificadorDeVideo(g, new Plano(640, 360, 30, com, "vbr", 2000, 23, 2, false, false, 0), x => { var p = (AVPacket*)x; if (p->pts == 6 && (p->flags & ffmpeg.AV_PKT_FLAG_KEY) != 0) chave = true; if (p->size > 0) pacotes++; ordem &= p->pts > antes; antes = p->pts; ffmpeg.av_packet_free(&p); }))
                {
                    for (int i = 0; i < 12; i++) { g.Limpar(im.Alvo, i / 12f, 0.4f, 1 - i / 12f); c.Por(im, i, i is 0 or 6, 1); }
                    c.Terminar(); if (c.Morreu) return null;
                }
                if (pacotes >= 11 && chave && ordem) return com;
                Fala.Registro($"{com.Nome}: recusado no teste ({pacotes} de 12 quadros, quadro-chave {(chave ? "sim" : "não")}, ordem {(ordem ? "certa" : "trocada")})");
            }
            catch (Exception ex) when (ex is FfErro or NotSupportedException or SharpGen.Runtime.SharpGenException) { Fala.Registro(com.Nome + (com.NaPlaca ? " direto" : "") + ": " + ex.Message); }
            return null;
        }

        static double Ram() { var m = new MEMORYSTATUSEX { Tam = 64 }; return GlobalMemoryStatusEx(ref m) ? Math.Round(m.Total / 1073741824.0, 1) : 8; }
        [StructLayout(LayoutKind.Sequential)] struct MEMORYSTATUSEX { public uint Tam, Uso; public ulong Total, Livre, A, B, C, D, E; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    }
}
