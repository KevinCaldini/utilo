using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Faixas
{
    // Abrir uma música, separar e exportar.
    sealed partial class FaixasView
    {
        CancellationTokenSource _obra, _exporta;
        // cortes, volumes e o resto dos outros modos (2, 4 ou 6) desta mesma música: voltar para ele não perde nada
        readonly Dictionary<int, (long, long, long, bool, bool, double)[]> _guardado = new();

        void EscolherArquivo()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Escolher uma música", Filter = "Músicas (MP3, WAV, FLAC, OGG, M4A)|" + string.Join(";", Som.Extensoes.Select(e => "*" + e)) };
            if (Dialogo(d)) Abrir(d.FileName);
        }

        // ---------------- arrastar do Explorador ----------------

        static string Arrastado(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f ? f.FirstOrDefault(Som.Aceita) ?? f[0] : null;

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            bool serve = Som.Aceita(Arrastado(e));
            e.Effects = serve ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true;
            _faixas.Tag = serve ? "soltar" : null;
        }
        protected override void OnDragLeave(DragEventArgs e) { base.OnDragLeave(e); _faixas.Tag = null; }
        protected override void OnDrop(DragEventArgs e)
        {
            base.OnDrop(e);
            _faixas.Tag = null; e.Handled = true;
            if (Arrastado(e) is { } f) Dispatcher.BeginInvoke(() => { _j.Atual?.Activate(); Abrir(f); });   // o Explorador só é liberado depois daqui
        }

        // ---------------- separar ----------------

        void Abrir(string arquivo)
        {
            if (!Som.Aceita(arquivo)) { _recado.Dizer("Este arquivo não é uma música que o Utilo Faixas abre. Use MP3, WAV, FLAC, OGG ou M4A.", true); return; }
            Separar(arquivo, P.Modo);
        }

        void TrocarModo(int modo)
        {
            if (modo == P.Modo) return;
            P.Modo = modo; FaixasSettings.Touch();
            if ((_abrindo ?? _m?.Arquivo) is { } a) Separar(a, modo);
        }

        string _abrindo;

        /// <param name="motor">Só desta vez, no lugar do escolhido em Configurações.</param>
        async void Separar(string arquivo, int modo, string motor = null)
        {
            _obra?.Cancel();
            if (_motor.Tocando) { _motor.Pausar(); Estado(); }
            Suspensa.Fechar(); _recado.Fechar();
            var minha = _obra = new CancellationTokenSource();
            _abrindo = arquivo;
            _ferramentas.Musica(Path.GetFileName(arquivo), false);
            _faixas.Separando(Path.GetFileName(arquivo));
            var diz = new Progress<StemSeparationService.Etapa>(e => { if (_obra == minha) _faixas.Andar(e.Texto, e.Parte); });
            string erro = null; bool noProcessador = false;
            try
            {
                var (m, pasta) = await StemSeparationService.Separar(arquivo, modo, motor ?? P.Motor, diz, minha.Token);
                if (_obra != minha) { m.Dispose(); return; }
                _obra = null; _abrindo = null;
                Mostrar(m, pasta);
                return;
            }
            catch (OperationCanceledException) { if (_obra != minha) return; }
            catch (WorkerProcess.Falhou ex) { erro = ex.Message; noProcessador = ex.NoProcessador; }
            catch (Exception ex) when (ex is Decodificador.SemSuporte or ModelDownloadService.Recusado) { erro = ex.Message; if (ex.InnerException != null) Falha.Registrar(ex.InnerException); }
            catch (Exception ex) { Falha.Registrar(ex); erro = "Não deu para separar esta música. O motivo ficou no registro do Utilo."; }
            finally { minha.Dispose(); }
            if (_obra != minha) return;
            Desfazer();
            if (noProcessador) _recado.Dizer(erro, true, "Tentar novamente (modo CPU)", () => { P.Modo = modo; FaixasSettings.Touch(); _ferramentas.Escolher(modo); Separar(arquivo, modo, "cpu"); });
            else if (erro != null) _recado.Dizer(erro, true);
        }

        /// <summary>Tira a música da tela e da memória e volta para o começo. O arquivo dela e as faixas no cache ficam.</summary>
        void Remover()
        {
            var o = _obra;
            if (_m == null && o == null) return;
            _obra = null; _abrindo = null;
            Suspensa.Fechar(); _recado.Fechar();
            _faixas.Desistir(); _exporta?.Cancel();
            // a tela larga as ondas antes de a memória delas sumir
            _faixas.Esperar(); Fechar(); _guardado.Clear();
            _segue = true;
            _faixas.Trecho(-1, -1); _faixas.Apontar(0);
            _ferramentas.Musica(null, false); _ferramentas.Trecho(false, false); _ferramentas.Valores(0, 1); _ferramentas.Andar(0, 0);
            Estado();
            o?.Cancel();
            GC.Collect(2, GCCollectionMode.Optimized, false);
        }

        void Cancelar() { var o = _obra; Desfazer(); o?.Cancel(); }

        /// <summary>A separação não terminou: volta o que estava aberto antes, no modo dele.</summary>
        void Desfazer()
        {
            _obra = null; _abrindo = null;
            if (_m != null && _m.Modo != P.Modo) { P.Modo = _m.Modo; FaixasSettings.Touch(); _ferramentas.Escolher(_m.Modo); }
            _ferramentas.Musica(_m == null ? null : Path.GetFileName(_m.Arquivo), _m != null);
            _faixas.Voltar();
        }

        void Mostrar(Musica nova, string pasta)
        {
            var velha = _m;
            long onde = 0;
            if (velha != null && velha.Arquivo == nova.Arquivo)
            {
                // a mesma música no outro modo: o tom, a velocidade, o trecho e o ponto continuam
                nova.Tom = velha.Tom; nova.Velocidade = velha.Velocidade; nova.A = velha.A; nova.B = velha.B; onde = _motor.Posicao;
                _guardado[velha.Modo] = velha.Trilhas.Select(t => (t.Inicio, t.CorteIni, t.CorteFim, t.Mudo, t.Solo, t.Volume)).ToArray();
                if (_guardado.TryGetValue(nova.Modo, out var g) && g.Length == nova.Trilhas.Count)
                    for (int i = 0; i < g.Length; i++) { var t = nova.Trilhas[i]; (t.Inicio, t.CorteIni, t.CorteFim, t.Mudo, t.Solo, t.Volume) = g[i]; }
            }
            else _guardado.Clear();
            _exporta?.Cancel();
            _faixas.Abrir(nova);
            Fechar();
            _m = nova; _pasta = pasta;
            _ferramentas.Musica(Path.GetFileName(nova.Arquivo), true);
            _faixas.Trecho(nova.A, nova.B); _ferramentas.Trecho(nova.A >= 0, nova.B >= 0);
            Valores();
            Ir(onde); Estado();
        }

        /// <summary>Larga a música: primeiro as linhas de som, depois a memória que elas liam.</summary>
        void Fechar()
        {
            if (_m is not { } m) return;
            _motor.Soltar();
            _m = null; _pasta = null;
            // uma exportação ainda pode estar lendo as faixas: ela já foi cancelada e avisa quando sair
            var fim = _exportando;
            if (fim is { IsCompleted: false }) fim.ContinueWith(_ => m.Dispose(), TaskScheduler.Default); else m.Dispose();
        }

        // ---------------- exportar ----------------

        Task _exportando;

        void Exportar(FrameworkElement botao)
        {
            if (_exporta != null) { _recado.Lembrar(); return; }
            Suspensa.Abrir(botao, 330, s =>
            {
                s.Item("Baixar mixagem atual", false, BaixarMixagem, "Com mudos, solos, volumes, cortes, atrasos, tom e velocidade", Kit.Glifo(Icone.Som, 15));
                s.Item("Baixar todas as faixas separadas", false, BaixarTodas, "Cada faixa inteira num arquivo, no volume dela", Kit.Glifo(Icone.Pasta, 15));
            }, direita: true);
        }

        string PedirDestino(string nome)
        {
            var d = new Microsoft.Win32.SaveFileDialog { Title = "Salvar", FileName = nome + "." + P.Formato, Filter = "MP3 (320 kbps)|*.mp3|WAV (sem perdas)|*.wav", FilterIndex = P.Formato == "wav" ? 2 : 1, AddExtension = true, DefaultExt = P.Formato, OverwritePrompt = true };
            if (!Dialogo(d)) return null;
            // o tipo escolhido na lista manda, mesmo com outra extensão digitada
            var quer = d.FilterIndex == 2 ? ".wav" : ".mp3";
            return Path.GetExtension(d.FileName).Equals(quer, StringComparison.OrdinalIgnoreCase) ? d.FileName : ExportService.Livre(d.FileName + quer);
        }

        void BaixarMixagem()
        {
            if (_m == null || Ocupado() || PedirDestino(_m.Nome + (_m.Tom == 0 && _m.Velocidade == 1 ? "" : " - editada")) is not { } para) return;
            var plano = _m.Plano();
            Gravar("Exportando a mixagem", para, (p, fim) => ExportService.Mixagem(plano, para, p, fim));
        }

        void BaixarFaixa(Trilha t)
        {
            if (_m == null || Ocupado() || PedirDestino(ExportService.NomeDe(_m, t)) is not { } para) return;
            Gravar("Exportando " + Nomes.De(t.Qual), para, (p, fim) => ExportService.Faixa(t, para, p, fim));
        }

        void BaixarTodas()
        {
            if (_m == null || Ocupado()) return;
            var d = new Microsoft.Win32.OpenFolderDialog { Title = "Onde salvar as faixas?" };
            if (!Dialogo(d)) return;
            var m = _m; var formato = P.Formato;
            Gravar("Exportando as faixas", d.FolderName, (p, fim) => ExportService.Todas(m, d.FolderName, formato, p, fim));
        }

        bool Ocupado() { if (_exporta == null) return false; _recado.Lembrar(); return true; }

        async void Gravar(string texto, string destino, Func<Action<double>, CancellationToken, Task> obra)
        {
            var meu = _exporta = new CancellationTokenSource();
            _recado.Andamento(texto, meu.Cancel);
            string erro = null; bool feito = false;
            try
            {
                long quando = 0;
                _exportando = obra(p =>
                {
                    // no máximo umas 20 vezes por segundo: a tela não precisa de mais
                    long agora = Environment.TickCount64;
                    if (agora - quando < 50) return;
                    quando = agora;
                    Dispatcher.BeginInvoke(() => { if (_exporta == meu) _recado.Andar(p); });
                }, meu.Token);
                await _exportando;
                feito = true;
            }
            catch (OperationCanceledException) { }
            catch (ExportService.SemMp3 ex) { Falha.Registrar(ex.InnerException); erro = ex.Message; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); erro = "Não deu para salvar nesse lugar. Confira o espaço livre e a permissão da pasta."; }
            catch (Exception ex) { Falha.Registrar(ex); erro = "Não deu para exportar. O motivo ficou no registro do Utilo."; }
            finally { _exporta = null; meu.Dispose(); }
            if (feito) _recado.Dizer("Salvo em " + (Directory.Exists(destino) ? Path.GetFileName(destino.TrimEnd('\\')) : Path.GetFileName(destino)), false, "Mostrar na pasta", () => MostrarNaPasta(destino));
            else if (erro != null) _recado.Dizer(erro, true);
            else _recado.Fechar();
        }

        static void MostrarNaPasta(string destino)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", Directory.Exists(destino) ? $"\"{destino}\"" : $"/select,\"{destino}\"") { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException) { Falha.Registrar(ex); }
        }
    }
}
