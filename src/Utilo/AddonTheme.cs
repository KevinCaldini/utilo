using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Utilo.Addons;

namespace Utilo
{
    /// <summary>
    /// Tema claro nas telas das extensões. Elas são desenhadas nas cores escuras; aqui cada pincel de cada elemento
    /// que aparece numa janela de extensão passa por <see cref="ThemeKit.ToLight"/> (véus brancos viram pretos,
    /// cinzas invertem, o azul vira o azul do tema claro). Vale também para as cores dos estilos e dos efeitos de
    /// passar o mouse: quando um gatilho troca a cor, ela é convertida de novo. Trocar o tema com as janelas abertas
    /// refaz tudo (e volta às cores originais no escuro). A janela principal do Utilo tem o próprio tema e fica de fora.
    /// </summary>
    static class AddonTheme
    {
        static readonly DependencyProperty[] Props = new[]
        {
            Panel.BackgroundProperty, Border.BackgroundProperty, Border.BorderBrushProperty,
            Control.BackgroundProperty, Control.ForegroundProperty, Control.BorderBrushProperty,
            TextBlock.ForegroundProperty, TextBlock.BackgroundProperty, TextElement.ForegroundProperty,
            Shape.FillProperty, Shape.StrokeProperty,
        }.Distinct().ToArray(); // vários são o mesmo (AddOwner): Border.Background é o Panel.Background, etc.

        sealed class State
        {
            public int Version;
            public bool HookedUnload;
            public readonly Dictionary<DependencyProperty, Brush> Original = new();
            public readonly List<(DependencyPropertyDescriptor d, EventHandler h)> Watches = new();
        }

        static readonly ConditionalWeakTable<DependencyObject, State> States = new();
        static readonly ConditionalWeakTable<Brush, object> Ours = new();
        static readonly Dictionary<Color, Color> Cache = new();
        static bool _light;

        static readonly ConditionalWeakTable<Window, object> Attached = new();
        static readonly ConditionalWeakTable<Window, System.Runtime.CompilerServices.StrongBox<int>> Framed = new();
        static int _version = 1;

