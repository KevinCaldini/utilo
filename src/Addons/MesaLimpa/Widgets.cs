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
    /// Um módulo que aparece na Tela de Descanso. Outras extensões podem registrar os seus com WidgetRegistry.Register:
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
        /// <summary>Para tudo o que Criar começou (timers, leituras). Chamado quando a Tela de Descanso some.</summary>
        void Parar();
    }

    /// <summary>Widget que para o que faz enquanto o Windows está bloqueado (ninguém vê) e continua na volta.</summary>
    public interface IMesaPausavel
    {
        void Pausar(bool pausar);
    }

    public static class WidgetRegistry
    {
        static readonly List<IMesaWidget> _all = new() { new RelogioWidget(), new TimerWidget(), new DownloadsWidget(), new MidiaWidget() };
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
            Margin = new Thickness(0), // o espaço entre widgets vem da pilha da célula (e nunca depois do último)
        };
    }

    // =========================================================== Relógio e Data

    /// <summary>Hora grande e a data por extenso, em português.</summary>
    sealed class RelogioWidget : IMesaWidget, IMesaPausavel
    {
        DispatcherTimer _t;
        Action _agora;
        public string Id => "relogio";
        public string Nome => "Relógio e Data";
        public string Glyph => "\uE823";
        public string LadoPadrao => "esquerda";

        public FrameworkElement Criar(DateTime idleSince, bool preview)
        {
            Parar();
            // hora e data centralizadas uma em relação à outra, em qualquer célula da tela
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var clock = W.T("", 96, 1, FontWeights.SemiBold, W.Display);
            clock.Margin = new Thickness(0, 0, 0, -6);
            clock.HorizontalAlignment = HorizontalAlignment.Center; clock.TextAlignment = TextAlignment.Center;
            var date = W.T("", 20, 0.9);
            date.HorizontalAlignment = HorizontalAlignment.Center; date.TextAlignment = TextAlignment.Center;
            sp.Children.Add(clock); sp.Children.Add(date);
            var pt = new System.Globalization.CultureInfo("pt-BR");
            void Tick()
            {
                var now = DateTime.Now;
                clock.Text = now.ToString("HH:mm", pt);
                var d = now.ToString("dddd, d 'de' MMMM", pt);
                date.Text = char.ToUpper(d[0], pt) + d.Substring(1);
            }
            Tick();
            _agora = Tick;
            _t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _t.Tick += (_, __) => Tick();
            _t.Start();
            return sp;
        }

        public void Pausar(bool pausar)
        {
            if (_t == null) return;
            if (pausar) _t.Stop(); else { _agora(); _t.Start(); }
        }

        public void Parar() { _t?.Stop(); _t = null; _agora = null; }
    }

    // =========================================================== Timer

    /// <summary>
    /// Há quanto tempo o PC está parado: um anel translúcido com os segundos andando dentro (o arco avança a cada
    /// segundo e fecha a volta no minuto) e, ao lado, o tempo escrito por extenso.
    /// </summary>
    sealed class TimerWidget : IMesaWidget, IMesaPausavel
    {
        DispatcherTimer _t;
        public string Id => "timer";
        public string Nome => "Timer";
        public string Glyph => "\uE916";
        public string LadoPadrao => "esquerda";

        const double Lado = 76, Espessura = 4;

        public FrameworkElement Criar(DateTime idleSince, bool preview)
        {
            Parar();
            var row = new StackPanel { Orientation = Orientation.Horizontal };

            var ring = new Grid { Width = Lado, Height = Lado, VerticalAlignment = VerticalAlignment.Center };
            ring.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Stroke = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)), StrokeThickness = Espessura,
                Fill = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
            });
            var arc = new System.Windows.Shapes.Path
            {
                Stroke = Brushes.White, StrokeThickness = Espessura, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 0, Opacity = 0.35 },
            };
            ring.Children.Add(arc);
            var unidade = W.T("", 26, 1, FontWeights.SemiBold, W.Display);
            unidade.HorizontalAlignment = HorizontalAlignment.Center; unidade.VerticalAlignment = VerticalAlignment.Center; unidade.Margin = new Thickness(0, -6, 0, 0);
            var sufixo = W.T("s", 11, 0.7);
            sufixo.HorizontalAlignment = HorizontalAlignment.Center; sufixo.VerticalAlignment = VerticalAlignment.Bottom; sufixo.Margin = new Thickness(0, 0, 0, 15);
            ring.Children.Add(unidade); ring.Children.Add(sufixo);
            row.Children.Add(ring);

            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            txt.Children.Add(W.T("Parado há", 13, 0.72));
            var escrito = W.T("", 20, 0.95);
            escrito.Margin = new Thickness(0, 2, 0, 0);
            txt.Children.Add(escrito);
            row.Children.Add(txt);

            // o arco anda suave entre um segundo e o outro (não salta)
            double atual = 0;
            var anim = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
            // conta pelo relógio UTC a partir do início: o tempo com o Windows bloqueado entra inteiro (nada zera no
            // bloqueio/desbloqueio) e a troca de horário de verão não pula
            DateTime inicio = DateTime.UtcNow - (DateTime.Now - idleSince);
            void Desenhar()
            {
                var el = DateTime.UtcNow - inicio;
                if (el < TimeSpan.Zero) el = TimeSpan.Zero;
                double alvo = (el.TotalSeconds % 60) / 60.0;
                // na virada do minuto fecha a volta e recomeça do zero
                atual = alvo < atual - 0.5 ? alvo : atual + (alvo - atual) * 0.35;
                arc.Data = Arco(atual);
            }
            void Tick()
            {
                var el = DateTime.UtcNow - inicio;
                if (el < TimeSpan.Zero) el = TimeSpan.Zero;
                unidade.Text = el.Seconds.ToString();
                escrito.Text = Duracao.Escrever(el);
            }
            Tick(); Desenhar();
            _agora = () => { Tick(); Desenhar(); };
            _t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _t.Tick += (_, __) => Tick();
            _t.Start();
            anim.Tick += (_, __) => Desenhar();
            anim.Start();
            _anim = anim;
            return row;
        }

        DispatcherTimer _anim;
        Action _agora;

        public void Pausar(bool pausar)
        {
            if (_t == null) return;
            if (pausar) { _t.Stop(); _anim?.Stop(); }
            else { _agora(); _t.Start(); _anim?.Start(); }
        }

        static Geometry Arco(double frac)
        {
            frac = Math.Clamp(frac, 0, 0.9999);
            double r = (Lado - Espessura) / 2, c = Lado / 2;
            if (frac < 0.002) return Geometry.Empty;
            double a = frac * 2 * Math.PI;
            var ini = new Point(c, c - r);
            var fim = new Point(c + r * Math.Sin(a), c - r * Math.Cos(a));
            var fig = new PathFigure { StartPoint = ini, IsClosed = false };
            fig.Segments.Add(new ArcSegment(fim, new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true));
            var g = new PathGeometry(); g.Figures.Add(fig); g.Freeze();
            return g;
        }

        public void Parar() { _t?.Stop(); _t = null; _anim?.Stop(); _anim = null; _agora = null; }
    }

    /// <summary>Tempo por extenso em português, com as unidades aparecendo conforme o tempo passa.</summary>
    public static class Duracao
    {
        static string N(long n, string um, string varios) => n + " " + (n == 1 ? um : varios);

        /// <summary>
        /// "42 segundos", "5 min e 12 s", "2 horas, 14 min e 30 s", "1 dia, 22 horas, 15 min e 8 s",
        /// "1 mês, 3 dias, 4 horas e 12 min" (um mês = 30 dias; a partir de um mês os segundos saem).
        /// Unidades zeradas no meio ficam de fora.
        /// </summary>
        public static string Escrever(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            long total = (long)t.TotalSeconds;
            if (total < 60) return N(total, "segundo", "segundos");
            long meses = total / (30L * 86400); total %= 30L * 86400;
            long dias = total / 86400; total %= 86400;
            long horas = total / 3600; total %= 3600;
            long min = total / 60, seg = total % 60;
            var partes = new List<string>();
            if (meses > 0) partes.Add(N(meses, "mês", "meses"));
            if (dias > 0) partes.Add(N(dias, "dia", "dias"));
            if (horas > 0) partes.Add(N(horas, "hora", "horas"));
            if (min > 0) partes.Add(min + " min");
            if (seg > 0 && meses == 0) partes.Add(seg + " s");
            if (partes.Count == 0) partes.Add(N(meses * 30 + dias, "dia", "dias"));
            if (partes.Count == 1) return partes[0];
            return string.Join(", ", partes.Take(partes.Count - 1)) + " e " + partes[^1];
        }
    }

    // =========================================================== Downloads

    /// <summary>
    /// Downloads em andamento: arquivos temporários de navegador na pasta Downloads (.crdownload, .part,
    /// .opdownload, .download, .partial e .tmp que estão crescendo). Só lê o tamanho (sem abrir o arquivo,
    /// sem travar nada e sem mexer no navegador). Quando o navegador não diz o tamanho final, a barra anda sozinha.
    /// </summary>
    sealed class DownloadsWidget : IMesaWidget, IMesaPausavel
    {
        static readonly string[] Temp = { ".crdownload", ".part", ".opdownload", ".download", ".partial" };
        DispatcherTimer _t;
        Action _agora;
        StackPanel _linhas;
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
            _agora = Tick;
            _linhas = rows;
            _t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _t.Tick += (_, __) => Tick();
            _t.Start();
            return list;
        }

        public void Pausar(bool pausar)
        {
            if (_t == null) return;
            // tirar as linhas também solta a animação sem fim da barra sem tamanho final
            if (pausar) { _t.Stop(); _linhas.Children.Clear(); }
            else { _agora(); _t.Start(); }
        }

        public void Parar() { _t?.Stop(); _t = null; _agora = null; _linhas = null; _seen.Clear(); }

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
