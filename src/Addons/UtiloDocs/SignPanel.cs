using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>
    /// Assinar: as assinaturas da pessoa (clicar põe na página, arrastar põe onde soltar), a data e o aviso de que a assinatura é só visual.
    /// </summary>
    sealed class SignPanel : Grid, IPainel
    {
        /// <summary>O que vai no arrasto da lista até a página.</summary>
        public const string Formato = "Utilo.Docs.Assinatura";
        const double LarguraNova = 0.28;
        public static readonly SolidColorBrush PapelNoHover = Tokens.Pincel(Color.FromRgb(0xE8, 0xF3, 0xFD));

        readonly UtiloDocsViewModel _m;
        readonly ResultPane _pagina;
        readonly StackPanel _lista = new();
        readonly TextBlock _nada = Peca.Fraco("Nenhuma assinatura ainda.");
        readonly CheckBox _data;
        readonly TextBox _texto;
        readonly Border _campo;
        bool _pondo;

        public string Titulo => "Assinar";
        public double Largura => 292;
        public event Action PedirNova;

        public SignPanel(UtiloDocsViewModel m, ResultPane pagina)
        {
            _m = m; _pagina = pagina;
            var nova = Kit.Botao("BotaoPrincipal", Peca.ComIcone(Icone.Mais, "Nova assinatura", 12), null, () => PedirNova?.Invoke());
            _nada.Margin = new Thickness(0, 0, 0, 10);

            _data = Peca.Interruptor("Inserir data de hoje", false, Datar, out var linha);
            _texto = Kit.Estilo(new TextBox { MaxLength = 60 }, "FieldBox");
            _texto.TextChanged += (_, __) => { if (!_pondo) Redatar(); };
            _campo = new Border { Child = _texto, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };

            var aviso = Peca.Fraco("Assinatura visual — não substitui certificado digital gov.br / ICP-Brasil.");
            Children.Add(Peca.Rolagem(Peca.Pagina(
                Peca.Cartao(Peca.Titulo("Minhas assinaturas"), _nada, _lista, nova),
                Peca.Cartao(linha, _campo),
                Peca.Cartao(aviso))));
            Loaded += async (_, __) =>
            {
                try { await SignatureService.Carregar(); } catch (Exception ex) { Falha.Registrar(ex); }
                Listar();
            };
            _pagina.Mudou += Atualizar;
        }

        // ---------------- lista ----------------

        public void Listar()
        {
            _lista.Children.Clear();
            foreach (var a in SignatureService.Todas) _lista.Children.Add(Linha(a));
            _nada.Visibility = Peca.Se(_lista.Children.Count == 0);
        }

        /// <summary>A assinatura sobre papel branco nos dois temas: a tinta é escura. O X só aparece com o mouse em cima.</summary>
        Border Linha(Assinatura a)
        {
            var img = new Image { Source = a.Tela, Stretch = Stretch.Uniform, MaxHeight = 52, Margin = new Thickness(12, 8, 12, 8), HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var papel = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Height = 70, Background = Brushes.White, Child = img, Cursor = Cursors.Hand };
            Cores.Pintar(papel, Border.BorderBrushProperty, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            var normal = new Grid(); var pergunta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            var x = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Lixeira, 12), "Excluir", () => { normal.Visibility = Visibility.Collapsed; pergunta.Visibility = Visibility.Visible; }); x.Width = x.Height = 26;
            // em cima do papel, que é sempre branco, o botão tem fundo próprio
            var caixa = new Border { CornerRadius = new CornerRadius(8), Child = x, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4), Visibility = Visibility.Hidden };
            Cores.Pintar(caixa, Border.BackgroundProperty, Color.FromRgb(0x2C, 0x2C, 0x2C));
            normal.Children.Add(papel); normal.Children.Add(caixa);

            var sim = Peca.Botao("BotaoLargo", "Excluir", null, () => { SignatureService.Excluir(a); Listar(); });
            var nao = Peca.Botao("BotaoLargo", "Cancelar", null, Listar);
            var g = Kit.Colunas("*", "8", "*"); g.Children.Add(sim); g.Children.Add(Kit.Em(nao, 2)); g.Margin = new Thickness(0, 6, 0, 0);
            pergunta.Children.Add(new TextBlock { Text = a.Guardada ? "Excluir esta assinatura do PC?" : "Tirar esta assinatura?", FontSize = 12 }); pergunta.Children.Add(g);

            var fora = new Border { Margin = new Thickness(0, 0, 0, 8), Height = 70, Child = new Grid { Children = { normal, pergunta } } };
            fora.MouseEnter += (_, __) => { caixa.Visibility = Visibility.Visible; Hover.Fundo(papel, PapelNoHover); };
            fora.MouseLeave += (_, __) => { caixa.Visibility = Visibility.Hidden; Hover.Fundo(papel, Brushes.White); };

            Point? aperto = null;
            papel.MouseLeftButtonDown += (_, e) => aperto = e.GetPosition(papel);
            void Puxar(MouseEventArgs e)
            {
                if (aperto is not { } p) return;
                if (e.LeftButton != MouseButtonState.Pressed) { aperto = null; return; }
                var v = e.GetPosition(papel) - p;
                if (Math.Abs(v.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(v.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                aperto = null;
                try { DragDrop.DoDragDrop(papel, new DataObject(Formato, a), DragDropEffects.Copy); }
                catch (System.Runtime.InteropServices.COMException ex) { Falha.Registrar(ex); }
            }
            // o puxão rápido já sai do cartão sem passar por um MouseMove dentro dele
            papel.MouseMove += (_, e) => Puxar(e); papel.MouseLeave += (_, e) => Puxar(e);
            papel.MouseLeftButtonUp += (_, __) => { if (aperto != null) Por(a); aperto = null; };
            return fora;
        }

        /// <summary>Põe na página: no ponto em que foi solta ou no meio do que está à vista.</summary>
        public void Por(Assinatura a, Point? em = null) =>
            // assinatura estreita e alta não vira um poste
            _pagina.Pousar(new Selo { Png = a.Png, Aspecto = a.Aspecto, L = Math.Min(LarguraNova, 0.09 * a.Aspecto) }, em);

        // ---------------- data ----------------

        Selo Data => _m.Atual?.Selos.LastOrDefault(s => s.Texto != null);

        static Selo Carimbar(Selo s, string texto)
        {
            var png = SignatureService.DoTexto(texto, new FontFamily("Segoe UI"), SignatureService.Preta);
            if (png == null) return null;
            using var m = OpenCvSharp.Cv2.ImDecode(png, OpenCvSharp.ImreadModes.Unchanged);
            double aspecto = (double)m.Width / m.Height;
            // a altura da letra é a mesma, com mais ou menos texto
            double altura = s.L > 0 ? s.L / s.Aspecto : 0.019;
            (s.Png, s.Aspecto, s.Texto, s.L) = (png, aspecto, texto, altura * aspecto);
            return s;
        }

        void Datar(bool sim)
        {
            if (_m.Atual is not { Erro: null } p) { _data.IsChecked = false; return; }
            if (!sim) { foreach (var s in p.Selos.Where(s => s.Texto != null).ToList()) _pagina.Remover(s); return; }
            var d = Carimbar(new Selo(), DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
            var perto = _pagina.Escolhido ?? p.Selos.LastOrDefault();
            _pagina.Pousar(d);
            if (perto != null && p.Selos.Contains(d))
            {
                // logo embaixo da assinatura
                double prop = _pagina.ProporcaoDaPagina; var l = perto.Lugar(prop);
                d.Cx = Math.Clamp(l.Cx, d.L / 2, 1 - d.L / 2); d.Cy = Math.Clamp(l.Embaixo + d.Lugar(prop).H, 0, 0.98);
                _pagina.InvalidateVisual();
            }
        }

        void Redatar()
        {
            var alvo = _pagina.Escolhido is { Texto: not null } e ? e : Data;
            if (alvo == null || string.IsNullOrWhiteSpace(_texto.Text)) return;
            if (Carimbar(alvo, _texto.Text.Trim()) != null) { _pagina.Trocou(alvo); _m.Mexeram(_m.Atual); }
        }

        public void Atualizar()
        {
            IsEnabled = _m.Atual is { Erro: null };
            var d = Data;
            _data.IsChecked = d != null; _campo.Visibility = Peca.Se(d != null);
            if (d != null && !_texto.IsKeyboardFocused) { _pondo = true; _texto.Text = d.Texto; _pondo = false; }
        }
    }
}
