using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>Fundo / Marca d'água: a página de verdade à esquerda, mudando junto, e as escolhas à direita.</summary>
    sealed class WatermarkDialog : InnerDialog
    {
        readonly UtiloPdfViewModel _m; readonly PageImages _imagens; readonly PageVisual _previa;
        readonly StackPanel _lado = new(); readonly Folha _folha; readonly FrameworkElement _rotacao;
        readonly Func<bool, string> _escolher; readonly Func<string, Task<Origem>> _abrirPdf;
        Fundo _u; Fundo _daImagem, _doPdf; bool _todas, _cabe;

        /// <summary>Depois de "ok": o fundo escolhido (nulo: tirar) e se é em todas as páginas.</summary>
        public Fundo Escolha => _u; public bool Todas => _todas;

        /// <param name="escolher">Janela de escolher arquivo: verdadeiro para PDF, falso para imagem.</param>
        public WatermarkDialog(UtiloPdfViewModel m, PageImages imagens, Func<bool, string> escolher, Func<string, Task<Origem>> abrirPdf) : base("Fundo / Marca d'água", 760)
        {
            _m = m; _imagens = imagens; _escolher = escolher; _abrirPdf = abrirPdf; _folha = m.Folha; bool ha = _folha.Fundo != null; _todas = m.Atual.Folhas.Length > 1 && !ha; _cabe = !ha;
            _u = _folha.Fundo ?? new Fundo(); if (_cabe) _u = _u with { Corpo = PdfWatermarkService.CorpoQueCabe(_u, _folha) };
            if (_u.Fonte == FonteDoFundo.Imagem) _daImagem = _u; if (_u.Fonte == FonteDoFundo.Pdf) _doPdf = _u;
            _previa = new PageVisual(imagens.Tela) { Width = 316, Height = 446 }; var mesa = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = _previa, Width = 344, MinHeight = 472 }; Cores.Pintar(mesa, Border.BackgroundProperty, Color.FromArgb(0x40, 0, 0, 0)); Cores.Pintar(mesa, Border.BorderBrushProperty, Bordas.Cartao);
            imagens.Chegou += Chegou; Unloaded += (_, __) => imagens.Chegou -= Chegou;

            var fonte = Peca.Partes<FonteDoFundo>("Pdf.Fonte", 4, Fonte, (FonteDoFundo.Texto, "Texto", null), (FonteDoFundo.Imagem, "Imagem", null), (FonteDoFundo.Pdf, "Outro PDF", null), (FonteDoFundo.Cor, "Cor", null)); Peca.Marcar(fonte, _u.Fonte);
            var camada = Peca.Partes<bool>("Pdf.Camada", 2, v => Mudar(_u with { Atras = v }), (true, "Atrás do conteúdo", null), (false, "Por cima", null)); Peca.Marcar(camada, _u.Atras);
            var op = Peca.Barra("Opacidade", 0, 100, v => Mudar(_u with { Opacidade = v / 100 }), out var opacidade, v => Math.Round(v) + "%"); Peca.Por(op, _u.Opacidade * 100); opacidade.Margin = new Thickness(0, 12, 0, 0);
            var onde = Peca.Partes<bool>("Pdf.Onde", 2, v => { _todas = v; }, (false, "Página atual", null), (true, "Todas as páginas", null)); Peca.Marcar(onde, _todas);
            _rotacao = Rotacao();
            var direita = new StackPanel { Children = { fonte, _lado, Rotulo("Camada"), camada, opacidade, _rotacao, Rotulo("Onde"), onde } };
            var g = Kit.Colunas("Auto", "16", "*"); g.Children.Add(mesa); g.Children.Add(Kit.Em(direita, 2)); Corpo.Children.Add(g);
            if (ha) Botao("Tirar o fundo", false, () => { _u = null; Sair("ok"); });
            Botao("Cancelar", false, () => Sair(null));
            Botao("Aplicar", true, () =>
            {
                if (_u.Fonte is FonteDoFundo.Imagem or FonteDoFundo.Pdf && _u.Chave == null) { Erro(_u.Fonte == FonteDoFundo.Pdf ? "Escolha o PDF." : "Escolha a imagem."); return; }
                if (_u.Fonte == FonteDoFundo.Texto && string.IsNullOrWhiteSpace(_u.Texto)) { Erro("Escreva o texto."); return; }
                Sair("ok");
            });
            Lado(); Mostrar();
        }

        void Chegou(Chave k) { if (PageImages.De(_previa.Folha).Contains(k)) _previa.InvalidateVisual(); }
        void Mudar(Fundo u) { _u = u; if (_cabe && u.Fonte == FonteDoFundo.Texto) _u = u with { Corpo = PdfWatermarkService.CorpoQueCabe(u, _folha) }; Mostrar(); }
        void Mostrar() { Erro(null); _previa.Folha = PdfWatermarkService.Por(_folha, _u.Fonte is FonteDoFundo.Imagem or FonteDoFundo.Pdf && _u.Chave == null ? null : _u); foreach (var k in PageImages.De(_previa.Folha)) _imagens.PedirMini(k); }

        void Fonte(FonteDoFundo f)
        {
            if (f == _u.Fonte) return;
            // papel timbrado costuma ir atrás e inteiro; uma marca, por cima e fraca. Só a chave de cada fonte é dela
            var outra = f == FonteDoFundo.Imagem ? _daImagem : f == FonteDoFundo.Pdf ? _doPdf : null;
            Mudar(_u with { Fonte = f, Chave = outra?.Chave, Nome = outra?.Nome, Pagina = outra?.Pagina ?? 0 }); Lado();
        }

        void Lado()
        {
            _rotacao.Visibility = Peca.Se(_u.Fonte == FonteDoFundo.Imagem);
            _lado.Children.Clear(); void P(params UIElement[] l) { foreach (var x in l) _lado.Children.Add(x); }
            switch (_u.Fonte)
            {
                case FonteDoFundo.Texto:
                    var t = Kit.Estilo(new TextBox { Tag = "Texto", Text = _u.Texto, MaxLength = 200, AcceptsReturn = false }, "FieldBox"); t.TextChanged += (_, __) => Mudar(_u with { Texto = t.Text });
                    var ang = Peca.Barra("Ângulo", -90, 90, v => Mudar(_u with { Angulo = Math.Round(v) }), out var angulo, v => Math.Round(v) + "°"); Peca.Por(ang, _u.Angulo); angulo.Margin = new Thickness(0, 10, 0, 0);
                    Slider tam = null; tam = Peca.Barra("Tamanho", 8, 300, v => { _cabe = false; Mudar(_u with { Corpo = Math.Round(v) }); }, out var tamanho, v => Medida.Escrever(Math.Round(v))); Peca.Por(tam, _u.Corpo); tamanho.Margin = new Thickness(0, 10, 0, 0);
                    ang.ValueChanged += (_, __) => Peca.Por(tam, _u.Corpo); t.TextChanged += (_, __) => Peca.Por(tam, _u.Corpo);
                    var letra = Peca.Partes<string>("Pdf.LetraDoFundo", 3, v => { Mudar(_u with { Letra = v }); Peca.Por(tam, _u.Corpo); }, Base14.Familias.Select(f => (f, f == Base14.Times ? "Times" : f, (Func<RadioButton, RadioButton>)null)).ToArray()); Peca.Marcar(letra, _u.Letra);
                    Peca.Interruptor("Negrito", _u.Negrito, v => { Mudar(_u with { Negrito = v }); Peca.Por(tam, _u.Corpo); }, out var negrito);
                    P(Rotulo("Texto"), t, Espaco(letra), Espaco(negrito, 4), Cor("Cor"), tamanho, angulo); break;
                case FonteDoFundo.Cor: P(Cor("Cor sólida")); break;
                default:
                    bool pdf = _u.Fonte == FonteDoFundo.Pdf; var nome = new TextBlock { Text = _u.Nome ?? (pdf ? "Escolher PDF..." : "Escolher imagem..."), TextTrimming = TextTrimming.CharacterEllipsis };
                    var b = Kit.Botao("BotaoLargo", Kit.Fila(Kit.Glifo(Icone.Pasta, 13), nome), null, () => Escolher(pdf)); nome.Margin = new Thickness(8, 0, 0, 0); nome.MaxWidth = 280; P(Rotulo(pdf ? "Arquivo" : "Imagem"), b);
                    if (pdf && _m.Sessao.De(_u.Chave) is { } o && o.Paginas.Length > 1)
                    {
                        var pg = Peca.Barra("Página do arquivo", 1, o.Paginas.Length, v => { int n = (int)Math.Round(v) - 1; if (n != _u.Pagina) Mudar(_u with { Pagina = n }); }, out var pagina, v => Math.Round(v) + " de " + o.Paginas.Length); Peca.Por(pg, _u.Pagina + 1); pagina.Margin = new Thickness(0, 10, 0, 0); P(pagina);
                    }
                    var encaixe = Peca.Partes<Encaixe>("Pdf.Encaixe", 1, v => Mudar(_u with { Encaixe = v }), (Encaixe.Ajustar, "Ajustar sem cortar", null), (Encaixe.Preencher, "Preencher", null), (Encaixe.A4, "Padronizar em A4", null)); Peca.Marcar(encaixe, _u.Encaixe); P(Rotulo("Encaixe"), encaixe); break;
            }
        }
        /// <summary>
        /// O giro da imagem, de -360° a 360°, com o zero no meio da barra. A roda em qualquer ponto da linha anda 5° por vez (com Shift, 1°). Dois
        /// cliques na bolinha, ou um no número, voltam ao zero.
        /// </summary>
        FrameworkElement Rotacao()
        {
            const double Fim = 360;
            var graus = Kit.Fixos(Peca.Fraco()); graus.VerticalAlignment = VerticalAlignment.Center; graus.TextAlignment = TextAlignment.Right; graus.MinWidth = 34;
            var volta = Kit.Glifo(Simbolo.Desfazer, 11); volta.Margin = new Thickness(6, 0, 0, 0);
            var s = Kit.Estilo(new Slider { Minimum = -Fim, Maximum = Fim, SmallChange = 1, LargeChange = 15, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(-1, 2, -1, 0) }, "Deslizante");
            var zerar = Kit.Botao("BotaoTexto", Kit.Fila(graus, volta), "Voltar a 0°", () => s.Value = 0); zerar.Height = 22; zerar.Margin = new Thickness(0, -3, -6, -3);
            void Escrever() { double v = Math.Round(s.Value); graus.Text = v + "°"; volta.Opacity = v == 0 ? 0 : 1; zerar.IsHitTestVisible = v != 0; }
            s.ValueChanged += (_, e) => { Escrever(); double v = Math.Round(e.NewValue); if (v != _u.Giro) Mudar(_u with { Giro = v }); };
            s.MouseDoubleClick += (_, e) => { if (e.ChangedButton != MouseButton.Left) return; e.Handled = true; s.Value = 0; };
            s.Value = _u.Giro; Escrever();
            var icone = Kit.Glifo("\uE7AD", 13); icone.Margin = new Thickness(0, 0, 8, 0);
            var topo = Kit.Colunas("*", "Auto"); topo.Children.Add(Kit.Fila(icone, new TextBlock { Text = "Rotação", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center })); topo.Children.Add(Kit.Em(zerar, 1));
            var zero = new Border { Width = 1, Height = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 0), IsHitTestVisible = false }; Cores.Pintar(zero, Border.BackgroundProperty, Color.FromArgb(0x58, 0xFF, 0xFF, 0xFF));
            var linha = new StackPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 12, 0, 0), Children = { topo, new Grid { Children = { zero, s } } } };
            // a roda é desta linha: nada atrás dela rola junto. O touchpad manda pedaços de volta, que se somam
            double resto = 0; SmoothWheel.SetOwnWheel(linha, true);
            linha.MouseWheel += (_, e) =>
            {
                e.Handled = true; resto += e.Delta / 120.0 * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 1 : 5);
                double anda = Math.Truncate(resto); if (anda == 0) return;
                resto -= anda; s.Value = Math.Clamp(s.Value + anda, -Fim, Fim);
            };
            return linha;
        }

        static FrameworkElement Espaco(FrameworkElement el, double cima = 8) { el.Margin = new Thickness(0, cima, 0, 0); return el; }
        FrameworkElement Cor(string nome) { var c = new ColorPickerPopup(false); c.Por(_u.Cor); c.Mudou += x => Mudar(_u with { Cor = x }); return new StackPanel { Children = { Rotulo(nome), c } }; }

        async void Escolher(bool pdf)
        {
            if (_escolher(pdf) is not { } arquivo) return;
            try
            {
                if (pdf) { if (await _abrirPdf(arquivo) is not { } o) return; _doPdf = _u with { Fonte = FonteDoFundo.Pdf, Chave = o.Id, Nome = o.Nome, Pagina = 0 }; }
                else { var b = await Task.Run(() => { var x = Midia.DeArquivo(arquivo); Midia.Abrir(x, 64); return x; }); _daImagem = _u with { Fonte = FonteDoFundo.Imagem, Chave = Midia.Guardar(b), Nome = System.IO.Path.GetFileName(arquivo) }; }
                var nova = pdf ? _doPdf : _daImagem; if (_u.Fonte != nova.Fonte) return;
                Mudar(_u with { Chave = nova.Chave, Nome = nova.Nome, Pagina = 0 }); Lado();
            }
            catch (PdfNaoAbriu ex) { Erro(ex.Message); }
            catch (Exception ex) { Erro(DocumentLoader.Traduzir(ex, arquivo)); }
        }
    }
}
