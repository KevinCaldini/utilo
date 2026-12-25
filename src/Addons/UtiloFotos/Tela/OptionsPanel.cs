using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Pdf;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>
    /// Em cima, à direita: o que se ajusta na moldura escolhida. Só é montado de novo quando muda o tipo dela; o resto passa pelos controles que
    /// já estão lá.
    /// </summary>
    sealed class OptionsPanel : Border
    {
        readonly UtiloFotosViewModel _m; readonly LayerThumbs _minis; readonly TextBlock _titulo = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(14, 0, 14, 0) };
        readonly ContentControl _dentro = new() { Focusable = false }; readonly List<Action> _situar = new(); (TipoDeCamada?, bool Aberto, bool Avancado)? _montado; bool _quieto, _proporcao = true; TextBox _texto; Histograma _histograma;

        public OptionsPanel(UtiloFotosViewModel m, LayerThumbs minis)
        {
            _m = m; _minis = minis; CornerRadius = new CornerRadius(8); BorderThickness = new Thickness(1); Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Tokens.CartaoBorda);
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) }); g.RowDefinitions.Add(new RowDefinition()); g.Children.Add(_titulo); g.Children.Add(Kit.Em(_dentro, 0, 1)); Child = g;
            _m.Escolheu += Atualizar; _m.Mudou += _ => Atualizar(); _minis.Chegou += id => { if (id == _m.CamadaId) Contar(); }; Atualizar();
        }

        Camada C => _m.Camada;
        public void Refazer() { _montado = null; Atualizar(); }
        public void Atualizar()
        {
            var agora = (C?.Tipo, _m.Aberto, UtiloFotosSettings.Valor.Avancado); if (_montado != agora) { _montado = agora; Construir(); } if (!_m.Aberto) return; _quieto = true; try { foreach (var a in _situar) a(); } finally { _quieto = false; }
        }
        void Contar() { if (_histograma != null && C is { EhFoto: true } c) _histograma.Mostrar(_minis.De(c)); }
        public void EscreverTexto() { Atualizar(); Dispatcher.BeginInvoke(() => { _texto?.Focus(); _texto?.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input); }

        void Construir()
        {
            _situar.Clear(); Suspensa.Fechar(); _texto = null; _histograma = null; var l = new List<UIElement>();
            if (!_m.Aberto) { _titulo.Text = "Opções"; var x = Peca.Fraco("Abra uma foto para começar."); x.Margin = new Thickness(14, Tokens.Respiro, 14, 0); x.VerticalAlignment = VerticalAlignment.Top; _dentro.Content = x; return; }
            switch (C?.Tipo)
            {
                case null: _titulo.Text = "Opções — Projeto"; l.Add(Projeto()); break;
                case TipoDeCamada.Foto:
                    _titulo.Text = "Opções — Luz e Cor"; if (UtiloFotosSettings.Valor.Avancado) { l.Add(_histograma = new Histograma()); _situar.Add(Contar); }
                    l.Add(Padroes()); l.Add(Luz()); break;
                case TipoDeCamada.Texto: _titulo.Text = "Opções — Texto"; l.Add(Texto()); l.Add(Padroes()); break;
                default: _titulo.Text = "Opções — Moldura"; l.Add(Padroes()); l.Add(Aparencia()); break;
            }
            if (C != null) { l.Add(Medidas()); l.Add(Acoes()); } _dentro.Content = Rolavel.De(Peca.Pagina(l.ToArray()));
        }

        // ------------------------------------------------ foto ------------------------------------------------

        FrameworkElement Luz()
        {
            Regua R(string nome, string k, Func<Ajustes, double> le, Func<Ajustes, double, Ajustes> poe, Brush trilho = null) { var r = new Regua(nome, -100, 100, 0, v => _m.Ajustar(k, a => poe(a, Math.Round(v))), trilho: trilho); _situar.Add(() => r.Por(le(C.Ajustes))); return r; }
            var morno = new LinearGradientBrush(new GradientStopCollection { new(Color.FromRgb(0x2F, 0x8B, 0xF0), 0), new(Color.FromRgb(0x9A, 0x9A, 0x9A), 0.5), new(Color.FromRgb(0xFF, 0xB0, 0x2E), 1) }, 0); morno.Freeze();
            var l = new[]
            {
                R("Exposição", "exposicao", a => a.Exposicao, (a, v) => a with { Exposicao = v }), R("Contraste", "contraste", a => a.Contraste, (a, v) => a with { Contraste = v }), R("Realces", "realces", a => a.Realces, (a, v) => a with { Realces = v }),
                R("Sombras", "sombras", a => a.Sombras, (a, v) => a with { Sombras = v }), R("Temperatura", "temperatura", a => a.Temperatura, (a, v) => a with { Temperatura = v }, morno), R("Saturação", "saturacao", a => a.Saturacao, (a, v) => a with { Saturacao = v }),
            };
            for (int i = 1; i < l.Length; i++) Regua.Junto(l[i], 4); return Peca.Cartao(l);
        }

        // ------------------------------------------------ cor, gradiente e moldura ------------------------------------------------

        FrameworkElement Aparencia()
        {
            var t = C.Tipo; var c = new List<UIElement>();
            BotaoDeCor Tinta(string k, bool podeSem, Func<Camada, string> le, Func<Camada, string, Camada> poe) { var b = new BotaoDeCor("Escolher a cor", podeSem); b.Mudou += v => _m.Mudar(k, x => poe(x, v)); b.Fechou += _m.Historico.Fechar; _situar.Add(() => b.Por(le(C))); return b; }
            if (t == TipoDeCamada.Gradiente)
            {
                var jeito = Peca.Partes<bool>("Fotos.Gradiente", 2, v => _m.Mudar(null, x => x with { Gradiente = x.Gradiente with { Radial = v } }), (false, "Linear", null), (true, "Radial", null)); c.Add(jeito);
                var faixa = new GradientBar { Margin = new Thickness(0, 12, 0, 0) }; c.Add(faixa); faixa.Mudou += p => _m.Mudar("paradas", x => x with { Gradiente = x.Gradiente with { Paradas = p } }); faixa.Largou += _m.Historico.Fechar;
                var cor = new BotaoDeCor("Cor desta parada"); cor.Mudou += v => faixa.Pintar(v); cor.Fechou += _m.Historico.Fechar; var lixo = Montar.Icone(Icone.Lixeira, "Tirar esta parada", faixa.Tirar, 28); var alfa = new Regua("Transparência", 0, 100, 0, v => faixa.Transparencia(v / 100), Regua.Porcento);
                c.Add(Montar.Linha("Cor da parada", Kit.Fila(lixo, cor))); c.Add(Regua.Junto(alfa)); var angulo = new Regua("Ângulo", 0, 360, 90, v => _m.Mudar("angulo", x => x with { Gradiente = x.Gradiente with { Angulo = Math.Round(v) } }), v => Math.Round(v) + "°"); c.Add(Regua.Junto(angulo));
                void Parada() { cor.Por(faixa.Vez.Cor); alfa.Por((1 - faixa.Vez.Alfa) * 100); lixo.IsEnabled = faixa.Paradas.Count > 2; } faixa.Escolheu += Parada;
                _situar.Add(() => { Peca.Marcar(jeito, C.Gradiente.Radial); faixa.Por(C.Gradiente.Paradas); Parada(); angulo.Por(C.Gradiente.Angulo); angulo.Visibility = Peca.Se(!C.Gradiente.Radial); });
            }
            else c.Add(Montar.Linha("Preenchimento", Tinta("cor", t == TipoDeCamada.Moldura, x => x.Cor, (x, v) => x with { Cor = v }), 0));
            c.Add(Montar.Linha("Borda", Tinta("borda", true, x => x.Espessura > 0 ? x.Borda : null, (x, v) => v == null ? x with { Borda = null, Espessura = 0 } : x with { Borda = v, Espessura = x.Espessura > 0 ? x.Espessura : Grosso() })));
            Regua R(string nome, string k, double ate, Func<Camada, double> le, Func<Camada, double, Camada> poe) { var r = new Regua(nome, 0, ate, 0, v => _m.Mudar(k, x => poe(x, Math.Round(v))), v => Math.Round(v) + " px"); _situar.Add(() => r.Por(le(C))); return r; }
            double lado = Math.Min(_m.Atual.Tela.W, _m.Atual.Tela.H); c.Add(Regua.Junto(R("Espessura", "espessura", Math.Max(20, Math.Round(lado / 6)), x => x.Espessura, (x, v) => x with { Espessura = v, Borda = x.Borda ?? "#FFFFFF" }))); c.Add(Regua.Junto(R("Raio dos cantos", "raio", Math.Max(50, Math.Round(lado / 2)), x => x.Raio, (x, v) => x with { Raio = v })));
            return Peca.Cartao(c.ToArray());
        }
        double Grosso() => Math.Max(2, Math.Round(Math.Min(_m.Atual.Tela.W, _m.Atual.Tela.H) * 0.01));

        // ------------------------------------------------ texto ------------------------------------------------

        FrameworkElement Texto()
        {
            var t = _texto = Kit.Estilo(new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Height = 74, MaxLength = 2000, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "MultiBox");
            t.TextChanged += (_, __) => { if (!_quieto) _m.Escrever("texto", l => l with { Texto = t.Text }); }; t.LostKeyboardFocus += (_, __) => _m.Historico.Fechar(); _situar.Add(() => { if (!t.IsKeyboardFocused && t.Text != C.Letra.Texto) t.Text = C.Letra.Texto; }); return Peca.Cartao(t);
        }

        // ------------------------------------------------ projeto ------------------------------------------------

        bool _soTela;
        FrameworkElement Projeto()
        {
            var w = new CaixaDeNumero("px", () => _m.Atual.Tela.W, v => { if (v >= 1) { double h = _m.Atual.Tela.H; _m.MudarTela(v, h, !_soTela); } }); var h = new CaixaDeNumero("px", () => _m.Atual.Tela.H, v => { if (v >= 1) { var t = _m.Atual.Tela; if (_soTela) _m.MudarTela(t.W, v, false); else _m.MudarTela(Math.Round(t.W * v / t.H), v, true); } }); _situar.Add(() => { w.Por(_m.Atual.Tela.W); h.Por(_m.Atual.Tela.H); });
            var jeito = Peca.Partes<bool>("Fotos.Tela", 2, v => _soTela = v, (false, "Redimensionar tudo", null), (true, "Só a área", null)); Peca.Marcar(jeito, _soTela); jeito.Margin = new Thickness(0, 10, 0, 0); return Peca.Cartao(Dois("Largura", w, "Altura", h), jeito);
        }

        // ------------------------------------------------ para todas ------------------------------------------------

        static Grid Dois(string a, UIElement x, string b, UIElement y, UIElement meio = null)
        {
            StackPanel P(string n, UIElement e) => new() { Children = { new TextBlock { Text = n, FontSize = 12, Margin = new Thickness(0, 0, 0, 5) }, e } }; var g = Kit.Colunas("*", meio == null ? "8" : "32", "*"); g.Children.Add(P(a, x)); g.Children.Add(Kit.Em(P(b, y), 2)); if (meio != null) g.Children.Add(Kit.Em(meio, 1)); return g;
        }

        FrameworkElement Medidas()
        {
            bool texto = C.Tipo == TipoDeCamada.Texto;
            void Tam(double w, double h, bool peloW)
            {
                if (C is not { Presa: false } c || w < 1 && peloW || h < 1 && !peloW) return; if (texto) { _m.Escrever(null, l => l, Math.Max(c.Letra.Corpo, w)); return; }
                if (_proporcao) { if (peloW) h = Math.Max(1, c.H * w / c.W); else w = Math.Max(1, c.W * h / c.H); } w = Math.Min(w, 60000); h = Math.Min(h, 60000); _m.Reformar(null, x => x with { W = w, H = h });
            }
            var w = new CaixaDeNumero("px", () => C?.W ?? 0, v => Tam(v, C.H, true)); var h = new CaixaDeNumero("px", () => C?.H ?? 0, v => Tam(C.W, v, false)); var x = new CaixaDeNumero("px", () => C?.X - _m.Atual.Tela.X ?? 0, v => Lugar(v, null)); var y = new CaixaDeNumero("px", () => C?.Y - _m.Atual.Tela.Y ?? 0, v => Lugar(null, v));
            void Lugar(double? a, double? b) { if (C is { Presa: false }) _m.Mudar(null, k => k with { X = a + _m.Atual.Tela.X ?? k.X, Y = b + _m.Atual.Tela.Y ?? k.Y }); }
            var elo = Dicas.Proporcao(Kit.Chave("ChaveIcone", Kit.Glifo("\uE71B", 12), null, v => _proporcao = v)); elo.IsChecked = _proporcao; elo.Width = elo.Height = 26; elo.VerticalAlignment = VerticalAlignment.Bottom; elo.Margin = new Thickness(0, 0, 0, 2); if (texto) elo.Visibility = Visibility.Hidden;
            var g = Dois("X", x, "Y", y); g.ColumnDefinitions[1].Width = new GridLength(32); g.Margin = new Thickness(0, 10, 0, 0);
            var giro = new Regua("Rotação", -180, 180, 0, v => { if (C is { Presa: false }) _m.Mudar("giro", c => c with { Giro = Math.Round(v) }); }, v => CaixaDeNumero.Escrever(v) + "°"); Regua.Junto(giro, 10);
            _situar.Add(() => { w.Por(C.W); h.Por(C.H); x.Por(C.X - _m.Atual.Tela.X); y.Por(C.Y - _m.Atual.Tela.Y); giro.Por(C.Giro); w.IsEnabled = x.IsEnabled = y.IsEnabled = giro.IsEnabled = !C.Presa; h.IsEnabled = !C.Presa && !texto; }); return Peca.Cartao(Dois("Largura", w, "Altura", h, elo), g, giro);
        }

        FrameworkElement Acoes()
        {
            var tras = Montar.Icone("\uE747", "Enviar para trás", () => _m.Empilhar(_m.CamadaId, -1)); var frente = Montar.Icone("\uE746", "Trazer para frente", () => _m.Empilhar(_m.CamadaId, 1)); var lixo = Montar.Icone(Icone.Lixeira, "Excluir (Delete)", () => _m.Excluir(_m.CamadaId));
            var trava = Dicas.Cadeado(Kit.Chave("ChaveIcone", null, null, _ => _m.Travar(_m.CamadaId))); trava.Width = trava.Height = 30; _situar.Add(() => { int i = _m.Atual.Onde(C.Id); tras.IsEnabled = i > 0; frente.IsEnabled = i < _m.Atual.Camadas.Count - 1; lixo.IsEnabled = !C.Presa; trava.IsChecked = C.Presa; trava.Content = Kit.Glifo(C.Presa ? "\uE72E" : "\uE785", 13); });
            var g = Kit.Colunas("*", "Auto"); g.Children.Add(Kit.Fila(tras, frente, Montar.Icone(Icone.Copiar, "Duplicar (Ctrl+D)", () => _m.Duplicar(_m.CamadaId)), lixo)); g.Children.Add(Kit.Em(trava, 1)); var b = Peca.Cartao(g); b.Padding = new Thickness(6, 4, 6, 4); return b;
        }

        // ------------------------------------------------ padrões ------------------------------------------------

        FrameworkElement Padroes()
        {
            var t = C.Tipo; var nome = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }; Button lista = null; var novo = Kit.Estilo(new TextBox { Tag = "Nome do padrão", MaxLength = 40 }, "FieldBox"); var criar = Kit.Colunas("*", "8", "Auto"); var ok = Peca.Botao("BotaoLargo", "Salvar", null, () => Guardar()); ok.MinWidth = 68; criar.Children.Add(novo); criar.Children.Add(Kit.Em(ok, 2)); criar.Margin = new Thickness(0, 8, 0, 0); criar.Visibility = Visibility.Collapsed;
            void Guardar() { var n = novo.Text.Trim(); if (n == "" || C == null) return; PresetStore.Guardar(t, Padrao.De(n, C)); criar.Visibility = Visibility.Collapsed; Atualizar(); }
            novo.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Guardar(); } else if (e.Key == Key.Escape) { e.Handled = true; criar.Visibility = Visibility.Collapsed; } }; lista = Kit.Botao("Caixa", nome, null, () => Suspensa.Abrir(lista, lista.ActualWidth + 38, s => Listar(s, t)));
            var guarda = Dicas.Guardar(Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Salvar, 13), null, () => { bool abre = criar.Visibility != Visibility.Visible; criar.Visibility = Peca.Se(abre); if (!abre) return; novo.Text = "Padrão " + (PresetStore.De(t).Count + 1); Dispatcher.BeginInvoke(() => { novo.Focus(); novo.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input); })); guarda.Width = guarda.Height = 30;
            var g = Kit.Colunas("62", "*", "8", "30"); g.Children.Add(new TextBlock { Text = "Padrão", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center }); g.Children.Add(Kit.Em(lista, 1)); g.Children.Add(Kit.Em(guarda, 3)); _situar.Add(() => { var p = Padrao.De("", C); nome.Text = DeFabrica(p) ? "De fábrica" : PresetStore.De(t).FirstOrDefault(x => x with { Nome = "" } == p)?.Nome ?? "Personalizado"; }); return Peca.Cartao(g, criar);
        }
        static bool DeFabrica(Padrao p) => p.Ajustes?.Equals(Ajustes.Nenhum) == true;

        void Listar(Suspensa s, TipoDeCamada t)
        {
            s.Limpar(); if (C == null) return; var agora = Padrao.De("", C); if (t == TipoDeCamada.Foto) s.Item("De fábrica", DeFabrica(agora), () => _m.Mudar(null, c => c with { Ajustes = Ajustes.Nenhum })); else if (PresetStore.De(t).Count == 0) s.Nota("Nenhum padrão salvo. O disquete guarda a aparência de agora.");
            foreach (var p in PresetStore.De(t))
            {
                var nome = new InlineName { Margin = new Thickness(10, 0, 0, 0), IsHitTestVisible = false }; nome.Rotulo.Text = p.Nome; nome.Mudou += n => { PresetStore.Renomear(t, p, n); Listar(s, t); Atualizar(); }; var linha = Kit.Botao("LinhaMenu", new TextBlock(), null, () => { if (nome.Editando) return; Suspensa.Fechar(); _m.Aplicar(p); }); if (p with { Nome = "" } == agora) linha.Tag = "on";
                var l = Montar.Icone(Icone.Lapis, "Renomear", () => { nome.IsHitTestVisible = true; nome.Editar(); }, 26); var x = Montar.Icone(Icone.Lixeira, "Excluir", () => { PresetStore.Excluir(t, p); Listar(s, t); Atualizar(); }, 26); var g = Kit.Colunas("*", "Auto"); var botoes = Kit.Fila(l, x); botoes.Margin = new Thickness(0, 0, 30, 0); Grid.SetColumnSpan(linha, 2); g.Children.Add(linha); g.Children.Add(nome); g.Children.Add(Kit.Em(botoes, 1)); s.Por(g);
            }
        }
    }
}
