using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Utilo.Addons.BrilhoTela
{
    /// <summary>As configurações de uma tela.</summary>
    sealed class PaginaDaTela : StackPanel, IPagina
    {
        readonly Tela _t;
        readonly StackPanel _atalhos = new(), _imagem = new();
        readonly Border _cartaoDaImagem;
        readonly TextBlock _secaoDaImagem;
        LinhaDeRegua _contraste, _volume;
        string _entradas, _reguas;

        public string Titulo => _t.Nome;

        public PaginaDaTela(BrilhoView v, Tela t)
        {
            _t = t;
            var c = t.Config;

            Children.Add(PecasDoPainel.Secao("Atalhos das entradas"));
            Children.Add(PecasDoPainel.Cartao(_atalhos));

            bool pode = Central.Ligadas.Count > 1;
            Children.Add(PecasDoPainel.Secao("Sincronização"));
            var linha = PecasDoPainel.Linha("\uE71B", "Vincular esta configuração às outras telas",
                pode ? "O brilho e a temperatura escolhidos aqui valem para todas as telas." : "Disponível com duas telas ou mais.", out var lugar);
            lugar.Child = PecasDoPainel.Chave(c.Vinculada && pode, sim =>
            {
                c.Vinculada = sim; Settings.Mudou();
                if (sim && t.Responde != null) { Central.Brilho(t, t.Brilho); Central.PorTemperatura(t, c.Temperatura); }
            });
            lugar.IsEnabled = pode; linha.Opacity = pode ? 1 : .5;
            Children.Add(PecasDoPainel.Cartao(linha));

            _secaoDaImagem = PecasDoPainel.Secao("Imagem e som"); Children.Add(_secaoDaImagem);
            _cartaoDaImagem = PecasDoPainel.Cartao(_imagem); Children.Add(_cartaoDaImagem);

            Children.Add(PecasDoPainel.Secao("Tipo de tela"));
            Children.Add(Tipos());

            Children.Add(PecasDoPainel.Secao("Padrões"));
            Children.Add(Peca.Acao(Simbolo.Recarregar, "Restaurar padrões desta tela", () => v.Perguntar(
                "Restaurar os padrões desta tela? O brilho e a cor voltam ao que eram antes do Utilo, e os atalhos e o vínculo são apagados.", "Restaurar",
                // a página inteira é refeita com os valores novos, depois do clique
                () => { Central.Restaurar(t); Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) v.Refazer(t); })); })));

            Atualizar();
            t.Mudou += Atualizar;
        }

        public void Sair() => _t.Mudou -= Atualizar;

        void Atualizar() { Atalhar(); Imagem(); }

        // ---------------- atalhos ----------------

        void Atalhar()
        {
            var l = _t.Entradas;
            var chave = string.Join(",", l.Select(e => e.Codigo)) + (_t.Capacidades == null ? "?" : "");
            if (chave == _entradas || Capturador.Gravando) return;
            _entradas = chave; _atalhos.Children.Clear();
            if (l.Count < 2)
            {
                _atalhos.Children.Add(Peca.Nota(_t.Dados.Interna ? "A tela do notebook não tem entradas para trocar."
                    : _t.Responde != false && _t.Capacidades == null ? "Procurando as entradas desta tela…" : "Esta tela não informa entradas que possam ser trocadas pelo PC."));
                return;
            }
            foreach (var e in l) _atalhos.Children.Add(new Capturador(_t, e.Codigo.ToString(), "\uE7F4", e.Nome));
            _atalhos.Children.Add(new Capturador(_t, Atalhos.Proxima, "\uE72A", "Próxima entrada"));
            _atalhos.Children.Add(new Capturador(_t, Atalhos.Anterior, Simbolo.Voltar, "Entrada anterior"));
            var nota = Peca.Nota("Funcionam com o painel fechado e com outro aparelho na tela. Alguns monitores mais antigos ou básicos ignoram o PC enquanto mostram outra entrada: é uma limitação deles.");
            nota.Margin = new Thickness(0, 8, 0, 0); _atalhos.Children.Add(nota);
        }

        // ---------------- contraste e volume (só o que o monitor tem) ----------------

        void Imagem()
        {
            var tem = (_t.Contraste != null ? "c" : "") + (_t.Volume != null ? "v" : "");
            if (tem != _reguas)
            {
                _reguas = tem; _imagem.Children.Clear(); _contraste = _volume = null;
                if (_t.Contraste != null) _imagem.Children.Add(_contraste = new LinhaDeRegua(Peca.Nome("\uE793", "Contraste"), v => Central.Contraste(_t, v), () => _t.Config.ContrasteDeAntes ?? 50, 100) { Height = 38 });
                if (_t.Volume != null) _imagem.Children.Add(_volume = new LinhaDeRegua(Peca.Nome("\uE767", "Volume"), v => Central.Volume(_t, v), () => 50, 100) { Height = 38 });
                _secaoDaImagem.Visibility = _cartaoDaImagem.Visibility = tem == "" ? Visibility.Collapsed : Visibility.Visible;
            }
            _contraste?.Por(_t.Contraste); _volume?.Por(_t.Volume);
        }

        // ---------------- tipo ----------------

        FrameworkElement Tipos()
        {
            var g = new Grid { Margin = Tokens.CartaoMargem };
            var todos = new (string Id, string Nome)[] { ("auto", "Automático"), ("Monitor", "Monitor"), ("TV", "TV"), ("Mini", "Mini-Display"), ("Laptop", "Laptop"), ("Celular", "Celular") };
            for (int i = 0; i < 5; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 1 ? new GridLength(8) : new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) }); g.RowDefinitions.Add(new RowDefinition());
            var botoes = new List<(string Id, Botao B)>();
            void Marcar() { foreach (var (id, b) in botoes) b.Ativo = _t.Config.Tipo == id; }
            for (int i = 0; i < todos.Length; i++)
            {
                var (id, nome) = todos[i];
                var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var tipo = id == "auto" ? _t.Dados.Tipo : Enum.Parse<Tipo>(id);
                p.Children.Add(new Silhueta(tipo, tipo == Tipo.Monitor ? _t.Dados.Proporcao : 16 / 9.0) { Height = 34, MaxWidth = 90 });
                var n = Peca.Texto(nome, 12); n.HorizontalAlignment = HorizontalAlignment.Center; n.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(n);
                var b = new Botao(p, () => { _t.Config.Tipo = id; Settings.Mudou(); Marcar(); }) { Height = 82 };
                Grid.SetColumn(b, i % 3 * 2); Grid.SetRow(b, i / 3 * 2);
                botoes.Add((id, b)); g.Children.Add(b);
            }
            Marcar();
            return g;
        }
    }

    /// <summary>As configurações gerais: o tema e a volta de tudo ao padrão.</summary>
    sealed class PaginaGeral : StackPanel, IPagina
    {
        public string Titulo => "Configurações Gerais";
        public void Sair() { }

        public PaginaGeral(BrilhoView v)
        {
            Children.Add(PecasDoPainel.Secao("Aparência", primeira: true));
            var tema = PecasDoPainel.Linha("\uE790", "Tema", null, out var lugar);
            lugar.Child = PecasDoPainel.Escolha(ThemeKit.Temas, Tema.Escolha, Tema.AoClicar);
            Children.Add(PecasDoPainel.Cartao(tema));

            Children.Add(PecasDoPainel.Secao("Padrões"));
            Children.Add(Peca.Acao(Simbolo.Recarregar, "Restaurar padrões de todas as telas", () => v.Perguntar("Tem certeza que deseja restaurar todas as telas para os padrões?", "Restaurar", Central.RestaurarTodas)));
        }
    }

    /// <summary>
    /// Uma linha de atalho: o nome da entrada, a caixa que grava (Esc ou clique fora cancela) e o X que tira. Uma combinação que não pode ser usada (já é de outra
    /// tela, por exemplo) não entra: a própria caixa diz de quem ela é e continua esperando outra. O atalho de antes só sai quando um novo é aceito.
    /// </summary>
    sealed class Capturador : Grid
    {
        static Capturador _atual;
        readonly Tela _t; readonly string _acao;
        readonly TextBlock _teclas; readonly Botao _caixa; readonly Button _tirar;

        public static bool Gravando => _atual != null;

        public Capturador(Tela t, string acao, string glifo, string nome)
        {
            _t = t; _acao = acao; MinHeight = 38;
            ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Children.Add(Peca.Nome(glifo, nome));
            _teclas = Peca.Texto("", 12); _teclas.HorizontalAlignment = HorizontalAlignment.Center; _teclas.Margin = new Thickness(10, 4, 10, 5); _teclas.TextAlignment = TextAlignment.Center;
            _caixa = new Botao(_teclas, Clicar) { Height = double.NaN, MinHeight = 30, Margin = new Thickness(8, 4, 0, 4), VerticalAlignment = VerticalAlignment.Center };
            Children.Add(Peca.Na(_caixa, 1));
            _tirar = new Button { Width = 28, Height = 28, Margin = new Thickness(4, 0, -4, 0), ToolTip = "Tirar o atalho", Content = new TextBlock { Text = Simbolo.Tirar, FontFamily = Peca.Icones, FontSize = Tokens.Icone } };
            _tirar.SetResourceReference(StyleProperty, "IconButton");
            _tirar.Click += (_, __) => { Cancelar(); Atalhos.Por(_t, _acao, null); Mostrar(); };
            Children.Add(Peca.Na(_tirar, 2));
            Mostrar();
        }

        void Mostrar()
        {
            Aviso(null);
            _t.Config.Atalhos.TryGetValue(_acao, out var s);
            _teclas.Text = Atalhos.Texto(s); _teclas.Foreground = s == null ? Tema.Fraco : Tema.Texto;
            _caixa.Ativo = false; _tirar.Visibility = s == null ? Visibility.Collapsed : Visibility.Visible;
        }

        void Clicar()
        {
            if (_atual == this) { Cancelar(); return; }
            Cancelar();
            _atual = this; _caixa.Ativo = true; _teclas.Foreground = Tema.Texto;
            Gravar();
        }

        void Gravar()
        {
            // depois de um aviso, ele fica até a pessoa soltar as teclas e começar outra combinação
            bool comecou = false, soltou = false;
            Gravador.Iniciar(
                t =>
                {
                    if (_atual != this) return;
                    if (_caixa.Alerta)
                    {
                        if (t == Gravador.Pedido) { soltou = comecou; comecou = true; return; }
                        if (!soltou) return;
                        Aviso(null); _teclas.Foreground = Tema.Texto;
                    }
                    _teclas.Text = t;
                },
                (mods, vk) =>
                {
                    if (_atual != this) return;
                    if (Atalhos.Por(_t, _acao, $"{mods}:{vk}") is { } motivo) { Aviso(motivo); Gravar(); return; }
                    _atual = null; Mostrar();
                },
                () => { if (_atual == this) { _atual = null; Mostrar(); } });
        }

        /// <summary>O motivo dentro da própria caixa, que cresce até caber; null volta ao normal.</summary>
        void Aviso(string motivo)
        {
            _caixa.Alerta = motivo != null;
            _teclas.TextWrapping = motivo == null ? TextWrapping.NoWrap : TextWrapping.Wrap;
            if (motivo == null) { _caixa.Width = Largura; return; }
            _teclas.Text = motivo; _teclas.Foreground = Tema.B("#FF99A4", "#C42B1C");
            _caixa.Width = 240 + (_tirar.IsVisible ? 0 : 28);
        }

        // sem o X, a caixa vai até a borda, na linha do que vem embaixo
        double Largura => _t.Config.Atalhos.ContainsKey(_acao) ? 150 : 178;

        public static void Cancelar() { if (_atual != null) Gravador.Parar(); }

        /// <summary>O clique em qualquer lugar fora da caixa que grava cancela.</summary>
        public static void CliqueFora(DependencyObject onde)
        {
            if (_atual == null) return;
            for (var d = onde; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d == _atual._caixa) return;
            Cancelar();
        }
    }
}
