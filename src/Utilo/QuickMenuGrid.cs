using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Utilo.Addons;

namespace Utilo
{
    /// <summary>
    /// Os atalhos do menu rápido na mesma grade em que ele abre na barra. São duas mudanças diferentes, de propósito: a seta troca o ícone só com o vizinho daquele lado;
    /// arrastar leva o ícone até outro lugar e empurra os do caminho, como na Lista.
    /// </summary>
    sealed class EditorEmGrade : Border
    {
        static readonly (string Simbolo, string Dica, int X, int Y)[] Lados =
        {
            (Simbolo.Antes, "Trocar com o da esquerda", -1, 0), (Simbolo.Cima, "Trocar com o de cima", 0, -1), (Simbolo.Depois, "Trocar com o da direita", 1, 0), (Simbolo.Baixo, "Trocar com o de baixo", 0, 1),
        };

        sealed class Atalho : Border { public Addon App; public Grid Setas; }

        readonly Settings _cfg;
        readonly Canvas _mesa = new();
        readonly Border _vaga = OrdemPorArraste.Vaga();
        readonly List<Atalho> _ordem;
        readonly Point[] _lugares;
        readonly int _linhas;
        readonly double _celula;
        // o que está sendo arrastado: de onde saiu, onde cairia agora e onde o mouse o pegou
        Atalho _pego;
        bool _andando;
        int _de, _para;
        Point _mouse;

        public EditorEmGrade(Settings cfg)
        {
            _cfg = cfg;
            var apps = TrayLauncher.Atalhos(cfg);
            var (colunas, linhas) = TrayLauncher.Layout(apps.Count, cfg.TrayWide, SystemParameters.WorkArea.Width);
            _linhas = linhas;
            // 80 px dá lugar às setas em volta do ícone; na Largura máxima são muitos por linha, e a célula encolhe
            _celula = Math.Clamp(Math.Floor(600.0 / colunas), 44, 80);
            _lugares = GradeDoMenu.Lugares(apps.Count, colunas, linhas).Select(l => new Point(l.x * _celula + 2, l.y * _celula + 2)).ToArray();
            _mesa.Width = colunas * _celula; _mesa.Height = linhas * _celula;
            _vaga.Width = _vaga.Height = _celula - 4;
            _mesa.Children.Add(_vaga);
            _ordem = apps.Select(Criar).ToList();
            for (int i = 0; i < _ordem.Count; i++) { _mesa.Children.Add(_ordem[i]); OrdemPorArraste.Levar(_ordem[i], _lugares[i], false); }
            AcertarSetas();

            CornerRadius = Tokens.Raio; BorderThickness = new Thickness(1); this.Borda = Bordas.Janela; Background = Ui.B("#2A2A2A"); Padding = new Thickness(10);
            Child = apps.Count > 0 ? _mesa : new TextBlock { Text = "Nenhum atalho ligado na Lista", FontSize = 12, Foreground = Ui.B("#A8A8A8"), Margin = new Thickness(8) };
        }

        Atalho Criar(Addon a)
        {
            var icone = Ui.AppIcon(a, Math.Min(34, _celula - 18));
            icone.HorizontalAlignment = HorizontalAlignment.Center; icone.VerticalAlignment = VerticalAlignment.Center;
            var setas = new Grid { Opacity = 0, IsHitTestVisible = false };
            var t = new Atalho
            {
                App = a, Setas = setas, Child = new Grid { Children = { icone, setas } }, Width = _celula - 4, Height = _celula - 4,
                CornerRadius = Tokens.Raio, Background = Brushes.Transparent, ToolTip = a.Title, Cursor = OrdemPorArraste.MaoAberta,
            };
            foreach (var (simbolo, dica, x, y) in Lados)
            {
                var b = Ui.IconButton(simbolo, dica, (_, __) => Trocar(t, x, y), 10);
                b.Width = b.Height = _celula < 80 ? 16 : 20;
                b.HorizontalAlignment = x < 0 ? HorizontalAlignment.Left : x > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Center;
                b.VerticalAlignment = y < 0 ? VerticalAlignment.Top : y > 0 ? VerticalAlignment.Bottom : VerticalAlignment.Center;
                System.Windows.Automation.AutomationProperties.SetName(b, dica + ": " + a.Title);
                setas.Children.Add(b);
            }
            t.MouseEnter += (_, __) => Acender(t, true);
            t.MouseLeave += (_, __) => { if (t != _pego) Acender(t, false); };
            t.MouseLeftButtonDown += Pegar;
            t.MouseMove += Arrastar;
            t.MouseLeftButtonUp += (_, e) => { if (t == _pego) { e.Handled = true; Soltar(true); } };
            t.LostMouseCapture += (_, __) => { if (t == _pego) Soltar(false); };        // outra janela tomou o mouse: volta para o lugar de antes
            return t;
        }

