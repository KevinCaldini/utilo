using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    /// <summary>
    /// As camadas da página à vista, a de cima primeiro. A ordem é a de verdade; o nome da categoria aparece a cada vez que ela muda. Um clique
    /// escolhe, outro solta, e arrastar muda quem fica por cima. Os campos de formulário são sempre os de cima: em todo leitor de PDF é assim.
    /// </summary>
    sealed class LayersPanel : Grid
    {
        const double Alto = 32, Entre = 4;

        readonly UtiloPdfViewModel _m;
        readonly StackPanel _linhas = new(); readonly TextBlock _nada = Peca.Fraco("Nada foi posto nesta página ainda.");
        readonly Border _aqui = new() { Height = 2, CornerRadius = new CornerRadius(1), VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Opacity = 0 };
        readonly List<Linha> _todas = new();        // de cima para baixo
        List<(string, Tipo, string, bool)> _montado;
        Linha _arrasta; Point _de; bool _andou; int _para;

        public LayersPanel(UtiloPdfViewModel m)
        {
            _m = m; Cores.Pintar(_aqui, Border.BackgroundProperty, Tokens.Acento); _nada.Margin = new Thickness(4, 0, 4, 0);
            Children.Add(_nada); Children.Add(_linhas); Children.Add(_aqui);
            _m.Mudou += _ => Situar(); _m.Escolheu += Situar; Situar();
        }

        static string Categoria(Tipo t) => t switch { >= Tipo.CampoTexto => "Formulários", Tipo.Imagem => "Assinaturas", Tipo.Texto or Tipo.Anotacao => "Textos", _ => "Contornos" };
        static string Glifo(Tipo t) => t switch
        {
            Tipo.Lapis => "\uE76D", Tipo.Retangulo or Tipo.Arredondado => "\uE739", Tipo.Circulo => "\uEA3A", Tipo.Linha => "\uE738", Tipo.Tarja => "\uE73B", Tipo.Texto => "\uE8D2", Tipo.Anotacao => "\uE70B", Tipo.Imagem => "\uEE56",
            Tipo.CampoTexto => "\uE8AC", Tipo.CampoLista => "\uE70D", Tipo.CampoMarcar => "\uE73A", Tipo.CampoOpcao => "\uECCB", Tipo.CampoArea => "\uE8E4", Tipo.CampoMultipla => "\uE8FD", Tipo.CampoData => "\uE787", _ => "\uE815",
        };
        static string Nome(Item i)
        {
            var t = (i.Tipo is Tipo.Texto or Tipo.Anotacao or Tipo.CampoBotao ? i.Texto : i.C?.Nome ?? "").ReplaceLineEndings(" ").Trim();
            return t == "" ? OptionsPanel.Nome(i.Tipo) : t.Length > 60 ? t[..60] : t;
        }

        void Situar()
        {
            var itens = _m.Folha?.Itens.Reverse().ToList() ?? new(); var agora = itens.Select(i => (i.Id, i.Tipo, Nome(i), i.Preso)).ToList();
            if (_montado == null || !_montado.SequenceEqual(agora))
            {
                Largar(); _montado = agora; _linhas.Children.Clear(); _todas.Clear(); string antes = null;
                foreach (var i in itens)
                {
                    var c = Categoria(i.Tipo);
                    if (c != antes) { var t = Peca.Fraco(c); t.FontSize = 11; t.Margin = new Thickness(4, antes == null ? 0 : 6, 0, 4); _linhas.Children.Add(t); antes = c; }
                    var l = new Linha(this, i); _todas.Add(l); _linhas.Children.Add(l);
                }
                _nada.Visibility = Peca.Se(itens.Count == 0);
            }
            foreach (var l in _todas) l.Tag = l.Id == _m.ItemId ? "on" : null;
        }

        // ---------------- arrastar ----------------

        void Levar(MouseEventArgs e)
        {
            if (_arrasta == null) return; var p = e.GetPosition(this);
            if (!_andou) { if ((p - _de).Length < 5) return; _andou = true; _arrasta.Opacity = 0.45; _aqui.Opacity = 1; }
            // a fronteira mais perto do mouse, sem misturar campos com desenhos
            int de = _todas.IndexOf(_arrasta), campos = _todas.Count(l => l.Campo), menor = _arrasta.Campo ? 0 : campos, maior = _arrasta.Campo ? campos : _todas.Count;
            _para = Enumerable.Range(menor, maior - menor + 1).OrderBy(n => Math.Abs(Fronteira(n) - p.Y)).First();
            _aqui.Margin = new Thickness(0, Math.Max(0, Fronteira(_para) - 1), 0, 0); _arrasta.BringIntoView(new Rect(0, p.Y - _arrasta.TranslatePoint(new Point(), this).Y - 20, 1, 40));
        }
        double Fronteira(int n) => n < _todas.Count ? _todas[n].TranslatePoint(new Point(0, -Entre / 2), this).Y : _todas[^1].TranslatePoint(new Point(0, Alto + Entre / 2), this).Y;

        void Soltar()
        {
            if (_arrasta is not { } l) return; bool andou = _andou; int de = _todas.IndexOf(l), para = _para; Largar();
            if (_m.Folha?.Itens.FirstOrDefault(i => i.Id == l.Id) is not { } i) return;
            if (!andou) { _m.Escolher(_m.FolhaId, _m.ItemId == l.Id ? null : l.Id); return; }
            if (para > de) para--; if (para == de) return;
            _m.Empilhar(i, _todas.Count - 1 - para); _m.Escolher(_m.FolhaId, i.Id);
        }
        void Largar() { if (_arrasta is not { } l) return; _arrasta = null; _andou = false; l.Opacity = 1; _aqui.Opacity = 0; if (l.IsMouseCaptured) l.ReleaseMouseCapture(); }
        /// <summary>O Esc no meio de um arrasto. Verdadeiro: havia um.</summary>
        public bool Desistir() { if (_arrasta == null || !_andou) return false; Largar(); return true; }

        void Menu(Linha l)
        {
            _m.Escolher(_m.FolhaId, l.Id); if (_m.Escolhido is not { } i) return; bool varios = _todas.Count > 1;
            MenuDeContexto.Abrir(l, new[] { new MenuDeContexto.Item("\uE746", "Trazer para a frente", () => _m.Ordem(true), varios), new MenuDeContexto.Item("\uE747", "Enviar para trás", () => _m.Ordem(false), varios), new MenuDeContexto.Item(i.Preso ? "\uE785" : "\uE72E", i.Preso ? "Destravar" : "Travar", _m.Travar), new MenuDeContexto.Item(Icone.Lixeira, "Excluir", _m.Tirar, !i.Preso, Perigo: true) });
        }

        sealed class Linha : ContentControl
        {
            public string Id { get; } public bool Campo { get; }

            public Linha(LayersPanel dono, Item i)
            {
                Id = i.Id; Campo = i.EhCampo; SetResourceReference(StyleProperty, "LinhaDePagina"); Height = Alto; Margin = new Thickness(0, 0, 0, Entre); Padding = new Thickness(10, 0, 4, 0);
                var g = Kit.Glifo(Glifo(i.Tipo), 13); g.Width = 16; var nome = Kit.Meio(LayersPanel.Nome(i)); nome.TextTrimming = TextTrimming.CharacterEllipsis; nome.Margin = new Thickness(8, 0, 4, 1);
                var trava = Kit.Chave("ChaveIcone", Kit.Glifo(i.Preso ? "\uE72E" : "\uE785", 12), i.Preso ? "Destravar" : "Travar no lugar", _ => dono._m.Travar(Id)); trava.IsChecked = i.Preso; trava.Width = trava.Height = 24;
                if (!i.Preso) { trava.Opacity = 0; trava.IsHitTestVisible = false; MouseEnter += (_, __) => DocumentPanel.Surgir(trava, dono._arrasta == null); MouseLeave += (_, __) => DocumentPanel.Surgir(trava, false); }
                var c = Kit.Colunas("Auto", "*", "Auto"); c.Children.Add(g); c.Children.Add(Kit.Em(nome, 1)); c.Children.Add(Kit.Em(trava, 2)); Content = c;
                MouseLeftButtonDown += (_, e) => { e.Handled = true; dono._arrasta = this; dono._andou = false; dono._de = e.GetPosition(dono); CaptureMouse(); };
                MouseMove += (_, e) => { if (dono._arrasta == this) dono.Levar(e); }; MouseLeftButtonUp += (_, e) => { if (dono._arrasta == this) { e.Handled = true; dono.Soltar(); } };
                LostMouseCapture += (_, __) => { if (dono._arrasta == this) dono.Largar(); };
                MouseRightButtonUp += (_, e) => { e.Handled = true; dono.Menu(this); };
            }
        }
    }
}
