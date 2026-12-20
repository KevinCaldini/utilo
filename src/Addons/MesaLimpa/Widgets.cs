using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>
    /// Um módulo que aparece na Mesa Limpa. Outras extensões podem registrar os seus com WidgetRegistry.Register:
    /// eles entram sozinhos na lista das configurações (ligar, ordem e lado).
    /// </summary>
    public interface IMesaWidget
    {
        string Id { get; }
        string Nome { get; }
        /// <summary>Ícone (Segoe Fluent Icons) da linha nas configurações.</summary>
        string Glyph { get; }
        /// <summary>"esquerda" ou "direita" quando entra pela primeira vez.</summary>
        string LadoPadrao { get; }
        /// <summary>Cria o desenho para uma exibição. idleSince: desde quando o PC está parado; preview: na prévia.</summary>
        FrameworkElement Criar(DateTime idleSince, bool preview);
        /// <summary>Para tudo o que Criar começou (timers, leituras). Chamado quando a Mesa Limpa some.</summary>
        void Parar();
    }

    public static class WidgetRegistry
    {
        static readonly List<IMesaWidget> _all = new() { new TimerWidget(), new DownloadsWidget() };
        public static IReadOnlyList<IMesaWidget> All => _all;
        public static event Action Changed;

        public static void Register(IMesaWidget w)
        {
            if (w == null || _all.Any(x => x.Id == w.Id)) return;
            _all.Add(w);
            Changed?.Invoke();
        }

        public static IMesaWidget Find(string id) => _all.FirstOrDefault(w => w.Id == id);
    }

    /// <summary>Visual comum: texto claro com sombra suave, para ler bem sobre qualquer fundo.</summary>
    static class W
    {
        public static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily Text = new("Segoe UI Variable Text, Segoe UI");

        public static TextBlock T(string text, double size, double opacity = 1, FontWeight? weight = null, FontFamily font = null) => new()
        {
            Text = text, FontSize = size, Foreground = Brushes.White, Opacity = opacity, FontWeight = weight ?? FontWeights.Normal, FontFamily = font ?? Text,
            // contorno escuro fino e uma sombra bem curta e leve (separa do fundo claro sem borrão em volta)
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 0, Opacity = 0.42, RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality },
        };

        /// <summary>Cartão de vidro bem leve (borda fina e um véu branco quase transparente).</summary>
        public static Border Glass(UIElement child) => new()
        {
            Child = child, CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 16, 20, 18),
            Background = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 14),
        };
    }

    // =========================================================== Timer

    /// <summary>Relógio grande com a data e, embaixo, há quanto tempo o PC está parado.</summary>
    sealed class TimerWidget : IMesaWidget
    {
        DispatcherTimer _t;
        public string Id => "timer";
        public string Nome => "Timer";
        public string Glyph => "\uE916";
        public string LadoPadrao => "esquerda";

        public FrameworkElement Criar(DateTime idleSince, bool preview)
        {
            Parar();
            var sp = new StackPanel();
            var clock = W.T("", 96, 1, FontWeights.SemiBold, W.Display);
            clock.Margin = new Thickness(-4, 0, 0, -6);
            var date = W.T("", 20, 0.9);
            var away = W.T("", 15, 0.75);
            away.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(clock); sp.Children.Add(date); sp.Children.Add(away);
            var pt = new System.Globalization.CultureInfo("pt-BR");
            void Tick()
            {
                var now = DateTime.Now;
                clock.Text = now.ToString("HH:mm", pt);
                var d = now.ToString("dddd, d 'de' MMMM", pt);
                date.Text = char.ToUpper(d[0], pt) + d.Substring(1);
                var el = now - idleSince;
                if (el < TimeSpan.Zero) el = TimeSpan.Zero;
                away.Text = "Parado há " + (el.TotalHours >= 1 ? $"{(int)el.TotalHours}:{el.Minutes:00}:{el.Seconds:00}" : $"{el.Minutes:00}:{el.Seconds:00}");
            }
            Tick();
            _t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _t.Tick += (_, __) => Tick();
            _t.Start();
            return sp;
        }

        public void Parar() { _t?.Stop(); _t = null; }
    }

    // =========================================================== Downloads

    /// <summary>
    /// Downloads em andamento: arquivos temporários de navegador na pasta Downloads (.crdownload, .part,
    /// .opdownload, .download, .partial e .tmp que estão crescendo). Só lê o tamanho (sem abrir o arquivo,
    /// sem travar nada e sem mexer no navegador). Quando o navegador não diz o tamanho final, a barra anda sozinha.
    /// </summary>
    sealed class DownloadsWidget : IMesaWidget
    {
        static readonly string[] Temp = { ".crdownload", ".part", ".opdownload", ".download", ".partial" };
        DispatcherTimer _t;
        readonly Dictionary<string, (long size, DateTime at, double speed, DateTime grew)> _seen = new(StringComparer.OrdinalIgnoreCase);

        public string Id => "downloads";
        public string Nome => "Progresso de Downloads";
        public string Glyph => "\uE896";
        public string LadoPadrao => "direita";

        sealed class Item { public string Nome; public long Baixado; public long Total; public double Velocidade; }

        public FrameworkElement Criar(DateTime idleSince, bool preview)
        {
            Parar();
            var list = new StackPanel { Width = 360 };
            var title = W.T("Downloads", 14, 0.8, FontWeights.SemiBold);
            title.Margin = new Thickness(0, 0, 0, 10);
            var rows = new StackPanel();
            var holder = new StackPanel();
            holder.Children.Add(title); holder.Children.Add(rows);
            var card = W.Glass(holder);
            list.Children.Add(card);
            string dir = Pasta();

            void Tick()
            {
                var items = Ler(dir);
                if (items.Count == 0 && preview) items = Exemplo();
                list.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
                rows.Children.Clear();
                foreach (var it in items.Take(3)) rows.Children.Add(Linha(it));
            }
            Tick();
            _t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _t.Tick += (_, __) => Tick();
            _t.Start();
            return list;
        }

        public void Parar() { _t?.Stop(); _t = null; _seen.Clear(); }

        static List<Item> Exemplo() => new()
        {
            new Item { Nome = "Fotos das férias.zip", Baixado = 734_000_000, Total = 1_200_000_000, Velocidade = 12_400_000 },
            new Item { Nome = "Instalador.exe", Baixado = 48_000_000, Total = 0, Velocidade = 3_100_000 },
        };

        List<Item> Ler(string dir)
        {
            var res = new List<Item>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return res;
            var now = DateTime.UtcNow;
            var alive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IEnumerable<FileInfo> files;
            try { files = new DirectoryInfo(dir).EnumerateFiles().ToList(); }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return res; }
            foreach (var f in files)
            {
                try
                {
                    string ext = f.Extension.ToLowerInvariant();
                    bool temp = Temp.Contains(ext);
                    if (!temp && ext != ".tmp") continue;
                    if (now - f.LastWriteTimeUtc > TimeSpan.FromMinutes(2) && !_seen.ContainsKey(f.FullName)) continue; // parado há muito tempo
                    long size = f.Length;
                    alive.Add(f.FullName);
                    double speed = 0;
                    DateTime grew = now;
                    if (_seen.TryGetValue(f.FullName, out var old))
                    {
                        double dt = (now - old.at).TotalSeconds;
                        double inst = dt > 0 ? Math.Max(0, (size - old.size) / dt) : 0;
                        speed = old.speed * 0.6 + inst * 0.4;
                        grew = size > old.size ? now : old.grew;
                    }
                    _seen[f.FullName] = (size, now, speed, grew);
                    // um .tmp só conta se estiver crescendo; qualquer um some se parar de crescer por 20 s
                    if (now - grew > TimeSpan.FromSeconds(20)) continue;
                    if (ext == ".tmp" && speed <= 0) continue;
                    string name = Path.GetFileNameWithoutExtension(f.Name);
                    if (name.StartsWith("Unconfirmed ", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Não confirmado", StringComparison.OrdinalIgnoreCase)) name = "Download do navegador";
                    res.Add(new Item { Nome = name, Baixado = size, Total = 0, Velocidade = speed });
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); } // sumiu, terminou ou sem acesso: só ignora
            }
            foreach (var k in _seen.Keys.Where(k => !alive.Contains(k)).ToList()) _seen.Remove(k);
            return res.OrderByDescending(i => i.Velocidade).ToList();
        }

        static FrameworkElement Linha(Item it)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition());
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var n = W.T(it.Nome, 13.5); n.TextTrimming = TextTrimming.CharacterEllipsis; n.Margin = new Thickness(0, 0, 10, 0);
            top.Children.Add(n);
            var pct = W.T(it.Total > 0 ? $"{Math.Min(100, it.Baixado * 100 / it.Total)}%" : "", 13, 0.85);
            Grid.SetColumn(pct, 1); top.Children.Add(pct);
            sp.Children.Add(top);

            var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(0, 7, 0, 6), ClipToBounds = true };
            var bar = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)), HorizontalAlignment = HorizontalAlignment.Left };
            var g = new Grid(); g.Children.Add(bar); track.Child = g;
            if (it.Total > 0)
                track.SizeChanged += (_, e) => bar.Width = e.NewSize.Width * Math.Clamp(it.Baixado / (double)it.Total, 0, 1);
            else
            {
                // sem o tamanho final: um trecho da barra passando de um lado ao outro
                var tt = new TranslateTransform();
                bar.RenderTransform = tt;
                track.SizeChanged += (_, e) =>
                {
                    bar.Width = e.NewSize.Width * 0.3;
                    tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-bar.Width, e.NewSize.Width, TimeSpan.FromSeconds(1.4)) { RepeatBehavior = RepeatBehavior.Forever });
                };
            }
            sp.Children.Add(track);
            string info = Tamanho(it.Baixado) + (it.Total > 0 ? " de " + Tamanho(it.Total) : "") + (it.Velocidade > 1 ? "  ·  " + Tamanho((long)it.Velocidade) + "/s" : "");
            sp.Children.Add(W.T(info, 12, 0.7));
            return sp;
        }

        static string Tamanho(long b)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            double v = b; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return (i == 0 ? v.ToString("0") : v.ToString(v >= 100 ? "0" : "0.0", new System.Globalization.CultureInfo("pt-BR"))) + " " + u[i];
        }

        static string Pasta()
        {
            try
            {
                var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
                if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var p) == 0)
                {
                    try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
                }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    }
}
