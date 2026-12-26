using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Rgb
{
    /// <summary>A aba Modo Simples: os efeitos que a própria peça faz, os 5 do Utilo, as cores, o brilho e a velocidade.</summary>
    sealed class SimplePanel : Grid
    {
        // o tempo de uma volta, do mais lento ao mais rápido
        const double Lento = 12000, Rapido = 200;

        readonly WorkspacePage _p;
        readonly UniformGrid _daPeca = new() { Columns = 2, Margin = new Thickness(-3) }, _doUtilo = new() { Columns = 2, Margin = new Thickness(-3) };
        readonly TextBlock _tituloDaPeca = Peca.Titulo("");
        readonly Border _cartaoDasCores;
        readonly ColorSlots _cores = new();
        readonly CheckBox _sorteia; readonly FrameworkElement _linhaSorteia;
        readonly Slider _brilho, _velocidade; readonly FrameworkElement _caixaDaVelocidade, _caixaDoBrilho;
        readonly List<(RadioButton Botao, string Modo)> _modos = []; readonly List<(Button Botao, Efeito Efeito, LivePreview Previa)> _efeitos = [];
        List<Modo> _la = [];

        public SimplePanel(WorkspacePage p)
        {
            _p = p;
            foreach (var e in RgbPresets.Simples) _doUtilo.Children.Add(Cartao(e));
            _cores.Mudou += c => _p.Mudar(l => l.Cores = c);
            _sorteia = Peca.Interruptor("Cores aleatórias", false, sim => { _p.Mudar(l => l.Aleatoria = sim); Marcar(); }, out _linhaSorteia);
            _cartaoDasCores = Peca.Cartao(Peca.Titulo("Cores"), _cores, _linhaSorteia);
            _brilho = Peca.Barra("Brilho", 0, 100, v => _p.Mudar(l => l.Brilho = (int)Math.Round(v)), out _caixaDoBrilho, v => Math.Round(v) + "%");
            _velocidade = Peca.Barra("Velocidade", 0, 100, v => _p.Mudar(l => { if (l.Tipo == TipoDeLuz.Efeito) l.Ciclo = Ms(v); else l.Velocidade = (int)Math.Round(v); }), out _caixaDaVelocidade, v => _p.Luz.Tipo == TipoDeLuz.Efeito ? Ms(v) + " ms" : Math.Round(v) + "%");
            _caixaDaVelocidade.Margin = new Thickness(0, 10, 0, 0);
            var pagina = new StackPanel { Margin = new Thickness(Tokens.Respiro) }; RecorteArredondado.SetEmCima(pagina, true);
            foreach (var c in new[] { Peca.Cartao(_tituloDaPeca, _daPeca), Peca.Cartao(Peca.Titulo("Efeitos do Utilo"), _doUtilo), _cartaoDasCores, Peca.Cartao(_caixaDoBrilho, _caixaDaVelocidade) }) pagina.Children.Add(c);
            Children.Add(Peca.Rolagem(pagina));
        }

        static int Ms(double v) { double ms = Lento * Math.Pow(Rapido / Lento, v / 100); return (int)(ms < 1000 ? Math.Round(ms / 10) * 10 : Math.Round(ms / 100) * 100); }
        static double Barra(int ms) => Math.Clamp(Math.Log(ms / Lento) / Math.Log(Rapido / Lento) * 100, 0, 100);

        Button Cartao(Efeito e)
        {
            var previa = new LivePreview(e, new CornerRadius(7, 7, 0, 0)) { Height = 46, Destaque = true };
            var s = new StackPanel(); s.Children.Add(previa); s.Children.Add(new TextBlock { Text = e.Nome, TextAlignment = TextAlignment.Center, Margin = new Thickness(6, 6, 6, 8) });
            var b = Kit.Estilo(new Button { Content = s, Margin = new Thickness(3), ToolTip = e.Descricao }, "CartaoDeEfeito");
            b.Click += (_, __) =>
            {
                // as cores e o ritmo são os do efeito escolhido; clicar no que já está escolhido não desfaz o que a pessoa ajustou
                if (_p.Luz.Tipo == TipoDeLuz.Efeito && _p.Luz.Efeito == e.Id) return;
                _p.Mudar(l => { l.Tipo = TipoDeLuz.Efeito; l.Efeito = e.Id; l.Cores = [.. e.Cores]; l.Ciclo = e.Ciclo; }); Marcar();
            };
            b.MouseEnter += (_, __) => previa.Anda = true;
            b.MouseLeave += (_, __) => previa.Anda = false;
            _efeitos.Add((b, e, previa));
            return b;
        }

        public void Montar()
        {
            _la = _p.Pc.Modos(_p.Chave);
            Trazido();
            _daPeca.Children.Clear(); _modos.Clear();
            var nomes = _la.Count > 0 ? _la.Select(m => m.Nome).ToList() : ["Static"];
            // uma escolha guardada que esta peça não tem continua à vista, para a pessoa saber o que está valendo
            foreach (var n in nomes)
            {
                var b = Kit.Estilo(new RadioButton { Content = new TextBlock { Text = RgbPresets.NomeDoModo(n), TextTrimming = TextTrimming.CharacterEllipsis }, GroupName = "Utilo.RGB.Modos." + GetHashCode(), Margin = new Thickness(3) }, "Ladrilho");
                b.Click += (_, __) => { _p.Mudar(l => { l.Tipo = TipoDeLuz.DaPeca; l.Modo = n; }); Marcar(); };
                _daPeca.Children.Add(b); _modos.Add((b, n));
            }
            _tituloDaPeca.Text = _p.Chave == null ? "Efeitos das peças" : "Efeitos da peça: " + _p.NomeDaParte;
            Marcar();
        }

        /// <summary>Um efeito que veio do Início por "Editar módulo" entra primeiro na lista, e fica nela: dá para experimentar outro e voltar.</summary>
        void Trazido()
        {
            var e = _p.Luz.Tipo == TipoDeLuz.Efeito ? RgbPresets.Inicio.FirstOrDefault(x => x.Id == _p.Luz.Efeito) : null;
            if (e == null || _efeitos.Any(x => x.Efeito == e)) return;
            if (_efeitos.Count > RgbPresets.Simples.Length) { _doUtilo.Children.RemoveAt(0); _efeitos.RemoveAt(_efeitos.Count - 1); }
            _doUtilo.Children.Insert(0, Cartao(e));
        }

        void Marcar()
        {
            var l = _p.Luz; bool peca = l.Tipo == TipoDeLuz.DaPeca;
            foreach (var (b, n) in _modos) b.IsChecked = peca && RgbPresets.NomeDoModo(n) == RgbPresets.NomeDoModo(l.Modo);
            foreach (var (b, e, _) in _efeitos) b.Tag = !peca && l.Efeito == e.Id ? "on" : null;

            var m = peca ? _la.FirstOrDefault(x => RgbPresets.NomeDoModo(x.Nome) == RgbPresets.NomeDoModo(l.Modo)) : null;
            bool sorteavel = m?.Tem(Aceita.CorAleatoria) == true, colorida = m == null || m.Tem(Aceita.CorDoModo | Aceita.CorPorLed);
            int maximo = !peca ? Luz.MaximoDeCores : m == null || !m.Tem(Aceita.CorDoModo) ? 1 : (int)Math.Clamp(m.CoresMax, 1, Luz.MaximoDeCores);
            _cartaoDasCores.Visibility = Peca.Se(colorida || sorteavel);
            _cores.Visibility = Peca.Se(colorida && !(sorteavel && l.Aleatoria)); _linhaSorteia.Visibility = Peca.Se(sorteavel); _linhaSorteia.Margin = new Thickness(0, _cores.Visibility == Visibility.Visible ? 8 : 0, 0, 0);
            _sorteia.IsChecked = l.Aleatoria;
            _cores.Mostrar(l.Cores, maximo);
            Peca.Por(_brilho, l.Brilho);
            Peca.Por(_velocidade, peca ? l.Velocidade : Barra(l.Ciclo));
            // o texto ao lado não muda sozinho quando só a unidade mudou
            ((TextBlock)((Grid)((StackPanel)_caixaDaVelocidade).Children[0]).Children[1]).Text = peca ? l.Velocidade + "%" : l.Ciclo + " ms";
            _caixaDaVelocidade.Visibility = Peca.Se(peca ? m?.Tem(Aceita.Velocidade) == true : true);
        }
    }
}
