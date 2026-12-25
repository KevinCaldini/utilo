using System;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    /// <summary>Exportar: tudo junto numa imagem ou um arquivo por moldura. As escolhas ficam para a próxima vez, menos o tamanho.</summary>
    sealed class ExportDialog : InnerDialog
    {
        readonly UtiloFotosViewModel _m; readonly Func<string, string> _pasta; readonly StackPanel _formato = new(), _separadas = new(); readonly TextBlock _nomeDaPasta = new() { TextTrimming = TextTrimming.CharacterEllipsis }, _medida = Kit.Fixos(Peca.Fraco()); readonly Regua _qualidade; readonly FrameworkElement _semPerda, _gps, _linhaDaCor; readonly CaixaDeNumero _largura, _altura; double _escala = 1; string _onde; static Preferencias P => UtiloFotosSettings.Valor;
        const double Maior = 30000;

        public PedidoDeSaida Pedido { get; private set; }

        /// <param name="escolherPasta">Abre a janela de escolher pasta a partir de outra (nulo: desistiu).</param>
        public ExportDialog(UtiloFotosViewModel m, bool separadas, string pastaInicial, Func<string, string> escolherPasta) : base("Exportar", 460)
        {
            _m = m; _pasta = escolherPasta; _onde = pastaInicial; P.Separadas = separadas; UtiloFotosSettings.Touch();
            var modo = Peca.Partes<bool>("Fotos.Modo", 2, v => { P.Separadas = v; Mostrar(); }, (false, "Imagem única", null), (true, "Molduras separadas", null)); Peca.Marcar(modo, separadas);
            var formato = Peca.Partes<Formato>("Fotos.Formato", 3, v => { P.Formato = v; Mostrar(); }, (Formato.Png, "PNG", null), (Formato.Webp, "WebP", null), (Formato.Jpg, "JPG", null)); Peca.Marcar(formato, P.Formato);
            Peca.Interruptor("Sem perda", P.WebpSemPerda, v => { P.WebpSemPerda = v; Mostrar(); }, out _semPerda); Montar.Com(_semPerda, 6);
            _qualidade = Regua.Junto(new Regua("Qualidade", 1, 100, 95, v => { if (P.Formato == Formato.Jpg) P.Jpg = (int)Math.Round(v); else P.Webp = (int)Math.Round(v); }), 10);
            var cor = new BotaoDeCor("Cor atrás do que é transparente", false, 28); cor.Por(P.FundoDoJpg); cor.Mudou += c => P.FundoDoJpg = c; _linhaDaCor = Montar.Linha("Cor de fundo", cor);
            _largura = new CaixaDeNumero("px", () => PhotoExportService.Tamanho(_m.Atual.Tela, _escala).W, v => Escalar(v / _m.Atual.Tela.W)); _altura = new CaixaDeNumero("px", () => PhotoExportService.Tamanho(_m.Atual.Tela, _escala).H, v => Escalar(v / _m.Atual.Tela.H));
            var parte = new CaixaDeNumero("%", () => _escala * 100, v => Escalar(v / 100)); void Medir() { _largura.Por(PhotoExportService.Tamanho(_m.Atual.Tela, _escala).W); _altura.Por(PhotoExportService.Tamanho(_m.Atual.Tela, _escala).H); parte.Por(_escala * 100); } _medir = Medir;
            var tamanho = Kit.Colunas("*", "8", "*", "8", "*"); StackPanel C(string n, UIElement x) => new() { Children = { Montar.Rotulo(n, 0), x } }; tamanho.Children.Add(C("Largura", _largura)); tamanho.Children.Add(Kit.Em(C("Altura", _altura), 2)); tamanho.Children.Add(Kit.Em(C("Escala", parte), 4));
            Peca.Interruptor("Manter os dados da câmera (EXIF)", P.Exif, v => { P.Exif = v; Mostrar(); }, out var exif); Peca.Interruptor("Manter o local da foto (GPS)", P.Gps, v => P.Gps = v, out _gps); Dicas.Exif(exif); Dicas.Gps(_gps);

            var pasta = Kit.Botao("Caixa", _nomeDaPasta, null, () => { if (_pasta(_onde) is { } d) { _onde = d; Mostrar(); } });
            Peca.Interruptor("Criar uma pasta com o nome do projeto", P.SubPasta, v => P.SubPasta = v, out var sub); Peca.Interruptor("Exportar apenas molduras visíveis", P.SoVisiveis, v => { P.SoVisiveis = v; Mostrar(); }, out var so); Peca.Interruptor("Manter o tamanho do projeto", P.ManterTela, v => P.ManterTela = v, out var tela); Dicas.Canvas(tela);
            foreach (var x in new UIElement[] { Montar.Rotulo("Pasta de destino", 12), pasta, Montar.Com(sub, 8), so, tela }) _separadas.Children.Add(x);
            foreach (var x in new UIElement[] { modo, Montar.Rotulo("Formato", 12), formato, _semPerda, _qualidade, _linhaDaCor, Montar.Com(tamanho, 12), _separadas, Montar.Com(exif, 8), _gps, Montar.Com(_medida, 8) }) Corpo.Children.Add(x);
            Botao("Cancelar", false, () => Sair(null)); Botao("Exportar", true, () => { if (P.Separadas && _onde == null) { if (_pasta(null) is not { } d) return; _onde = d; } if (P.Separadas && P.SoVisiveis && Quantas() == 0) { Erro("Não há nenhuma moldura visível."); return; } Pedido = Montado(); UtiloFotosSettings.Touch(); Sair("ok"); }); Mostrar();
        }

        readonly Action _medir;
        void Escalar(double k) { var t = _m.Atual.Tela; _escala = Math.Clamp(k, 1 / Math.Min(t.W, t.H), Math.Max(1, Maior / Math.Max(t.W, t.H))); _medir(); Mostrar(); }
        int Quantas() { int n = 0; foreach (var c in _m.Atual.Camadas) if (c.Visivel || !P.SoVisiveis) n++; return n; }

        void Mostrar()
        {
            Erro(null); bool jpg = P.Formato == Formato.Jpg, web = P.Formato == Formato.Webp; _semPerda.Visibility = Peca.Se(web); _qualidade.Visibility = Peca.Se(jpg || web && !P.WebpSemPerda); _qualidade.Por(jpg ? P.Jpg : P.Webp); _linhaDaCor.Visibility = Peca.Se(jpg); _separadas.Visibility = Peca.Se(P.Separadas); _nomeDaPasta.Text = _onde ?? "Escolher pasta..."; _nomeDaPasta.ToolTip = _onde;
            _gps.IsEnabled = P.Exif; _gps.Opacity = P.Exif ? 1 : 0.45; _medir(); int n = Quantas(); _medida.Text = P.Separadas ? n == 1 ? "1 arquivo" : n + " arquivos" : ""; _medida.Visibility = Peca.Se(P.Separadas);
        }

        PedidoDeSaida Montado() => new() { Formato = P.Formato, Qualidade = P.Formato == Formato.Jpg ? P.Jpg : P.Formato == Formato.Webp ? P.WebpSemPerda ? 101 : P.Webp : 100, Fundo = P.FundoDoJpg, Escala = _escala, Exif = P.Exif, Gps = P.Exif && P.Gps, Pasta = _onde, SubPasta = P.SubPasta, SoVisiveis = P.SoVisiveis, ManterTela = P.ManterTela };
    }
}
