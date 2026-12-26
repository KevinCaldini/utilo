using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// O Personalizado e os perfis, que são a mesma página: a coluna das peças, o desenho com os avisos embaixo e o cartão de configuração à
    /// direita. Mudar aqui não mexe nas luzes; quem mexe é "Aplicar efeito".
    /// </summary>
    sealed class WorkspacePage : Grid
    {
        readonly UtiloRgbView _v;
        readonly Perfil _perfil;        // nulo: o Personalizado
        readonly PilulaDoEstado _estado = new();
        readonly Button _descartar;
        readonly TextBox _nome;
        readonly Dictionary<string, RadioButton> _pecas = [];
        readonly StackPanel _partes = new() { Orientation = Orientation.Horizontal, Height = 26 };
        readonly SchematicPreviewControl _desenho = new();
        readonly WarningsPanel _avisos;
        readonly LightPanel _luz;
        PcMap _pc = PcMap.Vazio;
        string _parte, _sub;

        public WorkspacePage(UtiloRgbView v, Perfil perfil)
        {
            _v = v; _perfil = perfil;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition());

            // ---- nome, situação e o que fazer com o perfil ----
            var topo = Kit.Colunas("Auto", "*", "Auto", "Auto", "Auto"); topo.Height = 32; topo.Margin = new Thickness(0, 0, 0, Tokens.Respiro);
            if (perfil == null) topo.Children.Add(new TextBlock { Text = "Personalizado", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
            else
            {
                _nome = Kit.Estilo(new TextBox { Text = perfil.Nome, Width = 240, Height = 32, MaxLength = Perfil.MaiorNome, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Padding = new Thickness(10, 4, 8, 5), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Nome do perfil" }, "FieldBox");
                _nome.PreviewKeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; if (e.Key == Key.Escape) _nome.Text = _perfil.Nome; Keyboard.ClearFocus(); GuardarNome(); } };
                _nome.LostKeyboardFocus += (_, __) => GuardarNome();
                topo.Children.Add(_nome);
            }
            topo.Children.Add(Kit.Em(_estado, 2));
            _descartar = Peca.Botao("BotaoDescartar", "Descartar alterações", null, Descartar); _descartar.Height = 32; _descartar.Margin = new Thickness(16, 0, 0, 0); topo.Children.Add(Kit.Em(_descartar, 3));
            if (perfil != null) { var x = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Lixeira, 14), "Excluir perfil", () => _v.Excluir(perfil)); x.Margin = new Thickness(Tokens.Respiro, 0, 0, 0); topo.Children.Add(Kit.Em(x, 4)); }
            Children.Add(topo);

            // ---- as três regiões, com 8 px entre elas ----
            var tres = Kit.Colunas("100", "8", "*", "8", "340");
            var pecas = new StackPanel();
            Componente(pecas, Parte.Placa, Desenhos.Placa); Componente(pecas, Parte.Ram, Desenhos.Memoria); Componente(pecas, Parte.Saidas, Desenhos.Saida); Componente(pecas, Parte.Video, Desenhos.Video); Componente(pecas, Parte.Outros, Desenhos.Outros);
            tres.Children.Add(pecas);

            var meio = new Grid();
            meio.RowDefinitions.Add(new RowDefinition { Height = new GridLength(55, GridUnitType.Star) }); meio.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.Respiro) }); meio.RowDefinitions.Add(new RowDefinition { Height = new GridLength(45, GridUnitType.Star) });
            var cartao = new Border { CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Padding = new Thickness(11) };
            Cores.Pintar(cartao, Border.BackgroundProperty, Tokens.Cartao); Cores.Pintar(cartao, Border.BorderBrushProperty, Bordas.Cartao);
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            _desenho.Margin = new Thickness(0, 8, 0, 0);
            g.Children.Add(_partes); g.Children.Add(Kit.Em(_desenho, 0, 1)); cartao.Child = g;
            _avisos = new WarningsPanel(v);
            meio.Children.Add(cartao); meio.Children.Add(Kit.Em(_avisos, 0, 2)); tres.Children.Add(Kit.Em(meio, 2));

            _luz = new LightPanel(this); tres.Children.Add(Kit.Em(_luz, 4));
            Children.Add(Kit.Em(tres, 0, 1));

            _desenho.Escolheu += c => Escolher(_parte, c == _sub ? null : c);
            _desenho.MudouFita += (p, n) => { RgbProfileStorage.Valor.Fitas[RgbEffectEngine.ChaveDaFita(p.Aparelho, p.Zona)] = n; RgbProfileStorage.Touch(); RgbEffectEngine.Fitas(); };
            _desenho.VerExemplo += () => _v.Flutuar(new LedCountDemo());
        }

        void Componente(Panel onde, string parte, string desenho)
        {
            var traco = new System.Windows.Shapes.Path { Data = Geometry.Parse(desenho), StrokeThickness = 1.4, Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Center, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            traco.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding { RelativeSource = System.Windows.Data.RelativeSource.Self, Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty) });
            var nome = new TextBlock { Text = Parte.Nome(parte), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 7, 0, 0), LineHeight = 14, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            var b = Kit.Estilo(new RadioButton { Content = new StackPanel { Children = { traco, nome } }, GroupName = "Utilo.RGB.Pecas." + GetHashCode(), Height = 92, Margin = new Thickness(0, 0, 0, Tokens.Respiro) }, "PecaDoPc");
            b.Click += (_, __) => Escolher(parte, null);
            onde.Children.Add(b); _pecas[parte] = b;
        }

        static Preferencias P => RgbProfileStorage.Valor;

        /// <summary>A cena à vista.</summary>
        public Cena Cena => _perfil == null ? P.Personalizado : _perfil.Atual;
        public PcMap Pc => _pc;
        /// <summary>A chave da luz à vista. Nulo: a do PC inteiro.</summary>
        public string Chave => Cena.Sincronizar || _parte == null ? null : _sub ?? _pc.Chave(_parte);
        public Luz Luz => Cena.Da(Chave);
        public bool EhPerfil => _perfil != null;
        public bool TemRascunho => _perfil?.Rascunho != null;
        public string NomeDaParte => Cena.Sincronizar ? "Todo o PC" : _parte == null ? "" : _sub == null ? Parte.Nome(_parte) : _pc.De(_sub).FirstOrDefault()?.Nome;

        // ---------------- mudar ----------------

        /// <summary>A pessoa mexeu na luz à vista.</summary>
        public void Mudar(Action<Luz> faz)
        {
            var c = Escrever();
            if (!c.Sincronizar && _sub == null && Chave != null) c.Juntar(Chave);
            faz(c.Editar(Chave)); Mudou();
        }

        public void Sincronizar(bool sim) { if (Cena.Sincronizar == sim) return; Escrever().Sincronizar = sim; _sub = null; Mudou(); Montar(); }

        /// <summary>No perfil, o que a pessoa muda fica num rascunho até "Salvar no perfil".</summary>
        Cena Escrever() => _perfil == null ? P.Personalizado : _perfil.Rascunho ??= _perfil.Cena.Copia();

        void Mudou()
        {
            if (_perfil?.Rascunho != null && _perfil.Rascunho.Igual(_perfil.Cena)) _perfil.Rascunho = null;
            RgbProfileStorage.Touch();
            _desenho.Luz(_pc, Cena); _avisos.Atualizar(Cena); _luz.Rodape();
            _descartar.Visibility = Peca.Se(TemRascunho);
            if (_perfil != null) _v.PintarPerfil(_perfil);
        }

        void Descartar() { if (_perfil == null) return; _perfil.Rascunho = null; RgbProfileStorage.Touch(); _sub = null; Montar(); _v.PintarPerfil(_perfil); }

        public void Salvar()
        {
            if (_perfil == null) { _v.GuardarPersonalizado(); return; }
            if (_perfil.Rascunho == null) return;
            _perfil.Cena = _perfil.Rascunho; _perfil.Rascunho = null; RgbProfileStorage.Touch();
            _v.MudouPerfil(); Montar(); _v.Dizer("Perfil salvo.");
        }

        public void Aplicar() => _v.Aplicar(Cena, _perfil == null ? UtiloRgbView.Personalizado : "perfil:" + _perfil.Id);

        void GuardarNome()
        {
            var n = _nome.Text.Trim();
            if (n.Length == 0) { _nome.Text = _perfil.Nome; return; }
            if (n == _perfil.Nome) return;
            _perfil.Nome = n; RgbProfileStorage.Touch(); _v.MudouPerfil();
        }

        public void Renomear() => Dispatcher.BeginInvoke(() => { _nome?.Focus(); _nome?.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);

        // ---------------- mostrar ----------------

        public void Abrir() { _pc = _v.Estado.Pc; Montar(); }
        public void Repintar() { if (IsVisible) Montar(); }

        /// <summary>A conexão, as peças ou o programa mudaram.</summary>
        public void Atualizar()
        {
            if (!ReferenceEquals(_pc, _v.Estado.Pc)) { _pc = _v.Estado.Pc; Montar(); return; }
            _estado.Atualizar(_v.Estado); _avisos.Atualizar(Cena); _luz.Rodape();
        }

        void Escolher(string parte, string sub) { _parte = parte; _sub = sub; Montar(); }

        void Montar()
        {
            _estado.Atualizar(_v.Estado); _descartar.Visibility = Peca.Se(TemRascunho);
            bool pronto = _v.Estado.Pronto;
            if (_parte == null || !_pc.Tem(_parte)) { _parte = new[] { Parte.Placa, Parte.Ram, Parte.Saidas, Parte.Video, Parte.Outros }.FirstOrDefault(_pc.Tem); _sub = null; }
            if (_sub != null && !_pc.De(_sub).Any()) _sub = null;
            foreach (var (p, b) in _pecas)
            {
                bool tem = _pc.Tem(p);
                b.IsEnabled = tem; b.IsChecked = p == _parte;
                b.ToolTip = tem ? null : pronto ? "Não encontrada pelo OpenRGB" : "Esperando o OpenRGB";
                if (p == Parte.Outros) b.Visibility = Peca.Se(tem);
            }
            Partes();
            _desenho.Mostrar(_pc, Cena, _parte, _sub, _parte == null ? pronto ? "Nenhuma peça com luz" : "As luzes do seu PC aparecem aqui quando o OpenRGB estiver aberto" : null);
            _avisos.Atualizar(Cena); _luz.Montar();
        }

        /// <summary>Com cada parte por si: escolher o conjunto ou um pedaço dele.</summary>
        void Partes()
        {
            _partes.Children.Clear();
            var la = _parte == null ? [] : _pc.De(_parte).ToList();
            if (Cena.Sincronizar || la.Count < 2)
            {
                var t = new TextBlock { Text = _parte == null ? "Seu PC" : Parte.Nome(_parte), FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                _partes.Children.Add(t);
                if (_parte != null && la.Count > 0) { var f = Peca.Fraco(string.Join(", ", la.Select(p => p.Aparelho.Nome).Distinct())); f.Margin = new Thickness(10, 1, 0, 0); f.VerticalAlignment = VerticalAlignment.Center; f.TextWrapping = TextWrapping.NoWrap; _partes.Children.Add(f); }
                return;
            }
            void Por(string nome, string chave)
            {
                var b = Kit.Estilo(new RadioButton { Content = nome, IsChecked = _sub == chave, GroupName = "Utilo.RGB.Partes." + GetHashCode(), Height = 26, FontSize = 11.5, Margin = new Thickness(0, 0, 6, 0) }, "Ladrilho");
                b.Click += (_, __) => Escolher(_parte, chave);
                _partes.Children.Add(b);
            }
            Por("Tudo junto", null);
            foreach (var p in la.Take(7)) Por(p.Nome, p.Chave);
        }
    }

    /// <summary>Os desenhos das peças na coluna, no traço dos ícones do Windows (24 x 24).</summary>
    static class Desenhos
    {
        public const string Placa = "M5,3 H19 A2,2 0 0 1 21,5 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 V5 A2,2 0 0 1 5,3 Z M7,7 H13 V13 H7 Z M16.5,6.5 V13.5 M7,17 H13 M16,17 H17",
            Memoria = "M2.5,7 H21.5 V16 H2.5 Z M6,10 H9 V13 H6 Z M10.5,10 H13.5 V13 H10.5 Z M15,10 H18 V13 H15 Z M5,16 V18.5 M8.5,16 V18.5 M12,16 V18.5 M15.5,16 V18.5 M19,16 V18.5",
            Saida = "M3,4 H12 V9 H3 Z M5.5,6.5 H5.6 M9.4,6.5 H9.5 M7.5,9 V14 A3,3 0 0 0 10.5,17 H12 M12,14.5 H21 V19.5 H12 Z M15,17 H15.1 M18,17 H18.1",
            Video = "M3,4 V20 M3,6 H21.5 V16 H3 M9,8.2 A2.8,2.8 0 1 1 8.99,8.2 Z M16.5,8.2 A2.8,2.8 0 1 1 16.49,8.2 Z M6,16 V18.5 H13 V16",
            Outros = "M4,5 H20 V15 H4 Z M9,19 H15 M12,15 V19";
    }
}
