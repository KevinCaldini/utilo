using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Utilo.Addons;

namespace Utilo
{
    /// <summary>Peças de interface da janela principal: o mesmo sistema de cores, fontes e espaçamentos em todas as telas.</summary>
    public static class Ui
    {
        public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

        public static T Res<T>(string key) where T : class => Application.Current.Resources[key] as T;

        /// <summary>Cor do tema: escrita nas cores do escuro, convertida quando o Utilo está no claro.</summary>
        public static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }
        public static Color C(string hex) => Utilo.Addons.ThemeKit.Map((Color)ColorConverter.ConvertFromString(hex));
        /// <summary>Cor fixa, igual nos dois temas.</summary>
        public static SolidColorBrush Fixed(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFrom(hex); b.Freeze(); return b; }
        public static Brush Alpha(Brush brush, byte a)
        {
            var c = (brush as SolidColorBrush)?.Color ?? Colors.White;
            var b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)); b.Freeze(); return b;
        }

        /// <summary>Ícone do Windows 11 (Segoe Fluent Icons).</summary>
        public static TextBlock Icon(string glyph, double size = 16, string color = null)
        {
            // sem cor: herda do botão (pôr Foreground = null apagava o ícone)
            var t = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (color != null) t.Foreground = B(color);
            return t;
        }

        /// <summary>Ícone de traço das extensões (desenho 20×20 do catálogo).</summary>
        public static FrameworkElement Glyph(string data, Brush color, double size = 16, double stroke = 1.4)
        {
            Geometry g;
            try { g = Geometry.Parse(data); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); g = Geometry.Parse("M4,4 H16 V16 H4 Z"); }
            var p = new Path
            {
                Data = g, Stroke = color, StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round, Width = 20, Height = 20
            };
            return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 20, Height = 20, Children = { p } }, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>Ícone da extensão: objeto colorido em camadas (como a pasta do Windows), com a cor mais clara
        /// em cima, como luz batendo de cima. Sem desenho em camadas no catálogo, usa o quadrado antigo.</summary>
        public static FrameworkElement AppIcon(Addon a, double size)
        {
            if (a.Icon == null || a.Icon.Count == 0) return Tile(a.Glyph, a.Color, size);
            var c = a.Color is SolidColorBrush sb ? sb.Color : Color.FromRgb(0x2B, 0x7B, 0xE4);
            Color Mix(Color x, Color y, double t) => Color.FromRgb((byte)(x.R + (y.R - x.R) * t), (byte)(x.G + (y.G - x.G) * t), (byte)(x.B + (y.B - x.B) * t));
            Brush Fill(string f) => f switch
            {
                "g" => new LinearGradientBrush(Mix(c, Colors.White, 0.32), c, 90),
                "g2" => new LinearGradientBrush(Mix(c, Colors.White, 0.12), Mix(c, Colors.Black, 0.15), 90),
                "d" => new SolidColorBrush(Mix(c, Colors.Black, 0.22)),
                "dd" => new SolidColorBrush(Mix(c, Colors.Black, 0.45)),
                "c" => new SolidColorBrush(c),
                "w" => Brushes.White,
                "w8" => new SolidColorBrush(Color.FromArgb(0xD1, 255, 255, 255)),
                "w5" => new SolidColorBrush(Color.FromArgb(0x8C, 255, 255, 255)),
                "w2" => new SolidColorBrush(Color.FromArgb(0x33, 255, 255, 255)),
                "ink" => new SolidColorBrush(Color.FromArgb(0x73, 110, 70, 0)),
                "sun" => new SolidColorBrush(Color.FromRgb(0xFF, 0xD5, 0x4A)),
                "gt" => new LinearGradientBrush(Color.FromArgb(0xC7, Mix(c, Colors.White, 0.38).R, Mix(c, Colors.White, 0.38).G, Mix(c, Colors.White, 0.38).B), Color.FromArgb(0xE0, c.R, c.G, c.B), 90),
                _ when f.StartsWith("#") => (Brush)new BrushConverter().ConvertFrom(f),
                _ => new SolidColorBrush(c)
            };
            var canvas = new Canvas { Width = 20, Height = 20 };
            System.Collections.Generic.List<UIElement> flocos = null;
            foreach (var l in a.Icon)
            {
                try
                {
                    // Clima na Tela: os pontinhos de neve embaixo da nuvem viram peças soltas, que caem devagar
                    if (a.Id == "clima" && l[1] == "w" && !l[0].StartsWith("S:"))
                    {
                        flocos = new();
                        foreach (var fig in l[0].Split('M', StringSplitOptions.RemoveEmptyEntries))
                        {
                            var fp = new Path { Data = Geometry.Parse("M" + fig), Fill = Fill(l[1]) };
                            canvas.Children.Add(fp);
                            flocos.Add(fp);
                        }
                        continue;
                    }
                    bool stroke = l[0].StartsWith("S:");
                    var p = new Path { Data = Geometry.Parse(stroke ? l[0].Substring(2) : l[0]) };
                    if (stroke) { p.Stroke = Fill(l[1]); p.StrokeThickness = 1.7; p.StrokeStartLineCap = p.StrokeEndLineCap = PenLineCap.Round; p.StrokeLineJoin = PenLineJoin.Round; }
                    else p.Fill = Fill(l[1]);
                    canvas.Children.Add(p);
                }
                catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            }
            var vb = new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true };
            if (flocos != null)
            {
                // Clima: a nuvem balança para os lados e as gotas caem (sem o pulinho dos outros ícones)
                var nuvem = new System.Collections.Generic.List<UIElement>();
                foreach (UIElement ch in canvas.Children) if (!flocos.Contains(ch)) nuvem.Add(ch);
                Nevando(vb, flocos, nuvem);
            }
            else Animated(vb, canvas, a.Id);
            return vb;
        }

        /// <summary>O ícone do Clima: parado; a cada entrada do mouse a nuvem balança e as gotas caem uma vez (veja NeveNoIcone).</summary>
        public static void Nevando(FrameworkElement host, System.Collections.Generic.IList<UIElement> flocos, System.Collections.Generic.IList<UIElement> nuvem = null) =>
            global::Utilo.Addons.NeveNoIcone.Ligar(host, flocos, nuvem);

        // ---------------- ícone que se mexe ao passar o mouse ----------------

        /// <summary>Cada extensão ganha um gesto curto quando o mouse passa no card, no botão ou na linha dela:
        /// o sino balança, o microfone pulsa, o conta-gotas pinga, o Tempo Reverso volta no tempo; o sol do Brilho e Tela acende a tela; o resto dá um pulinho.</summary>
        static void Animated(Viewbox vb, Canvas canvas, string id)
        {
            var scale = new ScaleTransform(1, 1);
            var rot = new RotateTransform(0);
            var move = new TranslateTransform(0, 0);
            canvas.RenderTransform = new TransformGroup { Children = { scale, rot, move } };
            string kind = id switch
            {
                "lembretes" => "swing",
                "microfone" => "pulse",
                "historico" or "historicopc" or "prateleira" or "atalhos" or "notas" or "pip" or "dispositivos" or "animacoes" or "moldura"
                    or "espiar" or "copia" or "colar" or "colagem" or "cartao" or "caixas" or "mesalimpa" or "sound" or "faixas" or "docs" or "pdf" or "fotos" or "synth" or "desligar" or "brilho" => "layers",
                "contagotas" => "drip",
                "temporeverso" => "rewind",
                "cursores" => "cursor",
                "rgb" => "fan",
                "record" => "rec",
                "ditado" => "voz",
                "gamepad" => "pad",
                "teletexto" => "text",
                _ => "hop",
            };
            canvas.RenderTransformOrigin = kind switch
            {
                "swing" => new Point(0.5, 0.08),
                "drip" => new Point(0.25, 0.85),
                "hop" => new Point(0.5, 1),
                _ => new Point(0.5, 0.5),
            };
            bool busy = false;
            DateTime last = DateTime.MinValue;
            // cursores: a seta dá um clique e o anel de espera dá uma volta, cada um com a sua transformação
            ScaleTransform tapScale = null; TranslateTransform tapMove = null; RotateTransform spin = null;
            if (kind == "cursor" && canvas.Children.Count >= 2 && canvas.Children[0] is FrameworkElement arrow && canvas.Children[1] is FrameworkElement ring)
            {
                tapScale = new ScaleTransform(1, 1, 3.2, 2.2);
                tapMove = new TranslateTransform(0, 0);
                arrow.RenderTransform = new TransformGroup { Children = { tapScale, tapMove } };
                spin = new RotateTransform(0, 15.6, 15.9);
                ring.RenderTransform = spin;
            }

            // gestos por camada: cada parte do desenho (seta, ponteiro, tecla, janela...) ganha a sua transformação
            var parts = new System.Collections.Generic.Dictionary<int, (ScaleTransform s, RotateTransform r, TranslateTransform m)>();
            (ScaleTransform s, RotateTransform r, TranslateTransform m) Part(int i, double cx, double cy)
            {
                if (parts.TryGetValue(i, out var p)) return p;
                p = (new ScaleTransform(1, 1, cx, cy), new RotateTransform(0, cx, cy), new TranslateTransform());
                if (i < canvas.Children.Count && canvas.Children[i] is UIElement el) el.RenderTransform = new TransformGroup { Children = { p.s, p.r, p.m } };
                parts[i] = p;
                return p;
            }
            UIElement Layer(int i) => i < canvas.Children.Count ? canvas.Children[i] : new Canvas();
            // o visto da Cópia confiável é desenhado de novo: um traço que vai aparecendo
            if (id == "copia" && canvas.Children.Count > 2 && canvas.Children[2] is Shape check) { check.StrokeDashArray = new DoubleCollection { 20, 20 }; }

            // Brilho e Tela: a sombra e a luz que passam pela tela do monitor, por cima dele e embaixo do sol
            if (id == "brilho" && canvas.Children.Count == 4 && canvas.Children[0] is Path tela)
            {
                var luz = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new Point(10, 8.4), GradientOrigin = new Point(10, 8.4), RadiusX = 9.5, RadiusY = 7.5, GradientStops = { new(Color.FromArgb(0xD8, 255, 236, 170), 0), new(Color.FromArgb(0x70, 255, 236, 190), 0.5), new(Color.FromArgb(0, 255, 244, 214), 1) } }; luz.Freeze();
                canvas.Children.Insert(2, new Path { Data = tela.Data, Fill = Brushes.Black, Opacity = 0, IsHitTestVisible = false });
                canvas.Children.Insert(3, new Path { Data = tela.Data, Fill = luz, Opacity = 0, IsHitTestVisible = false });
            }

            // mexem enquanto o mouse está em cima e voltam ao desenho parado; os outros gestos tocam uma vez
            var gira = kind switch
            {
                "fan" => VentoinhaNoIcone.Ligar(vb, canvas), "rec" => PontoNoIcone.Ligar(vb, canvas), "text" => TextoNoIcone.Ligar(vb, canvas),
                "voz" => VozNoIcone.Ligar(vb, canvas), "pad" => ControleNoIcone.Ligar(vb, canvas), _ => null
            };

            void Play()
            {
                if (gira != null) { gira(true); return; }
                if (busy || (DateTime.Now - last).TotalMilliseconds < 250) return;
                busy = true;
                double total = 0;
                // animação direta em cada transformação (sem Storyboard: ele não acha alvos que não estão na árvore)
                void Keys(IAnimatable target, DependencyProperty prop, params (double t, double v)[] keys)
                {
                    var k = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                    foreach (var (t, v) in keys)
                        k.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(t)), new SineEase { EasingMode = EasingMode.EaseInOut }));
                    total = Math.Max(total, keys[^1].t);
                    target.BeginAnimation(prop, k);
                }
                // linhas que se apagam e são escritas de novo, uma de cada vez, da esquerda para a direita
                void Write(double x, int from, int to, double start)
                {
                    for (int i = from, k = 0; i <= to; i++, k++)
                    {
                        var p = Part(i, x, 0);
                        double d = start + k * 90;
                        Keys(p.s, ScaleTransform.ScaleXProperty, (0, 1), (110, 0), (d, 0), (d + 150, 1));
                    }
                }
                void Press(int i, double d)
                {
                    var p = Part(i, 10, 10);
                    Keys(p.m, TranslateTransform.YProperty, (0, 0), (d, 0), (d + 60, 0.7), (d + 150, 0));
                    Keys(Layer(i), UIElement.OpacityProperty, (0, 1), (d, 1), (d + 60, 0.5), (d + 150, 1));
                }
                void Pop(int i, double cx, double cy, double from, double d)
                {
                    var p = Part(i, cx, cy);
                    Keys(p.s, ScaleTransform.ScaleXProperty, (0, 1), (d, from), (d + 180, 1.06), (d + 280, 1));
                    Keys(p.s, ScaleTransform.ScaleYProperty, (0, 1), (d, from), (d + 180, 1.06), (d + 280, 1));
                }
                void Gesto()
                {
                    switch (id)
                    {
                        case "historico": // a prancheta prende a folha e as linhas são escritas de novo
                            Keys(Part(2, 10, 3.4).m, TranslateTransform.YProperty, (0, 0), (110, 1.0), (220, -0.4), (320, 0));
                            Write(7.6, 3, 5, 200);
                            break;
                        case "historicopc": // o ponteiro dá uma volta inteira no relógio
                            Keys(Part(2, 10, 10.3).r, RotateTransform.AngleProperty, (0, 0), (620, 360));
                            foreach (var i in new[] { 0, 1 })
                            {
                                Keys(Part(i, 10, 10.3).s, ScaleTransform.ScaleXProperty, (0, 1), (200, 1.06), (440, 1));
                                Keys(Part(i, 10, 10.3).s, ScaleTransform.ScaleYProperty, (0, 1), (200, 1.06), (440, 1));
                            }
                            break;
                        case "prateleira": // a seta cai na bandeja, que afunda, e volta de cima
                            Keys(Part(0, 10, 6).m, TranslateTransform.YProperty, (0, 0), (170, 4.2), (230, -4), (440, 0));
                            Keys(Layer(0), UIElement.OpacityProperty, (0, 1), (150, 1), (200, 0), (260, 0), (440, 1));
                            Keys(Part(1, 10, 18).s, ScaleTransform.ScaleYProperty, (0, 1), (170, 1), (240, 0.86), (360, 1.04), (460, 1));
                            Keys(Part(1, 10, 18).s, ScaleTransform.ScaleXProperty, (0, 1), (170, 1), (240, 1.06), (360, 0.99), (460, 1));
                            break;
                        case "atalhos": // teclas apertadas em sequência, como quem digita
                            int n = 0;
                            foreach (var i in new[] { 1, 3, 5, 7, 8, 9 }) Press(i, n++ * 75);
                            break;
                        case "notas": // o canto dobra e as linhas são escritas
                            Keys(Part(1, 17.5, 17.5).s, ScaleTransform.ScaleXProperty, (0, 1), (150, 1.4), (320, 0.95), (420, 1));
                            Keys(Part(1, 17.5, 17.5).s, ScaleTransform.ScaleYProperty, (0, 1), (150, 1.4), (320, 0.95), (420, 1));
                            Write(6.1, 2, 3, 180);
                            break;
                        case "pip": // a janelinha muda de canto e volta
                            Keys(Part(2, 12.4, 11.8).m, TranslateTransform.XProperty, (0, 0), (220, -5), (380, -5), (600, 0));
                            Keys(Part(2, 12.4, 11.8).m, TranslateTransform.YProperty, (0, 0), (220, -3.5), (380, -3.5), (600, 0));
                            break;
                        case "dispositivos": // o celular gira para a horizontal e volta
                            foreach (var i in new[] { 2, 3, 4 })
                            {
                                var p = Part(i, 13.9, 12.25);
                                Keys(p.r, RotateTransform.AngleProperty, (0, 0), (220, -90), (400, -90), (620, 0));
                                Keys(p.s, ScaleTransform.ScaleXProperty, (0, 1), (220, 0.8), (400, 0.8), (620, 1));
                                Keys(p.s, ScaleTransform.ScaleYProperty, (0, 1), (220, 0.8), (400, 0.8), (620, 1));
                            }
                            break;
                        case "animacoes": // a estrela gira e cresce, a pequena pisca
                            Keys(Part(0, 9.5, 9).r, RotateTransform.AngleProperty, (0, 0), (520, 90));
                            Keys(Part(0, 9.5, 9).s, ScaleTransform.ScaleXProperty, (0, 1), (220, 1.15), (520, 1));
                            Keys(Part(0, 9.5, 9).s, ScaleTransform.ScaleYProperty, (0, 1), (220, 1.15), (520, 1));
                            Keys(Part(1, 15.6, 15.3).s, ScaleTransform.ScaleXProperty, (0, 1), (150, 1), (280, 0.2), (450, 1.3), (560, 1));
                            Keys(Part(1, 15.6, 15.3).s, ScaleTransform.ScaleYProperty, (0, 1), (150, 1), (280, 0.2), (450, 1.3), (560, 1));
                            Keys(Part(1, 15.6, 15.3).r, RotateTransform.AngleProperty, (0, 0), (560, -90));
                            break;
                        case "moldura": // a tela encolhe e a moldura arredondada aparece em volta
                            Keys(Part(2, 10, 9).s, ScaleTransform.ScaleXProperty, (0, 1), (180, 0.8), (330, 1.04), (440, 1));
                            Keys(Part(2, 10, 9).s, ScaleTransform.ScaleYProperty, (0, 1), (180, 0.72), (330, 1.05), (440, 1));
                            break;
                        case "espiar": // o olho pisca e olha para os lados
                            foreach (var i in new[] { 0, 1, 2, 3 })
                                Keys(Part(i, 10, 10).s, ScaleTransform.ScaleYProperty, (0, 1), (110, 0.1), (220, 1));
                            foreach (var i in new[] { 2, 3 })
                                Keys(Part(i, 10, 10).m, TranslateTransform.XProperty, (0, 0), (240, 0), (360, 1.3), (480, -1.3), (580, 0));
                            break;
                        case "copia": // a cópia sai de trás e o visto é desenhado
                            Keys(Part(0, 7.5, 11.5).m, TranslateTransform.XProperty, (0, 0), (160, 1.6), (360, 0));
                            Keys(Part(0, 7.5, 11.5).m, TranslateTransform.YProperty, (0, 0), (160, -1.4), (360, 0));
                            if (Layer(2) is Shape ck) Keys(ck, Shape.StrokeDashOffsetProperty, (0, 20), (120, 20), (420, 0));
                            break;
                        case "colar": // a imagem é colada na folha
                            Keys(Part(4, 10, 3.4).m, TranslateTransform.YProperty, (0, 0), (110, 1.0), (220, -0.4), (320, 0));
                            foreach (var i in new[] { 2, 3 }) Pop(i, 10, 11.5, 0.3, 120);
                            break;
                        case "colagem": // a faísca gira e as linhas aparecem
                            Keys(Part(5, 15.4, 13.9).r, RotateTransform.AngleProperty, (0, 0), (520, 180));
                            Pop(5, 15.4, 13.9, 0.4, 0);
                            Write(7.6, 3, 4, 160);
                            break;
                        case "cartao": // a foto aparece e as informações são escritas
                            Pop(1, 6.6, 9.2, 0.5, 0);
                            Write(11.25, 2, 4, 140);
                            break;
                        case "mesalimpa": // a tela clareia como vidro e o brilho pisca
                            Keys(Layer(0), UIElement.OpacityProperty, (0, 1), (180, 0.55), (420, 1));
                            Pop(3, 14.2, 10.5, 0.2, 120);
                            Keys(Part(3, 14.2, 10.5).r, RotateTransform.AngleProperty, (0, 0), (520, 90));
                            Write(5.4, 2, 2, 160);
                            break;
                        case "sound": // o dial gira até o mínimo e o máximo, e o líquido desce e sobe junto com ele
                            Keys(Part(3, 10, 10.2).r, RotateTransform.AngleProperty, (0, 0), (260, -120), (640, 92), (900, 0));
                            Keys(Part(2, 10, 15.8).s, ScaleTransform.ScaleYProperty, (0, 1), (280, 0.4), (680, 1.2), (960, 1));
                            break;
                        case "faixas": // cada faixa desliza para o lado e volta para o lugar, uma depois da outra
                            for (int i = 1; i < canvas.Children.Count; i++)
                            {
                                double d = (i - 1) * 70, lado = i % 2 == 1 ? 1.9 : -1.9;
                                Keys(Part(i, 10, 10).m, TranslateTransform.XProperty, (0, 0), (d, 0), (d + 190, lado), (d + 430, 0));
                            }
                            break;
                        case "docs": // as linhas são escritas e a assinatura entra por último
                            Write(6.5, 2, 4, 130);
                            break;
                        case "pdf": // a tarja corre por cima da linha e o lápis vem atrás
                            Keys(Part(3, 5.6, 10.1).s, ScaleTransform.ScaleXProperty, (0, 0), (420, 1));
                            Keys(Part(4, 10, 10).m, TranslateTransform.XProperty, (0, -3.4), (420, 0)); Keys(Part(5, 10, 10).m, TranslateTransform.XProperty, (0, -3.4), (420, 0));
                            break;
                        case "fotos": // a foto de trás sai de debaixo da frente e o sol nasce atrás das montanhas
                            Keys(Part(0, 10, 10).m, TranslateTransform.XProperty, (0, -2.6), (380, 0)); Keys(Part(0, 10, 10).m, TranslateTransform.YProperty, (0, 3), (380, 0));
                            Keys(Part(4, 12, 8.7).m, TranslateTransform.YProperty, (0, 4.5), (120, 4.5), (540, 0));
                            break;
                        case "synth": // as teclas descem uma depois da outra, e a onda balança com elas
                            foreach (var (tecla, quando) in new[] { (2, 0), (3, 90), (4, 180), (5, 270), (6, 360) }) Press(tecla, quando);
                            Keys(Part(1, 10, 6).s, ScaleTransform.ScaleYProperty, (0, 1), (120, 1.5), (250, 0.6), (380, 1.35), (510, 1));
                            break;
                        case "desligar": // a haste do botão dá uma volta como um ponteiro de relógio, e o botão pulsa quando ela chega
                            Keys(Part(2, 10, 10).r, RotateTransform.AngleProperty, (0, 0), (560, 360));
                            Keys(Part(1, 10, 10).s, ScaleTransform.ScaleXProperty, (0, 1), (440, 1), (590, 1.14), (760, 1));
                            Keys(Part(1, 10, 10).s, ScaleTransform.ScaleYProperty, (0, 1), (440, 1), (590, 1.14), (760, 1));
                            Keys(Part(0, 10, 10).s, ScaleTransform.ScaleXProperty, (0, 1), (180, 0.95), (440, 0.95), (610, 1.05), (780, 1));
                            Keys(Part(0, 10, 10).s, ScaleTransform.ScaleYProperty, (0, 1), (180, 0.95), (440, 0.95), (610, 1.05), (780, 1));
                            break;
                        case "brilho": // a tela escurece com o sol recolhido; depois ele abre, os raios giram e a luz toma a tela
                            Keys(Layer(2), UIElement.OpacityProperty, (0, 0), (420, 0.42), (900, 0), (1500, 0));
                            Keys(Layer(3), UIElement.OpacityProperty, (0, 0), (420, 0), (960, 1), (1500, 0));
                            Keys(Part(5, 10, 8.4).r, RotateTransform.AngleProperty, (0, 0), (1500, 90));
                            foreach (var (i, menor, maior) in new[] { (4, 0.78, 1.2), (5, 0.62, 1.22) }) foreach (var eixo in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                                Keys(Part(i, 10, 8.4).s, eixo, (0, 1), (420, menor), (960, maior), (1500, 1));
                            break;
                        case "caixas": // a pasta abre e os ícones pulam um a um
                            Keys(Part(1, 10, 17.5).s, ScaleTransform.ScaleYProperty, (0, 1), (160, 0.86), (360, 1.02), (460, 1));
                            for (int i = 2; i < canvas.Children.Count; i++)
                            {
                                int g = i >= 9 ? i - 7 : i; // os símbolos brancos pulam junto com o quadradinho deles
                                double d = 60 + (g - 2) * 45;
                                Keys(Part(i, 10, 10).m, TranslateTransform.YProperty, (0, 0), (d, 0), (d + 100, -1.4), (d + 220, 0));
                            }
                            break;
                    }
                }

                switch (kind)
                {
                    case "swing":
                        Keys(rot, RotateTransform.AngleProperty, (0, 0), (110, 16), (240, -12), (360, 7), (470, -3), (580, 0));
                        break;
                    case "pulse":
                        Keys(scale, ScaleTransform.ScaleXProperty, (0, 1), (150, 1.13), (300, 0.97), (420, 1));
                        Keys(scale, ScaleTransform.ScaleYProperty, (0, 1), (150, 1.13), (300, 0.97), (420, 1));
                        break;
                    case "drip":
                        Keys(rot, RotateTransform.AngleProperty, (0, 0), (160, -16), (300, -16), (460, 4), (560, 0));
                        break;
                    case "cursor" when spin != null:
                        Keys(tapMove, TranslateTransform.XProperty, (0, 0), (140, -1.1), (260, 0.3), (380, 0));
                        Keys(tapMove, TranslateTransform.YProperty, (0, 0), (140, -1.1), (260, 0.3), (380, 0));
                        Keys(tapScale, ScaleTransform.ScaleXProperty, (0, 1), (200, 0.86), (330, 1.04), (440, 1));
                        Keys(tapScale, ScaleTransform.ScaleYProperty, (0, 1), (200, 0.86), (330, 1.04), (440, 1));
                        Keys(spin, RotateTransform.AngleProperty, (0, 0), (180, 40), (640, 360));
                        break;
                    case "rewind":
                        Keys(rot, RotateTransform.AngleProperty, (0, 0), (560, -360));
                        Keys(scale, ScaleTransform.ScaleXProperty, (0, 1), (280, 0.9), (560, 1));
                        Keys(scale, ScaleTransform.ScaleYProperty, (0, 1), (280, 0.9), (560, 1));
                        break;
                    case "layers":
                        Gesto();
                        break;
                    default:
                        Keys(move, TranslateTransform.YProperty, (0, 0), (150, -3.2), (290, 0), (360, 0));
                        Keys(scale, ScaleTransform.ScaleYProperty, (0, 1), (150, 1.04), (290, 0.93), (380, 1));
                        Keys(scale, ScaleTransform.ScaleXProperty, (0, 1), (150, 0.97), (290, 1.05), (380, 1));
                        break;
                }
                var done = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(total + 30) };
                done.Tick += (_, __) =>
                {
                    done.Stop(); busy = false; last = DateTime.Now;
                    // Brilho e Tela: a respiração se repete enquanto o mouse está em cima e termina sempre no desenho parado
                    if (id == "brilho" && vb.IsVisible && vb.Tag is UIElement { IsMouseOver: true }) { last = DateTime.MinValue; Play(); }
                };
                done.Start();
            }

            // o gesto começa quando o mouse entra no que é clicável em volta do ícone (card, botão, linha)
            vb.Loaded += (_, __) =>
            {
                FrameworkElement host = vb;
                DependencyObject d = vb;
                for (int i = 0; i < 8 && d != null; i++)
                {
                    d = VisualTreeHelper.GetParent(d);
                    if (d is System.Windows.Controls.Primitives.ButtonBase || d is ListBoxItem || (d is FrameworkElement fe && fe.Cursor == System.Windows.Input.Cursors.Hand))
                    { host = (FrameworkElement)d; break; }
                }
                if (vb.Tag is FrameworkElement old && old != host) { old.MouseEnter -= OnEnter; old.MouseLeave -= OnLeave; }
                if (vb.Tag != host) { host.MouseEnter += OnEnter; if (gira != null) host.MouseLeave += OnLeave; vb.Tag = host; }
            };
            void OnEnter(object s, System.Windows.Input.MouseEventArgs e) => Play();
            void OnLeave(object s, System.Windows.Input.MouseEventArgs e) => gira?.Invoke(false);
        }

        /// <summary>Ícone da extensão no padrão do Windows 11: quadrado com cantos levemente arredondados,
        /// fundo pastel da cor dela com um degradê suave puxado para o branco, um véu de vidro fosco bem leve
        /// e o desenho na cor forte. Sem sombra e sem borda 3D. Nada de Effect, para o ícone ficar nítido.</summary>
        public static Border Tile(string glyph, Brush color, double size = 40)
        {
            var c = color is SolidColorBrush sb ? sb.Color : Color.FromRgb(0x00, 0x67, 0xC0);
            Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
            Color A(Color x, byte al) => Color.FromArgb(al, x.R, x.G, x.B);
            double r = Math.Max(3, Math.Round(size * 0.2));
            var frost = new Border
            {
                CornerRadius = new CornerRadius(r), IsHitTestVisible = false,
                Background = new LinearGradientBrush(new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x2E, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(0x0C, 255, 255, 255), 0.55),
                    new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 1)
                }, 90)
            };
            var art = Glyph(glyph, new SolidColorBrush(Mix(c, Colors.Black, 0.12)), size * 0.56, size >= 56 ? 1.5 : 1.6);
            art.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(r), VerticalAlignment = VerticalAlignment.Center,
                UseLayoutRounding = true, SnapsToDevicePixels = true,
                Background = new LinearGradientBrush(A(Mix(c, Colors.White, 0.84), 0xF2), A(Mix(c, Colors.White, 0.72), 0xF2), 90),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x2C, 255, 255, 255)), BorderThickness = new Thickness(1),
                Child = new Grid { Children = { frost, art } }
            };
        }

        public static TextBlock T(string text, double size = 13, string color = "#F2F2F2", FontWeight? weight = null) => new()
        {
            Text = text, FontSize = size, Foreground = B(color), FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
        };

        public static TextBlock Title(string text, double size = 26) =>
            new() { Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, FontFamily = Display, Foreground = B("#F2F2F2"), TextTrimming = TextTrimming.CharacterEllipsis };

        public static TextBlock Muted(string text, double size = 12) => new() { Text = text, FontSize = size, Foreground = B("#A8A8A8"), TextWrapping = TextWrapping.Wrap };

        public static TextBlock Section(string text) => new()
        {
            Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = B("#F2F2F2"), Margin = new Thickness(2, 18, 0, 10)
        };

        public static Border Badge(string text, string color) => new()
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 1, 8, 2), Background = Alpha(B(color), 0x22),
            BorderBrush = Alpha(B(color), 0x2A), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = B(color) }
        };

        /// <summary>Card com borda fina; clicável: hover suave, levemente mais claro, com a marca azul.</summary>
        /// <summary>
        /// Texto de resumo de card: no máximo "linhas" linhas (ou as que couberem no espaço dado, se forem menos),
        /// cortado no fim de uma palavra com um único "..." (sem pontuação antes, então nunca "...."). O texto
        /// inteiro continua nos dados e na tela de detalhes; nada se expande com o mouse.
        /// </summary>
        public static FrameworkElement Resumo(string texto, double fontSize, Brush cor, double lineHeight, int linhas, Thickness margin)
        {
            texto ??= "";
            var tb = new TextBlock
            {
                FontSize = fontSize, Foreground = cor, TextWrapping = TextWrapping.Wrap, LineHeight = lineHeight,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextTrimming = TextTrimming.None, Text = texto,
            };
            var host = new Border { Child = tb, Margin = margin, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Stretch };
            double lastW = -1, lastH = -1;
            void Cortar()
            {
                double w = host.ActualWidth, h = host.ActualHeight;
                if (w <= 0 || (Math.Abs(w - lastW) < 0.5 && Math.Abs(h - lastH) < 0.5)) return;
                lastW = w; lastH = h;
                int max = linhas;
                if (h > 0 && !double.IsInfinity(h)) max = Math.Max(1, Math.Min(linhas, (int)Math.Floor((h + 0.5) / lineHeight)));
                double limite = max * lineHeight + 0.5;
                double dpi = VisualTreeHelper.GetDpi(host).PixelsPerDip;
                double Alto(string t)
                {
                    var ft = new FormattedText(t, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                        new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), fontSize, Brushes.White, dpi)
                    { MaxTextWidth = w, LineHeight = lineHeight };
                    return ft.Height;
                }
                if (Alto(texto) <= limite) { tb.Text = texto; return; }
                var palavras = texto.Split(' ');
                int lo = 1, hi = palavras.Length - 1, ok = 1;
                while (lo <= hi)
                {
                    int mid = (lo + hi) / 2;
                    if (Alto(Final(string.Join(" ", palavras, 0, mid))) <= limite) { ok = mid; lo = mid + 1; } else hi = mid - 1;
                }
                tb.Text = Final(string.Join(" ", palavras, 0, ok));
            }
            static string Final(string t) => t.TrimEnd(' ', '.', ',', ';', ':', '\u2026', '-', '\u2013', '(') + "...";
            host.SizeChanged += (_, __) => Cortar();
            return host;
        }

        public static Border Card(UIElement child, bool clickable = false, Thickness? pad = null)
        {
            var parado = B("#0DFFFFFF");
            var b = new HoverBorder
            {
                AnimaBorda = true, CornerRadius = new CornerRadius(8), Background = parado, Borda = Bordas.Cartao, BorderThickness = new Thickness(1),
                Padding = pad ?? new Thickness(16, 14, 16, 14), Child = child, Margin = new Thickness(0, 0, 0, 6)
            };
            if (clickable)
            {
                var claro = B("#17FFFFFF");
                b.Cursor = System.Windows.Input.Cursors.Hand;
                b.MouseEnter += (_, __) => { b.Background = claro; b.Borda = Bordas.Destaque; };
                b.MouseLeave += (_, __) => { b.Background = parado; b.Borda = Bordas.Cartao; };
            }
            return b;
        }

        /// <summary>Linha de configuração: título, descrição curta e o controle à direita.</summary>
        public static Border SettingRow(string title, string desc, UIElement right, string glyph = null)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (glyph != null) { var ic = Icon(glyph, 16, "#D6D6D6"); ic.Margin = new Thickness(2, 0, 16, 0); g.Children.Add(ic); }
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 13.5, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(desc)) { var d = Muted(desc); d.Margin = new Thickness(0, 2, 0, 0); sp.Children.Add(d); }
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            if (right != null) { Grid.SetColumn(right, 2); g.Children.Add(right); }
            return Card(g, false, new Thickness(16, 13, 16, 13));
        }

        public static CheckBox Switch(bool on, Action<bool> changed)
        {
            var c = new CheckBox { Style = Res<Style>("HubSwitch"), IsChecked = on };
            c.Click += (_, __) => changed(c.IsChecked == true);
            return c;
        }

        /// <summary>Escolha entre poucas opções lado a lado; só a escolhida fica com o azul de acento.</summary>
        public static Border Segmented(string[] options, int selected, Action<int> changed)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var box = new Border { CornerRadius = new CornerRadius(8), Background = B("#0DFFFFFF"), Borda = Bordas.Cartao, BorderThickness = new Thickness(1), Padding = new Thickness(2), Child = row, VerticalAlignment = VerticalAlignment.Center };
            var items = new Border[options.Length];
            void Paint(int sel)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    bool on = i == sel;
                    items[i].Background = on ? B("#4CC2FF") : Brushes.Transparent;
                    ((TextBlock)items[i].Child).Foreground = on ? B("#000000") : B("#E6E6E6");
                    items[i].Tag = on;
                }
            }
            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                var it = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 4, 12, 5), Cursor = System.Windows.Input.Cursors.Hand, Child = new TextBlock { Text = options[i], FontSize = 12.5 } };
                it.MouseEnter += (_, __) => { if (it.Tag is not true) global::Utilo.Addons.Hover.Fundo(it, B("#12FFFFFF")); };
                it.MouseLeave += (_, __) => { if (it.Tag is not true) global::Utilo.Addons.Hover.Fundo(it, Brushes.Transparent); };
                it.MouseLeftButtonUp += (_, __) => { if (it.Tag is true) return; Paint(idx); changed(idx); };
                items[i] = it;
                row.Children.Add(it);
            }
            Paint(selected);
            return box;
        }

        /// <summary>kind: null (normal), "accent" ou "danger".</summary>
        public static Button Button(string text, string glyph = null, string kind = null, RoutedEventHandler click = null)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            if (glyph != null) { var ic = Icon(glyph, 13); ic.Margin = new Thickness(0, 1, 8, 0); sp.Children.Add(ic); }
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = sp, Style = Res<Style>(kind == "accent" ? "HubAccentBtn" : kind == "danger" ? "HubDangerBtn" : "HubBtn") };
            if (click != null) b.Click += click;
            return b;
        }

        public static Button IconButton(string glyph, string tip, RoutedEventHandler click, double size = 15)
        {
            var b = new Button { Content = Icon(glyph, size), Style = Res<Style>("HubIconBtn"), ToolTip = tip };
            if (click != null) b.Click += click;
            return b;
        }

        public static Image Logo(double size)
        {
            var img = new Image { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            try { img.Source = new BitmapImage(new Uri("pack://application:,,,/Assets/utilo.png")); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }

        /// <summary>Entra subindo e aparecendo, rápido, no ritmo do Windows 11.</summary>
        public static void Enter(FrameworkElement el, double fromY = 14, int ms = 220)
        {
            var tt = new TranslateTransform(0, fromY);
            el.RenderTransform = tt;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms * 0.8)) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(fromY, 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
        }

        /// <summary>Aparece crescendo um pouquinho, como os diálogos do Windows 11.</summary>
        public static void Pop(FrameworkElement el)
        {
            var st = new ScaleTransform(0.95, 0.95);
            el.RenderTransformOrigin = new Point(0.5, 0.5);
            el.RenderTransform = st;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var d = TimeSpan.FromMilliseconds(200);
            st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, 1, d) { EasingFunction = ease });
            st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, 1, d) { EasingFunction = ease });
            el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        }
    }
}
