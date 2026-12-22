using System;

namespace Utilo.Addons.ContaGotas
{
    /// <summary>
    /// Extensão "Conta-gotas": captura a cor exata do pixel ou a cor inteligente de uma região, guarda as 9 últimas,
    /// organiza em pastas e mostra a escala tonal com os formatos prontos para copiar (Color, .NET e CSS).
    /// </summary>
    public static class Entry
    {
        static PaletteWindow _win;
        static bool _picking;

        public static void Start(string dir)
        {
            Shell.LogName = "contagotas";
            Store.Load();
        }

        public static void Stop()
        {
            Store.Save(false);
            _win?.Soltar();
            try { _win?.Close(); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            _win = null;
        }

        static PaletteWindow Win()
        {
            if (_win != null) return _win;
            _win = new PaletteWindow();
            _win.PickRequested += smart => Pick(smart, true);
            return _win;
        }

        /// <summary>Acionado pela janela do Utilo (Meus Apps, favorito ou atalho): abre a janela do conta-gotas.</summary>
        public static void Launch() => Win().BringUp();

        /// <summary>Opções da extensão: formato copiado ao clicar na miniatura.</summary>
        public static void Options() => Win().BringUp("config");

        /// <summary>Esconde a janela, captura a cor, copia no formato padrão e abre a inspeção dela.</summary>
        static void Pick(bool smart, bool reopen)
        {
            if (_picking) return;
            _picking = true;
            var w = Win();
            bool wasVisible = w.IsVisible;
            if (wasVisible) w.Hide();
            // espera a janela sumir da tela antes de ler os pixels
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(wasVisible ? 160 : 10) };
            t.Tick += (_, __) =>
            {
                t.Stop();
                try
                {
                    new Picker(smart).Start((c, wasSmart) =>
                    {
                        _picking = false;
                        if (c is Rgb color)
                        {
                            Store.AddRecent(color);
                            var text = ColorMath.FormatById(Store.D.DefaultFormat).Make(color, ColorMath.Name(color));
                            try { System.Windows.Clipboard.SetDataObject(text, true); } catch (Exception ex) { Shell.Log("copiar: " + ex.Message); }
                            if (reopen || wasVisible) { w.BringUp(); w.Inspect(color); w.ShowCopied(text); }
                        }
                        else if (wasVisible) w.BringUp();
                    });
                }
                catch (Exception ex) { _picking = false; Shell.Log("capturar: " + ex); if (wasVisible) w.BringUp(); }
            };
            t.Start();
        }
    }
}
