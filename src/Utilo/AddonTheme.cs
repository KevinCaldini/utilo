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
    ///
    /// Cada extensão pode ter um tema diferente do Utilo (<see cref="ThemeKit.Choice"/>): o que vale para cada janela é a <see cref="Pele"/>
    /// da extensão dela.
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

        /// <summary>O tema de uma extensão agora. A versão sobe a cada troca: elemento com outra versão ainda não foi refeito.</summary>
        sealed class Pele { public bool Claro; public int Versao = 1; }

        sealed class State
        {
            public Pele Pele;
            public int Version;
            public bool HookedUnload;
            public readonly Dictionary<DependencyProperty, Brush> Original = new();
            public readonly List<(DependencyPropertyDescriptor d, EventHandler h)> Watches = new();
        }

        static readonly ConditionalWeakTable<DependencyObject, State> States = new();
        static readonly ConditionalWeakTable<Brush, object> Ours = new();
        static readonly Dictionary<Color, Color> Cache = new();
        static readonly Dictionary<string, Pele> Peles = new();

        static Pele Da(string dona)
        {
            if (!Peles.TryGetValue(dona, out var p)) Peles[dona] = p = new Pele { Claro = ThemeKit.Claro(ThemeKit.De(dona)) };
            return p;
        }

        /// <summary>A do próprio Utilo: também das opções de extensão mostradas dentro dele.</summary>
        static Pele Geral => Da(ThemeKit.Dona);

        /// <summary>A de uma janela, pela extensão dela. Janela sem classe própria (new Window) diz de quem é no recurso "Utilo.Dona", ou vale a da janela dona.</summary>
        static Pele Da(Window w)
        {
            for (var x = w; x != null; x = x.Owner)
            {
                if (x.GetType() != typeof(Window)) return Da(x.GetType().Assembly.GetName().Name);
                if (x.Resources["Utilo.Dona"] is string dona) return Da(dona);
            }
            return Geral;
        }

        static readonly ConditionalWeakTable<Window, object> Attached = new();
        static readonly ConditionalWeakTable<Window, System.Runtime.CompilerServices.StrongBox<int>> Framed = new();

        // O WPF só manda o evento Loaded para os elementos que têm alguém ouvindo, então não dá para pegar elemento
        // por elemento. Cada janela de extensão é varrida inteira quando aparece e de novo (no fundo da fila)
        // quando o conteúdo muda, convertendo só o que ainda não foi convertido no tema atual.
        public static void Install()
        {
            Hover.Converter(NoHover);
            MenuDeContexto.Tema = w => w == null || !IsAddonWindow(w) ? Geral.Claro : Da(w).Claro;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) => { Attach(s as Window); if (s is Window { } w && w.GetType().Name == "AlertWindow") HeadIcons(w); }), true); // o aviso do lembrete cuida do próprio tema, mas o ícone é o da Loja
            var scan = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            scan.Tick += (_, __) => { foreach (Window w in Application.Current.Windows) Attach(w); };
            scan.Start();
            Ouvinte.LayoutUpdated += (_, __) => MudouLayout();
            Rolagem.AoParar(Depois);
        }

        static void Attach(Window w)
        {
            if (!IsAddonWindow(w) || Attached.TryGetValue(w, out _)) return;
            Attached.Add(w, null);
            Contornos(w, Da(w));        // também nas que cuidam das próprias cores: o risco de fora é da moldura, não da tela delas
            w.SourceInitialized += (_, __) => Frame(w);
            w.IsVisibleChanged += (_, __) => { if (w.IsVisible) { Frame(w); Varrer(w); Depois(); } };   // o que mudou nela escondida, já no tema antes do primeiro quadro
            Frame(w);
            Depois();
        }

        // O WPF avisa de cada layout a todos os que ouvem, de qualquer janela. Ouvir por janela fazia cada quadro da rolagem de uma lista varrer todos os
        // painéis já abertos desde o início, também os escondidos: quanto mais se usava o Utilo, mais ela engasgava. Agora ouve um só, por todas.
        static readonly FrameworkElement Ouvinte = new();
        static bool _marcado;
        static readonly HashSet<Action> Partes = new();     // as opções de extensões mostradas agora dentro do Utilo (Parte)

        static void MudouLayout()
        {
            Popups(false);
            // rolando, nada de novo aparece na página: a varredura espera ela parar (Rolagem.AoParar). Lista virtualizada cria linhas no caminho,
            // e só elas são convertidas, já neste layout (antes a linha nova passava um quadro na cor do outro tema)
            if (Rolagem.Atual is not { } sv) { Depois(); return; }
            if (sv.CanContentScroll && States.TryGetValue(sv, out var st) && st.Pele != null && st.Version != 0) Walk(sv, st.Pele);
        }

        /// <summary>Varre as janelas de extensão que estão à vista, no fundo da fila e uma vez só por mais avisos que cheguem.</summary>
        static void Depois()
        {
            if (_marcado) return;
            _marcado = true;
            Ouvinte.Dispatcher.BeginInvoke(new Action(() =>
            {
                _marcado = false;
                if (Rolagem.Atual != null) return;  // começou a rolar neste meio-tempo: quando parar, passa de novo
                foreach (Window w in Application.Current.Windows) if (w.IsVisible && Attached.TryGetValue(w, out _)) Varrer(w);
                foreach (var parte in Partes.ToArray()) parte();
                Popups(true);
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        static void Varrer(Window w)
        {
            HeadIcons(w);
            if (Proprio(w) != null) return;
            if (Da(w) is var pele && (pele.Claro || States.TryGetValue(w, out _))) Walk(w, pele);
        }

        /// <summary>
        /// As opções de uma extensão mostradas dentro de uma janela do Utilo (Clima, Tela de Descanso, Scroll Suave): também são desenhadas nas
        /// cores escuras, e a varredura das janelas de extensão não passa por elas (no tema claro ficava texto branco no fundo branco).
        /// </summary>
        public static void Parte(FrameworkElement el)
        {
            void Passar() { if (el.IsVisible && (Geral.Claro || States.TryGetValue(el, out _))) Walk(el, Geral); }
            Action passar = Passar;
            el.Loaded += (_, __) => { Passar(); Partes.Add(passar); };
            el.Unloaded += (_, __) => Partes.Remove(passar);
        }

        static readonly ConditionalWeakTable<FrameworkElement, object> Swapped = new();
        static readonly ConditionalWeakTable<FrameworkElement, object> Skip = new();
        static readonly ConditionalWeakTable<Window, FrameworkElement> Found = new(); // o HeadIcon já trocado de cada janela

        static readonly ConditionalWeakTable<Window, object> SemIcone = new();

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
                        icon.IsHitTestVisible = addon.Id == "clima"; // a nuvem balança com o mouse em cima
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
                // painel sem lugar para o ícone da Loja: é esquecimento (PanelWindow.IconeDaLoja)
                if (w is { IsVisible: true } && w.GetType().Name == "PanelWindow" && !SemIcone.TryGetValue(w, out _)) { SemIcone.Add(w, null); Log.Write("ícone do cabeçalho: o painel de " + addon.Id + " não tem HeadIcon"); }
            }
            catch (Exception ex) { Log.Write("ícone do cabeçalho: " + ex.Message); }
        }

        /// <summary>O tema do Utilo, do Windows ou de alguma extensão mudou: refaz as janelas que já existem e trocaram de tema.</summary>
        public static void Refresh()
        {
            var mudou = new HashSet<Pele>();
            foreach (var (dona, p) in Peles)
            {
                bool claro = ThemeKit.Claro(ThemeKit.De(dona));
                if (claro == p.Claro) continue;
                p.Claro = claro; p.Versao++;
                mudou.Add(p);
            }
            if (mudou.Count == 0) return;
            foreach (Window w in Application.Current.Windows)
            {
                if (!IsAddonWindow(w)) continue;
                var p = Da(w);
                var trocar = Proprio(w);
                Contornos(w, p);        // também quando só o do Utilo mudou: ela pode ter ficado diferente dele
                if (!mudou.Contains(p)) continue;
                Frame(w, true);
                if (trocar != null) trocar(); else Walk(w, p);
            }
            Popups(true);       // a lista ou a janelinha aberta (a do próprio seletor, por exemplo) troca junto
        }

        static readonly ConditionalWeakTable<FrameworkElement, ResourceDictionary> Contornadas = new();

        /// <summary>As bordas centrais (Bordas) moram nos recursos do programa, no tema do Utilo. Janela ou lista num tema diferente leva as dela junto.</summary>
        static void Contornos(FrameworkElement e, Pele p)
        {
            bool tem = Contornadas.TryGetValue(e, out var d), precisa = p.Claro != Geral.Claro;
            if (tem == precisa) return;     // são só dois temas: se já levava as dela, continuam certas
            if (tem) { e.Resources.MergedDictionaries.Remove(d); Contornadas.Remove(e); return; }
            Contornadas.Add(e, d = Bordas.DoTema(p.Claro));
            e.Resources.MergedDictionaries.Add(d);
        }

        static void Walk(DependencyObject root, Pele pele)
        {
            var stack = new Stack<DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                // ícone colorido: já vem pronto. "cor-fixa": a cor é o assunto (amostra), não a pele da tela
                if (d is FrameworkElement sk && (sk.Tag is "cor-fixa" || Skip.TryGetValue(sk, out _))) continue;
                Apply(d, pele);
                int n = 0;
                try { n = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0; } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
                for (int i = 0; i < n; i++) stack.Push(VisualTreeHelper.GetChild(d, i));
            }
        }

        static void Apply(DependencyObject d, Pele pele)
        {
            var st = States.GetValue(d, _ => new State());
            if (st.Pele == pele && st.Version == pele.Versao) return; // já convertido neste tema
            st.Pele = pele; st.Version = pele.Versao;
            foreach (var p in Props)
            {
                var src = DependencyPropertyHelper.GetValueSource(d, p);
                if (src.BaseValueSource == BaseValueSource.Default || src.BaseValueSource == BaseValueSource.Inherited) continue;
                if (src.IsExpression && src.BaseValueSource == BaseValueSource.Local) continue; // ligado a outra coisa
                if (Hover.Fonte(d.GetValue(p) as Brush) is not { } cur) continue;
                bool pronta = ThemeKit.EhFixa(cur);    // cor que não se converte ou borda central (Bordas), que já é a do tema
                // a cor de agora, se não é uma das convertidas: a guardada pode ser de outro estado (a aba era a escolhida e deixou de ser)
                if (pronta) st.Original.Remove(p);
                else if (!Ours.TryGetValue(cur, out _) && (!st.Original.ContainsKey(p) || src.BaseValueSource != BaseValueSource.DefaultStyle)) st.Original[p] = cur;
                if (!pronta) Set(d, p, st, src.BaseValueSource == BaseValueSource.Local && !src.IsAnimated);
                if (src.BaseValueSource != BaseValueSource.Local && !st.Watches.Any(x => x.d.DependencyProperty == p)) Watch(d, p, st);
            }
        }

        static void Set(DependencyObject d, DependencyProperty p, State st, bool local)
        {
            if (!st.Original.TryGetValue(p, out var orig)) return;
            var want = st.Pele.Claro ? Mapped(orig) : orig;
            if (ReferenceEquals(Hover.Fonte(d.GetValue(p) as Brush), want)) return;
            if (local) d.SetValue(p, want); else d.SetCurrentValue(p, want);
        }

        // o hover feito no código (Hover.Fundo) pede sempre a cor do tema escuro. Janela com tema próprio não tem estado: fica como veio
        static SolidColorBrush NoHover(DependencyObject d, DependencyProperty p, SolidColorBrush b)
        {
            if (Ours.TryGetValue(b, out _) || !States.TryGetValue(d, out var st) || st.Version == 0) return b;
            if (ThemeKit.EhFixa(b)) { st.Original.Remove(p); return b; }
            st.Original[p] = b;
            return st.Pele.Claro ? (SolidColorBrush)Mapped(b) : b;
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
                if (!wr.TryGetTarget(out var o) || !st.Pele.Claro) return;
                if (Hover.Fonte(o.GetValue(p) as Brush) is not { } b || Ours.TryGetValue(b, out _)) return;
                if (ThemeKit.EhFixa(b)) { st.Original.Remove(p); return; }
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
            if (ThemeKit.EhFixa(b)) return b;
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
                var pele = Da(w);
                if (done.Value == pele.Versao) return; // já repintada neste tema
                if (w.IsVisible) done.Value = pele.Versao;
                int dark = pele.Claro ? 0 : 1;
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

        static bool IsAddonWindow(Window w) => w is FlyoutWindow || w != null && w.GetType().Assembly != typeof(AddonTheme).Assembly && w.GetType().Name is not ("TrayMenu" or "ScreenToast" or "AlertWindow"); // o menu da bandeja já nasce no tema

        // listas, calendários e dicas abertos por uma janela de extensão: cada um é uma árvore à parte, que a varredura da janela não alcança
        // (a lista ficava escura com o texto do tema claro, preto no preto). Convertidos antes do primeiro quadro
        static void Popups(bool todos)
        {
            foreach (PresentationSource fonte in PresentationSource.CurrentSources)
            {
                if (fonte.RootVisual is not FrameworkElement { Parent: Popup { Child: { } filho } popup }) continue;
                bool antigo = States.TryGetValue(filho, out var st);
                if (!antigo && Peles.Values.All(x => !x.Claro) || !todos && antigo && st.Version == st.Pele.Versao) continue;
                var w = Dona(popup, filho);
                if (!IsAddonWindow(w)) continue;
                var pele = Da(w);
                bool proprio = Proprio(w) != null;
                if (filho is ToolTip dica) Vestir(dica, pele, proprio);
                if (proprio) continue;
                if (filho is FrameworkElement fe) Contornos(fe, pele);
                if (pele.Claro || antigo) Walk(filho, pele);
            }
        }

        static readonly Dictionary<bool, Style> Dicas = new();

        /// <summary>
        /// O desenho da dica vem dos recursos do programa, já no tema do Utilo. A de uma janela de extensão usa o do escuro, que a varredura converte
        /// junto com o texto dela, ou o do tema da janela, se ela cuida das próprias cores.
        /// </summary>
        static void Vestir(ToolTip dica, Pele pele, bool proprio)
        {
            bool claro = proprio && pele.Claro;
            if (!Dicas.TryGetValue(claro, out var estilo))
                Dicas[claro] = estilo = ThemeKit.Load(typeof(App).Assembly, "HubTheme.xaml.txt", claro)?[typeof(ToolTip)] as Style;
            if (estilo == null || dica.Style == estilo || dica.ReadLocalValue(FrameworkElement.StyleProperty) is Style s && !Dicas.ContainsValue(s)) return;
            dica.Style = estilo;
            dica.ApplyTemplate();
        }

        static Window Dona(Popup popup, UIElement filho)
        {
            DependencyObject e = popup;
            for (int guard = 0; e != null && guard < 64; guard++)
            {
                if (e is Window w || (w = Window.GetWindow(e)) != null) return w;
                e = e is Popup p ? p.PlacementTarget ?? (filho as ToolTip)?.PlacementTarget ?? LogicalTreeHelper.GetParent(p)
                    : (e is Visual ? VisualTreeHelper.GetParent(e) : null) ?? LogicalTreeHelper.GetParent(e);
            }
            return null;
        }
    }
}
