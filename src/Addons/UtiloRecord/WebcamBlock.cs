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
    /// <summary>A webcam: ligar, escolher qual, a máscara e o enquadramento dentro dela. Na aba de cenas, também espelhar e o contorno.</summary>
    sealed class BlocoDaWebcam : Bloco
    {
        readonly UtiloRecordView _v; readonly CheckBox _liga, _espelhar, _contorno; readonly Button _qual, _centro, _volta; readonly StackPanel _resto; readonly UniformGrid _mascaras = new() { Columns = 3, Margin = new Thickness(-4, 4, -4, -4) };
        readonly Slider _zoom; readonly FrameworkElement _linhaContorno; readonly TextBlock _aviso; string _montada;

        public BlocoDaWebcam(UtiloRecordView v, bool completo)
        {
            _v = v;
            // só o interruptor liga: um clique no nome não acende a câmera de ninguém
            _liga = Pecas.Chave("Webcam", Cenas.LigarWebcam, out var topo, Pecas.Info("Webcam", "Ligada, ela fica pronta em todas as cenas, e trocar de cena não a desliga. Na prévia, arraste para mover, puxe um canto para mudar o tamanho e dê dois cliques para enquadrar."));
            var nome = (TextBlock)((StackPanel)((Grid)topo).Children[0]).Children[0]; nome.FontSize = 12; nome.FontWeight = FontWeights.SemiBold; topo.Margin = default; topo.MinHeight = 24;
            _qual = Pecas.Lista(s =>
            {
                Motor.Listar();
                if (Motor.Webcams is not { Count: > 0 } w) { s.Nota("Nenhuma webcam encontrada. Conecte uma e ela aparece aqui."); return; }
                foreach (var x in w) s.Item(x, x == Atual, () => Escolhas.Mudar(a => a.Webcam = x), null, Kit.Glifo("\uE8B8", 15));
            });
            _aviso = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Tag = "atencao", Margin = new Thickness(0, 8, 0, 0) }, "Aviso");
            _volta = Kit.Botao("BotaoLargo", Peca.ComIcone("\uE7B3", "Mostrar webcam", 13), null, Cenas.AlternarWebcam); _volta.Margin = new Thickness(0, 8, 0, 0);
            _resto = Pecas.Grupo(_qual, _aviso, _volta, _mascaras); _qual.Margin = new Thickness(0, 8, 0, 0);

            _zoom = Peca.Barra("Aproximar", 100, 400, x => Cenas.Enquadrar(x / 100, A.CamX, A.CamY, false), out var barra, x => Math.Round(x) + "%"); ((FrameworkElement)barra).Margin = new Thickness(0, 12, 0, 0);
            var mover = Kit.Botao("BotaoLargo", Peca.ComIcone("\uE7C2", "Enquadrar", 13), "Arraste a imagem da webcam dentro da máscara, na prévia", () => _v.EnquadrarWebcam());
            _centro = Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Redefinir, "Centralizar", 13), "Volta ao enquadramento inteiro", () => Cenas.Enquadrar(1, 0, 0, true));
            var botoes = Kit.Colunas("*", "8", "*"); botoes.Margin = new Thickness(0, 8, 0, 0); botoes.Children.Add(mover); botoes.Children.Add(Kit.Em(_centro, 2));
            _resto.Children.Add(barra); _resto.Children.Add(botoes);
            if (completo)
            {
                _espelhar = Pecas.Chave("Espelhar", x => Escolhas.Mudar(a => a.Espelhar = x), out var l, Pecas.Info("Espelhar", "Inverte a webcam de um lado para o outro, como num espelho. Desligue se aparecer algo escrito nela.")); l.Margin = new Thickness(0, 8, 0, 0);
                _contorno = Pecas.Chave("Contorno", x => Escolhas.Mudar(a => a.Contorno = x), out _linhaContorno, Pecas.Info("Contorno", "Uma linha branca e fina em volta da máscara."));
                _resto.Children.Add(l); _resto.Children.Add(_linhaContorno);
            }
            Cartao = Peca.Cartao(topo, _resto);
        }

        static string Atual => A.Webcam != null && Motor.Webcams?.Contains(A.Webcam) == true ? A.Webcam : Motor.Webcams?.FirstOrDefault();

        void Montar()
        {
            // a grade só se refaz quando a lista muda; a escolha troca o contorno de quem já está nela
            var como = string.Join("|", A.Mascaras); if (como != _montada)
            {
                _montada = como; _mascaras.Children.Clear();
                foreach (var f in Formas.Todas) Por(Desenho(f), f.Nome, f.Id, null);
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

        static FrameworkElement Desenho(Formas.Forma f)
        {
            double h = f.Proporcao > 1.2 ? 18 : 24, w = h * f.Proporcao;
            Shape s = f.Numero switch
            {
                0 => new Rectangle(), 1 => new Ellipse(), 2 => new Rectangle { RadiusX = 5, RadiusY = 5 },
                3 => new System.Windows.Shapes.Path { Data = Geometry.Parse("M6,1.6 L18,1.6 L24,12 L18,22.4 L6,22.4 L0,12 Z"), StrokeLineJoin = PenLineJoin.Round },
                _ => new System.Windows.Shapes.Path { Data = Onda(f.Numero, w, h) },
            };
            s.Width = w; s.Height = h; s.StrokeThickness = f.Id == "moldura" ? 2 : 0; s.VerticalAlignment = VerticalAlignment.Center;
            Cores.Pintar(s, Shape.FillProperty, Color.FromArgb(0x5C, 0xFF, 0xFF, 0xFF)); if (f.Id == "moldura") Cores.Pintar(s, Shape.StrokeProperty, Tokens.Acento);
            return s;
        }

        /// <summary>O contorno de uma máscara orgânica, com a mesma conta da gravação.</summary>
        static Geometry Onda(int numero, double w, double h)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
                for (int i = 0; i < 96; i++)
                {
                    double t = i * Math.PI / 48, r = Formas.Raio(numero, t); var p = new Point(w / 2 * (1 + r * Math.Cos(t)), h / 2 * (1 + r * Math.Sin(t)));
                    if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, false, true);
                }
            g.Freeze(); return g;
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
            _aviso.Text = A.CamOculta ? "Escondida do vídeo pelo atalho. A câmera continua ligada, para voltar na hora." : Motor.Webcam; _volta.Visibility = Peca.Se(A.CamOculta && A.Atual.Cam); _aviso.Visibility = Peca.Se(_aviso.Text.Length > 0);
            Montar(); if (!_zoom.IsMouseCaptureWithin) Peca.Por(_zoom, A.CamZoom * 100);
            bool mexido = A.CamZoom > 1.001 || Math.Abs(A.CamX) > 0.001 || Math.Abs(A.CamY) > 0.001; _centro.IsEnabled = mexido; _centro.Opacity = mexido ? 1 : 0.4;
            if (_espelhar == null) return;
            _espelhar.IsChecked = A.Espelhar; _contorno.IsChecked = A.Contorno; _linhaContorno.Visibility = Peca.Se(A.Mascara is not ("arquivo" or "moldura"));
        }
    }
}
