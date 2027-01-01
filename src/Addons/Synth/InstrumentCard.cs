using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Os timbres do Modo avançado. Vários tocam juntos: a lista "Som" marca quais, e embaixo dela cada um tem o lápis, que põe os botões circulares
    /// para mudar só ele, e a lixeira, que o tira. As três abas só dizem de onde vêm os sons que a lista mostra: os do Utilo, os de um SoundFont ou os
    /// de um plugin VST3. Trocar de aba não muda o que está tocando.
    /// </summary>
    sealed class InstrumentCard : Card
    {
        readonly Border _abas, _splice;
        readonly SoundKnobs _botoes;
        readonly Button _arquivo, _plugins, _outraVez, _sons;
        readonly PluginWindowButton _tela;
        readonly TextBlock _editando, _aviso, _vazio;
        readonly StackPanel _linhas = new();
        List<PluginVst> _achados; List<SomInstalado> _biblioteca; List<ArquivoSf2.Timbre> _doSf; string _lidoSf;
        bool _lendoBiblioteca, _janelaAberta, _copiando; string _mostrado; CancellationTokenSource _procura; string _lendo;

        public InstrumentCard(UtiloSynthView v) : base(v, "\uE8D6", "Instrumento", out var corpo)
        {
            _abas = Peca.Partes<OrigemDoSom>("Origem", 3, Aba, (OrigemDoSom.Utilo, "Utilo", null), (OrigemDoSom.SoundFont, "SoundFont", null), (OrigemDoSom.Plugin, "Plugin VST3", null));
            _editando = Peca.Fraco(); _editando.TextWrapping = TextWrapping.NoWrap; _editando.TextTrimming = TextTrimming.CharacterEllipsis; _editando.Margin = new Thickness(Assunto, 0, 0, 0);
            NoCanto(_editando);

            _botoes = new SoundKnobs(Mexer) { Margin = new Thickness(0, Assunto, 0, 0) };

            // ---- o nome da lista e, na mesma linha, de onde ela vem ----
            _arquivo = Peca.Botao("BotaoLargo", "Abrir SoundFont", null, AbrirSf); _arquivo.Height = PluginWindowButton.Lado;
            _plugins = Caixa(null, ListarPlugins);
            _outraVez = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Recarregar, 13), "Procurar plugins de novo", () => Procurar(true)); _outraVez.Width = _outraVez.Height = PluginWindowButton.Lado; _outraVez.Margin = new Thickness(Vao, 0, 0, 0);
            _tela = new PluginWindowButton(() => { if (DaTela is { } t) V.TelaDoPlugin(t.Id, !t.JanelaAberta); }) { Margin = new Thickness(Vao, 0, 0, 0) };
            var nome = Rotulo("Som", "Marque um ou mais sons: todos tocam juntos, com a mesma tecla. No Splice INSTRUMENT aparecem os que já estão baixados neste PC; para baixar outros, abra a tela do plugin.", 0); nome.Margin = new Thickness(0);
            var linha = Kit.Colunas("Auto", "*", "Auto", "Auto"); linha.MinHeight = PluginWindowButton.Lado; linha.Margin = new Thickness(0, Assunto, 0, Junto);
            var deOnde = new Grid { Margin = new Thickness(Assunto, 0, 0, 0), Children = { _arquivo, _plugins } };
            linha.Children.Add(nome); linha.Children.Add(Kit.Em(deOnde, 1)); linha.Children.Add(Kit.Em(_tela, 2)); linha.Children.Add(Kit.Em(_outraVez, 3));

            _sons = Caixa(null, ListarSons);
            _aviso = Kit.Estilo(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, Junto, 0, 0) }, "Aviso");

            // ---- o convite do Splice, quando ele não está no PC ----
            var baixar = Peca.Botao("BotaoPrincipal", "Baixar", "Abre o site oficial, splice.com", () => Externo.Abrir(Externo.Splice));
            var como = Peca.Botao("BotaoLargo", "Passo a passo", null, () => V.Guiar(Guide.Splice(V.FecharGuia))); como.Margin = new Thickness(Junto, 0, 0, 0);
            var texto = Peca.Fraco("Centenas de instrumentos gravados de verdade, grátis para começar. Substitui o LABS e toca aqui dentro."); texto.Margin = new Thickness(0, 0, 0, 10);
            var titulo = Peca.Titulo("Splice INSTRUMENT não está neste PC"); titulo.Margin = new Thickness(0, 0, 0, 4);
            _splice = Moldura(new StackPanel { Children = { titulo, texto, Kit.Fila(baixar, como) } }, new Thickness(Dentro), new Thickness(0, 0, 0, Junto));

            _vazio = Peca.Fraco("Nenhum som marcado. Abra a lista e escolha um ou mais."); _vazio.TextAlignment = TextAlignment.Center;
            _vazio.HorizontalAlignment = HorizontalAlignment.Center; _vazio.VerticalAlignment = VerticalAlignment.Center; _vazio.Margin = new Thickness(24, 0, 24, 0);

            // a lista vai até as beiradas do cartão, com a própria margem de 12 em volta: 8 embaixo da caixa "Som"
            var lista = Pagina.Lista(_splice, _linhas); lista.Margin = new Thickness(-Dentro, Junto - Dentro, -Dentro, -Dentro);
            for (int i = 0; i < 5; i++) corpo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            corpo.RowDefinitions.Add(new RowDefinition());
            int l = 0; foreach (var el in new FrameworkElement[] { _abas, _botoes, linha, _sons, _aviso, _vazio }) corpo.Children.Add(Kit.Em(el, 0, l++));
            corpo.Children.Add(Kit.Em(lista, 0, l - 1));
        }

        // ---------------- os ajustes ----------------

        void Mexer(Ajuste a, double v)
        {
            if (P.EmEdicao is not { } i) return;
            if (V.Motor.Ajustar(i.Id, a, v)) { i.Por(a, v); SynthSettings.Touch(); }
            if (a == Ajuste.Pedal) SoDeste(i);
        }

        string _avisei;
        /// <summary>O tempo do pedal é de cada timbre: com outro soando por mais tempo, mudar só este não se ouve. Uma vez por timbre.</summary>
        void SoDeste(Instrumento i)
        {
            if (_avisei == i.Id || !P.Sons.Exists(x => x != i && !x.Mudo && x.Pedal != i.Pedal)) return;
            _avisei = i.Id;
            V.Dizer($"Este tempo vale só para {i.Nome ?? "este som"}{(i.Mudo ? ", que está no mudo" : "")}. Os outros seguem com o deles.", false, "Usar em todos", () =>
            {
                foreach (var x in P.Sons) { x.Por(Ajuste.Pedal, i.Pedal); V.Motor.Ajustar(x.Id, Ajuste.Pedal, i.Pedal); }
                SynthSettings.Touch(); Valores();
            });
        }

        /// <summary>Os ajustes andaram: só os botões são refeitos, não o cartão.</summary>
        public void Valores()
        {
            var i = P.EmEdicao; bool outro = i?.Id != _mostrado; _mostrado = i?.Id;
            _botoes.Por(a => i == null || a == Ajuste.Pedal && P.Pedal == ModoDoPedal.Desligado ? null : V.Motor.Valor(i.Id, a), outro);
        }

        void Editar(string id) { P.Editando = id; SynthSettings.Touch(); Atualizar(); }

        // ---------------- marcar e tirar ----------------

        void Por(Instrumento i)
        {
            if (P.Sons.Count >= Preferencias.MaximoDeSons) { V.Dizer($"Cabem {Preferencias.MaximoDeSons} sons ao mesmo tempo. Tire um para pôr outro."); return; }
            P.Sons.Add(i); P.Editando = i.Id;
            Mudou();
        }

        void Tirar(Instrumento i)
        {
            P.Sons.Remove(i); P.Acertar();
            Mudou();
        }

        /// <summary>Os botões acompanham o que se ouve: calado o som em edição, eles passam para outro que toca. O lápis volta a ele.</summary>
        void Calar(Instrumento i, bool sim)
        {
            i.Mudo = sim; if (sim && P.Editando == i.Id && P.Sons.Find(x => !x.Mudo) is { } outro) P.Editando = outro.Id;
            SynthSettings.Touch(); V.Motor.Calar(i.Id, sim); V.Atualizar();
        }

        void Mudou() { SynthSettings.Touch(); V.Motor.Escolher(P.Sons); Atualizar(); }

        static Instrumento Marcado(Func<Instrumento, bool> qual) => P.Sons.Find(i => qual(i));

        /// <summary>Uma linha da lista: marcada se já está tocando. A lista continua aberta; ao chegar no limite, ou sair dele, as outras linhas mudam.</summary>
        void Linha(Suspensa s, string nome, string sub, Func<Instrumento, bool> qual, Func<Instrumento> novo) => s.Marcar(null, nome, Marcado(qual) != null, sim =>
        {
            int antes = P.Sons.Count; var i = Marcado(qual);
            if (sim && i == null) Por(novo()); else if (!sim && i != null) Tirar(i);
            if (Math.Max(antes, P.Sons.Count) == Preferencias.MaximoDeSons) s.Refazer(ListarSons);
        }, sub, P.Sons.Count < Preferencias.MaximoDeSons || Marcado(qual) != null);

        void ListarSons(Suspensa s)
        {
            if (P.Catalogo == OrigemDoSom.Utilo)
            {
                for (int n = 0; n < Timbres.Nomes.Length; n++) { int t = n; Linha(s, Timbres.Nomes[t], null, i => i.Origem == OrigemDoSom.Utilo && i.Timbre == t, () => new Instrumento { Timbre = t, Nome = Timbres.Nomes[t] }); }
                return;
            }
            if (P.Catalogo == OrigemDoSom.SoundFont)
            {
                if (P.SoundFont is not { } f) { s.Nota("Abra um SoundFont (.sf2). Há muitos grátis na internet."); return; }
                if (_doSf == null || _doSf.Count == 0) { s.Nota(_doSf == null ? "Lendo o SoundFont…" : "Não deu para ler este SoundFont."); return; }
                // os maiores passam de mil: a lista leva os primeiros 400, que são os que têm nome de instrumento
                foreach (var x in _doSf.Take(400))
                    Linha(s, x.Nome, null, i => i.Origem == OrigemDoSom.SoundFont && i.Arquivo == f && i.Banco == x.Banco && i.Timbre == x.Numero, () => new Instrumento { Origem = OrigemDoSom.SoundFont, Arquivo = f, Banco = x.Banco, Timbre = x.Numero, Nome = x.Nome });
                if (_doSf.Count > 400) s.Nota($"E mais {_doSf.Count - 400} timbres que não cabem aqui.");
                return;
            }
            if (P.DoPlugin is not { } p) { s.Nota("Escolha um plugin ao lado."); return; }
            if (DeSplice && _biblioteca?.Count > 0)
            {
                foreach (var x in _biblioteca)
                    Linha(s, x.Nome, x.Biblioteca, i => i.Classe == p.Classe && i.Som == x.Arquivo, () => new Instrumento { Origem = OrigemDoSom.Plugin, Arquivo = p.Arquivo, Classe = p.Classe, Nome = x.Nome, Som = x.Arquivo, VersaoDoSom = x.Versao, Estado = NomeDoEstado(p.Classe, x.Arquivo) });
                return;
            }
            // a lista de programas do VST3 só é conhecida com ele aberto
            var programas = V.Motor.Estado.Timbres.Where(t => P.Sons.Exists(i => i.Id == t.Id && i.Classe == p.Classe)).Select(t => t.Som?.Programas).FirstOrDefault(l => l?.Count > 1);
            if (programas == null) { Linha(s, p.Nome, null, i => i.Classe == p.Classe && i.Arquivo == p.Arquivo, () => DoPlugin(p)); return; }
            for (int n = 0; n < Math.Min(programas.Count, 400); n++)
            {
                int q = n; string nome = programas[q] is { Length: > 0 } x ? x : "Programa " + (q + 1);
                Linha(s, nome, null, i => i.Classe == p.Classe && i.Programa == q, () => new Instrumento { Origem = OrigemDoSom.Plugin, Arquivo = p.Arquivo, Classe = p.Classe, Nome = nome, Programa = q, Estado = NomeDoEstado(p.Classe, "programa" + q) });
            }
        }

        static Instrumento DoPlugin(Instrumento p) => new() { Origem = OrigemDoSom.Plugin, Arquivo = p.Arquivo, Classe = p.Classe, Nome = p.Nome };

        /// <summary>Cada som tem o próprio arquivo de ajustes: tirar e pôr de novo volta como estava. Só letras e números, porque vira nome de arquivo.</summary>
        static string NomeDoEstado(string classe, string som)
        {
            var b = new StringBuilder(classe).Append('-');
            foreach (char c in som) if (b.Length < 120) b.Append(char.IsAsciiLetterOrDigit(c) ? c : '_');
            return b.ToString();
        }

        /// <summary>A pessoa trocou o som na janela do plugin: a lista e o que fica guardado acompanham.</summary>
        void Acompanhar()
        {
            bool mudou = false;
            foreach (var t in V.Motor.Estado.Timbres)
            {
                if (!t.Pronto || t.Som is not { } s || P.Sons.Find(i => i.Id == t.Id) is not { Origem: OrigemDoSom.Plugin } i) continue;
                if (!string.IsNullOrEmpty(s.Arquivo) && s.Arquivo != i.Som) { i.Som = s.Arquivo; i.Nome = s.Nome ?? i.Nome; i.VersaoDoSom = _biblioteca?.Find(x => x.Arquivo == s.Arquivo)?.Versao; mudou = true; }
                else if (s.Arquivo == null && s.Programas.Count > 1 && s.Programa >= 0 && s.Programa != i.Programa) { i.Programa = s.Programa; i.Nome = s.Mostra ?? i.Nome; mudou = true; }
            }
            if (mudou) { SynthSettings.Touch(); V.Motor.Escolher(P.Sons); }
        }

        // ---------------- de onde vêm ----------------

        void Aba(OrigemDoSom o)
        {
            if (o == P.Catalogo) return;
            P.Catalogo = o; SynthSettings.Touch();
            if (o == OrigemDoSom.Plugin) Procurar(false); else if (o == OrigemDoSom.SoundFont) LerSf();
            Atualizar();
        }

        void AbrirSf()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Abrir SoundFont", Filter = "SoundFont (*.sf2)|*.sf2" };
            if (P.SoundFont is { } s) d.InitialDirectory = Path.GetDirectoryName(s);
            if (V.Dialogo(d)) Guardar(d.FileName);
        }

        /// <summary>O arquivo é copiado para a pasta do Utilo, numa linha de fundo, e é a cópia que toca: o da pessoa pode mudar de lugar ou ser excluído.</summary>
        async void Guardar(string f)
        {
            if (_copiando) return;
            _copiando = true; Atualizar(); string usa = f;
            try
            {
                usa = await Task.Run(() => NomesDoSf2.Guardar(f));
                V.Dizer("Arquivo carregado com sucesso e copiado para a pasta interna do Utilo. Caso queira, você pode excluir o arquivo original.");
            }
            catch (SemSom ex) { V.Dizer(ex.Message, true); usa = null; }
            catch (Exception ex) { Falha.Registrar(ex); V.Dizer("Não deu para copiar o SoundFont para a pasta do Utilo. Ele vai ser lido de onde está: não o exclua.", true); }
            _copiando = false;
            if (usa != null)
            {
                P.SoundFont = usa; bool troca = false;
                foreach (var i in P.Sons) if (i.Origem == OrigemDoSom.SoundFont && usa != f && string.Equals(i.Arquivo, f, StringComparison.OrdinalIgnoreCase)) { i.Arquivo = usa; troca = true; }
                if (troca) V.Motor.Escolher(P.Sons);
                SynthSettings.Touch(); LerSf();
            }
            Atualizar();
        }

        async void LerSf()
        {
            if (P.SoundFont is not { } f || f == _lidoSf) return;
            _lidoSf = f; _doSf = null;
            List<ArquivoSf2.Timbre> l;
            try { l = await Task.Run(() => NomesDoSf2.Ler(f)); }
            catch (Exception ex) { Falha.Registrar(ex); l = new(); }
            if (_lidoSf != f) return;
            _doSf = l; Atualizar();
        }

        void ListarPlugins(Suspensa s)
        {
            if (_achados == null || _achados.Count == 0)
            {
                s.Nota(_procura != null ? "Ainda procurando…" : "Nenhum instrumento VST3 neste PC. Só entram instrumentos: efeitos ficam de fora.");
                DeFora(s); return;
            }
            foreach (var p in _achados)
                s.Item(p.Nome, P.DoPlugin?.Classe == p.Classe && P.DoPlugin.Arquivo == p.Arquivo, () =>
                {
                    P.DoPlugin = new Instrumento { Origem = OrigemDoSom.Plugin, Arquivo = p.Arquivo, Classe = p.Classe, Nome = p.Nome }; SynthSettings.Touch();
                    // sem uma lista de sons para marcar, escolher o plugin já o põe para tocar
                    if (!(p.Splice && _biblioteca?.Count > 0) && Marcado(i => i.Classe == p.Classe) == null) Por(DoPlugin(P.DoPlugin)); else Atualizar();
                }, p.Marca.Length > 0 ? p.Marca : null);
            DeFora(s);
        }

        /// <summary>O que está nas pastas e não entrou, com o porquê.</summary>
        static void DeFora(Suspensa s) { if (Vst3HostService.DeFora is { Count: > 0 } l) { s.Titulo("Ficaram de fora"); foreach (var x in l.Take(20)) s.Nota(x); } }

        bool DeSplice => P.DoPlugin is { } p && (_achados?.Find(x => x.Classe == p.Classe)?.Splice ?? p.Nome?.Contains("Splice", StringComparison.OrdinalIgnoreCase) == true);

        /// <summary>De quem é o botão de abrir a tela: do timbre em edição ou, se ele não é deste plugin, do último que é.</summary>
        EstadoDoTimbre DaTela
        {
            get
            {
                if (P.Catalogo != OrigemDoSom.Plugin || P.DoPlugin is not { } p) return null;
                var i = P.EmEdicao?.Classe == p.Classe ? P.EmEdicao : P.Sons.FindLast(x => x.Classe == p.Classe);
                return i == null ? null : V.Motor.Estado.Timbre(i.Id);
            }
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

        public void Abrindo()
        {
            if (!P.Avancado) return;
            if (P.Catalogo == OrigemDoSom.Plugin) Procurar(false); else if (P.Catalogo == OrigemDoSom.SoundFont) LerSf();
            if (_biblioteca == null && P.Sons.Exists(i => i.Som != null)) LerBiblioteca();
        }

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
                // a lista já abre no Splice, ou no único que existe
                if (P.DoPlugin == null && (_achados.Find(p => p.Splice) ?? (_achados.Count == 1 ? _achados[0] : null)) is { } u) P.DoPlugin = new Instrumento { Origem = OrigemDoSom.Plugin, Arquivo = u.Arquivo, Classe = u.Classe, Nome = u.Nome };
                if (_achados.Exists(p => p.Splice) && (_biblioteca == null || deNovo)) LerBiblioteca();
                // uma biblioteca reinstalada: os sons que não tinham aberto tentam outra vez
                if (deNovo) foreach (var t in V.Motor.Estado.Timbres) if (t.ComProblema && P.Sons.Exists(i => i.Id == t.Id && i.Origem == OrigemDoSom.Plugin)) V.Motor.TentarDeNovo(t.Id);
                if (deNovo) V.Dizer(_achados.Count switch { 0 => "Nenhum instrumento VST3 encontrado.", 1 => "1 instrumento VST3 encontrado.", var n => $"{n} instrumentos VST3 encontrados." });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Falha.Registrar(ex); }
            if (_procura == fim) { _procura = null; Atualizar(); }
        }

        // ---------------- a tela ----------------

        public override void Atualizar()
        {
            if (!P.Avancado) return;
            Acompanhar();
            var o = P.Catalogo;
            Peca.Marcar(_abas, o);
            _arquivo.Visibility = Peca.Se(o == OrigemDoSom.SoundFont); _plugins.Visibility = _outraVez.Visibility = Peca.Se(o == OrigemDoSom.Plugin);
            var nomeDoArquivo = (TextBlock)_arquivo.Content; nomeDoArquivo.Text = _copiando ? "Copiando…" : P.SoundFont == null ? "Abrir SoundFont" : Path.GetFileName(P.SoundFont); nomeDoArquivo.TextTrimming = TextTrimming.CharacterEllipsis;
            _arquivo.ToolTip = P.SoundFont == null ? "Abre um arquivo .sf2" : "Trocar de SoundFont";
            Escrever(_plugins, P.DoPlugin?.Nome ?? (_procura != null ? "Procurando…" : _achados?.Count > 0 ? "Escolher um plugin" : "Nenhum plugin"));
            _outraVez.IsEnabled = _procura == null; _arquivo.IsEnabled = !_copiando;
            var tela = DaTela;
            _tela.Visibility = Peca.Se(tela?.TemJanela == true); _tela.Aberta = tela?.JanelaAberta == true;
            // com a tela dele aberta a pessoa pode ter baixado outros sons
            bool aberta = V.Motor.Estado.Timbres.Any(t => t.JanelaAberta);
            if (_janelaAberta && !aberta) LerBiblioteca();
            _janelaAberta = aberta;

            Escrever(_sons, P.Sons.Count switch { 0 => "Escolher sons", 1 => P.Sons[0].Nome, var n => n + " sons tocando juntos" });
            string aviso = o == OrigemDoSom.Plugin && _procura != null && _lendo != null ? "Lendo " + _lendo + "…" : null;
            _aviso.Text = aviso; _aviso.Visibility = Peca.Se(aviso != null);
            _splice.Visibility = Peca.Se(o == OrigemDoSom.Plugin && _achados != null && _procura == null && !_achados.Any(p => p.Splice));
            _vazio.Visibility = Peca.Se(P.Sons.Count == 0 && _splice.Visibility != Visibility.Visible);
            _editando.Text = P.Sons.Count > 1 ? "Editando " + P.EmEdicao?.Nome : "";
            Linhas(); Valores();
        }

        /// <summary>As linhas que continuam não são refeitas: um clique nelas não pode encontrar outra no lugar.</summary>
        void Linhas()
        {
            for (int n = _linhas.Children.Count - 1; n >= 0; n--) if (!P.Sons.Contains(((LinhaDoSom)_linhas.Children[n]).De)) _linhas.Children.RemoveAt(n);
            for (int n = 0; n < P.Sons.Count; n++)
            {
                var i = P.Sons[n];
                if (n >= _linhas.Children.Count || ((LinhaDoSom)_linhas.Children[n]).De != i)
                {
                    var nova = new LinhaDoSom(i, () => Editar(i.Id), sim => Calar(i, sim), () => Tirar(i), () => V.Motor.TentarDeNovo(i.Id)); _linhas.Children.Insert(n, nova);
                    // o som recém-marcado é o que os botões mudam: a linha dele aparece
                    if (i.Id == P.Editando) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => nova.BringIntoView(new Rect(0, 0, nova.ActualWidth, nova.ActualHeight + Tokens.Respiro)));
                }
                ((LinhaDoSom)_linhas.Children[n]).Mostrar(V.Motor.Estado.Timbre(i.Id), i.Id == P.Editando, _biblioteca);
            }
        }

        /// <summary>Um timbre marcado: o nome, de onde ele vem ou por que não toca, o mudo, o lápis e a lixeira.</summary>
        sealed class LinhaDoSom : ContentControl
        {
            public Instrumento De { get; }
            readonly TextBlock _nome, _sub; readonly ToggleButton _editar, _mudo; readonly StackPanel _textos; readonly Button _outra; readonly Border _marca; readonly FrameworkElement _problema;

            public LinhaDoSom(Instrumento de, Action edita, Action<bool> cala, Action tira, Action tenta)
            {
                De = de; Focusable = false; Kit.Estilo(this, "LinhaGravacao");
                _nome = new TextBlock { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };
                _sub = Kit.Estilo(new TextBlock { Margin = new Thickness(0, 1, 0, 0) }, "Aviso");
                _editar = Kit.Chave("ChaveIcone", Kit.Glifo(Icone.Lapis, 13), "Editar este som", _ => edita());
                _mudo = Kit.Chave("ChaveMudo", null, null, cala);
                _editar.Margin = new Thickness(Vao, 0, Vao, 0);
                _outra = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Recarregar, 13), "Tentar de novo", tenta); _outra.Margin = new Thickness(0, 0, Vao, 0);
                // a barra azul fica por cima da beirada da linha, sem empurrar o texto
                _marca = Cores.Pintar(new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-Dentro, 0, 0, 0) }, BackgroundProperty, Tokens.Acento);
                _problema = Kit.Dica(Kit.Estilo(new TextBlock { Text = Icone.Info, FontFamily = Icone.Fonte, FontSize = 15, Tag = "atencao", Background = System.Windows.Media.Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Junto, 0) }, "Aviso"),
                    "Este som não carregou", "A biblioteca dele pode estar incompleta ou ter mudado. Se escolher o som na tela do plugin não resolver, reinstale:",
                    "Abra a tela do Splice INSTRUMENT.", "Desinstale a extensão ou biblioteca afetada.", "Baixe e instale novamente.", "Clique em recarregar, ao lado da lista de plugins, aqui no Utilo Synth.");
                var g = Kit.Colunas("*", "Auto", "Auto", "Auto", "Auto", "Auto"); g.MinHeight = 30;
                g.Children.Add(_textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Junto, 0), Children = { _nome, _sub } });
                g.Children.Add(Kit.Em(_problema, 1)); g.Children.Add(Kit.Em(_outra, 2)); g.Children.Add(Kit.Em(_mudo, 3)); g.Children.Add(Kit.Em(_editar, 4)); g.Children.Add(Kit.Em(Kit.Botao("BotaoPerigo", Kit.Glifo(Icone.Lixeira, 13), "Tirar este som", tira), 5));
                g.Children.Add(_marca);
                Content = g;
            }

            public void Mostrar(EstadoDoTimbre e, bool editando, List<SomInstalado> biblioteca)
            {
                _nome.Text = De.Nome ?? "Som"; _nome.FontWeight = editando ? FontWeights.SemiBold : FontWeights.Normal;
                _mudo.IsChecked = De.Mudo;
                if (!Equals(_mudo.Tag, De.Mudo))
                {
                    _mudo.Tag = De.Mudo; _mudo.Content = Kit.Glifo(De.Mudo ? Icone.Mudo : Icone.Som, 13);
                    _mudo.ToolTip = De.Mudo ? "Ouvir este timbre de novo" : "Mutar timbre — silencia esta camada sem removê-la da lista";
                    _textos.Opacity = De.Mudo ? 0.45 : 1;
                }
                _marca.Visibility = Peca.Se(editando); _editar.IsChecked = editando; _editar.ToolTip = editando ? "Os botões mudam este som" : "Editar este som";
                _sub.Text = e?.Abrindo == true ? "Abrindo…" : e?.Erro ?? (De.Mudo ? "No mudo" : e?.NaoTrocou == true ? "Escolha este som uma vez na janela do plugin" : null) ?? De.Origem switch
                {
                    OrigemDoSom.Utilo => "Utilo", OrigemDoSom.SoundFont => Path.GetFileNameWithoutExtension(De.Arquivo),
                    _ => (De.Som != null ? biblioteca?.Find(x => x.Arquivo == De.Som)?.Biblioteca : null) ?? Path.GetFileNameWithoutExtension(De.Arquivo),
                };
                bool problema = e?.ComProblema == true && !(e.Erro == null && De.Mudo); _problema.Visibility = Peca.Se(problema && De.Origem == OrigemDoSom.Plugin);
                _sub.Tag = problema ? "atencao" : null; _sub.ToolTip = e?.Erro; _outra.Visibility = Peca.Se(e?.Erro != null);
            }
        }
    }
}
