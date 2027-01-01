using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    enum Peso { Certo, Informa, Atencao }

    /// <summary>Um aviso: o que está acontecendo, em português de gente, e o que dá para fazer ali mesmo.</summary>
    sealed record Aviso(Peso Peso, string Titulo, string Texto, params (string Nome, Action Faz)[] Acoes)
    {
        /// <summary>Mais uma peça embaixo do texto: um interruptor, uma caixa.</summary>
        public Func<FrameworkElement> Extra { get; init; }

        public FrameworkElement Linha()
        {
            var g = Kit.Colunas("26", "*");
            var icone = Kit.Glifo(Peso switch { Peso.Certo => "\uE73E", Peso.Informa => "\uE946", _ => "\uE7BA" }, 14); icone.VerticalAlignment = VerticalAlignment.Top; icone.HorizontalAlignment = HorizontalAlignment.Left; icone.Margin = new Thickness(0, 1, 0, 0);
            Cores.Pintar(icone, TextBlock.ForegroundProperty, Peso switch { Peso.Certo => Color.FromRgb(0x6C, 0xCB, 0x5F), Peso.Informa => Tokens.Acento, _ => Color.FromRgb(0xF2, 0xC6, 0x61) });
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = Titulo, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            var texto = Peca.Fraco(Texto); texto.LineHeight = 16.5; texto.Margin = new Thickness(0, 2, 0, 0); t.Children.Add(texto);
            if (Extra != null) { var e = Extra(); e.Margin = new Thickness(0, 6, 0, 0); t.Children.Add(e); }
            if (Acoes.Length > 0) t.Children.Add(Botoes(new Thickness(0, 8, 0, 0)));
            g.Children.Add(icone); g.Children.Add(Kit.Em(t, 1));
            return g;
        }

        StackPanel Botoes(Thickness margem)
        {
            var b = new StackPanel { Orientation = Orientation.Horizontal, Margin = margem, VerticalAlignment = VerticalAlignment.Center };
            foreach (var (nome, faz) in Acoes) { var x = Peca.Botao("BotaoLargo", nome, null, faz); x.Height = 28; x.Margin = new Thickness(0, 0, Tokens.Respiro, 0); b.Children.Add(x); }
            return b;
        }

        /// <summary>O mesmo aviso num cartão largo, com os botões à direita (tela Início).</summary>
        public Border Cartao()
        {
            var g = Kit.Colunas("*", "Auto");
            g.Children.Add((this with { Acoes = [] }).Linha());
            var b = Botoes(new Thickness(16, 0, -Tokens.Respiro, 0)); g.Children.Add(Kit.Em(b, 1));
            var c = Peca.Cartao(g); c.Padding = new Thickness(12, 10, 12, 11);
            return c;
        }

        // ---------------- a conexão ----------------

        /// <summary>O que falta para as luzes responderem. Nulo: nada.</summary>
        public static Aviso DaConexao(UtiloRgbView v)
        {
            (string, Action) tentar = ("Tentar de novo", v.TentarDeNovo);
            if (v.Instalando != null) return new(Peso.Informa, v.Programa?.Exe == null ? "Instalando o OpenRGB" : "Instalando o PawnIO", v.Instalando);
            switch (v.Estado.Situacao)
            {
                case Situacao.SemServidor when v.Programa is { Exe: null, Aberto: false }:
                    return OpenRgbInstaller.Serve
                        ? new(Peso.Atencao, "Falta o OpenRGB", "É o programa livre e gratuito que conversa com as luzes; o Utilo RGB manda nelas por ele. O botão baixa a versão oficial, confere e instala, junto com o PawnIO, o driver que alcança as memórias. O Windows pede a sua permissão para cada um.", ("Instalar", v.AbrirOpenRgb), tentar)
                        : new(Peso.Atencao, "Falta o OpenRGB", "É o programa livre e gratuito que conversa com as luzes; o Utilo RGB manda nelas por ele. Para o processador deste PC, a instalação é pela página dele.", ("Baixar o OpenRGB", v.AbrirOpenRgb), tentar);
                case Situacao.SemServidor when v.Programa is { Aberto: true, Servico: true }:
                    return new(Peso.Informa, "O OpenRGB está começando", "Ele roda como serviço do Windows e ainda não respondeu. Costuma levar alguns segundos; se não passar disso, reinicie o PC.", tentar);
                case Situacao.SemServidor when v.Programa is { Aberto: true, Admin: true, Autorizado: true }:
                    return new(Peso.Informa, "O OpenRGB está começando", "Costuma levar alguns segundos. Se não passar disso, abra nele a aba SDK Server e clique em Start Server.", tentar);
                case Situacao.SemServidor when v.Programa is { Aberto: true }:
                    return new(Peso.Atencao, "O OpenRGB está aberto, mas o servidor dele não", "Nele, abra a aba SDK Server e clique em Start Server. A porta é a 6742.", tentar);
                case Situacao.SemServidor when v.Programa is { Autorizado: true }:
                    return new(Peso.Informa, "Abrindo o OpenRGB", "Ele já tem a sua permissão, então o Windows não pergunta nada. As luzes aparecem em alguns segundos.", ("Abrir agora", v.AbrirOpenRgb));
                case Situacao.SemServidor when OpenRgbApp.PodeAutorizar:
                    return new(Peso.Atencao, "O OpenRGB está fechado", "O Utilo RGB manda nas luzes por ele. O Windows pede a sua permissão uma vez só; depois ele abre sozinho, já alcançando a memória RAM.", ("Abrir o OpenRGB", v.AbrirOpenRgb), tentar);
                case Situacao.SemServidor:
                    return new(Peso.Atencao, "O OpenRGB está fechado", "O Utilo RGB manda nas luzes por ele. O Windows pede a sua permissão para abrir, porque as memórias só respondem a um programa de administrador.", ("Abrir o OpenRGB", v.AbrirOpenRgb), tentar);
                case Situacao.SemPecas when OpenRgbApp.PodeAutorizar && v.Programa is { Exe: not null, Servico: false, Admin: false, Autorizado: false }:
                    return new(Peso.Atencao, "O OpenRGB não achou nenhuma luz", "Ele está aberto sem permissão de administrador, e a memória RAM só responde com ela. Ative uma vez, e o Windows não pergunta de novo. Feche também outros programas de RGB.", ("Ativar memória RAM", v.AtivarRam), tentar);
                case Situacao.SemPecas:
                    return new(Peso.Atencao, "O OpenRGB não achou nenhuma luz", "Feche outros programas de RGB e abra o OpenRGB como administrador. Se ele acabou de abrir, a procura pode demorar alguns segundos.", tentar);
                default: return null;
            }
        }
    }

    /// <summary>O painel "Avisos e compatibilidade": o que as peças deste PC fazem ou não, e o que a luz escolhida exige.</summary>
    sealed class WarningsPanel : Border
    {
        readonly StackPanel _lista = new();
        readonly UtiloRgbView _v;
        string _antes;

        public WarningsPanel(UtiloRgbView v)
        {
            _v = v; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1);
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao);
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            g.Children.Add(new TextBlock { Text = "Avisos e compatibilidade", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 9, 12, 1) });
            _lista.Margin = new Thickness(Tokens.Respiro); RecorteArredondado.SetEmCima(_lista, true);
            g.Children.Add(Kit.Em(Peca.Rolagem(_lista), 0, 1));
            Child = g;
        }

        public void Atualizar(Cena cena)
        {
            var avisos = Todos(cena).ToList();
            // refeito só quando algum texto muda: um clique num interruptor daqui não pode refazer o próprio interruptor
            var agora = string.Join("\n", avisos.Select(a => a.Titulo + a.Texto + a.Acoes.Length));
            if (agora == _antes) return;
            _antes = agora; _lista.Children.Clear();
            foreach (var a in avisos)
            {
                var c = Peca.Cartao(a.Linha()); c.Padding = new Thickness(11, 9, 12, 11);
                if (a == avisos[^1]) c.Margin = new Thickness(0);
                _lista.Children.Add(c);
            }
        }

        IEnumerable<Aviso> Todos(Cena cena)
        {
            var e = _v.Estado; var pc = e.Pc;
            if (Aviso.DaConexao(_v) is { } a) yield return a;
            if (_v.Programa is { Rivais.Count: > 0 } prog)
                yield return new(Peso.Atencao, $"{Juntos(prog.Rivais)} também {(prog.Rivais.Count == 1 ? "está mandando" : "estão mandando")} nas luzes", "Dois programas na mesma peça se atropelam: a luz pisca ou volta sozinha. Feche o outro (também no ícone perto do relógio) e tire o início dele com o Windows enquanto usar o Utilo RGB.", ("Conferir de novo", _v.Conferir));
            // a permissão da memória vem antes do que só informa: é o que tem botão e muda as luzes
            if (e.Pronto && Falta(pc.Tem(Parte.Ram)) is { } ram) yield return ram;
            foreach (var x in DaLuz(cena, pc, e.Pronto)) yield return x;
            if (e.Pronto) foreach (var x in DasPecas(pc)) yield return x;
        }

        // ---------------- o que este PC tem ----------------

        IEnumerable<Aviso> DasPecas(PcMap pc)
        {
            bool Dito(Pedaco p) => RgbProfileStorage.Valor.Fitas.ContainsKey(RgbEffectEngine.ChaveDaFita(p.Aparelho, p.Zona));
            var chute = pc.Pedacos.Where(p => p.Zona.Ajustavel && p.Zona.Leds == Preferencias.LedsDeInicio && !Dito(p)).ToList();
            if (chute.Count > 0)
                yield return new(Peso.Informa, $"{Juntos(chute.Select(p => p.Nome))} {(chute.Count == 1 ? "começa" : "começam")} com {Preferencias.LedsDeInicio} LEDs", "A placa não informa quantos LEDs estão ligados nas saídas de 5 V. Se a animação parar no meio ou fizer uma pausa no fim, acerte o número em Saídas RGB / ARGB. Nenhum número estraga nada.", ("Ver exemplo", () => _v.Flutuar(new LedCountDemo())));
            var semFita = pc.Pedacos.Where(p => p.SemTamanho && !Dito(p)).ToList();
            if (semFita.Count > 0)
                yield return new(Peso.Atencao, "Quantos LEDs tem a sua fita?", $"{Juntos(semFita.Select(p => p.Nome))}: {(semFita.Count == 1 ? "esta saída de 5 V não sabe" : "estas saídas de 5 V não sabem")} o que está ligado nela{(semFita.Count == 1 ? "" : "s")}. Abra Saídas RGB / ARGB e escreva o número de LEDs; sem nada ligado, deixe 0.");

            if (pc.PlacaSemLuz)
                yield return new(Peso.Informa, "A placa-mãe só tem saídas", $"{Curto(pc.PlacaMae)} não tem luz própria que o OpenRGB controle (VRM, chipset ou logo). O que acende é o que está ligado nas saídas dela.");
            else if (pc.PlacaMae == null)
                yield return new(Peso.Atencao, "Placa-mãe não reconhecida", "O OpenRGB não achou o controle de luz da placa. Ela pode não ter RGB, ou ainda não ser compatível com ele.");
            if (!pc.Tem(Parte.Ram) && _v.Programa is { PawnIo: false } && OpenRgbInstaller.Serve)
                yield return new(Peso.Atencao, "Memória RAM não reconhecida", "O OpenRGB só alcança as memórias pelo PawnIO, um driver livre e gratuito que não está neste PC. Se as suas memórias têm luz, instale.", ("Instalar o PawnIO", _v.InstalarOpenRgb));
            else if (RgbEffectEngine.BuscandoRam && _v.Programa is { Admin: true })
                yield return new(Peso.Informa, "Procurando a memória RAM", "Logo depois de ligar o PC, ela pode demorar a responder. O Utilo RGB procura de novo sozinho.", ("Procurar agora", _v.TentarDeNovo));
            else if (!pc.Tem(Parte.Ram) && _v.Programa is { Admin: true })
                yield return new(Peso.Informa, "Nenhuma luz achada na memória RAM", "O OpenRGB já roda com a permissão que ela exige. As suas memórias podem não ter luz, ou ainda não ser compatíveis com ele.", ("Tentar de novo", _v.TentarDeNovo));
            else if (!pc.Tem(Parte.Ram) && Falta(false) == null)
                yield return new(Peso.Atencao, "Memória RAM não reconhecida", "Se as suas memórias têm luz, o OpenRGB precisa rodar como administrador ou como serviço do Windows para alcançá-las.", ("Tentar de novo", _v.TentarDeNovo));
            if (!pc.Tem(Parte.Video))
                yield return new(Peso.Informa, "Placa de vídeo sem luz controlável", "O OpenRGB não achou RGB nela, ou o modelo ainda não é compatível.");
        }

        /// <summary>A permissão que falta para a memória RAM ser detectada sempre. Nulo: já foi dada, ou não depende dela.</summary>
        Aviso Falta(bool aparece)
        {
            if (!OpenRgbApp.PodeAutorizar || _v.Programa is not { Exe: not null, Servico: false, Autorizado: false } p) return null;
            if (aparece)
                return new(Peso.Informa, "Memória RAM: só até o OpenRGB fechar", "Ele foi aberto como administrador à mão. Ative uma vez, e a memória passa a ser detectada automaticamente sempre que o PC ligar, sem o Windows perguntar de novo.", ("Ativar sempre", _v.AtivarRam));
            return p.Admin || !p.PawnIo && OpenRgbInstaller.Serve ? null : new(Peso.Atencao, "Memória RAM: falta a sua permissão", "O Windows só deixa um programa de administrador falar com ela. Ative uma vez: o OpenRGB passa a abrir assim sozinho, sem perguntar de novo. O Utilo continua sem permissão de administrador.", ("Ativar memória RAM", _v.AtivarRam));
        }

        // ---------------- o que a luz escolhida exige ----------------

        IEnumerable<Aviso> DaLuz(Cena cena, PcMap pc, bool pronto)
        {
            var (animada, guardam, esquecem) = Olhar(cena, pc, pronto);
            if (esquecem.Count > 0)
                yield return new(Peso.Atencao, $"{Juntos(esquecem)}: a cor não fica guardada na peça",
                    "Esta peça não tem memória para a cor. Ao desligar, reiniciar ou limpar a BIOS ela esquece a escolha e acende na cor de fábrica por alguns segundos, até o Windows carregar e o Utilo mandar a cor de novo. Para isso, ligue o início com o Windows e a Inicialização rápida.",
                    Rapida()) { Extra = Inicio };
            if (animada)
                yield return new(Peso.Atencao, "Este efeito é feito ao vivo",
                    "O Utilo desenha a animação e manda quadro a quadro pelo OpenRGB. Para ela continuar, os dois precisam ficar abertos em segundo plano: fechar esta janela pode, sair do Utilo ou do OpenRGB não." + (esquecem.Count > 0 ? "" : " Se fecharem, a peça fica na última cor ou volta à de fábrica."),
                    esquecem.Count > 0 ? [] : Rapida()) { Extra = esquecem.Count > 0 ? null : Inicio };
            if (guardam.Count > 0)
                yield return new(Peso.Certo, $"{Juntos(guardam)}: a luz fica guardada na peça", "Ao aplicar, a escolha é gravada na memória dela e continua valendo com o PC desligado ou sem o Utilo aberto.");
        }

        (string, Action)[] Rapida() => _v.Programa?.InicioRapido == false ? [("Ligar a Inicialização rápida", OpenRgbApp.AbrirEnergia)] : [];

        /// <summary>O interruptor que resolve o aviso ali mesmo.</summary>
        static FrameworkElement Inicio()
        {
            Peca.Interruptor("Ativar início com o Windows", InicioLigado, LigarInicio, out var linha);
            return linha;
        }

        /// <summary>O Utilo e o OpenRGB abrindo juntos com o Windows.</summary>
        public static bool InicioLigado => RgbProfileStorage.Valor.AbrirOpenRgb && (!OpenRgbApp.PodeLigarInicio || OpenRgbApp.ComWindows);
        public static void LigarInicio(bool sim)
        {
            RgbProfileStorage.Valor.AbrirOpenRgb = sim; RgbProfileStorage.Touch();
            // desligar aqui é só do OpenRGB: o início do Utilo serve também às outras extensões
            if (sim && OpenRgbApp.PodeLigarInicio) OpenRgbApp.ComWindows = true;
        }

        /// <summary>A mesma decisão do motor: quem é animado pelo Utilo, quem guarda a luz e quem a esquece.</summary>
        static (bool Animada, List<string> Guardam, List<string> Esquecem) Olhar(Cena cena, PcMap pc, bool pronto)
        {
            if (!pronto) return (cena.Sincronizar ? !Tocador.De(cena.Geral).Parada && cena.Geral.Tipo != TipoDeLuz.DaPeca : cena.Luzes.Values.Any(l => l.Tipo != TipoDeLuz.DaPeca), [], []);
            bool animada = false; List<string> guardam = [], esquecem = [];
            foreach (var g in pc.Pedacos.GroupBy(p => p.Aparelho))
            {
                var luzes = g.Select(p => pc.Luz(cena, p)).Distinct().ToList();
                var m = luzes.Count == 1 && luzes[0].Tipo == TipoDeLuz.DaPeca ? PcMap.Igual(g.Key, luzes[0].Modo) : null;
                if (m == null && g.Key.Direto != null && luzes.Any(l => !Tocador.De(l).Parada)) { animada = true; continue; }
                m ??= g.Key.Direto == null ? g.Key.Fixo : null;
                (m is { Guarda: true } ? guardam : esquecem).Add(NomeDo(g.First()));
            }
            return (animada, guardam.Distinct().ToList(), esquecem.Distinct().ToList());
        }

        static string NomeDo(Pedaco p) => p.Grupo == Parte.Saidas ? "Placa-mãe" : p.Grupo == Parte.Outros ? p.Aparelho.Nome : Parte.Nome(p.Grupo);
        static string Curto(Aparelho a) => a.Nome.StartsWith("Gigabyte", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(a.Fabricante) ? "A " + a.Nome : $"A {a.Fabricante} {a.Nome}";
        static string Juntos(IEnumerable<string> nomes) { var l = nomes.ToList(); return l.Count < 2 ? l.FirstOrDefault() ?? "" : string.Join(", ", l.Take(l.Count - 1)) + " e " + l[^1]; }
    }
}