        static void Acender(Atalho t, bool aceso)
        {
            Hover.Fundo(t, aceso ? Ui.B("#14FFFFFF") : Brushes.Transparent);
            Setas(t, aceso);
        }

        static void Setas(Atalho t, bool aVista)
        {
            t.Setas.IsHitTestVisible = aVista;
            t.Setas.BeginAnimation(OpacityProperty, new DoubleAnimation(aVista ? 1 : 0, Hover.Duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        /// <summary>Cada ícone só mostra as setas que têm com quem trocar.</summary>
        void AcertarSetas()
        {
            for (int i = 0; i < _ordem.Count; i++)
                for (int k = 0; k < Lados.Length; k++)
                    _ordem[i].Setas.Children[k].Visibility = GradeDoMenu.Vizinho(_ordem.Count, _linhas, i, Lados[k].X, Lados[k].Y) < 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        void Trocar(Atalho t, int x, int y)
        {
            int i = _ordem.IndexOf(t), j = GradeDoMenu.Vizinho(_ordem.Count, _linhas, i, x, y);
            if (j < 0 || _pego != null) return;
            (_ordem[i], _ordem[j]) = (_ordem[j], _ordem[i]);
            Guardar();
            OrdemPorArraste.Levar(_ordem[i], _lugares[i], true);
            OrdemPorArraste.Levar(_ordem[j], _lugares[j], true);
        }

        void Pegar(object s, MouseButtonEventArgs e)
        {
            var t = (Atalho)s;
            e.Handled = true;
            if (_pego != null || _ordem.Count < 2) return;
            _mouse = e.GetPosition(_mesa); _de = _para = _ordem.IndexOf(t); _andando = false;
            if (t.CaptureMouse()) _pego = t;
        }

        void Arrastar(object s, MouseEventArgs e)
        {
            if (s != _pego) return;
            var anda = e.GetPosition(_mesa) - _mouse;
            if (!_andando)
            {
                if (Math.Abs(anda.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(anda.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                _andando = true;
                foreach (var o in _ordem) Panel.SetZIndex(o, o == _pego ? 1 : 0);
                Hover.Fundo(_pego, Ui.B("#3D3D3D")); Setas(_pego, false); ToolTipService.SetIsEnabled(_pego, false);
                OrdemPorArraste.Levar(_vaga, _lugares[_de], false); _vaga.Visibility = Visibility.Visible;
            }
            var p = new Point(Math.Clamp(_lugares[_de].X + anda.X, 0, _mesa.Width - _pego.Width), Math.Clamp(_lugares[_de].Y + anda.Y, 0, _mesa.Height - _pego.Height));
            OrdemPorArraste.Levar(_pego, p, false);
            int novo = Enumerable.Range(0, _lugares.Length).MinBy(i => (_lugares[i] - p).LengthSquared);
            if (novo == _para) return;
            _para = novo;
            OrdemPorArraste.Levar(_vaga, _lugares[novo], true);
            var fica = Empurrada();
            for (int i = 0; i < fica.Count; i++) if (fica[i] != _pego) OrdemPorArraste.Levar(fica[i], _lugares[i], true);
        }

        /// <summary>A ordem com o ícone arrastado no lugar novo e os do caminho empurrados um lugar.</summary>
        List<Atalho> Empurrada()
        {
            var l = _ordem.ToList();
            l.RemoveAt(_de); l.Insert(_para, _pego);
            return l;
        }

        void Soltar(bool vale)
        {
            var t = _pego;
            if (!vale) _para = _de;
            var fica = Empurrada();
            _pego = null;       // antes de soltar o mouse: o LostMouseCapture não desfaz o que acabou de valer
            t.ReleaseMouseCapture();
            if (_andando)
            {
                _andando = false; ToolTipService.SetIsEnabled(t, true);
                if (_para != _de) { _ordem.Clear(); _ordem.AddRange(fica); Guardar(); }
                foreach (var o in _ordem) OrdemPorArraste.Levar(o, _lugares[_ordem.IndexOf(o)], true, o != t ? null : () => { if (!_andando) _vaga.Visibility = Visibility.Collapsed; });
            }
            Acender(t, t.IsMouseOver);
        }

        void Guardar()
        {
            _cfg.TrayOrdem = GradeDoMenu.Encaixar(TrayLauncher.Candidatas(_cfg).Select(a => a.Id), _ordem.Select(t => t.App.Id).ToList());
            _cfg.Save();
            AcertarSetas();
        }
    }
}
