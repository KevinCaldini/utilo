using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>A aba Modo Personalizado: uma etapa atrás da outra numa linha do tempo, cada uma com efeito, cores e tempos próprios.</summary>
    sealed class SequencePanel : Grid
    {
        const double Curto = 200, Longo = 60000;
        static readonly int[] Passos = [0, 50, 100, 250, 500];

        readonly WorkspacePage _p;
        readonly SequenceTimeline _linha = new();
        readonly TextBlock _total = Kit.Fixos(Peca.Fraco());
        readonly StackPanel _etapas = new() { Margin = new Thickness(-6, 0, -6, 0) };
        readonly Button _mais, _tipo;
        readonly TextBlock _titulo = Peca.Titulo(""), _nomeDoTipo = new() { VerticalAlignment = VerticalAlignment.Center };
        readonly ColorSlots _cores = new();
        readonly Slider _duracao, _ciclo, _brilho; readonly FrameworkElement _caixaDaDuracao, _caixaDoCiclo, _caixaDoBrilho;
        readonly Border _passos;
        readonly StackPanel _movel = new();     // o que só um efeito que anda tem
        readonly CheckBox _repetir, _suavizar;
        int _qual;

        public SequencePanel(WorkspacePage p)
        {
            _p = p;
            var topo = Kit.Colunas("*", "Auto"); topo.Children.Add(Peca.Titulo("Linha do tempo")); topo.Children.Add(Kit.Em(_total, 1));
            _linha.Escolheu += i => { _qual = i; Marcar(); };
            _mais = Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Mais, "Adicionar etapa", 11), null, Mais); _mais.Margin = new Thickness(0, 8, 0, 0);
            Peca.Interruptor("Repetir", true, s => _p.Mudar(l => l.Repetir = s), out var r1); Peca.Interruptor("Passar de uma etapa à outra sem corte", true, s => _p.Mudar(l => l.Suavizar = s), out var r2);
            _repetir = (CheckBox)((Grid)r1).Children[1]; _suavizar = (CheckBox)((Grid)r2).Children[1];
            _etapas.Margin = new Thickness(-6, 8, -6, 0); r1.Margin = new Thickness(0, 8, 0, 0);
            var sequencia = Peca.Cartao(topo, _linha, _etapas, _mais, r1, r2);

            var setinha = Kit.Glifo(Icone.Baixo, 9); setinha.Margin = new Thickness(8, 1, 0, 0);
            var dentro = Kit.Colunas("*", "Auto"); dentro.Children.Add(_nomeDoTipo); dentro.Children.Add(Kit.Em(setinha, 1));
            _tipo = Kit.Estilo(new Button { Content = dentro, HorizontalContentAlignment = HorizontalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch, Height = 32 }, "Pill"); _tipo.Click += (_, __) => Tipos();
            _cores.Margin = new Thickness(0, 12, 0, 0); _cores.Mudou += c => { Etapa(e => e.Cores = c); _linha.Refazer(); Linhas(); };
            _duracao = Peca.Barra("Duração da etapa", 0, 100, v => { Etapa(e => e.Duracao = Ms(v)); Tempos(); }, out _caixaDaDuracao, v => Tempo(Ms(v))); _caixaDaDuracao.Margin = new Thickness(0, 12, 0, 0);
            _ciclo = Peca.Barra("Duração de uma volta do efeito", 0, 100, v => Etapa(e => e.Ciclo = Math.Min(60000, Ms(v))), out _caixaDoCiclo, v => Tempo(Ms(v))); _caixaDoCiclo.Margin = new Thickness(0, 10, 0, 0);
            _passos = Peca.Partes<int>("Passo", 5, v => Etapa(e => e.Passo = v), Array.ConvertAll(Passos, v => (v, v == 0 ? "Liso" : v.ToString(), (Func<RadioButton, RadioButton>)null)));
            var nome = new TextBlock { Text = "Passo da animação (ms)", FontSize = 12.5, Margin = new Thickness(0, 10, 0, 6) };
            _movel.Children.Add(_caixaDoCiclo); _movel.Children.Add(nome); _movel.Children.Add(_passos);
            var etapa = Peca.Cartao(_titulo, _tipo, _cores, _caixaDaDuracao, _movel);

            _brilho = Peca.Barra("Brilho", 0, 100, v => _p.Mudar(l => l.Brilho = (int)Math.Round(v)), out _caixaDoBrilho, v => Math.Round(v) + "%");
            var pagina = new StackPanel { Margin = new Thickness(Tokens.Respiro) }; RecorteArredondado.SetEmCima(pagina, true);
            pagina.Children.Add(sequencia); pagina.Children.Add(etapa); pagina.Children.Add(Peca.Cartao(_caixaDoBrilho));
            Children.Add(Peca.Rolagem(pagina));
        }

        // ---------------- tempos ----------------

        static int Ms(double v) { double ms = Curto * Math.Pow(Longo / Curto, v / 100); return (int)(ms < 1000 ? Math.Round(ms / 50) * 50 : ms < 10000 ? Math.Round(ms / 100) * 100 : Math.Round(ms / 1000) * 1000); }
        static double Barra(int ms) => Math.Clamp(Math.Log(ms / Curto) / Math.Log(Longo / Curto) * 100, 0, 100);
        public static string Tempo(int ms) => ms < 1000 ? ms + " ms" : ms < 60000 ? (ms / 1000.0).ToString("0.#") + " s" : $"{ms / 60000}:{ms / 1000 % 60:00} min";

        // ---------------- o exemplo ----------------

        static Etapa Nova(Movimento m, int duracao, int ciclo) => new() { Movimento = m, Cores = [.. RgbPresets.Etapas.First(e => e.Movimento == m).Cores], Duracao = duracao, Ciclo = ciclo };
        public static List<Etapa> Exemplo() => [Nova(Movimento.Fixa, 3000, 2000), Nova(Movimento.ArcoIris, 6000, 3000), Nova(Movimento.Piscar, 2000, 500)];
        public static bool EhExemplo(Luz l) => JsonSerializer.Serialize(l.Etapas) == JsonSerializer.Serialize(Exemplo());

        // ---------------- mudar ----------------

        List<Etapa> Todas => _p.Luz.Etapas;
        void Etapa(Action<Etapa> faz) => _p.Mudar(l => { if (_qual < l.Etapas.Count) faz(l.Etapas[_qual]); });

        void Mais()
        {
            if (Todas.Count >= Luz.MaximoDeEtapas) return;
            // cada etapa nova é de um tipo diferente da última
            var ultima = Todas.Count > 0 ? Array.FindIndex(RgbPresets.Etapas, e => e.Movimento == Todas[^1].Movimento) : -1;
            _p.Mudar(l => l.Etapas.Add(Nova(RgbPresets.Etapas[(ultima + 1) % RgbPresets.Etapas.Length].Movimento, 4000, 2000)));
            _qual = Todas.Count - 1; Montar();
        }

        void Mover(int d) { int de = _qual, ate = de + d; if (ate < 0 || ate >= Todas.Count) return; _p.Mudar(l => (l.Etapas[de], l.Etapas[ate]) = (l.Etapas[ate], l.Etapas[de])); _qual = ate; Montar(); }
        void Duplicar() { if (Todas.Count >= Luz.MaximoDeEtapas) return; _p.Mudar(l => l.Etapas.Insert(_qual + 1, l.Etapas[_qual].Copia())); _qual++; Montar(); }
        void Excluir() { if (Todas.Count < 2) return; _p.Mudar(l => l.Etapas.RemoveAt(_qual)); _qual = Math.Min(_qual, Todas.Count - 1); Montar(); }

        void Tipos() => Suspensa.Abrir(_tipo, _tipo.ActualWidth, s =>
        {
            foreach (var (m, nome, cores) in RgbPresets.Etapas)
                s.Item(nome, Todas[_qual].Movimento == m, () => { Etapa(e => { e.Movimento = m; e.Cores = [.. cores]; }); Montar(); });
        });

        // ---------------- mostrar ----------------

        public void Montar()
        {
            _qual = Math.Clamp(_qual, 0, Math.Max(0, Todas.Count - 1));
            var l = _p.Luz; _repetir.IsChecked = l.Repetir; _suavizar.IsChecked = l.Suavizar; Peca.Por(_brilho, l.Brilho);
            _mais.IsEnabled = Todas.Count < Luz.MaximoDeEtapas;
            Marcar();
        }

        void Tempos() { _total.Text = "Total: " + Tempo(Todas.Sum(e => e.Duracao)); _linha.Refazer(); Linhas(); }

        void Marcar()
        {
            _linha.Mostrar(_p.Luz, _qual); Tempos();
            if (Todas.Count == 0) return;
            var e = Todas[_qual];
            _titulo.Text = $"Etapa {_qual + 1}"; _nomeDoTipo.Text = RgbPresets.NomeDaEtapa(e.Movimento);
            _cores.Mostrar(e.Cores, e.Movimento == Movimento.Fixa ? 1 : Luz.MaximoDeCores);
            Peca.Por(_duracao, Barra(e.Duracao)); Peca.Por(_ciclo, Barra(e.Ciclo)); Peca.Marcar(_passos, e.Passo);
            _movel.Visibility = Peca.Se(e.Movimento != Movimento.Fixa);
        }

        void Linhas()
        {
            _etapas.Children.Clear();
            for (int i = 0; i < Todas.Count; i++)
            {
                int qual = i; var e = Todas[i]; bool sim = i == _qual;
                var g = Kit.Colunas("18", "*", "Auto");
                g.Children.Add(Peca.Fraco((i + 1).ToString()));
                var nome = new TextBlock { Text = RgbPresets.NomeDaEtapa(e.Movimento), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                g.Children.Add(Kit.Em(nome, 1));
                var fim = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var tempo = Kit.Fixos(Peca.Fraco(Tempo(e.Duracao))); tempo.VerticalAlignment = VerticalAlignment.Center; tempo.Margin = new Thickness(6, 0, 4, 0); fim.Children.Add(tempo);
                if (sim)
                {
                    void Por(string glifo, string dica, Action faz, bool pode = true) { var b = Kit.Botao("BotaoIcone", Kit.Glifo(glifo, 11), dica, faz); b.Width = b.Height = 24; b.IsEnabled = pode; fim.Children.Add(b); }
                    Por(Icone.Cima, "Mais cedo", () => Mover(-1), i > 0); Por(Icone.Baixo, "Mais tarde", () => Mover(1), i < Todas.Count - 1);
                    Por(Icone.Copiar, "Duplicar", Duplicar, Todas.Count < Luz.MaximoDeEtapas); Por(Icone.Lixeira, "Excluir", Excluir, Todas.Count > 1);
                }
                g.Children.Add(Kit.Em(fim, 2)); ((FrameworkElement)g.Children[0]).VerticalAlignment = VerticalAlignment.Center;
                var c = Kit.Estilo(new ContentControl { Content = g, Height = 32, Padding = new Thickness(12, 0, 4, 0), Tag = sim ? "on" : null, HorizontalContentAlignment = HorizontalAlignment.Stretch }, "LinhaDaEtapa");
                c.MouseLeftButtonUp += (_, ev) => { if (_qual == qual) return; ev.Handled = true; _qual = qual; Marcar(); };
                _etapas.Children.Add(c);
            }
        }
    }

    /// <summary>
    /// A sequência inteira numa faixa: cada etapa com a largura do tempo dela, nas próprias cores, e um traço que anda junto com as luzes.
    /// </summary>
    sealed class SequenceTimeline : FrameworkElement
    {
        const double Faixa = 34;
        readonly TranslateTransform _onde = new();
        readonly DrawingVisual _traco = new();
        Luz _l = new(); int _qual; CustomSequencePlayer _t;

        public event Action<int> Escolheu;

        public SequenceTimeline()
        {
            Height = Faixa + 6; Cursor = Cursors.Hand; SnapsToDevicePixels = true;
            AddVisualChild(_traco); _traco.Transform = _onde;
            IsVisibleChanged += (_, __) => { if (IsVisible) Compasso.Entrar(Andar); else Compasso.Sair(Andar); };
            MouseLeftButtonUp += (_, e) => { double x = e.GetPosition(this).X; int i = 0; foreach (var r in Trechos()) { if (x < r.Right + 1) break; i++; } if (_l.Etapas.Count > 0) { e.Handled = true; Escolheu?.Invoke(Math.Min(i, _l.Etapas.Count - 1)); } };
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int i) => _traco;

        public void Mostrar(Luz l, int qual) { _l = l; _qual = qual; Refazer(); }
        public void Refazer() { _t = _l.Etapas.Count > 0 ? new CustomSequencePlayer(_l) : null; InvalidateVisual(); }

        void Andar()
        {
            if (_t == null) return;
            var (i, p) = _t.Onde(RgbEffectEngine.Agora); var r = Trechos().ElementAtOrDefault(i);
            _onde.X = r.X + r.Width * p;
        }

        // uma etapa curta perto de uma comprida ainda precisa dar para clicar
        IEnumerable<Rect> Trechos()
        {
            int n = _l.Etapas.Count; if (n == 0 || ActualWidth < 1) yield break;
            const double vao = 2, menor = 12; double livre = ActualWidth - vao * (n - 1) - menor * n, total = _l.Etapas.Sum(e => (double)e.Duracao), x = 0;
            foreach (var e in _l.Etapas) { double w = menor + Math.Max(0, livre) * e.Duracao / total; yield return new Rect(x, 3, w, Faixa); x += w + vao; }
        }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            int i = 0;
            foreach (var r in Trechos())
            {
                var cores = _l.Etapas[i].Cores.Select(CorDoBotao.Ler).Where(c => c != null).Select(c => c.Value).ToList(); if (_l.Etapas[i].Movimento == Movimento.Fixa) cores = cores.Take(1).ToList();
                if (cores.Count == 0) cores.Add(Tokens.Acento);
                Brush f = cores.Count == 1 ? Tokens.Pincel(cores[0]) : new LinearGradientBrush(new GradientStopCollection(cores.Select((c, k) => new GradientStop(c, k / (cores.Count - 1.0)))), 0);
                d.DrawRoundedRectangle(f, null, r, 5, 5);
                // sem o contorno, uma etapa branca some no tema claro (e uma preta, no escuro)
                d.DrawRoundedRectangle(null, new Pen(Tokens.Pincel(Bordas.Cor(Bordas.Destaque)), 1), Rect.Inflate(r, -.5, -.5), 4.5, 4.5);
                if (r.Width > 22) d.DrawText(new FormattedText((i + 1).ToString(), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 11, Tokens.Pincel(CorDoBotao.Letra(cores[0])), VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(r.X + 7, r.Y + 9));
                if (i == _qual) d.DrawRoundedRectangle(null, new Pen(Tokens.Pincel(Bordas.Cor(Bordas.Escolhida)), 2), Rect.Inflate(r, 1, 1.5), 6, 6);
                i++;
            }
            using var t = _traco.RenderOpen();
            if (i > 0) { var c = Tokens.Pincel(Cores.Da(Tokens.Texto)); t.DrawRectangle(c, new Pen(Tokens.Pincel(Color.FromArgb(0x80, 0, 0, 0)), 0.5), new Rect(-1, 0, 2, Faixa + 6)); }
        }
    }
}
