using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Utilo.Addons;

namespace Utilo
{
    /// <summary>"Atalhos do menu rápido", nas Configurações: quais extensões aparecem no menu da barra e em que ordem, na Lista (setas e mãozinha) ou na Grade (<see cref="EditorEmGrade"/>).</summary>
    public sealed partial class HubWindow
    {
        Action _refazAtalhos;       // a Largura máxima muda a divisão das linhas da Grade

        /// <summary>
        /// Padrão do Utilo: todas as ligadas. Personalizado: só as marcadas (as outras continuam ligadas e rodando, só somem do menu), na ordem escolhida.
        /// </summary>
        void AtalhosDaBandeja(StackPanel sp)
        {
            var cfg = App.Config;
            var lista = new StackPanel();
            ContentControl corpo = null;
            var seg = Ui.Segmented(new[] { "Padrão do Utilo (recomendado)", "Personalizado" }, cfg.TrayModo == "favoritos" ? 1 : 0, i =>
            {
                cfg.TrayModo = i == 1 ? "favoritos" : "padrao";
                // primeira vez no personalizado: começa com tudo marcado (nada some sem a pessoa tirar)
                if (i == 1 && cfg.TrayFavoritos == null) cfg.TrayFavoritos = TrayLauncher.Candidatas(cfg).Select(a => a.Id).ToList();
                cfg.Save();
                Abrir();
            });
            sp.Children.Add(Ui.SettingRow("Atalhos do menu rápido", null, seg, "\uE734"));
            sp.Children.Add(lista);

            void Abrir()
            {
                lista.Children.Clear();
                if (cfg.TrayModo != "favoritos") return;
                corpo = new ContentControl { Focusable = false };
                var vista = Ui.Segmented(new[] { "Lista", "Grade" }, cfg.TrayGrade ? 1 : 0, i => { cfg.TrayGrade = i == 1; cfg.Save(); Montar(); Ui.Enter(corpo); });
                vista.HorizontalAlignment = HorizontalAlignment.Right;
                var alto = new Grid { Margin = new Thickness(8, 0, 8, 8), Children = { new TextBlock { Text = "Ver como", FontSize = 13, VerticalAlignment = VerticalAlignment.Center }, vista } };
                lista.Children.Add(Ui.Card(new StackPanel { Children = { alto, corpo } }, false, new Thickness(8)));
                Montar();
            }

            // as duas vistas são lidas da mesma ordem guardada, sempre que abrem
            void Montar()
            {
                if (cfg.TrayModo != "favoritos") return;
                if (cfg.TrayGrade)
                {
                    corpo.Content = new Viewbox { Child = new EditorEmGrade(cfg), StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center };
                    return;
                }
                var apps = TrayLauncher.Candidatas(cfg);
                var linhas = new StackPanel();
                var vaga = OrdemPorArraste.Vaga();
                for (int i = 0; i < apps.Count; i++)
                {
                    var a = apps[i];
                    int idx = i;
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition());
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var ic = Ui.AppIcon(a, 24);
                    ic.VerticalAlignment = VerticalAlignment.Center;
                    ic.Margin = new Thickness(0, 0, 12, 0);
                    g.Children.Add(ic);
                    var nome = new TextBlock { Text = a.Title, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                    Grid.SetColumn(nome, 1); g.Children.Add(nome);
                    // a linha só clareia: quem liga é a chave, quem move são a mãozinha e as setas
                    var linha = new HoverBorder { Child = g, CornerRadius = Tokens.Raio, Background = Brushes.Transparent, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, AnimaBorda = true, Padding = new Thickness(7, 1, 7, 1), Height = OrdemPorArraste.Linha, Margin = new Thickness(0, 0, 0, OrdemPorArraste.Vao) };
                    linha.MouseEnter += (_, __) => linha.Background = Ui.B("#14FFFFFF");
                    linha.MouseLeave += (_, __) => linha.Background = Brushes.Transparent;
                    var setas = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) };
                    var sobe = Ui.IconButton(Simbolo.Cima, "Mover para cima", (_, __) => Mover(apps, idx, idx - 1));
                    var desce = Ui.IconButton(Simbolo.Baixo, "Mover para baixo", (_, __) => Mover(apps, idx, idx + 1));
                    sobe.IsEnabled = idx > 0; desce.IsEnabled = idx < apps.Count - 1;
                    sobe.Opacity = sobe.IsEnabled ? 1 : 0.35; desce.Opacity = desce.IsEnabled ? 1 : 0.35;
                    setas.Children.Add(OrdemPorArraste.Alca(linha, linhas, vaga, () => FindParent<ScrollViewer>(linhas), para => Mover(apps, idx, para)));
                    setas.Children.Add(sobe); setas.Children.Add(desce);
                    Grid.SetColumn(setas, 2); g.Children.Add(setas);
                    var sw = Ui.Switch(cfg.TrayFavoritos?.Contains(a.Id) != false, on =>
                    {
                        cfg.TrayFavoritos ??= apps.Select(x => x.Id).ToList();
                        cfg.TrayFavoritos.Remove(a.Id);
                        if (on) cfg.TrayFavoritos.Add(a.Id);
                        cfg.Save();
                    });
                    sw.ToolTip = "Mostrar no menu rápido";
                    sw.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(sw, 3); g.Children.Add(sw);
                    linhas.Children.Add(linha);
                }
                corpo.Content = new Grid { Children = { vaga, linhas }, Margin = new Thickness(0, 0, 0, -OrdemPorArraste.Vao) };
            }

