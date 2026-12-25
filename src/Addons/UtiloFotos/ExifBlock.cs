using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Os dados da câmera que viajam no arquivo. O bloco é sempre refeito do zero, só com o que entendemos: a miniatura de dentro (que mostraria a
    /// foto sem a censura) e as notas do fabricante (que podem repetir o lugar) nunca passam.
    /// </summary>
    sealed class ExifBlock
    {
        sealed class Campo { public ushort Id, Tipo; public uint N; public byte[] V; }
        List<Campo> _foto = new(), _exif = new(), _gps = new(); bool _le = true;
        public bool TemGps => _gps.Count > 0;
        public int Giro { get; private set; } = 1;

        static readonly int[] Tamanhos = { 0, 1, 1, 2, 4, 8, 1, 1, 2, 4, 8, 4, 8 };

        /// <summary>Procura num JPG, PNG ou WebP. Nulo: não tem, ou está estragado.</summary>
        public static ExifBlock Ler(byte[] a)
        {
            try { return Achar(a) is { } t ? DoTiff(t) : null; }
            catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or OverflowException) { return null; }
        }

        static byte[] Achar(byte[] a)
        {
            if (a.Length < 16) return null;
            if (a[0] == 0xFF && a[1] == 0xD8)
            {
                for (int i = 2; i + 4 <= a.Length && a[i] == 0xFF;)
                {
                    byte m = a[i + 1]; if (m == 0xFF) { i++; continue; } if (m == 0xDA || m == 0xD9) break; int n = a[i + 2] << 8 | a[i + 3]; if (n < 2 || i + 2 + n > a.Length) break;
                    if (m == 0xE1 && n > 8 && Encoding.ASCII.GetString(a, i + 4, 4) == "Exif") return a.AsSpan(i + 10, n - 8).ToArray(); i += 2 + n;
                }
                return null;
            }
            if (a[0] == 0x89 && a[1] == 'P')
            {
                for (long i = 8; i + 12 <= a.Length;) { uint n = BinaryPrimitives.ReadUInt32BigEndian(a.AsSpan((int)i)); if (i + 12 + n > a.Length) break; if (Encoding.ASCII.GetString(a, (int)i + 4, 4) == "eXIf") return a.AsSpan((int)i + 8, (int)n).ToArray(); i += 12 + n; }
                return null;
            }
            if (Encoding.ASCII.GetString(a, 0, 4) == "RIFF" && Encoding.ASCII.GetString(a, 8, 4) == "WEBP")
                for (long i = 12; i + 8 <= a.Length;)
                {
                    uint n = BinaryPrimitives.ReadUInt32LittleEndian(a.AsSpan((int)i + 4)); if (i + 8 + n > a.Length) break;
                    if (Encoding.ASCII.GetString(a, (int)i, 4) == "EXIF") { var t = a.AsSpan((int)i + 8, (int)n); return (t.Length > 6 && t[0] == 'E' && t[1] == 'x' ? t[6..] : t).ToArray(); }
                    i += 8 + n + (n & 1);
                }
            return null;
        }

        static ExifBlock DoTiff(byte[] t)
        {
            var r = new ExifBlock { _le = t[0] == 'I' }; if (t[0] != 'I' && t[0] != 'M' || r.L16(t, 2) != 42) return null; r._foto = r.Pasta(t, r.L32(t, 4));
            uint Onde(ushort id) { var c = r._foto.Find(x => x.Id == id); return c == null || c.V.Length < 4 ? 0 : r.L32(c.V, 0); }
            uint e = Onde(0x8769), g = Onde(0x8825); if (e > 0) r._exif = r.Pasta(t, e); if (g > 0) r._gps = r.Pasta(t, g); if (r._foto.Find(x => x.Id == 0x0112) is { V.Length: >= 2 } o) r.Giro = r.L16(o.V, 0) is >= 1 and <= 8 and var q ? q : 1;
            // o que descreve os pixels do arquivo antigo, os endereços e o que não se pode copiar às cegas
            ushort[] fora = { 0x0100, 0x0101, 0x0102, 0x0103, 0x0106, 0x0111, 0x0112, 0x0115, 0x0116, 0x0117, 0x011C, 0x013D, 0x0142, 0x0143, 0x0144, 0x0145, 0x014A, 0x0201, 0x0202, 0x02BC, 0x83BB, 0x8649, 0x8769, 0x8773, 0x8825, 0xC4A5 };
            r._foto.RemoveAll(c => fora.Contains(c.Id) || c.Id >= 0xC000); r._exif.RemoveAll(c => c.Id is 0x927C or 0x9286 or 0xA000 or 0xA001 or 0xA002 or 0xA003 or 0xA005 or 0xEA1C); return r;
        }

        List<Campo> Pasta(byte[] t, uint em)
        {
            var l = new List<Campo>(); if (em + 2 > t.Length) return l; int n = L16(t, (int)em);
            for (int i = 0; i < n; i++)
            {
                int o = (int)em + 2 + i * 12; if (o + 12 > t.Length) break; ushort tipo = L16(t, o + 2); uint q = L32(t, o + 4); if (tipo == 0 || tipo >= Tamanhos.Length || q > 65000) continue; long b = (long)q * Tamanhos[tipo];
                long de = b <= 4 ? o + 8 : L32(t, o + 8); if (b > 60000 || de + b > t.Length) continue; l.Add(new Campo { Id = L16(t, o), Tipo = tipo, N = q, V = t.AsSpan((int)de, (int)b).ToArray() });
            }
            return l;
        }
        ushort L16(byte[] t, int o) => _le ? BinaryPrimitives.ReadUInt16LittleEndian(t.AsSpan(o)) : BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(o));
        uint L32(byte[] t, int o) => _le ? BinaryPrimitives.ReadUInt32LittleEndian(t.AsSpan(o)) : BinaryPrimitives.ReadUInt32BigEndian(t.AsSpan(o));

        /// <summary>O bloco novo: em pé, com o tamanho do arquivo novo e, se pedido, sem o lugar.</summary>
        public byte[] Escrever(int w, int h, bool comLugar)
        {
            byte[] B16(ushort v) { var b = new byte[2]; if (_le) BinaryPrimitives.WriteUInt16LittleEndian(b, v); else BinaryPrimitives.WriteUInt16BigEndian(b, v); return b; }
            byte[] B32(uint v) { var b = new byte[4]; if (_le) BinaryPrimitives.WriteUInt32LittleEndian(b, v); else BinaryPrimitives.WriteUInt32BigEndian(b, v); return b; }
            Campo Longo(ushort id, uint v) => new() { Id = id, Tipo = 4, N = 1, V = B32(v) };
            int Tam(List<Campo> l) => 2 + l.Count * 12 + 4 + l.Sum(c => c.V.Length > 4 ? c.V.Length + (c.V.Length & 1) : 0);
            var exif = _exif.Append(Longo(0xA002, (uint)w)).Append(Longo(0xA003, (uint)h)).ToList(); var gps = comLugar ? _gps : new(); var e = Longo(0x8769, 0); var g = Longo(0x8825, 0);
            var foto = _foto.Append(new Campo { Id = 0x0112, Tipo = 3, N = 1, V = B16(1) }).Append(e).ToList(); if (gps.Count > 0) foto.Add(g);
            int onde = 8 + Tam(foto); e.V = B32((uint)onde); g.V = B32((uint)(onde + Tam(exif)));
            var s = new MemoryStream(); s.Write(Encoding.ASCII.GetBytes(_le ? "II" : "MM")); s.Write(B16(42)); s.Write(B32(8)); Uma(foto); Uma(exif); if (gps.Count > 0) Uma(gps); return s.ToArray();
            void Uma(List<Campo> l)
            {
                l = l.OrderBy(c => c.Id).ToList(); long dados = s.Position + 2 + l.Count * 12 + 4; var resto = new MemoryStream(); s.Write(B16((ushort)l.Count));
                foreach (var c in l) { s.Write(B16(c.Id)); s.Write(B16(c.Tipo)); s.Write(B32(c.N)); if (c.V.Length <= 4) { s.Write(c.V); for (int i = c.V.Length; i < 4; i++) s.WriteByte(0); } else { s.Write(B32((uint)(dados + resto.Position))); resto.Write(c.V); if ((c.V.Length & 1) == 1) resto.WriteByte(0); } }
                s.Write(B32(0)); resto.WriteTo(s);
            }
        }

        // ------------------------------------------------ dentro do arquivo ------------------------------------------------
        public static byte[] PorNoArquivo(byte[] a, byte[] tiff, int w, int h, bool transparente)
        {
            if (tiff == null || tiff.Length > 65000) return a;
            if (a[0] == 0xFF)
            {
                // logo depois do cabeçalho JFIF, onde os leitores procuram
                int em = 2; if (a[2] == 0xFF && a[3] == 0xE0) em = 4 + (a[4] << 8 | a[5]); int n = tiff.Length + 8; return Juntar(a.AsSpan(0, em), new byte[] { 0xFF, 0xE1, (byte)(n >> 8), (byte)n, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0 }, tiff, a.AsSpan(em));
            }
            if (a[0] == 0x89)
            {
                var corpo = Juntar(Encoding.ASCII.GetBytes("eXIf"), tiff); var n = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(n, (uint)tiff.Length); var c = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(c, Crc(corpo)); return Juntar(a.AsSpan(0, 33), n, corpo, c, a.AsSpan(33));
            }
            if (a[0] == 'R')
            {
                byte[] Le(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); return b; }
                var miolo = a.AsSpan(12).ToArray();
                if (Encoding.ASCII.GetString(miolo, 0, 4) == "VP8X") miolo[8] |= 0x08; else miolo = Juntar(Encoding.ASCII.GetBytes("VP8X"), Le(10), new byte[] { (byte)(0x08 | (transparente ? 0x10 : 0)), 0, 0, 0, (byte)(w - 1), (byte)((w - 1) >> 8), (byte)((w - 1) >> 16), (byte)(h - 1), (byte)((h - 1) >> 8), (byte)((h - 1) >> 16) }, miolo);
                miolo = Juntar(miolo, Encoding.ASCII.GetBytes("EXIF"), Le((uint)tiff.Length), tiff, new byte[tiff.Length & 1]); return Juntar(Encoding.ASCII.GetBytes("RIFF"), Le((uint)miolo.Length + 4), Encoding.ASCII.GetBytes("WEBP"), miolo);
            }
            return a;
        }
        static byte[] Juntar(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, ReadOnlySpan<byte> c = default, ReadOnlySpan<byte> d = default, ReadOnlySpan<byte> e = default)
        { var r = new byte[a.Length + b.Length + c.Length + d.Length + e.Length]; int o = 0; a.CopyTo(r); o += a.Length; b.CopyTo(r.AsSpan(o)); o += b.Length; c.CopyTo(r.AsSpan(o)); o += c.Length; d.CopyTo(r.AsSpan(o)); o += d.Length; e.CopyTo(r.AsSpan(o)); return r; }
        static uint Crc(byte[] v) { uint c = 0xFFFFFFFF; foreach (var b in v) { c ^= b; for (int i = 0; i < 8; i++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; } return ~c; }
    }
}
