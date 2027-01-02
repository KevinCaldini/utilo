using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>A primeira tela: as duas abas em cima e o conteúdo da escolhida embaixo.</summary>
    sealed class PaginaPrincipal : Grid, IPagina
    {
        readonly PainelView _v;
        readonly Grid _palco = new() { ClipToBounds = true };
        AbaDoTimer _timer;

        public string Titulo => "Desligar PC";
        public bool PodeVoltar() => true;

        public PaginaPrincipal(PainelView v)
        {
            _v = v;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition());
            Children.Add(new Abas(new[] { ("agendado", "Agendado / Escala"), ("timer", "Timer") }, Vigia.Atual.Aba, id =>
            {
                Vigia.Atual.Aba = id; Vigia.Gravar();
                Mostrar(id == "timer" ? 1 : -1);
            }) { Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro) });
            SetRow(_palco, 1); Children.Add(_palco);
            Mostrar(0);
            Vigia.Mudou += Refazer;
        }

        public void Sair() { Vigia.Mudou -= Refazer; _timer?.Sair(); }

        void Mostrar(int lado)
        {
            _timer?.Sair(); _timer = null;
            FrameworkElement nova = Vigia.Atual.Aba == "timer" ? _timer = new AbaDoTimer() : new AbaDosPerfis(_v);
            Peca.Trocar(_palco, Peca.Rolagem(nova), lado);
        }

        // um perfil mudou, o timer terminou: os cartões de novo, no mesmo lugar da rolagem
        void Refazer()
        {
            if (_timer != null) { _timer.Montar(); return; }
            double y = _palco.Children.OfType<ScrollViewer>().LastOrDefault()?.VerticalOffset ?? 0;
            // depois do clique: a chave que disparou isto está dentro do que vai ser trocado
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_timer != null || !IsLoaded) return;
                var r = Peca.Rolagem(new AbaDosPerfis(_v));
                Peca.Trocar(_palco, r, 0); r.ScrollToVerticalOffset(y);
            }), DispatcherPriority.Input);
        }
    }

    /// <summary>Os perfis guardados, um cartão para cada, com o próximo desligamento em cima.</summary>
    sealed class AbaDosPerfis : StackPanel
    {
        public AbaDosPerfis(PainelView v)
        {
            var c = Vigia.Atual; var agora = DateTimeOffset.Now;
            if (Vigia.Proximo() is { } m) Children.Add(Resumo(m, agora));
            foreach (var p in c.Perfis) Children.Add(Cartao(v, p, agora));
            if (c.Perfis.Count == 0)
            {
                var t = Peca.Nota("Crie um perfil para o PC desligar sozinho: em dias da semana ou pela sua escala de trabalho."); t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(30, 26, 30, 22);
                Children.Add(t);
            }
            Children.Add(Novo(v));
        }

        static Border Resumo(Marcado m, DateTimeOffset agora)
        {
            var textos = new StackPanel();
            textos.Children.Add(Peca.Texto(m.Adiado ? "Adiado para" : "Próximo desligamento", 12, "#A8A8A8"));
            var q = Peca.Texto(Agenda.Quando(m.Quando.LocalDateTime, agora.LocalDateTime), 17); q.FontWeight = FontWeights.SemiBold; q.Margin = new Thickness(0, 2, 0, 2); textos.Children.Add(q);
            textos.Children.Add(Peca.Texto($"{m.Nome}, em {Agenda.Falta(m.Quando - agora)}", 12, "#A8A8A8"));
            var g = Peca.Colunas("*", "Auto"); g.Children.Add(textos);
            if (m.Adiado) g.Children.Add(Peca.Na(PecasDoPainel.Botao("Cancelar", null, Vigia.PararAdiado), 1));
            return PecasDoPainel.Cartao(g);
        }

        static Border Cartao(PainelView v, Perfil p, DateTimeOffset agora)
        {
            var g = Peca.Colunas("Auto", "*", "Auto", "Auto");
            var quadro = Peca.Quadro(p.Icone, Paleta.De(p.Cor), 40); g.Children.Add(quadro);
            var textos = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var nome = Peca.Texto(p.Nome, 13.5); nome.FontWeight = FontWeights.SemiBold; textos.Children.Add(nome);
            var resumo = Peca.Texto(Agenda.Resumo(p), 12, "#A8A8A8"); resumo.Margin = new Thickness(0, 2, 0, 0); textos.Children.Add(resumo);
            if (p.Ligado && Vigia.Do(p) is { } q)
            {
                var t = Peca.Texto("Próximo: " + Agenda.Quando(q.LocalDateTime, agora.LocalDateTime), 12, "#A8A8A8"); t.Margin = new Thickness(0, 2, 0, 0); textos.Children.Add(t);
            }
            if (!p.Ligado) { quadro.Opacity = .5; textos.Opacity = .65; }
            g.Children.Add(Peca.Na(textos, 1));
            var chave = PecasDoPainel.Chave(p.Ligado, sim => Vigia.Ligar(p, sim)); chave.ToolTip = p.Ligado ? "Desligar este perfil" : "Ligar este perfil"; g.Children.Add(Peca.Na(chave, 2));

            var b = new Border { Child = g }; b.SetResourceReference(StyleProperty, "Card");
            IEnumerable<MenuDeContexto.Item> Itens() => new MenuDeContexto.Item[]
            {
                new(Simbolo.Lapis, "Editar", () => v.Editar(p)),
                new(Simbolo.Copiar, "Duplicar", () => Vigia.Duplicar(p)),
                new(Simbolo.Lixeira, "Excluir", () => v.Perguntar($"Excluir o perfil “{p.Nome}”? Ele deixa de desligar o PC.", "Excluir", () => Vigia.Excluir(p)), Perigo: true),
            };
            Button mais = null;
            mais = Peca.BotaoDeIcone(Simbolo.MaisOpcoes, 14, "Mais opções", () => MenuDeContexto.Abrir(mais, Itens(), false)); mais.Margin = new Thickness(6, 0, -6, 0); g.Children.Add(Peca.Na(mais, 3));
            Peca.Clicavel(b, () => "#0FFFFFFF", "#1AFFFFFF", () => v.Editar(p));
            b.MouseRightButtonUp += (_, e) => { e.Handled = true; MenuDeContexto.Abrir(b, Itens()); };
            return b;
        }

        static UIElement Novo(PainelView v)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var mais = PecasDoPainel.Glifo(Simbolo.Mais, 12, Peca.Cor("#F2F2F2")); mais.Margin = new Thickness(0, 1, 9, 0); s.Children.Add(mais); s.Children.Add(Peca.Texto("Novo perfil"));
            var g = new Grid { Height = 48, Margin = Tokens.CartaoMargem };
            var fundo = Peca.Clicavel(new Border { CornerRadius = Tokens.Raio, Child = s }, () => Peca.Nada, "#14FFFFFF", () => v.Editar(null));
            g.Children.Add(fundo);
            g.Children.Add(new System.Windows.Shapes.Rectangle { RadiusX = 8, RadiusY = 8, StrokeThickness = 1, StrokeDashArray = new() { 4, 3 }, Contorno = Bordas.Tracejada, IsHitTestVisible = false });
            return g;
        }
    }

    /// <summary>
    /// O timer: os quatro campos ou, andando, a contagem. O relógio da tela só existe com a contagem à vista; quem desliga na hora certa é o <see cref="Vigia"/>.
    /// </summary>
    sealed class AbaDoTimer : StackPanel
    {
        DispatcherTimer _segundo;
        TextBlock[] _numeros; TextBlock _quando; Border _cheio; Grid _trilho;

        public AbaDoTimer() => Montar();
        public void Sair() { _segundo?.Stop(); _segundo = null; }

        public void Montar()
        {
            Sair(); Children.Clear();
            if (Vigia.Atual.Timer.Ativa) Contando(); else Escolhendo();
        }

        // ---------------- escolher ----------------

        void Escolhendo()
        {
            var t = Vigia.Atual.Timer;
            var d = new CampoNumero(0, Agenda.MaximoDeDias, t.Dias, "Dias"); var h = new CampoNumero(0, 23, t.Horas, "Horas"); var m = new CampoNumero(0, 59, t.Minutos, "Minutos"); var s = new CampoNumero(0, 59, t.Segundos, "Segundos");
            var campos = Peca.Colunas("*", "8", "*", "8", "*", "8", "*");
            int i = 0; foreach (var (nome, c) in new[] { ("Dias", d), ("Horas", h), ("Minutos", m), ("Segundos", s) }) campos.Children.Add(Peca.Na(Peca.ComNome(nome, c), 2 * i++));
            var erro = Peca.Erro(); var nota = Peca.Nota(""); nota.Margin = new Thickness(0, 10, 0, 0);
            var dentro = new StackPanel(); dentro.Children.Add(campos); dentro.Children.Add(erro); dentro.Children.Add(nota);

            Children.Add(PecasDoPainel.Secao("Desligar daqui a"));
            Children.Add(PecasDoPainel.Cartao(dentro));
            var iniciar = PecasDoPainel.Botao("Iniciar timer", "\uE768", () => Vigia.Iniciar(new TimeSpan(t.Dias, t.Horas, t.Minutos, t.Segundos)), "AccentPill");
            iniciar.Height = 38; iniciar.HorizontalAlignment = HorizontalAlignment.Stretch; iniciar.VerticalAlignment = VerticalAlignment.Top; iniciar.Margin = new Thickness(0, 2, 0, 6);
            Children.Add(iniciar);

            bool acertando = false;
            void Conferir()
            {
                if (acertando) return;
                acertando = true;
                (t.Dias, t.Horas, t.Minutos, t.Segundos) = Agenda.Limitar(d.Valor, h.Valor, m.Valor, s.Valor);
                // 30 dias é o teto: o resto vira zero e não pode ser mexido
                bool teto = t.Dias == Agenda.MaximoDeDias;
                if (teto) { h.Valor = 0; m.Valor = 0; s.Valor = 0; }
                h.IsEnabled = m.IsEnabled = s.IsEnabled = !teto;
                acertando = false;
                bool vazio = d.Invalido || !teto && (h.Invalido || m.Invalido || s.Invalido);
                var total = new TimeSpan(t.Dias, t.Horas, t.Minutos, t.Segundos); bool serve = !vazio && total > TimeSpan.Zero;
                Peca.Dizer(erro, vazio ? "Preencha os quatro campos." : serve ? null : "Escolha um tempo maior que zero.");
                nota.Text = teto ? "30 dias é o máximo." : "No máximo, 30 dias."; nota.Visibility = serve ? Visibility.Visible : Visibility.Collapsed;
                iniciar.IsEnabled = serve; iniciar.Opacity = serve ? 1 : .5;
            }
            foreach (var c in new[] { d, h, m, s }) c.Mudou += Conferir;
            Conferir();
        }

        // ---------------- contando ----------------

        void Contando()
        {
            var t = Vigia.Atual.Timer; bool pausado = t.Pausada;
            var numeros = Peca.Colunas("*", "*", "*", "*"); _numeros = new TextBlock[4];
            for (int i = 0; i < 4; i++)
            {
                var n = _numeros[i] = Peca.Texto("", 34); n.FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Display, Segoe UI"); n.FontWeight = FontWeights.SemiBold; n.HorizontalAlignment = HorizontalAlignment.Center;
                System.Windows.Documents.Typography.SetNumeralAlignment(n, FontNumeralAlignment.Tabular);
                var nome = Peca.Texto(new[] { "dias", "horas", "minutos", "segundos" }[i], 12, "#A8A8A8"); nome.HorizontalAlignment = HorizontalAlignment.Center;
                numeros.Children.Add(Peca.Na(new StackPanel { Children = { n, nome }, Opacity = pausado ? .55 : 1 }, i));
            }
            _cheio = new Border { CornerRadius = new CornerRadius(2), Background = Peca.Cor(pausado ? "#8A8A8A" : "#4CC2FF"), HorizontalAlignment = HorizontalAlignment.Left };
            _trilho = new Grid { Height = 4, Margin = new Thickness(0, 16, 0, 12) };
            _trilho.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Peca.Cor("#24FFFFFF") }); _trilho.Children.Add(_cheio);
            _trilho.SizeChanged += (_, __) => Contar();
            _quando = Peca.Nota(""); _quando.TextAlignment = TextAlignment.Center;

            Children.Add(PecasDoPainel.Secao(pausado ? "Timer pausado" : "O PC desliga em"));
            Children.Add(PecasDoPainel.Cartao(new StackPanel { Margin = new Thickness(0, 8, 0, 4), Children = { numeros, _trilho, _quando } }));
            var botoes = Peca.Colunas("*", "8", "*"); botoes.Margin = new Thickness(0, 2, 0, 6);
            var andar = pausado ? PecasDoPainel.Botao("Retomar", "\uE768", Vigia.Retomar, "AccentPill") : PecasDoPainel.Botao("Pausar", "\uE769", Vigia.Pausar);
            var parar = PecasDoPainel.Botao("Cancelar", Simbolo.Tirar, Vigia.PararTimer);
            foreach (var b in new[] { andar, parar }) { b.Height = 38; b.HorizontalAlignment = HorizontalAlignment.Stretch; }
            botoes.Children.Add(andar); botoes.Children.Add(Peca.Na(parar, 2));
            Children.Add(botoes);
            Contar();
            if (pausado) return;
            _segundo = new DispatcherTimer(DispatcherPriority.Background);
            _segundo.Tick += (_, __) => Contar();
            Contar(); _segundo.Start();
        }

        void Contar()
        {
            var t = Vigia.Atual.Timer; var falta = t.Falta(DateTimeOffset.UtcNow);
            var inteiro = TimeSpan.FromSeconds(Math.Ceiling(falta.TotalSeconds));
            int i = 0; foreach (var v in new[] { inteiro.Days, inteiro.Hours, inteiro.Minutes, inteiro.Seconds }) _numeros[i++].Text = v.ToString(i == 1 ? "0" : "00");
            _cheio.Width = Math.Max(0, _trilho.ActualWidth * Math.Clamp(t.Total > 0 ? falta.TotalSeconds / t.Total : 0, 0, 1));
            _quando.Text = t.Alvo is { } a ? "Desliga " + Agenda.Quando(a.LocalDateTime, DateTime.Now, true) : "O PC não desliga enquanto o timer estiver pausado.";
            // junto com a virada do segundo
            if (_segundo != null) _segundo.Interval = TimeSpan.FromMilliseconds(Math.Clamp((falta - inteiro).TotalMilliseconds + 1005, 20, 1005));
        }
    }
}
