using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>De onde vem o som no Modo avançado: os timbres do Utilo, um SoundFont ou um plugin VST3 instalado no PC.</summary>
    sealed class InstrumentCard : Card
    {
        readonly Border _abas, _timbres, _splice;
        readonly Palco _palco = new();
        readonly FrameworkElement[] _paginas;
        readonly Button _arquivo, _timbreDoSf, _plugins, _outraVez, _somDoPlugin;
        readonly PluginWindowButton _tela;
        readonly FrameworkElement _rotuloDoSf, _rotuloDoSom;
        readonly TextBlock _avisoSf, _avisoVst, _nomeDoSom, _ajustes;
        OrigemDoSom _aba = P.Instrumento.Origem;
        List<PluginVst> _achados; List<SomInstalado> _biblioteca; bool _lendoBiblioteca, _janelaAberta; string _pedido; CancellationTokenSource _procura; string _lendo;

        public InstrumentCard(UtiloSynthView v) : base(v, "\uE8D6", "Instrumento", out var corpo)
        {
            _abas = Peca.Partes<OrigemDoSom>("Origem", 3, Aba, (OrigemDoSom.Utilo, "Utilo", null), (OrigemDoSom.SoundFont, "SoundFont", null), (OrigemDoSom.Plugin, "Plugin VST3", null));

            // ---- os timbres do Utilo ----
            _timbres = Peca.Partes<int>("Timbre", 2, i => Usar(new Instrumento { Timbre = i, Nome = Timbres.Nomes[i] }), Array.ConvertAll(Enumerable.Range(0, Timbres.Nomes.Length).ToArray(), i => (i, Timbres.Nomes[i], (Func<RadioButton, RadioButton>)null)));

            // ---- SoundFont ----
            _arquivo = Peca.Botao("BotaoLargo", "Abrir SoundFont (.sf2)", null, AbrirSf);
            _timbreDoSf = Caixa("Timbre do SoundFont", ListarTimbres);
            _rotuloDoSf = Rotulo("Timbre");
            _avisoSf = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, Assunto, 0, 0) }, "Aviso");

            // ---- plugin ----
            _plugins = Caixa("Instrumentos VST3 deste PC", ListarPlugins); _plugins.Margin = new Thickness(0, 0, 4, 0);
            _outraVez = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Recarregar, 13), "Procurar de novo", () => Procurar(true)); _outraVez.Width = _outraVez.Height = PluginWindowButton.Lado;
            _tela = new PluginWindowButton(() => V.TelaDoPlugin(!V.Motor.Estado.JanelaAberta));
            // o som é parte do plugin: um risco fino separa, e o que ele conta do som fica na linha do nome
            var som = Rotulo("Som", "O som que está em uso dentro do plugin. No Splice INSTRUMENT, a lista traz os que já estão baixados neste PC. Para baixar outros, abra a tela do plugin.", 0);
            _somDoPlugin = Caixa(null, ListarSons);
            _nomeDoSom = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _ajustes = Peca.Fraco(); _ajustes.TextWrapping = TextWrapping.NoWrap; _ajustes.TextTrimming = TextTrimming.CharacterEllipsis; _ajustes.HorizontalAlignment = HorizontalAlignment.Right; _ajustes.VerticalAlignment = VerticalAlignment.Center; _ajustes.Margin = new Thickness(Assunto, 0, 0, Junto);
            var nome = Kit.Colunas("Auto", "*"); nome.Children.Add(som); nome.Children.Add(Kit.Em(_ajustes, 1));
            var risco = Cores.Pintar(new Border { Height = 1, Margin = new Thickness(0, Assunto, 0, Assunto), SnapsToDevicePixels = true }, BackgroundProperty, Bordas.Divisor);
            _rotuloDoSom = new StackPanel { Children = { risco, nome } };
            _avisoVst = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, Assunto, 0, 0) }, "Aviso");
            var linha = Kit.Colunas("*", "Auto", "Auto"); linha.Children.Add(_plugins); linha.Children.Add(Kit.Em(_tela, 1)); linha.Children.Add(Kit.Em(_outraVez, 2));
            var baixar = Peca.Botao("BotaoPrincipal", "Baixar", "Abre o site oficial, splice.com", () => Externo.Abrir(Externo.Splice));
            var como = Peca.Botao("BotaoLargo", "Passo a passo", null, () => V.Guiar(Guide.Splice(V.FecharGuia))); como.Margin = new Thickness(Tokens.Respiro, 0, 0, 0);
            var texto = Peca.Fraco("Centenas de instrumentos gravados de verdade, grátis para começar. Substitui o LABS e toca aqui dentro."); texto.Margin = new Thickness(0, 0, 0, 10);
            var titulo = Peca.Titulo("Splice INSTRUMENT não está neste PC"); titulo.Margin = new Thickness(0, 0, 0, 4);
            _splice = Moldura(new StackPanel { Children = { titulo, texto, Kit.Fila(baixar, como) } }, new Thickness(Dentro), new Thickness(0, Assunto, 0, 0));

            _paginas = new FrameworkElement[]
            {
                _timbres,
                new StackPanel { Children = { _arquivo, _rotuloDoSf, _timbreDoSf, _avisoSf } },
                new StackPanel { Children = { linha, _rotuloDoSom, _somDoPlugin, _nomeDoSom, _avisoVst, _splice } },
            };
            corpo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); corpo.RowDefinitions.Add(new RowDefinition());
            foreach (var p in _paginas) p.VerticalAlignment = VerticalAlignment.Top;
            _palco.Margin = new Thickness(0, Assunto, 0, 0);
            corpo.Children.Add(_abas); corpo.Children.Add(Kit.Em(_palco, 0, 1));
            _palco.Trocar(_paginas[(int)_aba], 0);
        }

        // ---------------- escolher ----------------

        /// <summary>Trocar de aba já toca o último instrumento dela. Sem nenhum ainda, o de antes continua tocando.</summary>
        void Aba(OrigemDoSom o)
        {
            if (o == _aba) return;
            int lado = Math.Sign(o - _aba); _aba = o;
            _palco.Trocar(_paginas[(int)o], lado);
            if ((o switch { OrigemDoSom.SoundFont => P.DoSoundFont, OrigemDoSom.Plugin => P.DoPlugin, _ => P.DoUtilo }) is { } i) Usar(i);
            if (o == OrigemDoSom.Plugin) Procurar(false);
            Atualizar();
        }

        void Usar(Instrumento i) { P.Usar(i); SynthSettings.Touch(); V.Motor.Escolher(i); Atualizar(); }

        void AbrirSf()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Abrir SoundFont", Filter = "SoundFont (*.sf2)|*.sf2" };
            if (P.DoSoundFont is { } s) d.InitialDirectory = Path.GetDirectoryName(s.Arquivo);
            if (V.Dialogo(d)) Usar(new Instrumento { Origem = OrigemDoSom.SoundFont, Arquivo = d.FileName });
        }

        void ListarTimbres(Suspensa s)
        {
            var i = P.Instrumento; var t = V.Motor.Estado.Timbres;
            // os maiores passam de mil: a lista leva os primeiros 400, que são os que têm nome de instrumento
            foreach (var x in t.Take(400))
                s.Item(x.Nome, x.Banco == i.Banco && x.Numero == i.Timbre, () => Usar(new Instrumento { Origem = OrigemDoSom.SoundFont, Arquivo = i.Arquivo, Banco = x.Banco, Timbre = x.Numero, Nome = x.Nome }));
            if (t.Count > 400) s.Nota($"E mais {t.Count - 400} timbres que não cabem aqui.");
        }

        void ListarPlugins(Suspensa s)
        {
            if (_achados == null || _achados.Count == 0)
            {
                s.Nota(_procura != null ? "Ainda procurando…" : "Nenhum instrumento VST3 neste PC. Só entram instrumentos: efeitos ficam de fora.");
                return;
            }
            foreach (var p in _achados)
                s.Item(p.Nome, P.Instrumento.Origem == OrigemDoSom.Plugin && P.Instrumento.Classe == p.Classe && P.Instrumento.Arquivo == p.Arquivo,
                    () => Usar(new Instrumento { Origem = OrigemDoSom.Plugin, Arquivo = p.Arquivo, Classe = p.Classe, Nome = p.Nome }), p.Marca.Length > 0 ? p.Marca : null);
        }

        // ---------------- o som dentro do plugin ----------------

        /// <summary>Lista para trocar quando o plugin deixa; só o nome quando ele conta um; nada quando ele não conta.</summary>
        void Som(SomDoPlugin s)
        {
            string nome = s?.Mostra;
            if (s?.Arquivo != null && _biblioteca == null) LerBiblioteca();
            if (_pedido != null && s?.Arquivo == _pedido || s?.Arquivo == null) _pedido = null;
            if (_pedido != null) nome = _biblioteca?.Find(x => x.Arquivo == _pedido)?.Nome ?? nome;
            bool lista = s != null && (s.Arquivo != null ? _biblioteca?.Count > 0 : s.Programas.Count > 1);
            _rotuloDoSom.Visibility = Peca.Se(lista || nome != null || s?.Ajustes != null);
            _somDoPlugin.Visibility = Peca.Se(lista); _nomeDoSom.Visibility = Peca.Se(!lista && nome != null);
            Escrever(_somDoPlugin, nome ?? "Escolher um som"); _nomeDoSom.Text = nome ?? "";
            _ajustes.Text = s?.Ajustes ?? ""; if (s?.Ajustes == null) _ajustes.ToolTip = null; else Kit.Dica(_ajustes, "Ajustes do som", s.Ajustes);
        }

        void ListarSons(Suspensa s)
        {
            if (V.Motor.Estado.SomDoPlugin is not { } atual) return;
            if (atual.Arquivo != null)
                foreach (var x in _biblioteca)
                    s.Item(x.Nome, x.Arquivo == (_pedido ?? atual.Arquivo), () => { if (x.Arquivo == (_pedido ?? atual.Arquivo)) return; _pedido = x.Arquivo; V.Motor.TrocarSomDoPlugin(x); Atualizar(); }, x.Biblioteca);
            else
                for (int i = 0; i < Math.Min(atual.Programas.Count, 400); i++) { int n = i; s.Item(atual.Programas[i] is { Length: > 0 } nome ? nome : "Programa " + (i + 1), i == atual.Programa, () => V.Motor.ProgramaDoPlugin(n)); }
        }

        async void LerBiblioteca()
        {
            if (_lendoBiblioteca) return;
            _lendoBiblioteca = true;
            try { _biblioteca = await Task.Run(() => PluginSounds.Listar()); }
            catch (Exception ex) { Falha.Registrar(ex); _biblioteca = new(); }
            _lendoBiblioteca = false; Atualizar();
        }

        // ---------------- procurar ----------------

        public void Abrindo() { if (P.Avancado && _aba == OrigemDoSom.Plugin) Procurar(false); }
        public void Escondendo() { _procura?.Cancel(); _procura = null; }

        /// <summary>Lê as pastas de plugins numa linha de fundo. O que já é conhecido volta na hora.</summary>
        public async void Procurar(bool deNovo)
        {
            if (_procura != null) return;
            var fim = _procura = new CancellationTokenSource(); _lendo = null; Atualizar();
            try
            {
                var l = await Vst3HostService.Procurar(P.PastaDeVst, deNovo, n => Dispatcher.BeginInvoke(() => { if (_procura != fim) return; _lendo = n; Atualizar(); }), fim.Token);
                if (_procura != fim) return;
                // o mesmo plugin em duas pastas é um só
                _achados = l.DistinctBy(p => p.Classe).OrderByDescending(p => p.Splice).ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (deNovo) V.Dizer(_achados.Count switch { 0 => "Nenhum instrumento VST3 encontrado.", 1 => "1 instrumento VST3 encontrado.", var n => $"{n} instrumentos VST3 encontrados." });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Falha.Registrar(ex); }
            if (_procura == fim) { _procura = null; Atualizar(); }
        }

        public override void Atualizar()
        {
            var e = V.Motor.Estado; var i = P.Instrumento;
            Peca.Marcar(_abas, _aba);
            Peca.Marcar(_timbres, i.Origem == OrigemDoSom.Utilo ? i.Timbre : -1);

            bool sf = i.Origem == OrigemDoSom.SoundFont, vst = i.Origem == OrigemDoSom.Plugin;
            ((TextBlock)_arquivo.Content).Text = sf ? Path.GetFileName(i.Arquivo) : "Abrir SoundFont (.sf2)"; ((TextBlock)_arquivo.Content).TextTrimming = TextTrimming.CharacterEllipsis;
            _arquivo.ToolTip = sf ? "Trocar de SoundFont" : null;
            _rotuloDoSf.Visibility = _timbreDoSf.Visibility = Peca.Se(sf && e.Timbres.Count > 0);
            if (sf && e.Timbres.Count > 0) Escrever(_timbreDoSf, (e.Timbres.FirstOrDefault(t => t.Banco == i.Banco && t.Numero == i.Timbre) ?? e.Timbres[0]).Nome);
            Avisar(_avisoSf, sf && e.Abrindo ? "Abrindo…" : sf ? e.ErroDoInstrumento : "Um SoundFont é um arquivo com instrumentos gravados. Há muitos grátis na internet.", sf && e.ErroDoInstrumento != null);

            Escrever(_plugins, vst ? i.Nome : _procura != null ? "Procurando…" : _achados?.Count > 0 ? "Escolher um plugin" : "Nenhum plugin encontrado");
            _outraVez.IsEnabled = _procura == null;
            _tela.Visibility = Peca.Se(vst && e.TemJanela); _tela.Aberta = e.JanelaAberta;
            Som(vst ? e.SomDoPlugin : null);
            // com a tela dele aberta a pessoa pode ter baixado outros sons
            if (_janelaAberta && !e.JanelaAberta) LerBiblioteca();
            _janelaAberta = e.JanelaAberta;
            Avisar(_avisoVst, vst && e.Abrindo ? "Abrindo o plugin. Os maiores demoram um pouco na primeira vez." : vst && e.ErroDoInstrumento != null ? e.ErroDoInstrumento : _procura != null && _lendo != null ? "Lendo " + _lendo + "…" : null, vst && !e.Abrindo && e.ErroDoInstrumento != null);
            _splice.Visibility = Peca.Se(!vst && _achados != null && _procura == null && !_achados.Any(p => p.Splice));
        }

        static void Avisar(TextBlock t, string texto, bool atencao) { t.Text = texto; t.Tag = atencao ? "atencao" : null; t.Visibility = Peca.Se(texto != null); }
    }
}
