using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// O cartão das cenas, com dois conteúdos: a barra do modo simples, só com as três cenas prontas, e o do Modo avançado, com todas, o jeito de mostrar, Editar e Nova cena. O
    /// <see cref="Palco"/> leva o cartão de cima para baixo, e no caminho um conteúdo dá lugar ao outro.
    /// </summary>
    sealed class CartaoDasCenas : Border
    {
        readonly UtiloRecordView _v; readonly UniformGrid _simples = new() { Rows = 1, Margin = new Thickness(Tokens.Respiro - 1 - Tokens.Respiro / 2, 0, Tokens.Respiro - 1 - Tokens.Respiro / 2, 0), Height = 46, VerticalAlignment = VerticalAlignment.Top };
        readonly Grid _completo = new() { VerticalAlignment = VerticalAlignment.Top }; readonly Border _solido = new() { CornerRadius = new CornerRadius(7), IsHitTestVisible = false };
        readonly PainelDeCenas _painel; readonly ScrollViewer _rola; readonly Border _vista; readonly Button _editar, _restaurar; string _montada;

        /// <summary>A altura do cartão quando ele termina de descer: o conteúdo já é montado nela, e não se espreme no caminho.</summary>
        public double Cheio { set { double h = Math.Max(0, value - 2); if (_completo.Height != h) _completo.Height = h; } }

        public CartaoDasCenas(UtiloRecordView v)
        {
            _v = v; CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); ClipToBounds = true;
            Cores.Pintar(this, BackgroundProperty, Tokens.Cartao); Cores.Pintar(this, BorderBrushProperty, Bordas.Cartao); Cores.Pintar(_solido, BackgroundProperty, Tokens.SuperficieSolida);

            var titulo = Peca.Titulo("Cenas"); titulo.FontSize = 13.5; titulo.Margin = new Thickness(6, 0, 8, 0); titulo.VerticalAlignment = VerticalAlignment.Center;
            var antes = Seta(Icone.Antes, "Cena anterior", "cenaantes", -1); var depois = Seta(Icone.Depois, "Próxima cena", "cena", 1);
            // só ícones: o nome e o que cada um faz ficam na dica
            Button Um(string estilo, string glifo, Action faz) { var b = Kit.Botao(estilo, Kit.Glifo(glifo, 14), null, faz); b.Width = b.Height = 32; b.Padding = default; b.Margin = new Thickness(Tokens.Respiro, 0, 0, 0); return b; }
            _restaurar = Um("BotaoQuadrado", Icone.Redefinir, Cenas.Restaurar); _restaurar.Margin = new Thickness(0, 0, Tokens.Respiro, 0); Kit.Dica(_restaurar, "Restaurar prontas", "Traz de volta as cenas prontas que você excluiu daqui.");
            _vista = Vistas();
            _editar = Um("BotaoQuadrado", Icone.Lapis, () => Editar(!_painel.Edita));
            var atalhos = Um("BotaoQuadrado", "\uE765", _v.AbrirAtalhos); Kit.Dica(atalhos, "Definir atalhos", "Configure atalhos globais de gravação, cenas e webcam.");
            var nova = Um("BotaoNovo", Icone.Mais, () => _v.NovaCena()); Kit.Dica(nova, "Nova cena", "Cria uma nova cena personalizada, começando do arranjo de agora.");
            var topo = Kit.Colunas("*", "Auto"); topo.Height = 32; topo.Margin = new Thickness(Tokens.Respiro - 1);
            topo.Children.Add(Kit.Fila(titulo, antes, depois)); var direita = Kit.Fila(_restaurar, _vista, _editar, atalhos, nova); topo.Children.Add(Kit.Em(direita, 1));

            _painel = new PainelDeCenas(v) { Margin = new Thickness(Tokens.Respiro - 1, 0, Tokens.Respiro - 1, Tokens.Respiro - 1) }; _rola = Peca.Rolagem(_painel); _painel.Rola = _rola;
            _completo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); _completo.RowDefinitions.Add(new RowDefinition());
            _completo.Children.Add(topo); _completo.Children.Add(Kit.Em(_rola, 0, 1));
            Child = new Grid { Children = { _solido, _simples, _completo } };
            Editar(false);
        }

        /// <summary>Uma seta que passa de cena em cena. A dica diz também o atalho dela.</summary>
        static Button Seta(string glifo, string nome, string acao, int passo)
        {
            var b = Kit.Botao("BotaoIcone", Kit.Glifo(glifo, 12), nome, () => Cenas.Proxima(passo)); b.ToolTipOpening += (_, __) => b.ToolTip = nome + (Atalhos.De(acao) is { } t ? "\nAtalho: " + Atalhos.Texto(t) : "");
            return b;
        }

        /// <summary>Pílulas, grade ou lista: três desenhos, para não ocupar o lugar das cenas com palavras.</summary>
        static Border Vistas()
        {
            static FrameworkElement Desenho(string d) => Pecas.DaCorDoTexto(new System.Windows.Shapes.Path { Data = Geometry.Parse(d), Width = 14, Height = 12 });
            var g = new UniformGrid { Rows = 1 };
            foreach (var (id, nome, texto, d) in new[]
            {
                ("pilulas", "Pílulas", "Só o ícone e o nome de cada cena.", "M1.5,1 H6 A1.5,1.5 0 0 1 6,5 H1.5 A1.5,1.5 0 0 1 1.5,1 Z M9,1 H12.5 A1.5,1.5 0 0 1 12.5,5 H9 A1.5,1.5 0 0 1 9,1 Z M1.5,7 H9 A1.5,1.5 0 0 1 9,11 H1.5 A1.5,1.5 0 0 1 1.5,7 Z"),
                ("grade", "Grade", "Cartões que mostram também o que cada cena grava.", "M1,0.5 H6 V5.2 H1 Z M8,0.5 H13 V5.2 H8 Z M1,6.8 H6 V11.5 H1 Z M8,6.8 H13 V11.5 H8 Z"),
                ("lista", "Lista", "Uma cena por linha, com o atalho e as ações dela.", "M0.5,1.2 H2.5 V2.8 H0.5 Z M4.5,1.2 H13.5 V2.8 H4.5 Z M0.5,5.2 H2.5 V6.8 H0.5 Z M4.5,5.2 H13.5 V6.8 H4.5 Z M0.5,9.2 H2.5 V10.8 H0.5 Z M4.5,9.2 H13.5 V10.8 H4.5 Z"),
            })
            {
                var r = Kit.Estilo(new RadioButton { Content = Desenho(d), GroupName = "Record.Vista", Tag = id, Margin = new Thickness(0, 1, 0, 1) }, "Parte"); Kit.Dica(r, nome, texto);
                // só muda o que se vê aqui: o motor não precisa saber
                r.Click += (_, __) => { Escolhas.A.VistaDasCenas = id; Escolhas.Guardar(); Escolhas.Avisar(); }; g.Children.Add(r);
            }
            var b = new Border { CornerRadius = Tokens.Raio, BorderThickness = new Thickness(1), Padding = new Thickness(0, 1, 0, 1), Child = g };
            Cores.Pintar(b, BackgroundProperty, Tokens.Cartao); return Cores.Pintar(b, BorderBrushProperty, Bordas.Cartao);
        }

        /// <summary>Editar: as ações aparecem em cada cena, e arrastar muda a ordem.</summary>
        public void Editar(bool sim)
        {
            _painel.Edita = sim; _editar.Content = Kit.Glifo(sim ? "\uE73E" : Icone.Lapis, 14);
            Kit.Dica(_editar, sim ? "Concluir" : "Editar cenas", sim ? "Guarda a ordem e esconde as opções de edição." : "Ativa a reorganização por arraste e as opções de edição.");
            Atualizar();
        }

        /// <summary>Esc: primeiro solta o que está sendo arrastado, depois sai da edição.</summary>
        public bool Cancelar() { if (_painel.Cancelar()) return true; if (!_painel.Edita || !Escolhas.A.Avancado) return false; Editar(false); return true; }

        /// <summary>0: a barra do modo simples. 1: o cartão do Modo avançado. No meio do caminho o cartão é opaco, porque passa por cima da prévia.</summary>
        public void Misturar(double t)
        {
            bool anda = t > 0 && t < 1; _simples.Visibility = Peca.Se(t < 1); _completo.Visibility = Peca.Se(t > 0); _simples.IsHitTestVisible = _completo.IsHitTestVisible = !anda;
            _simples.Opacity = Math.Clamp(1 - 2.2 * t, 0, 1); _completo.Opacity = Math.Clamp(2.2 * t - 1.2, 0, 1);
            _solido.Opacity = Math.Clamp(Math.Min(t, 1 - t) * 10, 0, 1); _solido.Visibility = Peca.Se(anda);
            if (t <= 0 && _painel.Edita) Editar(false);
        }

        public void Atualizar()
        {
            var a = Escolhas.A; var tres = a.Cenas.Where(c => c.Pronta).OrderBy(c => Array.IndexOf(Cena.Ordem, c.Id)).ToList(); var como = string.Join("|", tres.Select(c => c.Nome + PainelDeCenas.Desenho(c)));
            if (como != _montada)
            {
                _montada = como; _simples.Children.Clear();
                foreach (var c in tres)
                {
                    var g = Kit.Glifo(PainelDeCenas.Desenho(c), 14); g.FontWeight = FontWeights.Normal; g.Margin = new Thickness(0, 0, 8, 0);
                    var r = Kit.Estilo(new RadioButton { Content = Kit.Fila(g, Kit.Meio(c.Nome)), GroupName = "Record.Cenas", Tag = c.Id, Margin = new Thickness(Tokens.Respiro / 2, 0, Tokens.Respiro / 2, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = c.Nome }, "PilulaDeAba");
                    r.Click += (_, __) => Cenas.Ir(c.Id); r.ToolTipOpening += (_, __) => r.ToolTip = Nomes.DaCena(c); _simples.Children.Add(r);
                }
            }
            foreach (RadioButton r in _simples.Children) r.IsChecked = Equals(r.Tag, a.CenaAtual);
            _restaurar.Visibility = Peca.Se(_painel.Edita && a.Cenas.Any(c => c.Escondida)); Peca.Marcar(_vista, a.VistaDasCenas); _painel.Atualizar();
        }
    }
}
