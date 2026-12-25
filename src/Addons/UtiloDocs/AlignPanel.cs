using System;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    /// <summary>Alinhar: bordas, filtro, luz e giro da página à vista.</summary>
    sealed class AlignPanel : Grid, IPainel
    {
        readonly UtiloDocsViewModel _m;
        readonly Border _filtros;
        readonly Slider _brilho, _contraste;
        readonly Button _detectar, _todas;
        readonly TextBlock _recado = Peca.Fraco();

        public string Titulo => "Alinhar";
        public double Largura => 292;
        public event Action Detectar, Resetar;

        public AlignPanel(UtiloDocsViewModel m)
        {
            _m = m;
            _detectar = UtiloDocsTooltips.Detectar(Peca.Botao("BotaoPrincipal", "Auto-detectar bordas", null, () => Detectar?.Invoke()));
            _recado.Margin = new Thickness(0, 8, 0, 0); _recado.Text = "Ou arraste os cantos azuis no Original.";
            _filtros = Peca.Partes<Filtro>("Filtro", 2, f => _m.Filtrar(f), (Filtro.Original, "Original", UtiloDocsTooltips.FiltroOriginal), (Filtro.Documento, "Documento", UtiloDocsTooltips.FiltroDocumento), (Filtro.Cinza, "Cinza", UtiloDocsTooltips.FiltroCinza), (Filtro.AltoContraste, "Alto contraste", UtiloDocsTooltips.FiltroContraste));
            _brilho = Peca.Barra("Brilho", -100, 100, _ => Luz(), out var b); _contraste = Peca.Barra("Contraste", -100, 100, _ => Luz(), out var c);
            ((FrameworkElement)c).Margin = new Thickness(0, 10, 0, 0);
            _todas = UtiloDocsTooltips.EmTodas(Peca.Botao("BotaoLargo", "Aplicar filtro em todas", null, () => { _m.FiltroEmTodas(); Dizer("Filtro aplicado nas " + _m.Paginas.Count + " páginas."); })); _todas.Margin = new Thickness(0, 12, 0, 0);
            var giros = Kit.Colunas("*", "8", "*");
            giros.Children.Add(Peca.Botao("BotaoLargo", "Esquerda", "Girar 90° para a esquerda", () => _m.Girar(-1))); giros.Children.Add(Kit.Em(Peca.Botao("BotaoLargo", "Direita", "Girar 90° para a direita", () => _m.Girar(1)), 2));
            var resetar = UtiloDocsTooltips.Resetar(Peca.Botao("BotaoLargo", "Resetar página", null, () => Resetar?.Invoke()));
            Children.Add(Peca.Rolagem(Peca.Pagina(
                Peca.Cartao(_detectar, _recado),
                Peca.Cartao(Peca.Titulo("Filtro"), _filtros, _todas),
                Peca.Cartao(b, c),
                Peca.Cartao(Peca.Titulo("Girar 90°"), giros),
                Peca.Cartao(resetar))));
        }

        void Luz() => _m.Luz(_brilho.Value, _contraste.Value);
        public void Dizer(string t) => _recado.Text = t;
        public void Procurando(bool sim) => _detectar.IsEnabled = !sim;

        Pagina _de;
        public void Atualizar()
        {
            var p = _m.Atual;
            IsEnabled = p is { Erro: null };
            _todas.Visibility = Peca.Se(_m.Paginas.Count > 1);
            if (p != _de) { _de = p; Dizer("Ou arraste os cantos azuis no Original."); }
            if (p == null) return;
            Peca.Marcar(_filtros, p.Filtro); Peca.Por(_brilho, p.Brilho); Peca.Por(_contraste, p.Contraste);
        }
    }
}