        // O WPF só manda o evento Loaded para os elementos que têm alguém ouvindo, então não dá para pegar elemento
        // por elemento. Cada janela de extensão é varrida inteira quando aparece e de novo (no fundo da fila)
        // quando o conteúdo muda, convertendo só o que ainda não foi convertido no tema atual.
        public static void Install()
        {
            _light = ThemeKit.Light;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) => Attach(s as Window)), true);
            var scan = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            scan.Tick += (_, __) => { foreach (Window w in Application.Current.Windows) Attach(w); };
            scan.Start();
        }

        static void Attach(Window w)
        {
            if (!IsAddonWindow(w) || Attached.TryGetValue(w, out _)) return;
            Attached.Add(w, null);
            bool pending = false;
            void Later()
            {
                if (pending) return;
                pending = true;
                w.Dispatcher.BeginInvoke(new Action(() =>
                {
                    pending = false;
                    HeadIcons(w);
                    if (Proprio(w) != null) return;
                    if (_light || States.TryGetValue(w, out _)) Walk(w);
                }), System.Windows.Threading.DispatcherPriority.Background);
            }
            w.LayoutUpdated += (_, __) => Later();
            w.SourceInitialized += (_, __) => Frame(w);
            w.IsVisibleChanged += (_, __) => { if (w.IsVisible) Frame(w); };
            Frame(w);
            Later();
        }

        static readonly ConditionalWeakTable<FrameworkElement, object> Swapped = new();
        static readonly ConditionalWeakTable<FrameworkElement, object> Skip = new();
        static readonly ConditionalWeakTable<Window, FrameworkElement> Found = new(); // o HeadIcon já trocado de cada janela

        /// <summary>
        /// O ícone do cabeçalho das janelas das extensões (o elemento chamado "HeadIcon") vira o ícone colorido da
        /// Loja. O original fica no lugar, invisível, porque cada extensão mostra e esconde ele (botão de voltar):
        /// o novo segue a visibilidade dele.
        /// </summary>
        static void HeadIcons(Window w)
        {
            try
            {
                // já trocado e ainda na janela: nada a procurar (isto roda a cada mudança de layout). Tela refeita solta o antigo
                if (Found.TryGetValue(w, out var done) && Window.GetWindow(done) == w) return;
                var asm = w.GetType().Assembly.GetName().Name + ".dll";
                var addon = Addon.All.FirstOrDefault(a => string.Equals(a.Assembly, asm, StringComparison.OrdinalIgnoreCase));
                if (addon == null || addon.Icon == null || addon.Icon.Count == 0) return;
                var stack = new Stack<DependencyObject>();
                stack.Push(w);
                while (stack.Count > 0)
                {
                    var d = stack.Pop();
                    if (d is not FrameworkElement { Name: "HeadIcon" } fe) { }
                    else if (Swapped.TryGetValue(fe, out _)) { Found.AddOrUpdate(w, fe); return; }
                    else if (VisualTreeHelper.GetParent(fe) is Panel host)
                    {
                        Swapped.Add(fe, null);
                        double size = Math.Max(16, Math.Max(double.IsNaN(fe.Width) ? 0 : fe.Width, double.IsNaN(fe.Height) ? 0 : fe.Height));
                        if (size > 40) size = 18;
                        var icon = Ui.AppIcon(addon, size + 2);
                        icon.VerticalAlignment = VerticalAlignment.Center;
                        icon.HorizontalAlignment = fe.HorizontalAlignment;
                        icon.Margin = new Thickness(fe.Margin.Left - 1, fe.Margin.Top, fe.Margin.Right - 1, fe.Margin.Bottom);
                        icon.IsHitTestVisible = false;
                        Skip.Add(icon, null);
                        Grid.SetRow(icon, Grid.GetRow(fe)); Grid.SetColumn(icon, Grid.GetColumn(fe));
                        Grid.SetRowSpan(icon, Grid.GetRowSpan(fe)); Grid.SetColumnSpan(icon, Grid.GetColumnSpan(fe));
                        DockPanel.SetDock(icon, DockPanel.GetDock(fe));
                        icon.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = fe });
                        if (host is StackPanel || host is DockPanel || host is WrapPanel)
                        {
                            // painéis em fila: o novo entra no lugar e o antigo some de vez
                            host.Children.Insert(host.Children.IndexOf(fe), icon);
                            fe.Width = 0; fe.Height = 0; fe.Margin = new Thickness(0);
                        }
                        else host.Children.Add(icon);
                        fe.Opacity = 0;
                        Found.AddOrUpdate(w, fe);
                        return; // um por janela
                    }
                    int n = 0;
                    try { n = d is Visual ? VisualTreeHelper.GetChildrenCount(d) : 0; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                    for (int i = 0; i < n; i++) stack.Push(VisualTreeHelper.GetChild(d, i));
                }
            }
            catch (Exception ex) { Log.Write("ícone do cabeçalho: " + ex.Message); }
        }

        /// <summary>O tema mudou: refaz as janelas de extensão que já existem.</summary>
        public static void Refresh()
        {
            bool light = ThemeKit.Light;
            if (light == _light) return;
            _light = light;
            _version++;
            foreach (Window w in Application.Current.Windows)
            {
                if (!IsAddonWindow(w)) continue;
                Frame(w, true);
                if (Proprio(w) is { } trocar) trocar(); else Walk(w);
            }
        }

        static void Walk(DependencyObject root)
        {
            var stack = new Stack<DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                if (d is FrameworkElement sk && Skip.TryGetValue(sk, out _)) continue; // ícone colorido: já vem pronto
                Apply(d);
                int n = 0;
                try { n = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                for (int i = 0; i < n; i++) stack.Push(VisualTreeHelper.GetChild(d, i));
            }
        }

        static void Apply(DependencyObject d)
        {
            var st = States.GetValue(d, _ => new State());
            if (st.Version == _version) return; // já convertido neste tema
            st.Version = _version;
            foreach (var p in Props)
            {
                var src = DependencyPropertyHelper.GetValueSource(d, p);
                if (src.BaseValueSource == BaseValueSource.Default || src.BaseValueSource == BaseValueSource.Inherited) continue;
                if (src.IsExpression && src.BaseValueSource == BaseValueSource.Local) continue; // ligado a outra coisa
                if (d.GetValue(p) is not Brush cur) continue;
                if (!Ours.TryGetValue(cur, out _) && !st.Original.ContainsKey(p)) st.Original[p] = cur;
                Set(d, p, st, src.BaseValueSource == BaseValueSource.Local && !src.IsAnimated);
                if (src.BaseValueSource != BaseValueSource.Local && !st.Watches.Any(x => x.d.DependencyProperty == p)) Watch(d, p, st);
            }
        }

        static void Set(DependencyObject d, DependencyProperty p, State st, bool local)
        {
            if (!st.Original.TryGetValue(p, out var orig)) return;
            var want = _light ? Mapped(orig) : orig;
            if (ReferenceEquals(d.GetValue(p), want)) return;
            if (local) d.SetValue(p, want); else d.SetCurrentValue(p, want);
        }

        // gatilhos (passar o mouse, selecionado) trocam a cor depois: converte a nova também
        static void Watch(DependencyObject d, DependencyProperty p, State st)
        {
            var desc = DependencyPropertyDescriptor.FromProperty(p, d.GetType());
            if (desc == null) return;
            var wr = new WeakReference<DependencyObject>(d);
            EventHandler h = null;
            h = (_, __) =>
            {
                if (!wr.TryGetTarget(out var o) || !_light) return;
                if (o.GetValue(p) is not Brush b || Ours.TryGetValue(b, out _)) return;
                // fora da janela (página guardada) o elemento perde o estilo dele e cai no padrão do WPF, de texto preto: essa cor
                // não é a original. Guardá-la deixava o texto preto depois de voltar ao tema escuro
                if (st.Original.ContainsKey(p) && DependencyPropertyHelper.GetValueSource(o, p).BaseValueSource is BaseValueSource.DefaultStyle or BaseValueSource.Default) return;
                st.Original[p] = b;
                o.SetCurrentValue(p, Mapped(b));
            };
            desc.AddValueChanged(d, h);
            if (!st.HookedUnload && d is FrameworkElement fe && (st.HookedUnload = true))
                fe.Unloaded += (_, __) => { Unwatch(fe); st.Version = 0; }; // saiu da tela: solta (e converte de novo se voltar)
            st.Watches.Add((desc, h));
        }

        static void Unwatch(DependencyObject d)
        {
            if (d == null || !States.TryGetValue(d, out var st) || st.Watches.Count == 0) return;
            foreach (var (desc, h) in st.Watches) desc.RemoveValueChanged(d, h);
            st.Watches.Clear();
        }

        static Brush Mapped(Brush b)
        {
            Brush r;
            switch (b)
            {
                case SolidColorBrush s:
                    r = new SolidColorBrush(Map(s.Color)) { Opacity = s.Opacity };
                    break;
                case GradientBrush g:
                    var c = g.CloneCurrentValue();
                    foreach (var stop in c.GradientStops) stop.Color = Map(stop.Color);
                    r = c;
                    break;
                default:
                    return b; // imagens e desenhos ficam como estão
            }
            r.Freeze();
            Ours.AddOrUpdate(r, null);
            return r;
        }

        static Color Map(Color c)
        {
            lock (Cache)
            {
                if (!Cache.TryGetValue(c, out var m)) Cache[c] = m = ThemeKit.ToLight(c);
                return m;
            }
        }

        // barra e borda do Windows (e o acrílico) no tema certo
        static void Frame(Window w, bool themeChanged = false)
        {
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                if (h == IntPtr.Zero) return;
                var done = Framed.GetValue(w, _ => new System.Runtime.CompilerServices.StrongBox<int>());
                if (done.Value == _version) return; // já repintada neste tema
                if (w.IsVisible) done.Value = _version;
                int dark = _light ? 0 : 1;
                DwmSetWindowAttribute(h, 20, ref dark, 4);
                // o Mica/acrílico só pega o modo novo quando o tipo de fundo é aplicado de novo e a borda é redesenhada
                // (repetir o mesmo valor não faz nada: passa por "sem fundo" e volta)
                if (DwmGetWindowAttribute(h, 38, out int type, 4) == 0 && type > 1)
                {
                    int none = 1;
                    DwmSetWindowAttribute(h, 38, ref none, 4);
                    DwmSetWindowAttribute(h, 38, ref type, 4);
                }
                SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
                // e o DWM só repinta o material quando a janela muda de tamanho: 1 px a mais e de volta
                if (themeChanged && w.IsVisible && w.WindowState == WindowState.Normal && w.SizeToContent == SizeToContent.Manual && w.ResizeMode != ResizeMode.NoResize && GetWindowRect(h, out var r))
                {
                    SetWindowPos(h, IntPtr.Zero, 0, 0, r.R - r.L + 1, r.B - r.T, 0x0002 | 0x0004 | 0x0010);
                    SetWindowPos(h, IntPtr.Zero, 0, 0, r.R - r.L, r.B - r.T, 0x0002 | 0x0004 | 0x0010);
                }
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        /// <summary>
        /// Extensão que já nasce nas cores do tema e troca sozinha: a janela guarda nos recursos dela, com este nome, o que
        /// fazer quando o tema muda. Converter por cima estragaria as cores.
        /// </summary>
        static Action Proprio(Window w) => w.Resources.Contains("Utilo.TemaProprio") ? w.Resources["Utilo.TemaProprio"] as Action : null;

        static bool IsAddonWindow(Window w) => w != null && w.GetType().Assembly != typeof(AddonTheme).Assembly && w.GetType().Name is not ("TrayMenu" or "ScreenToast" or "AlertWindow"); // o menu da bandeja já nasce no tema

        static bool IsAddon(DependencyObject e)
        {
            for (int guard = 0; e != null && guard < 8; guard++)
            {
                var w = e as Window ?? Window.GetWindow(e);
                if (w != null) return IsAddonWindow(w);
                // menus e dicas: a janela de quem abriu
                DependencyObject root = e;
                for (var p = VisualTreeHelper.GetParent(root); p != null; p = VisualTreeHelper.GetParent(root)) root = p;
                var popup = (root as FrameworkElement)?.Parent as Popup;
                if (popup == null) return false;
                e = popup.PlacementTarget ?? (popup.Child as ToolTip)?.PlacementTarget ?? LogicalTreeHelper.GetParent(popup);
                if (e == null && popup.Child is ToolTip tt) e = tt.PlacementTarget;
            }
            return false;
        }
    }
}
