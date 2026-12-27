using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    /// <summary>Configurações: o passo do tempo, onde a IA roda, o formato de exportar, os modelos e o espaço em disco.</summary>
    sealed class SettingsDrawer : Gaveta
    {
        readonly FaixasView _v;
        readonly List<LinhaDoModelo> _modelos = new();
        readonly TextBlock _cache;
        readonly Button _limpar;

        public SettingsDrawer(FaixasView v) : base(esquerda: true)
        {
            _v = v;
            var p = new StackPanel { Margin = new Thickness(12, 0, 12, 0) };

            if (ThemeKit.PodeEscolher) { p.Children.Add(Secao("Aparência")); p.Children.Add(Cartao(Temas())); }

            p.Children.Add(Secao("Avanço e retorno"));
            var passos = new StackPanel { Margin = new Thickness(-10, 5, -10, -5) };
            foreach (var ms in Preferencias.Passos) passos.Children.Add(FaixasTooltips.PassoDoTempo(Opcao("Passo", Preferencias.NomeDoPasso(ms), P.PassoMs == ms, () => { P.PassoMs = ms; _v.MudouPasso(); }), ms));
            p.Children.Add(Cartao(Pergunta("Em quantos milissegundos dividir o avanço e o retorno?"), passos));

            p.Children.Add(Secao("Motor de processamento"));
            p.Children.Add(Cartao(Opcoes(
                FaixasTooltips.Automatico(Opcao("Motor", "Automático (recomendado)", P.Motor == "auto", () => P.Motor = "auto", "Placa de vídeo, com o processador de reserva")),
                FaixasTooltips.Placa(Opcao("Motor", "Placa de vídeo (GPU)", P.Motor == "gpu", () => P.Motor = "gpu", "Mais rápido")),
                FaixasTooltips.Processador(Opcao("Motor", "Processador e RAM (CPU)", P.Motor == "cpu", () => P.Motor = "cpu", "Mais lento e mais estável")))));

            p.Children.Add(Secao("Formato para exportar"));
            p.Children.Add(Cartao(Opcoes(
                Opcao("Formato", "MP3", P.Formato == "mp3", () => P.Formato = "mp3", "320 kbps, arquivo menor"),
                Opcao("Formato", "WAV", P.Formato == "wav", () => P.Formato = "wav", "Sem perdas, arquivo bem maior"))));

            p.Children.Add(Secao("Modelos de IA"));
            var modelos = new StackPanel();
            foreach (var m in Modelo.Todos)
            {
                if (_modelos.Count > 0) { var r = Kit.Divisor(); r.Margin = new Thickness(0, 10, 0, 10); modelos.Children.Add(r); }
                var l = new LinhaDoModelo(m, () => _v.Separando); _modelos.Add(l); modelos.Children.Add(l);
            }
            p.Children.Add(Cartao(modelos));

            p.Children.Add(Secao("Músicas separadas"));
            _cache = Fraco(); _cache.TextWrapping = TextWrapping.Wrap;
            _limpar = Kit.Botao("Pill", Kit.Meio("Limpar"), null, Limpar); _limpar.Margin = new Thickness(10, 0, 0, 0);
            var c = Kit.Colunas("*", "Auto"); c.Children.Add(_cache); _cache.VerticalAlignment = VerticalAlignment.Center; c.Children.Add(Kit.Em(_limpar, 1));
            p.Children.Add(Cartao(c));

            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            g.Children.Add(Topo("Configurações")); g.Children.Add(Kit.Em(Rolagem(p), 0, 1));
            Child = g;
        }

        static Preferencias P => FaixasSettings.Valor;

        static TextBlock Secao(string t) { var x = Kit.Texto(t, "Section"); x.Margin = new Thickness(4, 2, 0, 6); return x; }
        static TextBlock Pergunta(string t) => new() { Text = t, FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
        static TextBlock Fraco() => Cores.Pintar(new TextBlock { FontSize = 11.5 }, TextBlock.ForegroundProperty, Tokens.TextoFraco);
        static StackPanel Opcoes(params UIElement[] o) { var s = new StackPanel { Margin = new Thickness(-10, -5, -10, -5) }; foreach (var x in o) s.Children.Add(x); return s; }
        static Border Cartao(params UIElement[] itens)
        {
            var s = new StackPanel(); foreach (var i in itens) s.Children.Add(i);
            var b = Kit.Estilo(new Border { Child = s }, "Card"); b.Margin = new Thickness(0, 0, 0, 12);
            return b;
        }

        static RadioButton Opcao(string grupo, string nome, bool marcada, Action escolher, string sub = null)
        {
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = nome });
            if (sub != null) { var f = Fraco(); f.Text = sub; f.Margin = new Thickness(0, 1, 0, 0); s.Children.Add(f); }
            var r = Kit.Estilo(new RadioButton { Content = s, GroupName = "Utilo.Faixas." + grupo, IsChecked = marcada }, "OptionRow");
            r.Click += (_, __) => { escolher(); FaixasSettings.Touch(); };
            return r;
        }

        protected override void Abrindo() => Atualizar();

        public override void Atualizar()
        {
            foreach (var m in _modelos) m.Atualizar();
            Medir();
        }

        /// <summary>O tamanho é lido do disco, fora da linha da interface.</summary>
        async void Medir()
        {
            try
            {
                long t = await Task.Run(() => Pastas.Tamanho(Pastas.Cache));
                _cache.Text = t == 0 ? "Nenhuma guardada" : $"{(t < 1 << 30 ? (t / 1048576.0).ToString("0") + " MB" : (t / 1073741824.0).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + " GB")} em disco, para abrir de novo na hora";
                _limpar.IsEnabled = t > 0;
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        async void Limpar()
        {
            // a que está sendo separada agora escreve na mesma pasta
            if (_v.Separando) { _cache.Text = "Espere a separação terminar para limpar."; return; }
            _limpar.IsEnabled = false;
            try { var menos = _v.PastaAberta; await Task.Run(() => Pastas.LimparCache(menos)); }
            catch (Exception ex) { Falha.Registrar(ex); }
            Medir();
        }

        public void Soltar() { foreach (var m in _modelos) m.Soltar(); }

        /// <summary>Um modelo: nome, tamanho, de quem é, e baixar, cancelar ou remover.</summary>
        sealed class LinhaDoModelo : StackPanel
        {
            readonly Modelo _m;
            readonly Func<bool> _ocupado;
            readonly TextBlock _estado = Fraco(), _erro;
            readonly Button _botao;
            CancellationTokenSource _baixa;

            public LinhaDoModelo(Modelo m, Func<bool> ocupado)
            {
                _m = m; _ocupado = ocupado;
                Children.Add(new TextBlock { Text = m.Titulo, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
                var credito = Fraco(); credito.Text = m.Credito; credito.Margin = new Thickness(0, 2, 0, 0); Children.Add(credito);
                _botao = Kit.Botao("Pill", Kit.Meio(""), null, Clicar);
                var g = Kit.Colunas("*", "Auto"); g.Margin = new Thickness(0, 7, 0, 0);
                _estado.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(_estado); g.Children.Add(Kit.Em(_botao, 1)); Children.Add(g);
                _erro = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Tag = "atencao", Visibility = Visibility.Collapsed }, "Aviso"); Children.Add(_erro);
            }

            public void Atualizar()
            {
                if (_baixa != null) return;
                bool tem = _m.Instalado;
                _estado.Text = _m.Peso + (tem ? ", instalado" : ", não baixado");
                ((TextBlock)_botao.Content).Text = tem ? "Remover" : "Baixar";
            }

            void Avisar(string t) { _erro.Text = t; _erro.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible; }

            async void Clicar()
            {
                Avisar(null);
                if (_baixa != null) { _baixa.Cancel(); return; }
                if (_m.Instalado)
                {
                    if (_ocupado()) { Avisar("Espere a separação terminar."); return; }
                    ModelDownloadService.Remover(_m); Atualizar();
                    return;
                }
                var b = _baixa = new CancellationTokenSource();
                ((TextBlock)_botao.Content).Text = "Cancelar"; _estado.Text = "Baixando...";
                int antes = -1;
                var p = new Progress<double>(x => { int n = (int)(x * 100); if (_baixa == b && n != antes) { antes = n; _estado.Text = $"Baixando... {n}%"; } });
                try { await ModelDownloadService.Garantir(_m, p, b.Token); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Falha.Registrar(ex); Avisar(ex is ModelDownloadService.Recusado ? ex.Message : "Não deu para guardar o modelo no disco."); }
                finally { _baixa = null; b.Dispose(); }
                Atualizar();
            }

            public void Soltar() => _baixa?.Cancel();
        }
    }
}
