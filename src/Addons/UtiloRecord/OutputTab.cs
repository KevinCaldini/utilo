using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>Aba Saída: a pasta, o nome e a divisão dos arquivos.</summary>
    sealed class BlocoDaPasta : Bloco
    {
        readonly TextBlock _pasta = new() { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis }, _exemplo = Peca.Fraco(); readonly TextBox _nome; readonly Border _divide, _mb, _min;

        public BlocoDaPasta(UtiloRecordView v)
        {
            var botoes = Kit.Colunas("*", "8", "*"); botoes.Margin = new Thickness(0, 8, 0, 0);
            botoes.Children.Add(Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Pasta, "Trocar pasta", 13), null, () => { if (v.Pasta("Onde salvar as gravações", Escolhas.Pasta) is { } p) Escolhas.Mudar(a => a.Pasta = p); }));
            botoes.Children.Add(Kit.Em(Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Abrir, "Abrir pasta", 13), null, () => v.Mostrar(Escolhas.Pasta, true)), 2));
            _nome = Pecas.Texto(t => Escolhas.Mudar(a => a.Modelo = string.IsNullOrWhiteSpace(t) ? "Gravação {data} {hora}" : t.Trim())); _nome.TextChanged += (_, __) => Exemplo();
            _exemplo.Margin = new Thickness(0, 6, 0, 0);
            _divide = Pecas.Partes<string>("Divide", 3, x => Escolhas.Mudar(a => { a.DividirMB = x == "mb" ? 4096 : 0; a.DividirMin = x == "min" ? 30 : 0; }), ("", "Nunca"), ("mb", "Por tamanho"), ("min", "Por tempo"));
            _mb = Pecas.Partes<int>("DivideMB", 4, x => Escolhas.Mudar(a => a.DividirMB = x), (1024, "1 GB"), (2048, "2 GB"), (4096, "4 GB"), (10240, "10 GB")); _min = Pecas.Partes<int>("DivideMin", 4, x => Escolhas.Mudar(a => a.DividirMin = x), (10, "10 min"), (30, "30 min"), (60, "1 h"), (120, "2 h"));
            _mb.Margin = _min.Margin = new Thickness(0, 8, 0, 0);
            Cartao = Peca.Cartao(Peca.Titulo("Pasta e nome"), _pasta, botoes,
                Pecas.Campo("Nome dos arquivos", Pecas.Grupo(_nome, _exemplo), Pecas.Info("Nome dos arquivos", "Escreva o que quiser. O que está entre chaves é trocado na hora de gravar: {data}, {hora}, {janela} e {qualidade}.")),
                Pecas.Campo("Dividir a gravação", Pecas.Grupo(_divide, _mb, _min), Pecas.Info("Dividir a gravação", "Em gravações longas, um arquivo novo começa sozinho ao chegar no limite. Nada se perde entre uma parte e outra.")));
        }

        void Exemplo()
        {
            var d = DateTime.Now; var t = (string.IsNullOrWhiteSpace(_nome.Text) ? "Gravação {data} {hora}" : _nome.Text).Replace("{data}", d.ToString("yyyy-MM-dd")).Replace("{hora}", d.ToString("HH.mm.ss")).Replace("{janela}", A.Fonte.Tipo == "janela" ? A.Fonte.Titulo ?? "" : "").Replace("{qualidade}", A.Qualidade);
            foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, ' ');
            _exemplo.Text = "Fica assim: " + t.Trim() + "." + A.Arquivo;
        }

        public override void Atualizar()
        {
            _pasta.Text = Escolhas.Pasta; _pasta.ToolTip = Escolhas.Pasta; if (!_nome.IsKeyboardFocused) _nome.Text = A.Modelo; Exemplo();
            Peca.Marcar(_divide, A.DividirMB > 0 ? "mb" : A.DividirMin > 0 ? "min" : ""); _mb.Visibility = Peca.Se(A.DividirMB > 0); _min.Visibility = Peca.Se(A.DividirMB == 0 && A.DividirMin > 0);
            Peca.Marcar(_mb, A.DividirMB); Peca.Marcar(_min, A.DividirMin);
        }
    }

    /// <summary>O replay: os últimos instantes, sempre prontos para salvar.</summary>
    sealed class BlocoDoReplay : Bloco
    {
        readonly CheckBox _liga; readonly Border _tempo; readonly TextBlock _guardado = Peca.Fraco(); readonly Button _salvar; readonly StackPanel _resto; string _antes;
        public BlocoDoReplay()
        {
            _liga = Pecas.Chave("Guardar os últimos instantes", Motor.LigarReplay, out var l, Pecas.Info("Replay", "Enquanto está ligado, o Utilo Record guarda os últimos instantes na memória, mesmo com a janela fechada. Aconteceu algo bom? Salve, e só esse trecho vira um arquivo.")); l.Margin = default;
            _tempo = Pecas.Partes<int>("Replay", 4, x => Escolhas.Mudar(a => a.ReplaySeg = x), (30, "30 s"), (60, "1 min"), (120, "2 min"), (300, "5 min")); _tempo.Margin = new Thickness(0, 8, 0, 0);
            _salvar = Kit.Botao("BotaoLargo", Peca.ComIcone(Icone.Salvar, "Salvar agora", 13), null, Motor.SalvarReplay); _salvar.Margin = new Thickness(0, 8, 0, 0); _guardado.Margin = new Thickness(0, 8, 0, 0);
            _resto = Pecas.Grupo(_guardado, _salvar); Cartao = Peca.Cartao(Peca.Titulo("Replay"), l, _tempo, _resto);
        }
        public override void Atualizar() { _liga.IsChecked = Motor.Replay; Peca.Marcar(_tempo, A.ReplaySeg == 0 ? 60 : A.ReplaySeg); _resto.Visibility = Peca.Se(Motor.Replay); }
        public override void Medir()
        {
            if (!Motor.Replay) return;
            var t = Quadros.ReplaySeg < 1 ? "Começando a guardar…" : $"Guardado: {Kit.Relogio(Quadros.ReplaySeg)} · {Quadros.ReplayMB} MB na memória"; if (t != _antes) _guardado.Text = _antes = t;
        }
    }

    /// <summary>Uma caixa de atalho global: clique e aperte as teclas. O X tira. Usada na aba Saída e em cada cena.</summary>
    sealed class CaixaDeAtalho : Grid
    {
        string _acao, _aviso; bool _gravando; readonly TextBlock _texto = new() { TextTrimming = TextTrimming.CharacterEllipsis }; readonly Button _tirar;

        public CaixaDeAtalho(string acao, double largura)
        {
            _acao = acao; ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var c = Kit.Botao("BotaoLargo", _texto, "Clique e aperte as teclas", Gravar); c.MinWidth = 128; c.MaxWidth = largura; c.Height = 30;
            _tirar = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 10), "Tirar atalho", () => { Atalhos.Por(_acao, null); Atualizar(); }); _tirar.Width = _tirar.Height = 28; _tirar.Margin = new Thickness(0, 0, 4, 0);
            // o X fica antes da caixa: com ou sem ele, todas as caixas acabam no mesmo lugar
            Children.Add(_tirar); Children.Add(Kit.Em(c, 1));
            // um clique em qualquer outro lugar, ou a página que sai, cancela
            IsVisibleChanged += (_, __) => { if (!IsVisible && _gravando) Gravador.Parar(); };
        }

        /// <summary>Outra ação na mesma caixa (a cena escolhida mudou).</summary>
        public void De(string acao) { if (acao != _acao) { if (_gravando) Gravador.Parar(); _acao = acao; } Atualizar(); }

        void Texto(string t) { _texto.Text = t; _texto.ToolTip = t; }

        void Gravar()
        {
            if (_gravando) { Gravador.Parar(); return; }
            Gravador.Iniciar(t => Texto(_aviso != null && t == Gravador.Pedido ? _aviso : t == Gravador.Pedido ? "Aperte as teclas…" : t),
                (mods, vk) =>
                {
                    _aviso = Atalhos.Por(_acao, mods + ":" + vk); _gravando = false;
                    // recusado: o motivo aparece na própria caixa, e ela continua esperando
                    if (_aviso != null) { Gravar(); return; }
                    Atualizar();
                },
                () => { _gravando = false; _aviso = null; Atualizar(); });
            _gravando = true;
        }

        public void Atualizar()
        {
            if (_gravando) return;
            var t = Atalhos.De(_acao); Texto(Atalhos.Texto(t)); _tirar.Visibility = t == null ? Visibility.Hidden : Visibility.Visible;
        }
    }

    /// <summary>Os atalhos globais do gravador. Os das cenas ficam em cada cena.</summary>
    sealed class BlocoDosAtalhos : Bloco
    {
        readonly List<CaixaDeAtalho> _caixas = new();

        public BlocoDosAtalhos()
        {
            var s = new StackPanel();
            foreach (var (id, nome) in Atalhos.Acoes)
            {
                var g = Kit.Colunas("*", "Auto"); g.Margin = new Thickness(0, s.Children.Count == 0 ? 0 : 8, 0, 0); var c = new CaixaDeAtalho(id, 200); _caixas.Add(c);
                var t = new TextBlock { Text = nome, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) };
                // as duas de passar de cena são um par: uma seta para cada lado
                if (id is "cena" or "cenaantes") { var seta = Kit.Glifo(id == "cena" ? Icone.Depois : Icone.Antes, 11); seta.Margin = new Thickness(0, 0, 8, 0); g.Children.Add(Kit.Fila(seta, t)); } else g.Children.Add(t);
                g.Children.Add(Kit.Em(c, 1)); s.Children.Add(g);
            }
            Cartao = Peca.Cartao(Pecas.Titulo("Atalhos", Pecas.Info("Atalhos", "Valem em qualquer programa, mesmo com esta janela fechada. \"Cena anterior\" e \"Próxima cena\" seguem a ordem das cenas na tela e dão a volta no fim. O atalho para ir direto a uma cena fica na aba Cenas, dentro da própria cena.")), s);
        }

        public override void Atualizar() { foreach (var c in _caixas) c.Atualizar(); }
    }
}
