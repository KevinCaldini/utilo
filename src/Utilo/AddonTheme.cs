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
            public readonly Dictionary<DependencyProperty, Brush> Original = new();
            public readonly List<(DependencyPropertyDescriptor d, EventHandler h)> Watches = new();
        }

        static readonly ConditionalWeakTable<DependencyObject, State> States = new();
        static readonly ConditionalWeakTable<Brush, object> Ours = new();
        static readonly Dictionary<Color, Color> Cache = new();
        static bool _light;

        public static void Install()
        {
            _light = ThemeKit.Light;
            EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) => OnLoaded(s as FrameworkElement)), true);
            EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.UnloadedEvent, new RoutedEventHandler((s, e) => Unwatch(s as DependencyObject)), true);
        }

        /// <summary>O tema mudou: refaz as janelas de extensão que já existem.</summary>
        public static void Refresh()
        {
            bool light = ThemeKit.Light;
            if (light == _light) return;
            _light = light;
            foreach (Window w in Application.Current.Windows)
            {
                if (!IsAddonWindow(w)) continue;
                Frame(w);
                Walk(w);
            }
        }

        static void OnLoaded(FrameworkElement e)
        {
            if (e == null) return;
            bool tracked = States.TryGetValue(e, out _);
            if (!_light && !tracked) return; // escuro e nunca mexido: nada a fazer (caminho comum)
            if (!IsAddon(e)) return;
            if (e is Window w) Frame(w);
            Apply(e); // o Loaded chega em cada elemento da árvore (inclusive os dos modelos), um por um
        }

        static void Walk(DependencyObject root)
        {
            var stack = new Stack<DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                Apply(d);
                int n = 0;
                try { n = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0; } catch { }
                for (int i = 0; i < n; i++) stack.Push(VisualTreeHelper.GetChild(d, i));
            }
        }

        static void Apply(DependencyObject d)
        {
            var st = States.GetValue(d, _ => new State());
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
                st.Original[p] = b;
                o.SetCurrentValue(p, Mapped(b));
            };
            desc.AddValueChanged(d, h);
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
        static void Frame(Window w)
        {
            try { var h = new WindowInteropHelper(w).Handle; if (h != IntPtr.Zero) ThemeKit.ApplyFrame(h); } catch { }
        }

        static bool IsAddonWindow(Window w) => w != null && w.GetType().Assembly != typeof(AddonTheme).Assembly && w.GetType().Name != "TrayMenu"; // o menu da bandeja já nasce no tema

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
