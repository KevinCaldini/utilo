using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Utilo.Addons.Sound
{
    /// <summary>Entrada Virtual (EV1, EV2...): todo o som do computador, um programa, arquivos de áudio ou um cabo virtual, com equalizador.</summary>
    sealed class CartaoVirtual : Cartao
    {
        readonly RotaryDial _ganho;
        readonly CirculoDial _graves, _medios, _agudos;
        readonly ToggleButton _mono, _solo, _mudo;
        ToggleButton _repetir;
        Button _taxa;
        readonly MiniPlayer _toca;
        readonly BotaoUtiloSound _som;

        public CartaoVirtual(SoundView v, Canal c) : base(v, c)
        {
            _ganho = DialGanho();
            _graves = Graves(x => C.Graves = x);
            _medios = Medios(x => C.Medios = x);
            _agudos = Agudos(x => C.Agudos = x);
            _mono = Mono(s => C.Mono = s);
            _solo = Solo(s => C.Solo = s);
            _mudo = Mudo("desta entrada", s => C.Mudo = s);

            _som = new BotaoUtiloSound(this);
            _toca = new MiniPlayer(v, c) { Margin = new Thickness(0, 6, 0, 0) };
            Montar(ComBotoes(new GrupoDeDials(_ganho) { Reserva = LarguraDosDials, Embaixo = true }.Com(_graves, 0.31, -0.345).Com(_medios, 0.31, 0).Com(_agudos, 0.31, 0.345), new[] { _mono, _solo, _mudo }, _toca, _som));

            AllowDrop = true;
            DragEnter += Arrastando; DragOver += Arrastando;
            DragLeave += (_, __) => Tag = null;
            Drop += (_, e) =>
            {
                Tag = null; e.Handled = true;
                var a = Audio(e);
                if (a.Length > 0) Carregar(a, false);
                else if (e.Data.GetDataPresent(DataFormats.FileDrop)) Recado("Só áudio: mp3, wav, flac, ogg ou m4a");
            };
        }

        protected override UIElement[] Extras()
        {
            _taxa = Kit.Botao("Caixa", "", "Taxa de amostragem", () => Suspensa.Abrir(_taxa, 130, s =>
            {
                foreach (var t in new[] { 44100, 48000 }) s.Item(TextoTaxa(t), C.Taxa == t, () => { C.Taxa = t; Mudou(); V.Sincronizar(null); });
            }));
            _taxa.Height = 26; _taxa.Margin = new Thickness(0, 0, 4, 0);
            _repetir = Kit.Chave("ChaveIcone", Kit.Glifo(Icone.Repetir), "Repetir", s => { C.Repetir = s; Mudou(); V.Sincronizar(this); });
            return new UIElement[] { _taxa, Kit.Botao("BotaoIcone", Icone.Abrir, "Escolher arquivos de áudio", () => EscolherArquivos(false)), _repetir };
        }

        static string TextoTaxa(int t) => t == 44100 ? "44,1 kHz" : "48 kHz";

        // ---------------- arquivo ----------------

        static string[] Audio(DragEventArgs e) => (e.Data.GetData(DataFormats.FileDrop) as string[] ?? Array.Empty<string>()).Where(FonteArquivo.Aceita).ToArray();

        void Arrastando(object s, DragEventArgs e)
        {
            bool ok = Audio(e).Length > 0;
            e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            Tag = ok ? "soltar" : null;
            e.Handled = true;
        }

        void EscolherArquivos(bool somar)
        {
            var f = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Escolher áudio para " + C.Id, Multiselect = true,
                Filter = "Áudio (mp3, wav, flac, ogg, m4a)|" + string.Join(";", FonteArquivo.Extensoes.Select(x => "*" + x)),
                CheckFileExists = true,
            };
            if (V.Dialogo(f) != true) return;
            // o nome pode ser digitado à mão na caixa do Windows, fora do filtro
            var bons = f.FileNames.Where(FonteArquivo.Aceita).ToArray();
            if (bons.Length > 0) Carregar(bons, somar); else Recado("Só áudio: mp3, wav, flac, ogg ou m4a");
        }

        void Carregar(string[] arquivos, bool somar)
        {
            // somar à lista não interrompe o que já toca
            bool segue = somar && C.Fonte == FonteVirtual.Arquivo && C.Tocando;
            C.PorNaLista(arquivos, somar);
            if (segue) { Mudou(); V.Sincronizar(null); } else V.Recomecar(C, true);
        }

        // ---------------- de onde vem o som ----------------

        protected override void EscolherOrigem(FrameworkElement alvo) => Suspensa.Abrir(alvo, 300, s =>
        {
            Montar(s, null);
            _ = Procurar(s, 0);
        });

        /// <summary>
        /// Perguntar ao Windows quem está com som aberto pode demorar: a lista abre na hora e completa em seguida. "minimo" é o
        /// tempo em ms que o botão de recarregar gira, para dar para ver que ele procurou.
        /// </summary>
        async Task Procurar(Suspensa s, int minimo)
        {
            var programas = Task.Run(() => { try { return Catalogo.Programas(); } catch (Exception ex) { Falha.Registrar(ex); return new(); } });
            await Task.WhenAll(programas, Task.Delay(minimo));
            if (!s.Aberta) return;
            s.Limpar();
            Montar(s, programas.Result);
        }

        /// <summary>Procura de novo os programas com som, com a lista aberta.</summary>
        Button Recarregar(Suspensa s)
        {
            var icone = Kit.Glifo(Icone.Recarregar, 12);
            icone.RenderTransformOrigin = new Point(0.5, 0.5);
            Button b = null;
            b = Kit.Botao("BotaoIcone", icone, "Recarregar", () =>
            {
                b.IsHitTestVisible = false;
                var gira = new RotateTransform(); icone.RenderTransform = gira;
                gira.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(600)) { RepeatBehavior = RepeatBehavior.Forever });
                _ = Procurar(s, 450);
            });
            return b;
        }

        void Montar(Suspensa s, System.Collections.Generic.List<Programa> programas)
        {
            s.Item(TudoNome, C.Fonte == FonteVirtual.Sistema, () => Usar(() => C.Fonte = FonteVirtual.Sistema),
                "O que toca em " + (Nomes.Curto(Motor.Catalogo.Resolver(Catalogo.Padrao, null, false)?.Nome) ?? "nenhuma saída"), Kit.Glifo(Icone.Computador, 15));
            s.Titulo("Programas com som", programas == null ? null : Recarregar(s));
            if (programas == null) s.Nota("Procurando…");
            else if (programas.Count == 0) s.Nota("Nenhum programa com som aberto agora.");
            else foreach (var p in programas)
                s.Item(p.Nome, C.Fonte == FonteVirtual.Programa && string.Equals(C.Programa, p.Exe, StringComparison.OrdinalIgnoreCase), () => Usar(() =>
                {
                    C.Fonte = FonteVirtual.Programa; C.Programa = p.Exe; C.ProgramaNome = p.Nome;
                }), null, IconeDe(p.Caminho));
            if (Motor.Catalogo.Cabos.Any(c => c.Saida != null))
            {
                s.Titulo("Cabos virtuais");
                foreach (var c in Motor.Catalogo.Cabos.Where(c => c.Saida != null))
                    s.Item(c.Nome, C.Fonte == FonteVirtual.Cabo && C.AparelhoId == c.Saida.Id, () => Usar(() =>
                    {
                        C.Fonte = FonteVirtual.Cabo; C.AparelhoId = c.Saida.Id; C.AparelhoNome = c.Saida.Nome;
                    }), null, Kit.Glifo(Icone.Cabo, 15));
            }
            s.Titulo("Arquivos");
            foreach (var f in C.Lista)
                s.Item(Path.GetFileName(f), C.Fonte == FonteVirtual.Arquivo && f == C.Arquivo, () => { C.Fonte = FonteVirtual.Arquivo; C.Arquivo = f; V.Recomecar(C, true); }, null, Kit.Glifo(Icone.Virtual, 15));
            s.Item("Escolher arquivos…", false, () => EscolherArquivos(false), null, Kit.Glifo(Icone.Abrir, 15));
            if (C.Lista.Count > 0) s.Item("Adicionar à lista…", false, () => EscolherArquivos(true), null, Kit.Glifo(Icone.Mais, 15));
            if (C.Fonte != FonteVirtual.Nenhuma) s.Item("Nenhum", false, () => Usar(() => C.Fonte = FonteVirtual.Nenhuma), null, Kit.Glifo(Icone.Nada, 15));
        }

        void Usar(Action troca)
        {
            C.Tocando = false;
            troca();
            C.Medidor.Mudar(Sound.Situacao.Parado);
            Mudou(); V.Sincronizar(null);
        }

        static FrameworkElement IconeDe(string caminho)
        {
            try
            {
                if (caminho != null && System.Drawing.Icon.ExtractAssociatedIcon(caminho) is { } i)
                    using (i)
                    {
                        var img = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                        img.Freeze();
                        var x = new Image { Source = img, Width = 16, Height = 16 };
                        RenderOptions.SetBitmapScalingMode(x, BitmapScalingMode.HighQuality);
                        return x;
                    }
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or System.Runtime.InteropServices.ExternalException) { Falha.Registrar(ex); }
            return Kit.Glifo(Icone.Programas, 15);
        }

        // ---------------- estado ----------------

        internal const string TudoNome = "Todo o áudio do computador";

        protected override string Nome() => C.Fonte switch
        {
            FonteVirtual.Sistema => TudoNome,
            FonteVirtual.Programa => C.ProgramaNome ?? C.Programa,
            FonteVirtual.Arquivo => C.Arquivo == null ? null : Path.GetFileName(C.Arquivo),
            FonteVirtual.Cabo => Motor.Catalogo.Todos.FirstOrDefault(a => a.Id == C.AparelhoId)?.Cabo ?? C.AparelhoNome,
            _ => null,
        };

        protected override (string, bool) Situacao() => C.Medidor.Situacao switch
        {
            Sound.Situacao.Ativo when C.Medidor.Detalhe == "repetido" => ("Já toca neste aparelho de saída, sem repetir", false),
            Sound.Situacao.Aguardando => ("Esperando o programa abrir", false),
            Sound.Situacao.Desconectado => ("Desconectado", true),
            Sound.Situacao.SemFonte when C.Fonte == FonteVirtual.Arquivo => ("Arquivo não encontrado", true),
            Sound.Situacao.Erro => (C.Fonte == FonteVirtual.Arquivo ? "Não deu para ler este arquivo" : "O Windows não liberou este som", true),
            _ => (null, false),
        };

        public override void Atualizar()
        {
            base.Atualizar();
            _ganho.Valor = C.Ganho; _graves.Valor = C.Graves; _medios.Valor = C.Medios; _agudos.Valor = C.Agudos;
            _mono.IsChecked = C.Mono; _solo.IsChecked = C.Solo; _mudo.IsChecked = C.Mudo;
            _repetir.IsChecked = C.Repetir;
            _taxa.Content = TextoTaxa(C.Taxa);
            _som.Atualizar();
            _toca.Atualizar();
        }

        public override void Quadro(double dt)
        {
            var l = C.Medidor.Ler();
            _ganho.Alimentar(Math.Max(l.PicoE, l.PicoD));
            _toca.Andar();
            _ganho.Quadro(dt); _graves.Quadro(dt); _medios.Quadro(dt); _agudos.Quadro(dt);
        }
    }
}
