using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Utilo.Addons.DesligarPC
{
    /// <summary>
    /// Criar ou editar um perfil. Tudo mexe num rascunho: o perfil guardado só muda no Salvar, e nada desliga por causa de um horário ainda pela metade.
    /// </summary>
    sealed class PaginaDoPerfil : Grid, IPagina
    {
        readonly PainelView _v;
        readonly Perfil _antes; readonly bool _novo;
        public Perfil Rascunho { get; }
        Escala E => Rascunho.Escala;

        readonly Border _quadro = new() { Cursor = Cursors.Hand, ToolTip = "Escolher o ícone" };
        readonly TextBox _nome;
        readonly StackPanel _semana, _escala, _previa = new();
        readonly TextBlock _erroDaSemana = Peca.Erro(), _erroDaEscala = Peca.Erro();
        readonly List<Border> _dias = new();
        CampoHora _hora, _comeca, _desliga;
        CampoNumero _trabalho, _descanso;
        Grid _duracao;
        readonly Button _salvar;

        public string Titulo => _novo ? "Novo perfil" : "Editar perfil";
        /// <summary>Há o que salvar.</summary>
        public bool Mudou => !Rascunho.Igual(_antes);
        public void Sair() { }

        public PaginaDoPerfil(PainelView v, Perfil p)
        {
            _v = v; _novo = p == null;
            Rascunho = (p ?? new Perfil { Escala = { Inicio = DateTime.Today } }).Copia();
            _antes = Rascunho.Copia();
            RowDefinitions.Add(new RowDefinition()); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var pilha = new StackPanel();

            // quem é: o ícone, o nome e a cor
            _nome = new TextBox { Text = Rascunho.Nome, Tag = "Nome do perfil", MaxLength = 40, Height = 36, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center };
            _nome.SetResourceReference(StyleProperty, "FieldBox");
            _nome.TextChanged += (_, __) => { Rascunho.Nome = _nome.Text.Trim(); Conferir(); };
            _quadro.MouseLeftButtonUp += (_, e) => { e.Handled = true; _v.EscolherIcone(this); };
            var icone = PecasDoPainel.Botao("Ícone", Simbolo.Lapis, () => _v.EscolherIcone(this)); icone.Height = 36;
            var alto = Peca.Colunas("Auto", "*", "Auto"); alto.Children.Add(_quadro);
            _nome.Margin = new Thickness(12, 0, 8, 0); alto.Children.Add(Peca.Na(_nome, 1)); alto.Children.Add(Peca.Na(icone, 2));
            var cores = new CoresDoPerfil(Paleta.De(Rascunho.Cor), c => { Rascunho.Cor = Paleta.Texto(c); Desenhar(); Conferir(); }) { Margin = new Thickness(0, 12, 0, 0) };
            pilha.Children.Add(PecasDoPainel.Secao("Perfil"));
            pilha.Children.Add(PecasDoPainel.Cartao(new StackPanel { Children = { alto, cores } }));

            pilha.Children.Add(PecasDoPainel.Secao("Quando desligar"));
            _semana = Semana(); _escala = Turnos();
            pilha.Children.Add(PecasDoPainel.Cartao(_semana));
            var linha = PecasDoPainel.Linha("\uE895", "Ativar escala", null, out var lugar);
            lugar.Child = PecasDoPainel.Chave(E.Ativa, sim => { E.Ativa = sim; Lado(true); Conferir(); });
            pilha.Children.Add(PecasDoPainel.Cartao(new StackPanel { Children = { linha, _escala } }));

            pilha.Children.Add(PecasDoPainel.Secao("Próximos desligamentos"));
            pilha.Children.Add(PecasDoPainel.Cartao(_previa));
            Children.Add(Peca.Rolagem(pilha));

            var rodape = Peca.Colunas("*", "8", "*"); rodape.Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro);
            var cancelar = PecasDoPainel.Botao("Cancelar", null, () => { if (PodeVoltar()) _v.Principal(); });
            _salvar = PecasDoPainel.Botao("Salvar", null, Salvar, "AccentPill");
            foreach (var b in new[] { cancelar, _salvar }) { b.Height = 38; b.HorizontalAlignment = HorizontalAlignment.Stretch; }
            rodape.Children.Add(cancelar); rodape.Children.Add(Peca.Na(_salvar, 2));
            SetRow(rodape, 1); Children.Add(rodape);

            Desenhar(); Lado(false); Conferir();
        }

        public bool PodeVoltar()
        {
            if (!Mudou) return true;
            _v.Perguntar(_novo ? "Descartar este perfil? Ele ainda não foi salvo." : "Descartar as alterações deste perfil?", "Descartar", _v.Principal);
            return false;
        }

        void Salvar()
        {
            if (!Serve()) return;
            if (Rascunho.Nome.Length == 0) Rascunho.Nome = Enumerable.Range(1, 999).Select(i => "Perfil " + i).First(n => Vigia.Atual.Perfis.All(p => p.Nome != n || p.Id == Rascunho.Id));
            // o rascunho é o guardado a partir daqui: a tela sai antes de o Utilo refazer as contas
            var p = Rascunho.Copia();
            Vigia.Guardar(p);
            _v.Principal();
        }

        public void PorIcone(string id) { Rascunho.Icone = id; Desenhar(); Conferir(); }

        void Desenhar() => _quadro.Child = Peca.Quadro(Rascunho.Icone, Paleta.De(Rascunho.Cor), 44);

        /// <summary>A escala toma o lugar dos dias da semana, e vice-versa.</summary>
        void Lado(bool suave)
        {
            ((FrameworkElement)_semana.Parent).Visibility = E.Ativa ? Visibility.Collapsed : Visibility.Visible;
            _escala.Visibility = E.Ativa ? Visibility.Visible : Visibility.Collapsed;
            if (suave) (E.Ativa ? _escala : _semana).BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        // ---------------- dias da semana ----------------

        StackPanel Semana()
        {
            var s = new StackPanel();
            var linha = PecasDoPainel.Linha("\uE823", "Desligar às", null, out var lugar);
            lugar.Child = _hora = new CampoHora(Rascunho.Minuto) { Width = 158 };
            _hora.Mudou += () => { Rascunho.Minuto = _hora.Minuto; Conferir(); };
            s.Children.Add(linha);
            var dias = new UniformGrid { Rows = 1, Margin = new Thickness(-3, 10, -3, 0) };
            for (int i = 0; i < 7; i++)
            {
                int bit = 1 << i;
                var t = Peca.Texto(Agenda.Semana[i], 12); t.HorizontalAlignment = HorizontalAlignment.Center;
                var b = new Border { Child = t, Height = 34, Margin = new Thickness(3, 0, 3, 0), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1) };
                Peca.Clicavel(b, () => Tem(bit) ? "#304CC2FF" : "#0FFFFFFF", "#1FFFFFFF", () => { Rascunho.Dias ^= bit; Pintar(); Conferir(); });
                b.MouseEnter += (_, __) => { if (Tem(bit)) Hover.Fundo(b, Peca.Cor("#3D4CC2FF")); };
                _dias.Add(b); dias.Children.Add(b);
            }
            s.Children.Add(dias);
            var prontos = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            foreach (var (nome, valor) in new[] { ("Seg a Sex", Agenda.SegASex), ("Todos os dias", Agenda.Todos) })
            {
                var b = PecasDoPainel.Botao(nome, null, () => { Rascunho.Dias = valor; Pintar(); Conferir(); }); b.Margin = new Thickness(0, 0, 8, 0); prontos.Children.Add(b);
            }
            s.Children.Add(prontos); s.Children.Add(_erroDaSemana);
            Pintar();
            return s;
        }

        bool Tem(int bit) => (Rascunho.Dias & bit) != 0;

        void Pintar()
        {
            for (int i = 0; i < 7; i++)
            {
                bool sim = Tem(1 << i);
                Hover.Fundo(_dias[i], Peca.Cor(sim ? "#304CC2FF" : "#0FFFFFFF"));
                _dias[i].Borda = sim ? Bordas.Escolhida : Bordas.Cartao;
                Hover.Texto((TextBlock)_dias[i].Child, Peca.Cor(sim ? "#F2F2F2" : "#C8C8C8"));
            }
        }

        // ---------------- escala ----------------

        StackPanel Turnos()
        {
            var s = new StackPanel { Margin = new Thickness(0, 4, 0, 2) };
            s.Children.Add(Peca.Nota("Você informa sua escala (em horas ou dias) e a data de início. O Utilo calcula automaticamente os dias de trabalho e descanso."));
            s.Children.Add(Peca.Par(
                Peca.ComNome("Unidade", new Lista(new[] { ("horas", "Horas"), ("dias", "Dias") }, E.PorHoras ? "horas" : "dias", id => { E.Unidade = id; Duracao(); Conferir(); })),
                Peca.ComNome("Data de início", new CampoData(E.Inicio, d => { E.Inicio = d; Conferir(); }), "O primeiro dia de trabalho. O ciclo é contado a partir dele.")));
            _duracao = new Grid(); s.Children.Add(_duracao); s.Children.Add(_erroDaEscala);
            _comeca = new CampoHora(E.Comeca); _desliga = new CampoHora(E.Desliga);
            _comeca.Mudou += () => Acompanhar(() => E.Comeca = _comeca.Minuto);
            _desliga.Mudou += () => { E.Desliga = _desliga.Minuto; Conferir(); };
            s.Children.Add(Peca.Par(Peca.ComNome("Início do turno", _comeca),
                Peca.ComNome("Desligar às", _desliga, "Na escala por horas, vale para o primeiro turno; nos seguintes, o PC desliga com a mesma distância do início. Antes do início do turno, conta como o dia seguinte.")));
            Duracao();
            return s;
        }

        /// <summary>Trabalho e descanso, na unidade da vez: de 1 a 720 horas ou de 1 a 30 dias.</summary>
        void Duracao()
        {
            bool horas = E.PorHoras; int maximo = horas ? Agenda.MaximoDeHoras : Agenda.MaximoDeDias; string de = horas ? "horas" : "dias";
            _trabalho = new CampoNumero(1, maximo, horas ? E.HorasTrabalho : E.DiasTrabalho, "Trabalho"); _descanso = new CampoNumero(1, maximo, horas ? E.HorasDescanso : E.DiasDescanso, "Descanso");
            _trabalho.Mudou += () => { if (horas) Acompanhar(() => E.HorasTrabalho = _trabalho.Valor); else { E.DiasTrabalho = _trabalho.Valor; Conferir(); } };
            _descanso.Mudou += () => { if (horas) E.HorasDescanso = _descanso.Valor; else E.DiasDescanso = _descanso.Valor; Conferir(); };
            _duracao.Children.Clear();
            _duracao.Children.Add(Peca.Par(Peca.ComNome($"Trabalho ({de})", _trabalho), Peca.ComNome($"Descanso ({de})", _descanso)));
        }

        /// <summary>Na escala por horas, o desligamento acompanha o fim do turno enquanto a pessoa não escolher outro horário.</summary>
        void Acompanhar(Action mudar)
        {
            bool junto = E.PorHoras && E.Desliga == Agenda.FimDoTurno(E.Comeca, E.HorasTrabalho);
            mudar();
            if (junto) { E.Desliga = Agenda.FimDoTurno(E.Comeca, E.HorasTrabalho); _desliga.Minuto = E.Desliga; }
            Conferir();
        }

        // ---------------- conferir ----------------

        bool Serve() => E.Ativa ? !_trabalho.Invalido && !_descanso.Invalido && !_comeca.Invalido && !_desliga.Invalido && E.Valida : Rascunho.Dias != 0 && !_hora.Invalido;

        void Conferir()
        {
            if (_salvar == null) return;    // ainda montando
            Peca.Dizer(_erroDaSemana, Rascunho.Dias == 0 ? "Escolha pelo menos um dia." : _hora.Invalido ? "Preencha a hora e os minutos." : null);
            Peca.Dizer(_erroDaEscala, _trabalho.Invalido || _descanso.Invalido ? $"Trabalho e descanso vão de 1 a {(E.PorHoras ? "720 horas" : "30 dias")}." : null);
            bool serve = Serve();
            _salvar.IsEnabled = serve; _salvar.Opacity = serve ? 1 : .5;

            _previa.Children.Clear();
            var agora = DateTime.Now; var l = serve ? Agenda.Proximos(Rascunho, agora, 3) : new List<DateTime>();
            if (l.Count == 0) { _previa.Children.Add(Peca.Nota("Os próximos aparecem aqui quando os campos de cima estiverem preenchidos.")); return; }
            for (int i = 0; i < l.Count; i++)
            {
                var t = Peca.Texto((i == 0 ? "Próximo desligamento: " : "Depois: ") + Agenda.Quando(l[i], agora), 13, i == 0 ? "#F2F2F2" : "#A8A8A8");
                if (i == 0) t.FontWeight = FontWeights.SemiBold; else t.Margin = new Thickness(0, 6, 0, 0);
                _previa.Children.Add(t);
            }
        }
    }

    /// <summary>Os ícones, por assunto, com a pesquisa em cima. O clique escolhe e volta.</summary>
    sealed class PaginaDeIcones : Grid, IPagina
    {
        const int PorLinha = 7;
        readonly StackPanel _grupos = new();
        readonly Perfil _p; readonly Action<string> _escolher;

        public string Titulo => "Escolher ícone";
        public bool PodeVoltar() => true;
        public void Sair() { }

        public PaginaDeIcones(Perfil p, Action<string> escolher)
        {
            _p = p; _escolher = escolher;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition());
            var procurar = new TextBox { Tag = "Pesquisar ícone", Height = 36, Margin = new Thickness(Tokens.Respiro, 0, Tokens.Respiro, Tokens.Respiro) }; procurar.SetResourceReference(StyleProperty, "SearchBox");
            procurar.TextChanged += (_, __) => Mostrar(procurar.Text);
            Children.Add(procurar);
            var r = Peca.Rolagem(_grupos); SetRow(r, 1); Children.Add(r);
            Mostrar("");
        }

        void Mostrar(string texto)
        {
            _grupos.Children.Clear();
            var cor = Paleta.De(_p.Cor);
            foreach (var (nome, itens) in Desenhos.Procurar(texto))
            {
                _grupos.Children.Add(PecasDoPainel.Secao(nome));
                var g = new UniformGrid { Columns = PorLinha, Margin = new Thickness(-4) };
                foreach (var d in itens)
                {
                    bool sim = d.Id == _p.Icone;
                    // o escolhido aparece como vai ficar: na cor do perfil
                    var b = new Border { Height = 44, Margin = new Thickness(4), CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), ToolTip = d.Nome, Child = sim ? Peca.Quadro(d.Id, cor, 32) : Desenhos.Fazer(d.Id, 22, Peca.Cor("#E0E0E0")) };
                    Peca.Clicavel(b, () => "#0FFFFFFF", "#1FFFFFFF", () => _escolher(d.Id));
                    b.Borda = sim ? Bordas.Escolhida : Bordas.Cartao;
                    g.Children.Add(b);
                }
                _grupos.Children.Add(PecasDoPainel.Cartao(g));
            }
            if (_grupos.Children.Count == 0) { var t = Peca.Nota("Nenhum ícone com esse nome."); t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 28, 0, 0); _grupos.Children.Add(t); }
        }
    }
}