            // as setas e a mãozinha passam por aqui: a mesma ordem, guardada do mesmo jeito
            void Mover(List<Addon> apps, int de, int para)
            {
                if (para < 0 || para >= apps.Count || para == de) return;
                var ids = apps.Select(a => a.Id).ToList();
                var id = ids[de]; ids.RemoveAt(de); ids.Insert(para, id);
                cfg.TrayOrdem = ids;
                cfg.Save();
                Montar();
            }

            _refazAtalhos = Montar;
            Abrir();
        }
    }

    /// <summary>
    /// Arrastar uma linha para outro lugar da lista, pela mãozinha. A linha sobe junto com o mouse, as vizinhas abrem espaço deslizando e a vaga azul mostra onde
    /// ela vai cair. Perto da beirada a página rola sozinha. Só existe trabalho por quadro entre apertar e soltar.
    /// </summary>
    static class OrdemPorArraste
    {
        public const double Linha = 40, Vao = 2;
        const double Passo = Linha + Vao, Beirada = 48;
        // a mão aberta do Fluent UI System Icons, da Microsoft (licença MIT): a de traço é a alça e a cheia, o cursor
        const string Mao = "M16 12.02q0 1.6-.6 3.08l-.6 1.42a2.6 2.6 0 0 1-1.17 1.29q-.4.21-.86.21h-2.55c-.77 0-1.49-.41-1.87-1.08-.5-.87-1.02-1.7-1.72-2.43l-1.32-1.39c-.44-.46-.97-.84-1.49-1.23l-.59-.45a.6.6 0 0 1-.23-.47c0-.75.54-1.57 1.22-1.79A3.3 3.3 0 0 1 7 9.47V4.5a1.5 1.5 0 0 1 2.05-1.4 1.5 1.5 0 0 1 2.9 0A1.5 1.5 0 0 1 14 4.5v.09A1.5 1.5 0 0 1 16 6zM12 4.5v4a.5.5 0 0 1-1 0v-5a.5.5 0 0 0-1 0v5a.5.5 0 0 1-1 0v-4a.5.5 0 0 0-1 0v6a.5.5 0 0 1-.85.37h-.01q-.31-.35-.72-.58c-.7-.35-2.22-.57-2.4.5l.53.4c.52.4 1.04.78 1.48 1.24l1.33 1.38c.75.79 1.31 1.7 1.85 2.63.21.36.6.58 1.01.58h2.55q.2 0 .4-.1.49-.26.71-.78l.59-1.42q.53-1.3.53-2.7V6a.5.5 0 0 0-1 0v3.5a.5.5 0 0 1-1 0v-5a.5.5 0 0 0-1 0";
        const string MaoCheia = "M11 8.5V2.75a.75.75 0 0 0-1.5 0V8.5a.5.5 0 0 1-1 0V3.75a.75.75 0 0 0-1.5 0v6.5a4 4 0 0 0-2-.75c-.97 0-1.79.32-1.98 1.12l-.02.14q0 .24.2.38l1.3.99c1.07.8 2.07 1.86 2.76 2.99q.56.9 1.06 1.86C8.68 17.66 8.9 18 10 18h3.05c.95 0 1.31-.53 1.95-2s1-2.94 1-3.5V5.25a.75.75 0 0 0-1.5 0V9a.5.5 0 0 1-1 0V3.75a.75.75 0 0 0-1.5 0V8.5a.5.5 0 0 1-1 0";
        static Cursor _cursor;
        public static Cursor MaoAberta => _cursor ??= CriarCursor();

        /// <summary>O lugar azul em que o que está sendo arrastado vai cair.</summary>
        public static Border Vaga() => new()
        {
            CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), BorderBrush = Ui.B("#4CC2FF"), Background = Ui.B("#1F4CC2FF"), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, IsHitTestVisible = false,
        };

        /// <param name="mover">Recebe o lugar novo, só se ele mudou.</param>
        public static Button Alca(HoverBorder linha, StackPanel linhas, Border vaga, Func<ScrollViewer> rolagem, Action<int> mover)
        {
            var b = Ui.IconButton("", "Segure e arraste para mudar a ordem", null);
            var mao = new System.Windows.Shapes.Path { Data = Geometry.Parse(Mao), Width = 16, Height = 16, Stretch = Stretch.Uniform, IsHitTestVisible = false };
            mao.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
            b.Content = mao; b.Cursor = MaoAberta;
            System.Windows.Automation.AutomationProperties.SetName(b, "Arrastar para mudar a ordem");

            bool andando = false; int de = 0, para = 0; double pego = 0; ScrollViewer sv = null; TimeSpan antes = default;
            b.PreviewMouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (andando || linhas.Children.Count < 2 || !b.CaptureMouse()) return;
                andando = true; antes = default; sv = rolagem(); de = para = linhas.Children.IndexOf(linha); pego = e.GetPosition(linhas).Y - de * Passo;
                Panel.SetZIndex(linha, 1);
                linha.Background = Ui.B("#3D3D3D"); linha.Borda = Bordas.Destaque;
                vaga.Height = Linha; vaga.Visibility = Visibility.Visible; Levar(vaga, de * Passo, false);
                CompositionTarget.Rendering += Quadro;
            };
            b.PreviewMouseLeftButtonUp += (_, e) => { if (andando) { e.Handled = true; Soltar(true); } };
            b.LostMouseCapture += (_, __) => Soltar(false);        // outra janela tomou o mouse: volta para o lugar de antes
            b.Unloaded += (_, __) => Soltar(false);
            return b;

            void Quadro(object s, EventArgs e)
            {
                try
                {
                    var agora = ((RenderingEventArgs)e).RenderingTime; double dt = antes == default ? 0 : (agora - antes).TotalSeconds;
                    if (agora == antes) return;
                    antes = agora;
                    if (sv != null)
                    {
                        double m = Mouse.GetPosition(sv).Y, fora = m < Beirada ? m - Beirada : m > sv.ViewportHeight - Beirada ? m - sv.ViewportHeight + Beirada : 0;
                        if (fora != 0) sv.ScrollToVerticalOffset(sv.VerticalOffset + Math.Clamp(fora, -Beirada, Beirada) * 12 * dt);
                    }
                    double y = Math.Clamp(Mouse.GetPosition(linhas).Y - pego, 0, (linhas.Children.Count - 1) * Passo);
                    Levar(linha, y - de * Passo, false);
                    int novo = (int)Math.Round(y / Passo);
                    if (novo == para) return;
                    para = novo; Levar(vaga, para * Passo, true);
                    for (int i = 0; i < linhas.Children.Count; i++)
                        if (i != de) Levar((FrameworkElement)linhas.Children[i], i > de && i <= para ? -Passo : i < de && i >= para ? Passo : 0, true);
                }
                catch (Exception falha) { Falha.Registrar(falha); Soltar(false); }
            }

            void Soltar(bool vale)
            {
                if (!andando) return;
                andando = false; CompositionTarget.Rendering -= Quadro;
                if (b.IsMouseCaptured) b.ReleaseMouseCapture();
                if (!vale) para = de;
                if (!vale) foreach (FrameworkElement l in linhas.Children) if (l != linha) Levar(l, 0, true);
                // a linha assenta na vaga e só então a ordem é guardada
                Levar(linha, (para - de) * Passo, true, () =>
                {
                    vaga.Visibility = Visibility.Collapsed; Panel.SetZIndex(linha, 0);
                    linha.Background = linha.IsMouseOver ? Ui.B("#14FFFFFF") : Brushes.Transparent; linha.BorderBrush = Brushes.Transparent;
                    if (para != de) mover(para);
                });
            }
        }

        static void Levar(FrameworkElement el, double y, bool suave, Action fim = null) => Levar(el, new Point(0, y), suave, fim);

        public static void Levar(FrameworkElement el, Point p, bool suave, Action fim = null)
        {
            if (el.RenderTransform is not TranslateTransform t || t.IsFrozen) el.RenderTransform = t = new TranslateTransform();
            if (!suave) { t.BeginAnimation(TranslateTransform.XProperty, null); t.BeginAnimation(TranslateTransform.YProperty, null); t.X = p.X; t.Y = p.Y; return; }
            DoubleAnimation Ate(double v) => new(v, TimeSpan.FromMilliseconds(Tokens.Hover)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            var a = Ate(p.Y);
            if (fim != null) a.Completed += (_, __) => fim();
            t.BeginAnimation(TranslateTransform.XProperty, Ate(p.X));
            t.BeginAnimation(TranslateTransform.YProperty, a);
        }

        /// <summary>A mão branca de contorno escuro, como cursor. O WPF só aceita um arquivo .cur, então ele é montado na memória, em três tamanhos (100 %, 150 % e 200 %).</summary>
        static Cursor CriarCursor()
        {
            try
            {
                int[] lados = { 32, 48, 64 };
                using var ms = new MemoryStream();
                using var w = new BinaryWriter(ms);
                w.Write((short)0); w.Write((short)2); w.Write((short)lados.Length);
                int onde = 6 + 16 * lados.Length;
                foreach (int n in lados)
                {
                    int bytes = 40 + n * n * 4 + Mascara(n);
                    w.Write((byte)n); w.Write((byte)n); w.Write((short)0); w.Write((short)(n / 2)); w.Write((short)(n / 2)); w.Write(bytes); w.Write(onde);
                    onde += bytes;
                }
                var mao = Geometry.Parse(MaoCheia);
                foreach (int n in lados)
                {
                    var dv = new DrawingVisual();
                    using (var d = dv.RenderOpen())
                    {
                        d.PushTransform(new MatrixTransform(n / 26.0, 0, 0, n / 26.0, n * 3 / 26.0, n * 3 / 26.0));
                        d.DrawGeometry(Brushes.Black, new Pen(Brushes.Black, 1.8) { LineJoin = PenLineJoin.Round }, mao);
                        d.DrawGeometry(Brushes.White, null, mao);
                    }
                    var r = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32); r.Render(dv);
                    var px = new byte[n * n * 4]; new FormatConvertedBitmap(r, PixelFormats.Bgra32, null, 0).CopyPixels(px, n * 4, 0);
                    w.Write(40); w.Write(n); w.Write(n * 2); w.Write((short)1); w.Write((short)32); for (int i = 0; i < 6; i++) w.Write(0);
                    for (int l = n - 1; l >= 0; l--) w.Write(px, l * n * 4, n * 4);
                    w.Write(new byte[Mascara(n)]);
                }
                ms.Position = 0;
                return new Cursor(ms, true);
            }
            catch (Exception falha) { Falha.Registrar(falha); return Cursors.Hand; }
        }

        static int Mascara(int n) => (n + 31) / 32 * 4 * n;
    }
}
