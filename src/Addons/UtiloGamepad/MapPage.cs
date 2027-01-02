using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>O que o botão escolhido no desenho faz, e a lista do que já foi mudado.</summary>
    sealed class MapPage : ConfigPage
    {
        readonly TextBlock _titulo, _faz;
        readonly Border _tipos, _cartao, _vazio, _mudados;
        readonly StackPanel _tecla, _detalhe = new();
        readonly Button _gravar, _especiais, _mouse, _midia, _ajustar;
        readonly TextBlock _explica;
        readonly StackPanel _lista = new();
        int _junto;

        public bool Gravando { get; private set; }

        public MapPage(UtiloGamepadView v) : base(v)
        {
            _titulo = new TextBlock { FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            _faz = Abaixo(Nota(""), 2);
            _tipos = Abaixo(Peca.Partes<TipoDeAcao>("Acao", 3, Trocar, (TipoDeAcao.Padrao, "Padrão", null), (TipoDeAcao.Tecla, "Tecla", null), (TipoDeAcao.Mouse, "Mouse", null), (TipoDeAcao.Midia, "Mídia", null), (TipoDeAcao.Desativado, "Desativado", null)), 10);

            _gravar = Peca.Botao("BotaoLargo", "", null, () => { if (Gravando) PararDeGravar(); else Gravar(); });
            _gravar.PreviewKeyDown += Apertou; _gravar.PreviewKeyUp += Soltou; _gravar.Focusable = true; _gravar.FocusVisualStyle = null;
            _gravar.LostKeyboardFocus += (_, _) => PararDeGravar();
            _especiais = Lista("Esc, Tab, Windows e outras que não dá para gravar", s => { foreach (var (k, j, n) in Nomes.Especiais) s.Item(n, Da is { Tipo: TipoDeAcao.Tecla } a && a.Tecla == k && a.Junto == j, () => Por(new Acao { Tipo = TipoDeAcao.Tecla, Tecla = k, Junto = j })); });
            _tecla = new StackPanel { Children = { _gravar, Abaixo(_especiais) } };
            _mouse = Lista(null, s => { foreach (var (q, n) in Nomes.Mouse) s.Item(n, Da.Tipo == TipoDeAcao.Mouse && Da.Mouse == q, () => Por(new Acao { Tipo = TipoDeAcao.Mouse, Mouse = q })); });
            _midia = Lista(null, s => { foreach (var (k, n) in Nomes.Midia) s.Item(n, Da.Tipo == TipoDeAcao.Midia && Da.Tecla == k, () => Por(new Acao { Tipo = TipoDeAcao.Midia, Tecla = k })); });
            _explica = Nota("");
            _ajustar = Peca.Botao("BotaoLargo", "", null, () => V.Abrir(M.Selecionado is Botao.LT or Botao.RT ? Aba.Gatilhos : Aba.Analogicos));
            foreach (var x in new UIElement[] { _tecla, _mouse, _midia, _explica }) _detalhe.Children.Add(x);
            _cartao = Peca.Cartao(_titulo, _faz, _tipos, Abaixo(_detalhe, 10), Abaixo(_ajustar));
            _vazio = Peca.Cartao(Peca.Titulo("Nenhum botão escolhido"), Nota("Clique num botão do controle ao lado."));

            var todos = Peca.Botao("BotaoLargo", "Voltar todos ao padrão", null, () => M.Editar(p => p.Mapa.Clear()));
            _mudados = Peca.Cartao(Peca.Titulo("Botões mudados"), _lista, Abaixo(todos));
            var limite = Peca.Cartao(Peca.Titulo("Dentro dos jogos"), Nota("O Utilo Gamepad envia a tecla, o clique ou a mídia junto com o botão. O jogo continua recebendo o botão original do controle, porque bloqueá-lo ou trocá-lo por outro exigiria instalar um driver."),
                Abaixo(Nota("Com esta janela em uso nada é enviado, para você testar os botões sem digitar. Jogos abertos como administrador não aceitam as teclas.")));
            Child = Peca.Rolagem(Peca.Pagina(_vazio, _cartao, _mudados, limite));
        }

        Acao Da => M.Selecionado is { } b ? M.Perfil.Da(b) : Acao.Nada;

        void Trocar(TipoDeAcao t)
        {
            PararDeGravar();
            if (t == Da.Tipo) return;
            Por(t switch { TipoDeAcao.Midia => new Acao { Tipo = t, Tecla = Nomes.Midia[0].Tecla }, TipoDeAcao.Padrao => null, _ => new Acao { Tipo = t } });
            if (t == TipoDeAcao.Tecla) Gravar();
        }

        void Por(Acao a) { if (M.Selecionado is not { } b) return; M.Editar(p => { if (a == null) p.Mapa.Remove(b); else p.Mapa[b] = a; }); }

        // ---------------- gravar uma tecla ----------------

        void Gravar() { Gravando = true; _junto = 0; Textos(); _gravar.Focus(); }
        public void PararDeGravar() { if (!Gravando) return; Gravando = false; _junto = 0; Textos(); }

        static int Modificador(Key k) => k switch { Key.LeftCtrl or Key.RightCtrl => 1, Key.LeftShift or Key.RightShift => 2, Key.LeftAlt or Key.RightAlt => 4, Key.LWin or Key.RWin => 8, _ => 0 };

        void Apertou(object s, KeyEventArgs e)
        {
            if (!Gravando) return;
            e.Handled = true;
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (k == Key.Escape) { PararDeGravar(); return; }
            if (Modificador(k) is var m and not 0) { _junto |= m; Textos(); return; }
            int vk = KeyInterop.VirtualKeyFromKey(k);
            if (vk is > 0 and < 255 && k is not (Key.ImeProcessed or Key.DeadCharProcessed)) Gravou(vk, _junto);
        }

        /// <summary>Uma tecla como Shift ou Ctrl sozinha só vale ao soltar: antes, ela pode ser o começo de uma combinação.</summary>
        void Soltou(object s, KeyEventArgs e)
        {
            if (!Gravando) return;
            e.Handled = true;
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (Modificador(k) != 0 && _junto == Modificador(k)) Gravou(KeyInterop.VirtualKeyFromKey(k), 0);
            else _junto &= ~Modificador(k);
        }

        void Gravou(int vk, int junto) { Gravando = false; _junto = 0; Por(new Acao { Tipo = TipoDeAcao.Tecla, Tecla = vk, Junto = junto }); Textos(); Keyboard.ClearFocus(); }

        void Textos()
        {
            string j = Nomes.Da(new Acao { Tipo = TipoDeAcao.Tecla, Junto = _junto });
            ((TextBlock)_gravar.Content).Text = Gravando ? (_junto == 0 ? "Aperte a tecla…" : j + " + …") : Da is { Tipo: TipoDeAcao.Tecla, Envia: true } ? "Gravar outra tecla" : "Gravar uma tecla";
            _gravar.ToolTip = Gravando ? "Esc cancela" : "Aceita combinações, como Ctrl + C";
        }

        // ---------------- tela ----------------

        public override void Atualizar()
        {
            var f = M.Familia; var p = M.Perfil; var a = Da;
            bool tem = M.Selecionado != null;
            _vazio.Visibility = Peca.Se(!tem); _cartao.Visibility = Peca.Se(tem);
            if (M.Selecionado is { } b)
            {
                _titulo.Text = Nomes.Inteiro(b, f); _faz.Text = a.Tipo switch { TipoDeAcao.Padrao => "Só o que o jogo ou o Windows já faz com ele.", TipoDeAcao.Desativado => "O Utilo não envia nada.", _ => a.Envia ? "Envia " + Nomes.Da(a) + "." : Nomes.Da(a) + "." };
                Peca.Marcar(_tipos, a.Tipo);
                _tecla.Visibility = Peca.Se(a.Tipo == TipoDeAcao.Tecla); _mouse.Visibility = Peca.Se(a.Tipo == TipoDeAcao.Mouse); _midia.Visibility = Peca.Se(a.Tipo == TipoDeAcao.Midia);
                _explica.Visibility = Peca.Se(a.Tipo == TipoDeAcao.Desativado); _explica.Text = "O jogo ainda recebe este botão. Para tirá-lo do jogo, mude nos controles do próprio jogo.";
                _detalhe.Visibility = Peca.Se(a.Tipo != TipoDeAcao.Padrao);
                Escrever(_especiais, Nomes.Especiais.FirstOrDefault(x => a.Tipo == TipoDeAcao.Tecla && x.Tecla == a.Tecla && x.Junto == a.Junto).Nome ?? "Teclas especiais");
                Escrever(_mouse, Nomes.Da(a)); Escrever(_midia, Nomes.Da(a)); Textos();
                bool analogico = b is Botao.L3 or Botao.R3, gatilho = b is Botao.LT or Botao.RT;
                _ajustar.Visibility = Peca.Se(analogico || gatilho); ((TextBlock)_ajustar.Content).Text = gatilho ? "Ajustar os gatilhos" : "Ajustar o analógico";
            }
            _lista.Children.Clear();
            foreach (var (qual, acao) in p.Mapa.Where(x => x.Value.Tipo != TipoDeAcao.Padrao && Desenhos.Tem(f, x.Key, true)).OrderBy(x => x.Key))
            {
                var g = Kit.Colunas("*", "Auto");
                g.Children.Add(new StackPanel { Children = { new TextBlock { Text = Nomes.Inteiro(qual, f), TextTrimming = TextTrimming.CharacterEllipsis }, Pequeno(Nomes.Da(acao)) } });
                var linha = Kit.Botao("LinhaMenu", g, null, () => M.Selecionar(qual)); linha.Tag = qual == M.Selecionado ? "on" : null;
                var tira = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Fechar, 9), "Voltar ao padrão", () => M.Editar(x => x.Mapa.Remove(qual))); tira.Width = tira.Height = 28; tira.VerticalAlignment = VerticalAlignment.Center;
                var fila = Kit.Colunas("*", "Auto"); fila.Children.Add(linha); fila.Children.Add(Kit.Em(tira, 1)); _lista.Children.Add(fila);
            }
            _mudados.Visibility = Peca.Se(_lista.Children.Count > 0);
        }

        static TextBlock Pequeno(string t) { var x = Peca.Fraco(t); x.FontSize = 11; x.TextWrapping = TextWrapping.NoWrap; x.TextTrimming = TextTrimming.CharacterEllipsis; return x; }
    }
}
