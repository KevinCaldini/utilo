using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Os módulos de IA, um cartão para cada. Sem o módulo, o cartão diz para que ele serve, quanto pesa e baixa ali mesmo; com ele, traz as
    /// ferramentas.
    /// </summary>
    sealed class AiDrawer : Dentro
    {
        readonly CanvasEditor _editor; readonly Dictionary<Modulo, ContentControl> _lugares = new(); readonly Dictionary<Modulo, (CancellationTokenSource C, double P)> _baixando = new(); readonly HashSet<Modulo> _prontos = new(); ToggleButton _pincel; Regua _tamanho; Button _apaga, _limpa; Button _recorta, _devolve; bool _montou;
        public event Action<Modulo, int> Rodar; public event Action<string> Problema;
        public bool Ocupada { get; set; }

        public AiDrawer(UtiloFotosViewModel m, CanvasEditor editor) : base(m)
        {
            _editor = editor; foreach (var x in Modelo.Todos) { var c = _lugares[x.Qual] = new ContentControl { Focusable = false }; Children.Add(c); }
            ModelDownloadService.Mudou += Chegou;
        }
        void Chegou() => Dispatcher.BeginInvoke(() => { _montou = false; if (IsVisible) Situar(); });

        static Border Cartao(Modelo m, bool ultimo, params UIElement[] mais)
        {
            var b = Peca.Cartao(new TextBlock { Text = m.Nome, FontSize = 12.5, FontWeight = FontWeights.SemiBold }, Montar.Com(Peca.Fraco(m.Sobre), 3)); foreach (var x in mais) ((Panel)b.Child).Children.Add(x); if (ultimo) b.Margin = new Thickness(0); return b;
        }

        void Refazer(Modelo m)
        {
            bool ultimo = m == Modelo.Todos[^1]; if (_baixando.TryGetValue(m.Qual, out var d))
            {
                var trilho = new Border { Height = 4, CornerRadius = new CornerRadius(2) }; Cores.Pintar(trilho, Border.BackgroundProperty, Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)); var cheio = new Border { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Tag = "cheio" }; Cores.Pintar(cheio, Border.BackgroundProperty, Tokens.Acento);
                var g = Kit.Colunas("*", "Auto", "Auto"); g.Margin = new Thickness(0, 10, 0, 0); var barra = new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { trilho, cheio } }; var parte = Kit.Fixos(Peca.Fraco(Regua.Porcento(d.P * 100))); parte.Width = 40; parte.TextAlignment = TextAlignment.Right; parte.VerticalAlignment = VerticalAlignment.Center; parte.Margin = new Thickness(0, 0, 8, 0); var x = Peca.Botao("PilulaCurta", "Cancelar", null, () => d.C.Cancel()); x.Height = 26;
                g.Children.Add(barra); g.Children.Add(Kit.Em(parte, 1)); g.Children.Add(Kit.Em(x, 2)); void Andar() { if (_baixando.TryGetValue(m.Qual, out var e)) { cheio.Width = barra.ActualWidth * e.P; parte.Text = Regua.Porcento(e.P * 100); } } barra.SizeChanged += (_, __) => Andar(); var c = Cartao(m, ultimo, g); c.Tag = (Action)Andar; _lugares[m.Qual].Content = c; return;
            }
            if (!m.Instalado) { _prontos.Remove(m.Qual); var b = Kit.Botao("BotaoPrincipal", Peca.ComIcone("\uE896", "Baixar módulo (" + m.Peso + ")", 13), null, () => Baixar(m)); _lugares[m.Qual].Content = Cartao(m, ultimo, Montar.Com(b, 10)); return; }
            _prontos.Add(m.Qual);
            switch (m.Qual)
            {
                case Modulo.Fundo: _recorta = Peca.Botao("BotaoLargo", "Remover o fundo", null, () => Rodar?.Invoke(Modulo.Fundo, 1)); _devolve = Peca.Botao("BotaoLargo", "Trazer o fundo de volta", null, () => M.Mudar(null, c => c with { SemFundo = null })); _lugares[m.Qual].Content = Cartao(m, ultimo, Montar.Com(_recorta, 10), Montar.Com(_devolve, 10)); break;
                case Modulo.Apagador:
                    var i = Kit.Glifo("\uE771", 13); i.Margin = new Thickness(0, 0, 8, 0); _pincel = Kit.Chave("PecaEmLinha", Kit.Fila(i, Kit.Meio("Pintar o que sai")), null, v => { M.Pegar(v ? Mao.Apagador : Mao.Mover); }); _tamanho = new Regua("Tamanho do pincel", 1, 40, 6, v => _editor.Pincel = v / 100, Regua.Porcento); _limpa = Peca.Botao("BotaoLargo", "Limpar", null, () => M.MarcarApagar(Serie<Traco>.Vazia)); _apaga = Peca.Botao("BotaoPrincipal", "Apagar", "Enter", () => Rodar?.Invoke(Modulo.Apagador, 1));
                    var pe = Kit.Colunas("*", "8", "*"); pe.Children.Add(_limpa); pe.Children.Add(Kit.Em(_apaga, 2)); _lugares[m.Qual].Content = Cartao(m, ultimo, Montar.Com(_pincel, 10), Montar.Com(_tamanho, 8), Montar.Com(pe, 8)); break;
                default: Button F(int n) => Peca.Botao("BotaoLargo", $"Ampliar {n}x", null, () => Rodar?.Invoke(Modulo.Nitidez, n)); _lugares[m.Qual].Content = Cartao(m, ultimo, Montar.Com(Montar.Grade(2, F(2), F(4)), 10)); break;
            }
        }

        async void Baixar(Modelo m)
        {
            if (_baixando.ContainsKey(m.Qual)) return; var c = new CancellationTokenSource(); _baixando[m.Qual] = (c, 0); Refazer(m);
            try { await ModelDownloadService.Baixar(m, new Progress<double>(p => { if (!_baixando.ContainsKey(m.Qual)) return; _baixando[m.Qual] = (c, p); ((_lugares[m.Qual].Content as FrameworkElement)?.Tag as Action)?.Invoke(); }), c.Token); }
            catch (OperationCanceledException) { } catch (ErroDeFoto ex) { if (ex.InnerException != null) Falha.Registrar(ex.InnerException); Problema?.Invoke(ex.Message); } catch (Exception ex) { Falha.Registrar(ex); Problema?.Invoke("Não deu para baixar o módulo. O motivo ficou no registro do Utilo."); }
            finally { _baixando.Remove(m.Qual); c.Dispose(); Refazer(m); if (IsVisible) Situar(); }
        }
        /// <summary>A extensão vai parar: nenhum download continua.</summary>
        public void Soltar() { ModelDownloadService.Mudou -= Chegou; foreach (var x in _baixando.Values.ToList()) x.C.Cancel(); }

        protected override void Mostrar()
        {
            if (!_montou) { _montou = true; foreach (var m in Modelo.Todos) if (!_baixando.ContainsKey(m.Qual)) Refazer(m); } bool ha = Foto != null && !Ocupada; foreach (var q in _prontos) { _lugares[q].IsEnabled = ha || q == Modulo.Apagador && M.FotoPrincipal != null && !Ocupada; _lugares[q].Opacity = _lugares[q].IsEnabled ? 1 : 0.45; } foreach (var (q, c) in _lugares) if (!_prontos.Contains(q)) { c.IsEnabled = true; c.Opacity = 1; }
            if (_prontos.Contains(Modulo.Fundo)) { bool sem = Foto?.SemFundo != null; _recorta.Visibility = Peca.Se(!sem); _devolve.Visibility = Peca.Se(sem); }
            if (_prontos.Contains(Modulo.Apagador)) { bool mao = M.Mao == Mao.Apagador; _pincel.IsChecked = mao; _tamanho.Visibility = Peca.Se(mao); ((UIElement)_apaga.Parent).Visibility = Peca.Se(mao); _tamanho.Por(_editor.Pincel * 100); _apaga.IsEnabled = _limpa.IsEnabled = M.Apagar.Count > 0; }
        }
    }
}
