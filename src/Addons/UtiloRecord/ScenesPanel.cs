using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>Uma cena no cartão. As ações dela são botões por cima, e não dentro de outro botão: quem responde ao clique na cena é o <see cref="PainelDeCenas"/>.</summary>
    sealed class ItemDaCena : ContentControl
    {
        public Cena Cena { get; }
        /// <summary>Tudo o que aparece nela. Mudou, ela é refeita.</summary>
        public string Sinal { get; }
        /// <summary>Onde ela está. Vazio: ainda não apareceu.</summary>
        public Rect Lugar { get; set; } = Rect.Empty;
        public TranslateTransform Anda { get; } = new();

        public ItemDaCena(Cena c, string sinal, UIElement dentro)
        {
            (Cena, Sinal, Content) = (c, sinal, dentro); RenderTransform = Anda; Kit.Estilo(this, "ItemDaCena");
            ToolTip = c.Nome; ToolTipOpening += (_, __) => ToolTip = Nomes.DaCena(c);
        }

        /// <summary>Vai de um afastamento até o lugar de verdade.</summary>
        public void Deslizar(double x, double y)
        {
            foreach (var (p, de) in new[] { (TranslateTransform.XProperty, x), (TranslateTransform.YProperty, y) })
                Anda.BeginAnimation(p, new DoubleAnimation(de, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        public void Parar(double x, double y) { Anda.BeginAnimation(TranslateTransform.XProperty, null); Anda.BeginAnimation(TranslateTransform.YProperty, null); (Anda.X, Anda.Y) = (x, y); }
    }

    /// <summary>
    /// As cenas do Modo avançado, em pílulas, grade ou lista. Nada passa da borda: o que não cabe na linha desce para a de baixo. Editando, arrastar uma cena abre lugar entre as
    /// outras, que andam até o lugar novo.
    /// </summary>
    sealed class PainelDeCenas : Panel
    {
        const double Vao = Tokens.Respiro, Pilula = 32, MenorPilula = 104, Linha = 40, MenorCartao = 172, Acao = 26;
        readonly UtiloRecordView _v; readonly DispatcherTimer _beirada = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        List<string> _ordem = new(); string _vista, _atual; bool _edita, _anima; Rect[] _lugares = Array.Empty<Rect>();
        ItemDaCena _apertou, _arrasta; Point _de; Vector _pega;

        public ScrollViewer Rola { get; set; }

        public PainelDeCenas(UtiloRecordView v)
        {
            _v = v; Background = Brushes.Transparent;
            // perto da beirada de cima ou de baixo, a lista anda sozinha para mostrar o resto
            _beirada.Tick += (_, __) =>
            {
                if (_arrasta == null || Rola == null) { _beirada.Stop(); return; }
                double y = Mouse.GetPosition(Rola).Y, h = Rola.ActualHeight, passo = y < 24 ? y - 24 : y > h - 24 ? y - h + 24 : 0; if (passo == 0) return;
                double era = Rola.VerticalOffset; Rola.ScrollToVerticalOffset(era + Math.Clamp(passo / 3, -9, 9)); Rola.UpdateLayout(); if (Rola.VerticalOffset != era) Acompanhar();
            };
        }

        /// <summary>As ações à vista e o arraste ligado.</summary>
        public bool Edita { get => _edita; set { if (_edita == value) return; _edita = value; Largar(false); _anima = true; } }

        public static string Desenho(Cena c) => !c.Tela ? "\uE77B" : c.Cam ? "\uE8B8" : c.Fonte.Tipo switch { "janela" => "\uE737", "regiao" => "\uE7A8", _ => "\uE7F4" };
        static string Resumo(Cena c) => !c.Tela ? "Só a webcam" : Nomes.DaFonte(c.Fonte).Replace(" (principal)", "") + (c.Cam ? " + webcam" : "");

        IEnumerable<ItemDaCena> Itens => Children.Cast<ItemDaCena>();
        ItemDaCena Item(string id) => Itens.FirstOrDefault(i => i.Cena.Id == id);

        // ---------------- montar ----------------

        public void Atualizar()
        {
            var a = Escolhas.A; var cenas = a.Cenas.Where(c => !c.Escondida).ToList(); bool primeira = Children.Count == 0, unica = cenas.Count == 1;
            if (_vista != a.VistaDasCenas)
            {
                // outra vista: tudo muda de tamanho, então ela aparece por inteiro em vez de cada cena voar de um lado para o outro
                bool havia = _vista != null; _vista = a.VistaDasCenas; Largar(false); foreach (var i in Itens) i.Parar(0, 0); _anima = false;
                if (havia) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                InvalidateMeasure();
            }
            foreach (var c in cenas)
            {
                var atalho = Atalhos.De(Atalhos.DaCena(c)); var sinal = string.Join("|", _vista, _edita, unica, c.Nome, Desenho(c), atalho, _vista == "pilulas" ? "" : Resumo(c)); var era = Item(c.Id);
                if (era != null && era.Sinal == sinal && era.Cena == c) continue;
                if (era != null && era == _arrasta) Largar(false);
                var novo = new ItemDaCena(c, sinal, Montar(c, atalho, unica));
                // refeita entre apertar e soltar (o clique guardou o nome que estava sendo escrito): o clique continua valendo
                if (era != null && era == _apertou) _apertou = novo;
                if (era != null) { novo.Lugar = era.Lugar; novo.Parar(era.Anda.X, era.Anda.Y); if (era.Anda.X != 0 || era.Anda.Y != 0) novo.Deslizar(era.Anda.X, era.Anda.Y); Children.Remove(era); } else if (!primeira) { _anima = true; Aparecer(novo); }
                Children.Add(novo); InvalidateMeasure();
            }
            foreach (var i in Itens.Where(i => !cenas.Contains(i.Cena)).ToList()) { if (i == (_arrasta ?? _apertou)) Largar(false); Children.Remove(i); _anima = true; InvalidateMeasure(); }
            if (_arrasta == null)
            {
                var ordem = cenas.Select(c => c.Id).ToList(); if (!ordem.SequenceEqual(_ordem)) { _ordem = ordem; _anima |= !primeira; InvalidateMeasure(); }
            }
            foreach (var i in Itens) i.Tag = i.Cena.Id == a.CenaAtual ? "on" : null;
            if (_atual == a.CenaAtual) return;
            _atual = a.CenaAtual; if (!primeira && Item(_atual) is { } esta) Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (_arrasta == null) esta.BringIntoView(); });
        }

        static void Aparecer(UIElement x) => x.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Tokens.TrocaDePagina)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

        UIElement Montar(Cena c, string atalho, bool unica)
        {
            var g = Kit.Glifo(Desenho(c), _vista == "grade" ? 16 : 14); g.FontWeight = FontWeights.Normal;
            var nome = new TextBlock { Text = c.Nome, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var acoes = _edita || _vista == "lista" ? Acoes(c, unica) : null;
            if (_vista == "pilulas")
            {
                g.Margin = new Thickness(0, 0, 8, 0); nome.FontSize = 12; var p = Kit.Colunas("Auto", "*"); p.Children.Add(g); p.Children.Add(Kit.Em(nome, 1)); p.VerticalAlignment = VerticalAlignment.Center;
                if (acoes == null) { p.HorizontalAlignment = HorizontalAlignment.Center; p.Margin = new Thickness(12, 0, 14, 0); return p; }
                var e = Kit.Colunas("*", "Auto"); p.Margin = new Thickness(12, 0, 6, 0); acoes.Margin = new Thickness(0, 0, 3, 0); e.Children.Add(p); e.Children.Add(Kit.Em(acoes, 1)); return e;
            }
            var sub = Peca.Fraco(Resumo(c)); sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis; sub.VerticalAlignment = VerticalAlignment.Center;
            if (_vista == "grade")
            {
                var quadro = Cores.Pintar(new Border { Width = 34, Height = 34, CornerRadius = Tokens.Raio, Child = g, Margin = new Thickness(0, 0, 10, 0) }, Border.BackgroundProperty, Tokens.Cartao);
                nome.FontSize = 12.5; sub.FontSize = 11; var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { nome, sub } };
                var k = Kit.Colunas("Auto", "*"); k.Margin = new Thickness(11, 11, 11, 11); k.Children.Add(quadro); k.Children.Add(Kit.Em(t, 1)); if (acoes == null) return k;
                k.VerticalAlignment = VerticalAlignment.Top; acoes.HorizontalAlignment = HorizontalAlignment.Right; acoes.VerticalAlignment = VerticalAlignment.Bottom; acoes.Margin = new Thickness(0, 0, 5, 5);
                return new Grid { Children = { k, acoes } };
            }
            g.Margin = new Thickness(12, 0, 10, 0); nome.FontSize = 12.5; sub.Margin = new Thickness(12, 0, 12, 0);
            var l = Kit.Colunas("Auto", "Auto", "*", "Auto", "Auto"); l.Children.Add(g); l.Children.Add(Kit.Em(nome, 1)); l.Children.Add(Kit.Em(sub, 2));
            if (atalho != null) { var x = Peca.Fraco(Atalhos.Texto(atalho)); x.VerticalAlignment = VerticalAlignment.Center; x.Margin = new Thickness(0, 0, 10, 0); l.Children.Add(Kit.Em(x, 3)); }
            acoes.Margin = new Thickness(0, 0, 6, 0); l.Children.Add(Kit.Em(acoes, 4)); return l;
        }

        StackPanel Acoes(Cena c, bool unica)
        {
            Button Um(string estilo, string glifo, string dica, Action faz) { var b = Kit.Botao(estilo, Kit.Glifo(glifo, 12), dica, faz); b.Width = b.Height = Acao; return b; }
            var x = Um("BotaoPerigo", Icone.Lixeira, unica ? "É preciso ter pelo menos uma cena" : "Excluir", () => _v.ExcluirCena(c)); x.IsEnabled = !unica; x.Opacity = unica ? 0.4 : 1; ToolTipService.SetShowOnDisabled(x, true);
            var f = Kit.Fila(Um("BotaoIcone", Icone.Lapis, "Editar", () => _v.EditarCena(c)), Um("BotaoIcone", Icone.Copiar, "Duplicar", () => Cenas.Duplicar(c)), x); f.VerticalAlignment = VerticalAlignment.Center; return f;
        }

        // ---------------- lugares ----------------

        Rect[] Lugares(double w, int n)
        {
            double cw, ch; int colunas;
            if (_vista == "lista") (cw, ch, colunas) = (w, Linha, 1);
            else if (_vista == "grade")
            {
                // poucas cenas: os cartões crescem até encher a linha
                colunas = Math.Max(1, Math.Min((int)((w + Vao) / (MenorCartao + Vao)), Math.Max(3, n))); cw = Math.Floor((w - (colunas - 1) * Vao) / colunas); ch = _edita ? 88 : 58;
            }
            else
            {
                // todas da largura do nome mais comprido
                double maior = MenorPilula; foreach (var i in Itens) { i.Measure(new Size(double.PositiveInfinity, Pilula)); maior = Math.Max(maior, Math.Ceiling(i.DesiredSize.Width) + 2); }
                cw = Math.Min(maior, w); ch = Pilula; colunas = Math.Max(1, (int)((w + Vao) / (cw + Vao)));
            }
            double gap = _vista == "lista" ? Vao / 2 : Vao; var r = new Rect[n];
            for (int i = 0; i < n; i++) r[i] = new Rect(i % colunas * (cw + Vao), i / colunas * (ch + gap), cw, ch);
            return r;
        }

        protected override Size MeasureOverride(Size s)
        {
            double w = double.IsInfinity(s.Width) ? 600 : s.Width; _lugares = Lugares(w, _ordem.Count); if (_lugares.Length == 0) return default;
            foreach (var i in Itens) i.Measure(_lugares[0].Size);
            return new Size(w, _lugares[^1].Bottom);
        }

        protected override Size ArrangeOverride(Size s)
        {
            for (int n = 0; n < _ordem.Count && n < _lugares.Length; n++)
            {
                if (Item(_ordem[n]) is not { } i) continue;
                var r = _lugares[n]; var era = i.Lugar; i.Arrange(r); i.Lugar = r;
                if (i == _arrasta) Acompanhar(false); else if (_anima && !era.IsEmpty && era.TopLeft != r.TopLeft) i.Deslizar(era.X + i.Anda.X - r.X, era.Y + i.Anda.Y - r.Y);
            }
            _anima = false; return s;
        }

        // ---------------- mouse ----------------

        ItemDaCena Sob(object o)
        {
            for (var d = o as DependencyObject; d != null && d != this; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d)) if (d is ItemDaCena i) return i;
            return null;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (Sob(e.OriginalSource) is not { } i) return;
            e.Handled = true; _apertou = i; _de = e.GetPosition(this); _pega = _de - i.Lugar.TopLeft; CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_apertou == null) return;
            if (_arrasta == null)
            {
                if (!_edita || _ordem.Count < 2 || (e.GetPosition(this) - _de).Length < 4) return;
                _arrasta = _apertou; SetZIndex(_arrasta, 1); _arrasta.Opacity = 0.9; _beirada.Start();
            }
            Acompanhar();
        }

        /// <summary>A cena arrastada segue o mouse, e as outras abrem o lugar mais perto dela.</summary>
        void Acompanhar(bool troca = true)
        {
            var i = _arrasta; var p = Mouse.GetPosition(this) - _pega;
            // só anda dentro do cartão: de lado, nunca passa da borda
            p = new Point(Math.Clamp(p.X, 0, Math.Max(0, ActualWidth - i.Lugar.Width)), Math.Clamp(p.Y, -6, Math.Max(0, ActualHeight - i.Lugar.Height) + 6)); i.Parar(p.X - i.Lugar.X, p.Y - i.Lugar.Y);
            if (!troca) return;
            int era = _ordem.IndexOf(i.Cena.Id), perto = era; double menor = double.MaxValue;
            for (int n = 0; n < _lugares.Length; n++) { double d = (_lugares[n].TopLeft - p).LengthSquared; if (d < menor) (menor, perto) = (d, n); }
            if (perto == era) return;
            _ordem.RemoveAt(era); _ordem.Insert(perto, i.Cena.Id); _anima = true; InvalidateArrange();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_apertou is not { } i) return;
            // o painel prende o mouse, e com ele preso nenhum filho tem IsMouseOver: o clique é conferido pelo lugar do ponteiro
            e.Handled = true; bool clicou = _arrasta == null && new Rect(i.RenderSize).Contains(e.GetPosition(i)); Largar(true); if (clicou) _v.IrParaCena(i.Cena);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); Largar(false); }

        /// <summary>O fim do arraste. Falso: tudo volta para onde estava.</summary>
        void Largar(bool guarda)
        {
            var i = _arrasta; if (_apertou == null && i == null) return;
            _apertou = _arrasta = null; _beirada.Stop(); if (IsMouseCaptured) ReleaseMouseCapture(); if (i == null) return;
            SetZIndex(i, 0); i.Opacity = 1; var antes = Escolhas.A.Cenas.Where(c => !c.Escondida).Select(c => c.Id).ToList(); _anima = true;
            if (guarda && !antes.SequenceEqual(_ordem)) { i.Deslizar(i.Anda.X, i.Anda.Y); Cenas.Ordenar(_ordem); }
            else if (antes.SequenceEqual(_ordem)) i.Deslizar(i.Anda.X, i.Anda.Y);
            else { _ordem = antes; InvalidateMeasure(); }
        }

        /// <summary>Esc no meio do arraste.</summary>
        public bool Cancelar() { if (_arrasta == null) return false; Largar(false); return true; }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            if (Sob(e.OriginalSource) is not { Cena: { } c } i) return;
            e.Handled = true;
            MenuDeContexto.Abrir(i, new MenuDeContexto.Item[] { new(Icone.Lapis, "Editar", () => _v.EditarCena(c)), new(Icone.Copiar, "Duplicar", () => Cenas.Duplicar(c)), new(Icone.Lixeira, "Excluir", () => _v.ExcluirCena(c), _ordem.Count > 1, true) });
        }
    }
}
