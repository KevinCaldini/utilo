using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Synth
{
    /// <summary>
    /// Reprodutor: toca um arquivo .mid, sozinho ou de uma pasta de músicas, no instrumento do Utilo Synth, no piano ligado pela USB (que toca
    /// sozinho) ou nos dois.
    /// </summary>
    sealed class PlayerPage : Pagina
    {
        const int PorVez = 30, Maximo = 3000;
        static readonly string[] Tipos = { ".mid", ".midi" };
        readonly Border _destino;
        readonly Button _tocar, _parar, _mais, _pasta;
        readonly TextBlock _nome, _tempo, _vazio, _deOnde;
        readonly BarraDeTempo _barra = new() { Margin = new Thickness(MusicCard.Lado, Card.Junto, MusicCard.Lado, 0) };
        readonly StackPanel _linhas = new();
        List<string> _lista = new(); string _arquivo; bool? _achou; bool _abrindo; int _mostra = PorVez, _leitura;

        public PlayerPage(UtiloSynthView v) : base(v)
        {
            _destino = Peca.Partes<Destino>("Destino", 3, Trocar,
                (Destino.Pc, "Som no PC", r => Kit.Dica(r, "Som no PC", "A música toca no instrumento do Utilo Synth e sai pela saída de áudio escolhida.")),
                (Destino.Piano, "Tocar no piano", r => Kit.Dica(r, "Tocar no piano", "As notas vão pela USB e o seu piano toca sozinho, com o som dele. O PC fica em silêncio.")),
                (Destino.Ambos, "Ambos", r => Kit.Dica(r, "Ambos", "Toca no piano e no PC ao mesmo tempo.")));
            _destino.Margin = new Thickness(MusicCard.Lado, 0, MusicCard.Lado, 0);

            _tocar = Kit.Botao("BotaoLargo", Kit.Glifo(Icone.Tocar, 20), null, Alternar); _tocar.Width = _tocar.Height = 56;
            _parar = Kit.Botao("BotaoIcone", Kit.Glifo(Icone.Parar, 14), "Parar", Parar); _parar.Width = _parar.Height = 32; _parar.VerticalAlignment = VerticalAlignment.Center;
            _nome = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _tempo = Kit.Fixos(Peca.Fraco()); _tempo.Margin = new Thickness(0, 2, 0, 0);
            var textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0), Children = { _nome, _tempo } };
            var topo = Kit.Colunas("Auto", "*", "Auto"); topo.Margin = new Thickness(MusicCard.Lado, Card.Assunto, MusicCard.Lado, 0);
            topo.Children.Add(_tocar); topo.Children.Add(Kit.Em(textos, 1)); topo.Children.Add(Kit.Em(_parar, 2));
            _barra.Ir += s => { V.Motor.Musica?.Ir(s); Andar(); };

            _pasta = Peca.Botao("BotaoLargo", "Escolher pasta", "Lista todas as músicas .mid de uma pasta", EscolherPasta);
            var botoes = Kit.Colunas("*", Tokens.Respiro.ToString(), "*"); botoes.Margin = new Thickness(MusicCard.Lado, 8, MusicCard.Lado, 0);
            botoes.Children.Add(Peca.Botao("BotaoLargo", "Abrir música", "Toca um arquivo .mid", Abrir)); botoes.Children.Add(Kit.Em(_pasta, 2));
            _deOnde = Peca.Fraco(); _deOnde.TextWrapping = TextWrapping.NoWrap; _deOnde.TextTrimming = TextTrimming.CharacterEllipsis; _deOnde.Margin = new Thickness(MusicCard.Lado, Card.Assunto, MusicCard.Lado, 0);

            _vazio = Peca.Fraco("Abra uma música .mid ou escolha a pasta em que elas estão."); _vazio.TextAlignment = TextAlignment.Center;
            _vazio.HorizontalAlignment = HorizontalAlignment.Center; _vazio.VerticalAlignment = VerticalAlignment.Center; _vazio.Margin = new Thickness(24, 0, 24, 0);
            _mais = Peca.Botao("BotaoLargo", "Mostrar mais", null, () => { _mostra += PorVez; Montar(); });

            for (int i = 0; i < 5; i++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            int l = 0; foreach (var el in new FrameworkElement[] { _destino, topo, _barra, botoes, _deOnde }) Children.Add(Kit.Em(el, 0, l++));
            Children.Add(Kit.Em(_vazio, 0, l)); Children.Add(Kit.Em(Lista(_linhas, _mais), 0, l));
            Montar();
        }

        // ---------------- tocar ----------------

        void Alternar()
        {
            if (V.Motor.Musica is { } m) { m.Tocando = !m.Tocando; V.Atualizar(); }
            else if (_arquivo != null) Tocar(_arquivo);
            else Abrir();
        }

        void Parar() { V.Motor.PararMusica(); V.Atualizar(); }

        /// <summary>Uma gravação volta para o piano: se o destino era só o PC, passa a ser ele.</summary>
        public void TocarNoPiano(string arquivo, string nome)
        {
            if (P.Destino == Destino.Pc) { P.Destino = Destino.Piano; SynthSettings.Touch(); }
            Tocar(arquivo, 0, nome);
        }

        async void Tocar(string arquivo, double de = 0, string nome = null)
        {
            if (_abrindo) return;
            _abrindo = true;
            if (arquivo != _arquivo) { _arquivo = arquivo; _nomeDado = nome; _barra.Andar(0, 0); }
            Atualizar(); Marcar();
            if (P.PianoMudo && P.Destino != Destino.Pc) V.Dizer("A Saída MIDI está mutada, e o piano não vai tocar.");
            try { await V.Motor.TocarMusica(arquivo, P.Destino, V.Piano, de); }
            catch (SemSom ex) { V.Dizer(ex.Message, true); }
            catch (Exception ex) { Falha.Registrar(ex); V.Dizer("Esta música não tocou.", true); }
            _abrindo = false; V.Atualizar();
        }
        string _nomeDado;

        /// <summary>No meio da música, ela continua do mesmo ponto no destino novo.</summary>
        void Trocar(Destino d)
        {
            if (d == P.Destino) return;
            P.Destino = d; SynthSettings.Touch();
            Continuar();
        }

        /// <summary>O destino ou o piano escolhido mudou.</summary>
        public void Continuar()
        {
            if (V.Motor.Musica is not { } m) { Atualizar(); return; }
            bool tocava = m.Tocando; double de = m.Posicao;
            V.Motor.PararMusica();
            if (tocava) Tocar(m.Arquivo, de, _nomeDado); else V.Atualizar();
        }

        // ---------------- escolher ----------------

        void Abrir()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Abrir música", Filter = "Músicas MIDI (*.mid;*.midi)|*.mid;*.midi" };
            if (P.PastaDeMusicas is { } p) d.InitialDirectory = p;
            if (V.Dialogo(d)) Tocar(d.FileName);
        }

        void EscolherPasta()
        {
            var d = new Microsoft.Win32.OpenFolderDialog { Title = "Onde estão as músicas .mid" };
            if (P.PastaDeMusicas is { } p) d.InitialDirectory = p;
            if (!V.Dialogo(d)) return;
            P.PastaDeMusicas = d.FolderName; SynthSettings.Touch(); _mostra = PorVez;
            Abrindo();
        }

        /// <summary>Lê a pasta numa linha de fundo: pode ser grande, ou estar na rede.</summary>
        public async void Abrindo()
        {
            if (P.PastaDeMusicas is not { } pasta) return;
            int vez = ++_leitura;
            try
            {
                var l = await Task.Run(() => Ler(pasta));
                if (vez != _leitura) return;
                _lista = l ?? new(); _achou = l != null;
                Montar();
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        static List<string> Ler(string pasta)
        {
            if (!Directory.Exists(pasta)) return null;
            try
            {
                return Directory.EnumerateFiles(pasta, "*.mid*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true })
                    .Where(f => Tipos.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).Take(Maximo).OrderBy(Path.GetFileNameWithoutExtension, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); return null; }
        }

        void Montar()
        {
            _linhas.Children.Clear();
            foreach (var f in _lista.Take(_mostra))
            {
                var b = Kit.Estilo(new Button { Content = new TextBlock { Text = Path.GetFileNameWithoutExtension(f), TextTrimming = TextTrimming.CharacterEllipsis }, DataContext = f }, "LinhaMenu");
                b.Click += (_, _) => Tocar(f);
                _linhas.Children.Add(b);
            }
            Marcar();
            _mais.Visibility = Peca.Se(_lista.Count > _mostra); _mais.Margin = new Thickness(0, Card.Junto, 0, 0);
            _vazio.Visibility = Peca.Se(_lista.Count == 0);
            string pasta = P.PastaDeMusicas;
            if (pasta != null) _vazio.Text = _achou switch { null => "Lendo a pasta…", false => "A pasta das músicas não está mais no lugar.", _ => "Nenhuma música .mid nesta pasta." };
            _deOnde.Visibility = Peca.Se(_lista.Count > 0);
            _deOnde.Text = $"{Path.GetFileName(pasta?.TrimEnd('\\'))}  ·  {(_lista.Count == 1 ? "1 música" : _lista.Count + " músicas")}"; _deOnde.ToolTip = pasta;
            ((TextBlock)_pasta.Content).Text = pasta == null ? "Escolher pasta" : "Trocar pasta";
        }

        void Marcar() { foreach (Button b in _linhas.Children) b.Tag = (string)b.DataContext == _arquivo ? "on" : null; }

        // ---------------- à vista ----------------

        public void Atualizar()
        {
            var m = V.Motor.Musica; bool toca = m?.Tocando == true || _abrindo;
            Peca.Marcar(_destino, P.Destino);
            ((TextBlock)_tocar.Content).Text = toca ? Icone.Pausar : Icone.Tocar;
            _tocar.ToolTip = toca ? "Pausar" : _arquivo == null ? "Abrir uma música" : "Tocar";
            _parar.IsEnabled = m != null;
            _nome.Text = _arquivo == null ? "Nenhuma música aberta" : _nomeDado ?? Path.GetFileNameWithoutExtension(_arquivo); _nome.ToolTip = _arquivo == null ? null : _nome.Text;
            Andar();
        }

        /// <summary>A barra e o tempo do que está tocando.</summary>
        public void Andar()
        {
            var m = V.Motor.Musica;
            if (m != null) _barra.Andar(m.Posicao, m.Segundos); else _barra.Andar(0, 0);
            _barra.IsHitTestVisible = m != null;
            _tempo.Text = m != null ? Kit.Relogio(_barra.Ponto) + " de " + Kit.Relogio(m.Segundos) : P.Destino == Destino.Pc ? "Toca no instrumento do Utilo Synth." : V.Piano is { } p ? "Toca em " + Apelidos.Curto(p, V.Motor.Pianos.Lista) + "." : "Nenhum piano ligado pela USB.";
        }
    }
}
