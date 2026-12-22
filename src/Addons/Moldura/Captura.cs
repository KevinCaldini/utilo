using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using static Utilo.Addons.Moldura.Native;

namespace Utilo.Addons.Moldura
{
    /// <summary>
    /// A linha de fundo da moldura: lê os papéis de parede e fotografa a camada do papel de parede animado. É uma linha só
    /// (STA, o leitor de imagens do Windows prefere assim), viva enquanto a moldura está ligada. O DC e o bitmap da foto
    /// são dela, usados de novo a cada captura e soltos quando a captura pausa ou a moldura desliga.
    /// </summary>
    sealed class Captura : IDisposable
    {
        readonly WorkerThread _linha = new("Utilo.Moldura.Fundo");
        volatile bool _fim;
        volatile bool _comBitmap;
        /// <summary>Na última foto havia um programa desenhando o papel de parede (mesmo que a foto tenha saído vazia).</summary>
        public volatile bool HaCamada;
        // daqui para baixo, só a linha de fundo mexe
        IntPtr _mem, _dib, _old, _bits;
        int _w, _h;
        readonly Dictionary<string, Photo> _ultimas = new();
        readonly Dictionary<string, (string chave, Photo foto)> _arquivos = new();

        public Captura() => _linha.Dispatcher.BeginInvoke(new Action(() =>
            System.Threading.Thread.CurrentThread.Priority = System.Threading.ThreadPriority.BelowNormal));

        /// <summary>Põe um trabalho na fila da linha de fundo (nunca espera por ele).</summary>
        public void Rodar(Action trabalho)
        {
            if (_fim) return;
            _linha.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_fim) return;
                try { trabalho(); }
                catch (Exception ex) { Shell.Log("fundo: " + ex.Message); }
            }));
        }

        /// <summary>
        /// Fotografa a camada do papel de parede animado uma vez e recorta os cantos de cada monitor. Sem papel animado, ou
        /// se a foto saiu vazia num monitor, ele fica de fora. Cantos iguais aos da última vez devolvem a mesma Photo.
        /// </summary>
        public Dictionary<string, Photo> Fotografar(List<(string key, RECT full)> mons)
        {
            var r = new Dictionary<string, Photo>();
            var camada = Photo.LiveLayer();
            HaCamada = camada != IntPtr.Zero;
            if (camada == IntPtr.Zero || !GetWindowRect(camada, out var wr) || wr.Width <= 0 || wr.Height <= 0) { Limpar(); return r; }
            if (!Garantir(wr.Width, wr.Height)) return r;
            // o bitmap é o mesmo da vez passada: sem limpar, uma captura que não desenha nada passaria a foto velha por nova
            foreach (var m in mons) Photo.LimparCantos(_bits, wr, m.full);
            if (!PrintWindow(camada, _mem, 2 /*PW_RENDERFULLCONTENT*/)) return r;
            GdiFlush();
            foreach (var (key, full) in mons)
            {
                _ultimas.TryGetValue(key, out var antes);
                var foto = Photo.DaCamada(_bits, wr, full, antes);
                if (foto == null) { _ultimas.Remove(key); continue; }
                _ultimas[key] = foto;
                r[key] = foto;
            }
            return r;
        }

        /// <summary>Os cantos tirados do arquivo do papel de parede; o mesmo arquivo não é decodificado de novo.</summary>
        public Photo DoArquivo(string key, Wallpaper.Info info, int w, int h)
        {
            string chave = info.Key + "|" + w + "x" + h;
            if (_arquivos.TryGetValue(key, out var a) && a.chave == chave) return a.foto;
            var foto = Photo.Build(info, w, h);
            if (foto.HasImage) _arquivos[key] = (chave, foto); else _arquivos.Remove(key);
            return foto;
        }

        bool Garantir(int w, int h)
        {
            if (_dib != IntPtr.Zero && _w == w && _h == h) return true;
            SoltarBitmap();
            _mem = CreateCompatibleDC(IntPtr.Zero);
            if (_mem == IntPtr.Zero) return false;
            var bmi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            _dib = CreateDIBSection(_mem, ref bmi, 0, out _bits, IntPtr.Zero, 0);
            if (_dib == IntPtr.Zero || _bits == IntPtr.Zero) { SoltarBitmap(); return false; }
            _old = SelectObject(_mem, _dib);
            _w = w; _h = h;
            _comBitmap = true;
            return true;
        }

        void SoltarBitmap()
        {
            if (_old != IntPtr.Zero) SelectObject(_mem, _old);
            if (_dib != IntPtr.Zero) DeleteObject(_dib);
            if (_mem != IntPtr.Zero) DeleteDC(_mem);
            _mem = _dib = _old = _bits = IntPtr.Zero;
            _w = _h = 0;
            _comBitmap = false;
        }

        void Limpar() { SoltarBitmap(); _ultimas.Clear(); }

        /// <summary>A captura pausou: devolve a memória do bitmap (do tamanho da área de trabalho inteira).</summary>
        public void Aliviar()
        {
            if (_comBitmap) Rodar(SoltarBitmap);
        }

        /// <summary>
        /// Encerra sem esperar: a tela do Utilo não pode ficar presa a uma captura em andamento. O bitmap é solto na própria
        /// linha, que é a dona dele, e só depois ela termina.
        /// </summary>
        public void Dispose()
        {
            if (_fim) return;
            _fim = true;
            _linha.Dispatcher.BeginInvoke(new Action(() => { Limpar(); _arquivos.Clear(); }));
            _linha.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        }

        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
    }
}
