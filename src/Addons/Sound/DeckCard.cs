using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Entrada de Stream Deck Virtual (EDV1, EDV2...): ocupa as duas colunas. À esquerda, os mesmos controles da Entrada Virtual; à
    /// direita, a grade de botões que tocam sons, ou o editor de um deles, no mesmo lugar.
    /// </summary>
    sealed class CartaoDeck : Cartao
    {
        internal const string SemTitulo = "Sem título";

        readonly RotaryDial _ganho;
        readonly CirculoDial _graves, _medios, _agudos;
        readonly ToggleButton _mono, _solo, _mudo;
        readonly MiniPlayer _toca;
        readonly BotaoUtiloSound _som;
        readonly Palco _lado = new();
        readonly GradeDoDeck _grade = new();
        Button _tamanho;
        EditorDoBotao _editor;

        public CartaoDeck(SoundView v, Canal c) : base(v, c)
        {
            _ganho = DialGanho();
            _graves = Graves(x => C.Graves = x); _medios = Medios(x => C.Medios = x); _agudos = Agudos(x => C.Agudos = x);
            _mono = Mono(s => C.Mono = s); _solo = Solo(s => C.Solo = s); _mudo = Mudo("deste deck", s => C.Mudo = s);
            _som = new BotaoUtiloSound(this);
            _toca = new MiniPlayer(v, c) { Margin = new Thickness(0, 6, 0, 0) };
            var esquerda = ComBotoes(new GrupoDeDials(_ganho) { Reserva = LarguraDosDials }.Com(_graves, 0.31, -0.345).Com(_medios, 0.31, 0).Com(_agudos, 0.31, 0.345), new[] { _mono, _solo, _mudo }, _toca, _som);

            // meio a meio, com o mesmo respiro dos dois lados da linha
            var corpo = Kit.Colunas("*", "16", "1", "16", "*");
            corpo.Children.Add(esquerda);
            corpo.Children.Add(Kit.Em(Cores.Pintar(new Border(), BackgroundProperty, Tokens.Divisor), 2));
            corpo.Children.Add(Kit.Em(_lado, 4));
            _lado.Trocar(_grade, 0);
            LugarDoNome.Children.Add(_digita);
            IsVisibleChanged += (_, __) => { if (!IsVisible) { Digitando(false); Editar(0, false); } };
            Montar(corpo);
        }

        protected override UIElement[] Extras()
        {
            _tamanho = Kit.Botao("Caixa", "", "Quantidade de botões", () => Suspensa.Abrir(_tamanho, 120, s =>
            {
                for (int n = Canal.GradeMin; n <= Canal.GradeMax; n += 2)
                {
                    int quantos = n;
                    s.Item(n.ToString(), C.Grade == n, () => { C.Grade = quantos; Mudou(); V.Sincronizar(null); });
                }
            }));
            _tamanho.Height = 26; _tamanho.Margin = new Thickness(0, 0, 4, 0);
            return new UIElement[] { _tamanho };
        }

        // ---------------- título ----------------

        // a caixa de texto entra no lugar do nome, com o "EDV1 •" parado onde estava
        readonly StackPanel _digita = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
        TextBox _titulo;
        Window _janela;

        protected override string Nome() => C.Titulo;
        protected override string SemNome => SemTitulo;
        protected override TextBlock SinalDoNome() { var l = Kit.Glifo(Icone.Lapis, 11); l.Opacity = 0.55; return l; }
        protected override void EscolherOrigem(FrameworkElement alvo) => Digitando(true);

        void Digitando(bool sim, bool vale = true)
        {
            bool aberto = _digita.Visibility == Visibility.Visible;
            if (sim == aberto) return;
            if (!sim)
            {
                // some antes de guardar: esconder tira o foco da caixa, que chamaria aqui de novo
                _digita.Visibility = Visibility.Collapsed;
                if (_janela != null) { _janela.PreviewMouseDown -= CliqueFora; _janela = null; }
                foreach (UIElement x in LugarDoNome.Children) if (x != _digita) x.Visibility = Visibility.Visible;
                if (vale && C.Titulo != Canal.Limpo(_titulo.Text, Canal.MaxTitulo)) { C.Titulo = Canal.Limpo(_titulo.Text, Canal.MaxTitulo); Store.Touch(); V.Sincronizar(this); }
                Atualizar();
                return;
            }
            if (_titulo == null)
            {
                _titulo = Kit.Estilo(new TextBox { Width = 230, Height = 28, MaxLength = Canal.MaxTitulo, Tag = SemTitulo, Padding = new Thickness(8, 3, 8, 4) }, "FieldBox");
                _titulo.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; Digitando(false, e.Key == Key.Enter); } };
                _titulo.LostKeyboardFocus += (_, __) => Digitando(false);
                _digita.Children.Add(new TextBlock { Text = C.Id + "  •  ", FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                _digita.Children.Add(_titulo);
            }
            _titulo.Text = C.Titulo ?? "";
            foreach (UIElement x in LugarDoNome.Children) x.Visibility = x == _digita ? Visibility.Visible : Visibility.Hidden;
            _janela = Window.GetWindow(this);
            if (_janela != null) _janela.PreviewMouseDown += CliqueFora;
            _titulo.Focus(); Keyboard.Focus(_titulo); _titulo.SelectAll();
        }

        void CliqueFora(object s, MouseButtonEventArgs e) { if (!_titulo.IsMouseOver) Digitando(false); }

        // ---------------- botões ----------------

        /// <summary>Clique: toca. Sem áudio, só diz como se escolhe um.</summary>
        void Tocar(int numero)
        {
            if (C.Botao(numero).Audio == null) Recado("Para escolher o áudio, clique com o botão direito e em Editar"); else V.TocarBotao(C, numero);
        }

        /// <summary>Clique direito: nunca vai direto para o editor.</summary>
        void Menu(int numero)
        {
            Suspensa.Fechar(); Digitando(false);
            var itens = new List<MenuDeContexto.Item> { new(Icone.Lapis, "Editar", () => Editar(numero)) };
            if (!C.Botao(numero).Vazio) itens.Add(new(Icone.Lixeira, "Limpar botão", () => V.PorBotao(C, new BotaoDoDeck(numero))));
            MenuDeContexto.Abrir(this, itens);
        }

        /// <summary>Abre o editor do botão no lugar da grade; 0 volta para ela.</summary>
        void Editar(int numero, bool desliza = true)
        {
            Suspensa.Fechar();
            if (numero == 0)
            {
                if (_editor == null) return;
                _editor.Soltar(); _editor = null;
                AcertarGrade();
                _lado.Trocar(_grade, desliza ? -1 : 0);
                return;
            }
            Digitando(false);
            _editor = new EditorDoBotao(V, C, numero, () => Editar(0));
            _lado.Trocar(_editor, 1);
        }

        void AcertarGrade()
        {
            if (_grade.Children.Count != C.Grade)
            {
                // os de número maior só saem da tela: continuam guardados em C.Botoes
                while (_grade.Children.Count > C.Grade) _grade.Children.RemoveAt(_grade.Children.Count - 1);
                while (_grade.Children.Count < C.Grade) _grade.Children.Add(new BotaoNaGrade(_grade.Children.Count + 1, Tocar, Menu));
            }
            foreach (BotaoNaGrade b in _grade.Children) b.Acertar(C.Botao(b.Numero), b.Numero != C.BotaoDaVez ? 0 : C.Tocando ? 1 : 0.35);
        }

        // ---------------- estado ----------------

        /// <summary>Alguma saída em uso ouve este cartão?</summary>
        bool Ouvido => C.UtiloSound || Store.Mesa.Ativos(TipoCanal.Saida).Any(s => s.AparelhoId != null && s.Monitora.Contains(C.Id));

        protected override (string, bool) Situacao() => C.Medidor.Situacao switch
        {
            _ when C.Tocando && !Ouvido => ($"Para ouvir, marque {C.Id} em Monitorar ou ligue o Utilo Sound", true),
            Sound.Situacao.Ativo when CartaoEntrada.AvisoDoCabo(C) is { } aviso => (aviso, true),
            _ => (null, false),
        };

        public override void Atualizar()
        {
            // o arquivo sumiu ou não abriu: um recado, e o cartão volta ao normal
            if (!C.Tocando && C.Arquivo != null && C.Medidor.Situacao is (Sound.Situacao.SemFonte or Sound.Situacao.Erro))
            {
                bool sumiu = C.Medidor.Situacao == Sound.Situacao.SemFonte;
                C.Medidor.Mudar(Sound.Situacao.Parado);
                if (sumiu) MidiaDoDeck.Marcar(C.Arquivo);
                Recado(sumiu ? $"O áudio de \"{C.Botao(C.BotaoDaVez).Nome}\" não foi encontrado" : $"Não deu para ler o áudio de \"{C.Botao(C.BotaoDaVez).Nome}\"");
                return;
            }
            if (C.Tocando) SemRecado();     // outro botão já toca: o recado do anterior não vale mais
            base.Atualizar();
            _ganho.Valor = C.Ganho; _graves.Valor = C.Graves; _medios.Valor = C.Medios; _agudos.Valor = C.Agudos;
            _mono.IsChecked = C.Mono; _solo.IsChecked = C.Solo; _mudo.IsChecked = C.Mudo;
            if (!Equals(_tamanho.Tag, C.Grade))
            {
                _tamanho.Tag = C.Grade;
                var i = Kit.Glifo(Icone.Deck, 13); i.Margin = new Thickness(0, 0, 7, 0);
                _tamanho.Content = Kit.Fila(i, Kit.Fixos(new TextBlock { Text = C.Grade.ToString(), VerticalAlignment = VerticalAlignment.Center }));
            }
            _som.Atualizar();
            _toca.Atualizar();
            if (_editor != null && _editor.Numero > C.Grade) Editar(0);
            if (_editor != null) _editor.Atualizar(); else AcertarGrade();
        }

        public override void Quadro(double dt)
        {
            var l = C.Medidor.Ler();
            _ganho.Alimentar(Math.Max(l.PicoE, l.PicoD));
            _toca.Andar();
            _ganho.Quadro(dt); _graves.Quadro(dt); _medios.Quadro(dt); _agudos.Quadro(dt);
        }
    }
}
