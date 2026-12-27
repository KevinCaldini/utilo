using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>A webcam: ligar, escolher qual e a máscara dela. Na aba de cenas, também espelhar.</summary>
    sealed class BlocoDaWebcam : Bloco
    {
        static readonly (string Id, string Nome)[] Prontas = { ("circulo", "Círculo"), ("redondo", "Arredondada"), ("hexagono", "Hexágono"), ("moldura", "Moldura"), ("nenhuma", "Reta") };
        readonly UtiloRecordView _v; readonly CheckBox _liga, _espelhar; readonly Button _qual; readonly StackPanel _resto; readonly UniformGrid _mascaras = new() { Columns = 3, Margin = new Thickness(-4, 4, -4, -4) };
        readonly TextBlock _aviso; string _montada;

        public BlocoDaWebcam(UtiloRecordView v, bool completo)
        {
            _v = v;
            _liga = Kit.Estilo(new CheckBox(), "Switch"); _liga.Click += (_, __) => Cenas.LigarWebcam(_liga.IsChecked == true);
            var topo = Kit.Colunas("*", "Auto"); topo.Background = Brushes.Transparent; topo.Cursor = Cursors.Hand; var t = Peca.Titulo("Webcam"); t.Margin = default; t.VerticalAlignment = VerticalAlignment.Center; topo.MinHeight = 24;
            topo.Children.Add(t); topo.Children.Add(Kit.Em(_liga, 1));
            topo.MouseLeftButtonUp += (_, e) => { if (!e.Handled) Cenas.LigarWebcam(!A.WebcamLigada); };
            _qual = Pecas.Lista(s =>
            {
                Motor.Listar();
                if (Motor.Webcams is not { Count: > 0 } w) { s.Nota("Nenhuma webcam encontrada. Conecte uma e ela aparece aqui."); return; }
                foreach (var x in w) s.Item(x, x == Atual, () => Escolhas.Mudar(a => a.Webcam = x), null, Kit.Glifo("\uE8B8", 15));
            });
            _aviso = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Tag = "atencao", Margin = new Thickness(0, 8, 0, 0) }, "Aviso");
            _resto = Pecas.Grupo(_qual, _aviso, _mascaras); _qual.Margin = new Thickness(0, 8, 0, 0);
            if (completo) { _espelhar = Pecas.Chave("Espelhar", x => Escolhas.Mudar(a => a.Espelhar = x), out var l); l.Margin = new Thickness(0, 8, 0, 0); _resto.Children.Add(l); }
            Cartao = Peca.Cartao(topo, _resto);
        }

        static string Atual => A.Webcam != null && Motor.Webcams?.Contains(A.Webcam) == true ? A.Webcam : Motor.Webcams?.FirstOrDefault();

        void Montar()
        {
            // a grade só se refaz quando a lista muda; a escolha troca o contorno de quem já está nela
            var como = string.Join("|", A.Mascaras); if (como != _montada)
            {
                _montada = como; _mascaras.Children.Clear();
                foreach (var (id, nome) in Prontas) Por(Desenho(id), nome, id, null);
                foreach (var m in A.Mascaras.ToList()) Por(Miniatura(m), System.IO.Path.GetFileNameWithoutExtension(m), "arquivo", m);
                var mais = Quadrinho(Kit.Glifo(Icone.Mais, 16), "Adicionar"); mais.Click += (_, __) => Adicionar(); _mascaras.Children.Add(Kit.Dica(mais, "Adicionar máscara", "Uma moldura sua por cima da webcam: PNG ou WebP com fundo transparente, ou um WebM animado com transparência."));
            }
            foreach (Button b in _mascaras.Children) if (b.DataContext is ValueTuple<string, string> q) b.Tag = q.Item1 == A.Mascara && (q.Item1 != "arquivo" || q.Item2 == A.MascaraArquivo) ? "on" : null;
        }

        void Por(FrameworkElement desenho, string nome, string id, string arquivo)
        {
            var b = Quadrinho(desenho, nome); b.DataContext = (id, arquivo); b.ToolTip = nome; b.Click += (_, __) => Cenas.Mascarar(id, arquivo, _v.Proporcao);
            if (arquivo != null) b.MouseRightButtonUp += (_, e) => { e.Handled = true; MenuDeContexto.Abrir(b, new MenuDeContexto.Item[] { new(Icone.Lixeira, "Tirar da lista", () => Escolhas.Mudar(a => { a.Mascaras.Remove(arquivo); if (a.MascaraArquivo == arquivo) { a.MascaraArquivo = null; if (a.Mascara == "arquivo") a.Mascara = "circulo"; } }), true, true) }); };
            _mascaras.Children.Add(b);
        }

        /// <summary>O desenho em cima e o nome embaixo.</summary>
        internal static Button Quadrinho(FrameworkElement desenho, string nome)
        {
            desenho.HorizontalAlignment = HorizontalAlignment.Center;
            var t = new TextBlock { Text = nome, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 92, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
            return Kit.Estilo(new Button { Content = new StackPanel { Children = { new Grid { Height = 24, Children = { desenho } }, t } }, Margin = new Thickness(4) }, "Quadrinho");
        }

        static FrameworkElement Desenho(string id)
        {
            Shape s = id switch
            {
                "circulo" => new Ellipse { Width = 22, Height = 22 },
                "hexagono" => new System.Windows.Shapes.Path { Data = Geometry.Parse("M5.5,1 L16.5,1 L22,11 L16.5,21 L5.5,21 L0,11 Z"), StrokeLineJoin = PenLineJoin.Round, Width = 22, Height = 22 },
                "nenhuma" => new Rectangle { Width = 30, Height = 18 },
                _ => new Rectangle { Width = 30, Height = 18, RadiusX = 5, RadiusY = 5 },
            };
            s.StrokeThickness = id == "moldura" ? 2 : 0; s.VerticalAlignment = VerticalAlignment.Center;
            Cores.Pintar(s, Shape.FillProperty, Color.FromArgb(0x5C, 0xFF, 0xFF, 0xFF)); if (id == "moldura") Cores.Pintar(s, Shape.StrokeProperty, Tokens.Acento);
            return s;
        }

        /// <summary>A miniatura chega depois, lida fora da linha da interface; até lá (e nos vídeos) fica o ícone.</summary>
        static FrameworkElement Miniatura(string arquivo)
        {
            var lugar = new Border { Child = Kit.Glifo("\uE714", 18), VerticalAlignment = VerticalAlignment.Center };
            if (System.IO.Path.GetExtension(arquivo).ToLowerInvariant() is not (".webm" or ".mp4")) _ = Trazer(arquivo, lugar);
            return lugar;
        }

        static async Task Trazer(string arquivo, Border lugar)
        {
            try
            {
                var b = await Task.Run(() =>
                {
                    if (!File.Exists(arquivo)) return null;
                    var i = new BitmapImage(); i.BeginInit(); i.UriSource = new Uri(arquivo); i.DecodePixelHeight = 48; i.CacheOption = BitmapCacheOption.OnLoad; i.EndInit(); i.Freeze();
                    return i;
                });
                if (b != null) lugar.Child = new Image { Source = b, Height = 24 };
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        void Adicionar()
        {
            var arq = _v.Arquivo("Escolher máscara da webcam", "Máscaras|*.png;*.webp;*.webm"); if (arq == null) return;
            Cenas.Mascarar("arquivo", arq, _v.Proporcao);
        }

        public override void Atualizar()
        {
            _liga.IsChecked = A.WebcamLigada; _resto.Visibility = Peca.Se(A.WebcamLigada); if (!A.WebcamLigada) return;
            _qual.Visibility = Peca.Se(Motor.Webcams is not { Count: 1 }); Pecas.Por(_qual, Atual ?? (Motor.Webcams == null ? "Procurando…" : "Nenhuma webcam encontrada"));
            _aviso.Text = Motor.Webcam; _aviso.Visibility = Peca.Se(Motor.Webcam.Length > 0);
            Montar(); if (_espelhar != null) _espelhar.IsChecked = A.Espelhar;
        }
    }
}
