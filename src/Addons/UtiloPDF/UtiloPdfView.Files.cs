using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Pdf
{
    // Abrir, juntar, rascunhos, salvar e fechar.
    sealed partial class UtiloPdfView
    {
        CancellationTokenSource _abre, _exporta;

        void EscolherArquivos()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = _m.Aberto ? "Juntar PDFs" : "Abrir PDFs", Filter = "PDF|*.pdf", Multiselect = true };
            if (Dialogo(d)) Abrir(d.FileNames);
        }
        string Arquivo(string titulo, string filtro) { var d = new Microsoft.Win32.OpenFileDialog { Title = titulo, Filter = filtro }; return Dialogo(d) ? d.FileName : null; }
        string Pasta(string titulo, string de) { var d = new Microsoft.Win32.OpenFolderDialog { Title = titulo }; if (de != null && Directory.Exists(de)) d.InitialDirectory = de; return Dialogo(d) ? d.FolderName : null; }

        // ---------------- arrastar ----------------

        static string[] Arquivos(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
        static bool Serve(string f) => string.Equals(Path.GetExtension(f), ".pdf", StringComparison.OrdinalIgnoreCase);
        protected override void OnDragOver(DragEventArgs e) { base.OnDragOver(e); bool sim = _dialogo == null && _nova == null && Arquivos(e)?.Any(Serve) == true; e.Effects = sim ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; _vista.Soltando(sim); }
        protected override void OnDragLeave(DragEventArgs e) { base.OnDragLeave(e); _vista.Soltando(false); }
        protected override void OnDrop(DragEventArgs e)
        {
            base.OnDrop(e); _vista.Soltando(false); e.Handled = true;
            if (_dialogo == null && _nova == null && Arquivos(e) is { } f) Dispatcher.BeginInvoke(() => { _j.Atual?.Activate(); Abrir(f); });      // o Explorador só é liberado depois daqui
        }

        // ---------------- abrir ----------------

        /// <summary>Os PDFs entram na ordem, no fim do documento aberto. Os que não abrem ficam de fora, cada um com o seu motivo.</summary>
        async void Abrir(IReadOnlyList<string> caminhos)
        {
            _abre?.Cancel(); var c = _abre = new CancellationTokenSource(); Suspensa.Fechar(); if (_configuracoes.Aberta) Gaveta(false);
            var erros = new List<string>(); int fora = caminhos.Count(x => !Serve(x)); bool assinado = false; var sessao = _m.Sessao;
            var espera = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; espera.Tick += (_, __) => { espera.Stop(); _recado.Andamento("Abrindo", c.Cancel); }; espera.Start();
            try
            {
                var pdfs = caminhos.Where(Serve).ToList(); var junto = new List<Folha>(); string nome = null;
                for (int i = 0; i < pdfs.Count; i++)
                {
                    try
                    {
                        if (await AbrirUm(sessao, pdfs[i], c.Token, espera) is not { } o) continue;
                        nome ??= Path.GetFileNameWithoutExtension(o.Nome); assinado |= o.Assinado;
                        junto.AddRange(PdfDocumentSession.Folhas(o));
                    }
                    catch (PdfNaoAbriu ex) { erros.Add(ex.Message); }
                    _recado.Andar((i + 1.0) / pdfs.Count);
                }
                espera.Stop(); c.Token.ThrowIfCancellationRequested(); if (sessao != _m.Sessao) return;
                _recado.Fechar();
                if (junto.Count > 0) _m.Juntar(nome, junto);
                if (fora > 0) erros.Add(fora == caminhos.Count ? "O Utilo PDF abre só arquivos PDF." : fora == 1 ? "1 arquivo de outro tipo ficou de fora." : fora + " arquivos de outros tipos ficaram de fora.");
                if (erros.Count > 0) _recado.Dizer(erros.Count == 1 ? erros[0] : $"{erros[0]} Mais {erros.Count - 1} não abriram.", true);
                else if (assinado) _recado.Dizer("Este PDF tem assinatura digital. Salvar uma versão alterada invalida essa assinatura; o original não muda.", true);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException) { _recado.Fechar(); }
            catch (Exception ex) { Falha.Registrar(ex); _recado.Dizer("Não deu para abrir. O motivo ficou no registro do Utilo.", true); }
            finally { espera.Stop(); if (_abre == c) _abre = null; c.Dispose(); }
        }

        /// <summary>Um PDF, pedindo a senha quantas vezes for preciso. Nulo: a pessoa desistiu dele.</summary>
        async Task<Origem> AbrirUm(PdfDocumentSession sessao, string arquivo, CancellationToken t, System.Windows.Threading.DispatcherTimer espera = null)
        {
            string senha = null, texto = null;
            while (true)
                try { return await sessao.Abrir(arquivo, senha, t); }
                catch (PdfNaoAbriu ex) when (ex.Qual is Problema.Senha or Problema.SenhaErrada or Problema.Restrito)
                {
                    espera?.Stop(); _recado.Fechar(); if (ex.Qual != Problema.SenhaErrada) texto = ex.Message;
                    var d = new PasswordDialog(texto ?? $"“{Path.GetFileName(arquivo)}” tem senha.", ex.Qual == Problema.SenhaErrada ? ex.Message : null);
                    if ((senha = await Perguntar(d)) == null) return null;
                }
        }

        // ---------------- rascunhos ----------------

        void NovoRascunho() { if (!_m.Aberto) return; _vista.Editor.Concluir(); var r = _m.GuardarRascunho(); _documento.Listar(); if (P.RascunhosNoDisco) Gravar(r); }

        async void Gravar(Rascunho r)
        {
            try { await DraftSnapshotStore.Gravar(r, _m.Sessao); }
            catch (Exception ex) { Falha.Registrar(ex); _recado.Dizer("O rascunho ficou só na memória: não deu para gravar no disco.", true); }
        }

        void MudouRascunhos() { if (P.RascunhosNoDisco) foreach (var r in _m.Rascunhos) Gravar(r); else DraftSnapshotStore.Apagar(_m.Rascunhos); }

        async void ProcurarSobras()
        {
            try { var l = await DraftSnapshotStore.Sobras(); if (!_m.Aberto) _vista.Sobras(l, r => { DraftSnapshotStore.Apagar(new[] { r }); r.NoDisco = false; ProcurarSobras(); }); }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        /// <summary>Um rascunho do disco: os PDFs dele são abertos de onde estavam, e precisam ser os mesmos.</summary>
        async void Recuperar(Rascunho r)
        {
            try
            {
                var sessao = _m.Sessao; var troca = new Dictionary<string, string>();
                foreach (var g in r.Origens)
                {
                    if (await AbrirUm(sessao, g.Caminho, default) is not { } o) return;
                    if (o.Tamanho != g.Tamanho || o.Quando != g.Quando) { _recado.Dizer($"“{o.Nome}” mudou depois deste rascunho e não serve mais para ele.", true); return; }
                    troca[g.Id] = o.Id;
                }
                if (_m.Aberto || sessao != _m.Sessao) return;
                var e = r.Estado with { Folhas = System.Collections.Immutable.ImmutableArray.CreateRange(r.Estado.Folhas.Select(f => f with { Origem = troca[f.Origem], Fundo = f.Fundo is { Fonte: FonteDoFundo.Pdf } u ? u with { Chave = troca[u.Chave] } : f.Fundo })) };
                _m.Rascunhos.Add(new Rascunho { Id = r.Id, Nome = r.Nome, Quando = r.Quando, Estado = e, NoDisco = true }); _m.Recuperar(e); _documento.Listar();
            }
            catch (PdfNaoAbriu ex) { _recado.Dizer(ex.Message, true); }
            catch (Exception ex) { Falha.Registrar(ex); _recado.Dizer("Não deu para abrir este rascunho.", true); }
        }

        // ---------------- salvar ----------------

        static string Limpo(string nome) { var n = string.Concat((nome ?? "").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim().TrimEnd('.'); return n == "" ? "Documento" : n.Length > 120 ? n[..120].Trim() : n; }
        string PastaInicial() => P.Pasta != null && Directory.Exists(P.Pasta) ? P.Pasta : _m.Folha is { } f && _m.Sessao.De(f.Origem)?.Caminho is { } c ? Path.GetDirectoryName(c) : null;
        bool EhOriginal(string arquivo) => _m.Sessao.Todas.Any(o => string.Equals(o.Caminho, arquivo, StringComparison.OrdinalIgnoreCase));

        async void SalvarUnico() { try { await Unico(); } catch (Exception ex) { Falha.Registrar(ex); } }

        /// <returns>Verdadeiro: o arquivo foi gravado.</returns>
        async Task<bool> Unico()
        {
            if (!_m.Aberto) return false; if (_exporta != null) { _recado.Lembrar(); return false; }
            _vista.Editor.Concluir(); var de = PastaInicial(); var nome = Limpo(_m.Atual.Nome);
            // a sugestão nunca é o próprio original
            if (de != null && File.Exists(Path.Combine(de, nome + ".pdf"))) nome += " - editado";
            var d = new Microsoft.Win32.SaveFileDialog { Title = "Salvar arquivo único", FileName = nome, DefaultExt = ".pdf", AddExtension = true, OverwritePrompt = true, Filter = "PDF|*.pdf" }; if (de != null) d.InitialDirectory = de;
            if (!Dialogo(d)) return false;
            if (EhOriginal(d.FileName))
            {
                bool tarja = _m.Atual.Folhas.Any(PdfRedactionService.Tem);
                if (await Perguntar(InnerDialog.Pergunta(tarja ? "Substituir o original e apagar o que está sob a tarja?" : "Substituir o arquivo original?", tarja ? $"O texto e as imagens cobertos por tarja vão deixar de existir em “{Path.GetFileName(d.FileName)}”, sem volta. Se precisar deles um dia, cancele e salve com outro nome." : $"“{Path.GetFileName(d.FileName)}” é o arquivo que você abriu. A versão de antes não fica guardada.", "Cancelar", "Substituir")) == null) return false;
            }
            var arquivo = d.FileName;
            return await Exportar(Path.GetFileName(arquivo), (e, s, n, andou, t) => { PdfExportService.Gravar(arquivo, s.Montar(e, e.Folhas, n.Nivel, n.Senha, andou, t), t); return arquivo; }, _ => Path.GetFileName(arquivo) + " salvo (" + DrawersPanel.Tamanho(new FileInfo(arquivo).Length) + ")", arquivo);
        }

        async void SalvarSeparado()
        {
            try
            {
                if (!_m.Aberto) return; if (_exporta != null) { _recado.Lembrar(); return; }
                _vista.Editor.Concluir(); if (Pasta("Pasta para as folhas", PastaInicial()) is not { } pasta) return;
                await Exportar(_m.Atual.Folhas.Length + " folhas", (e, s, n, andou, t) =>
                {
                    string ultimo = null; int casas = e.Folhas.Length.ToString().Length;
                    for (int i = 0; i < e.Folhas.Length; i++)
                    {
                        t.ThrowIfCancellationRequested(); double base_ = (double)i / e.Folhas.Length; var f = e.Folhas[i];
                        var nome = Limpo(e.Nome + " - " + (string.IsNullOrWhiteSpace(f.Nome) ? "Página " + (i + 1).ToString("D" + casas) : f.Nome)); var livre = Path.Combine(pasta, nome + ".pdf");
                        for (int k = 2; File.Exists(livre); k++) livre = Path.Combine(pasta, $"{nome} ({k}).pdf");      // nunca por cima de nada
                        PdfExportService.Gravar(livre, s.Montar(e with { Nome = nome }, new[] { f }, n.Nivel, n.Senha, x => andou(base_ + x / e.Folhas.Length), t), t); ultimo = livre;
                    }
                    return ultimo;
                }, e => e.Folhas.Length == 1 ? "1 folha salva em " + Path.GetFileName(pasta) : e.Folhas.Length + " folhas salvas em " + Path.GetFileName(pasta), pasta);
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        async Task<bool> Exportar(string oque, Func<Estado, PdfExportService, (Nivel Nivel, Protecao Senha), Action<double>, CancellationToken, string> faz, Func<Estado, string> feito, string destino)
        {
            var c = _exporta = new CancellationTokenSource(); var estado = _m.Atual; var sessao = _m.Sessao; var com = (_m.Nivel, _m.Senha);
            _recado.Andamento("Salvando " + oque, c.Cancel); var andou = new Progress<double>(x => { if (_exporta == c && !c.IsCancellationRequested) _recado.Andar(x); }) as IProgress<double>;
            try
            {
                var caminho = await Task.Run(() => faz(estado, new PdfExportService(sessao), com, andou.Report, c.Token)); _exporta = null;
                if (sessao == _m.Sessao) { _m.Salvou(estado, com.Senha, com.Nivel); DraftSnapshotStore.Apagar(_m.Rascunhos); }
                _recado.Dizer(feito(estado), false, "Mostrar na pasta", () => Mostrar(caminho)); return true;
            }
            catch (Exception ex) when (ex is OperationCanceledException || c.IsCancellationRequested) { _exporta = null; _recado.Dizer("Salvamento cancelado.", false); return false; }
            catch (Exception ex) { _exporta = null; _recado.Dizer(Motivo(ex, destino), true); return false; }
            finally { if (_exporta == c) _exporta = null; c.Dispose(); if (_parada) _m.Sessao.SoltarNativos(); }
        }

        static string Motivo(Exception ex, string destino)
        {
            Falha.Registrar(ex);
            return ex switch
            {
                UnauthorizedAccessException => "Sem permissão para salvar nesta pasta, ou o arquivo está aberto em outro programa.",
                IOException { HResult: unchecked((int)0x80070020) or unchecked((int)0x80070021) or unchecked((int)0x80070497) or unchecked((int)0x80070498) } => Path.GetFileName(destino) + " está aberto em outro programa. Feche-o e tente de novo.",
                IOException { HResult: unchecked((int)0x80070070) or unchecked((int)0x80070027) } => "Não há espaço no disco para salvar.",
                IOException => "Não deu para salvar nesta pasta.",
                OutOfMemoryException => "O documento é grande demais para a memória livre agora. Feche outros programas ou salve em partes.",
                _ => "Não deu para salvar. O motivo ficou no registro do Utilo.",
            };
        }

        static void Mostrar(string oque)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{oque}\"") { UseShellExecute = false })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Falha.Registrar(ex); }
        }

        // ---------------- fechar ----------------

        async void Descartar()
        {
            _vista.Editor.Desistir();
            if (_m.TemOriginal) { _m.Descartar(); DraftSnapshotStore.Apagar(_m.Rascunhos); _recado.Dizer("Alterações descartadas.", false, "Desfazer", _m.Desfazer); }
            // veio de um rascunho do disco: não há um "antes" para voltar
            else if (await Perguntar(InnerDialog.Pergunta("Descartar este rascunho?", "O documento fecha e o rascunho é apagado do disco.", "Cancelar", "Descartar")) != null) Concluir(false);
        }

        /// <summary>Fecha o documento e volta à tela de abrir. Os rascunhos dele somem, da memória e do disco.</summary>
        void Concluir(bool guardaRascunhos)
        {
            _exporta?.Cancel(); _abre?.Cancel(); _vista.Editor.Desistir(); if (!guardaRascunhos) DraftSnapshotStore.Apagar(_m.Rascunhos);
            _copiado = null; _m.Fechar(); _imagens.Parar(); if (!_parada) _imagens.Voltar(); _documento.Listar(); ProcurarSobras();
        }

        /// <summary>Tira o documento da tela para abrir outro, sem fechar o Utilo PDF. Só pergunta se houver o que perder.</summary>
        async void Remover()
        {
            try
            {
                if (!_m.Aberto || _dialogo != null || _nova != null) return; _vista.Editor.Concluir();
                if (_exporta != null) { _recado.Lembrar(); return; }
                if (_m.Sujo)
                {
                    int n = _m.Rascunhos.Count;
                    var texto = $"“{_m.Atual.Nome}” tem alterações que ainda não foram salvas. Se remover o arquivo agora, elas serão descartadas" + (n == 0 ? "." : n == 1 ? ", junto com o rascunho." : $", junto com os {n} rascunhos.") + " O PDF original no computador não muda.";
                    if (await Perguntar(InnerDialog.Cuidado("Remover o arquivo sem salvar?", texto, "Remover")) == null) return;
                }
                _recado.Fechar(); Concluir(false); _vista.Focus();
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        /// <summary>O X da janela. Com alterações por salvar, pergunta antes; depois o documento é solto e nada fica na memória.</summary>
        public async void FecharJanela()
        {
            try
            {
                if (_dialogo != null || _nova != null) return; _vista.Editor.Concluir();
                if (_exporta != null) { _recado.Lembrar(); return; }
                if (_m.Sujo)
                {
                    var r = await Perguntar(InnerDialog.Pergunta("Salvar as alterações antes de fechar?", $"“{_m.Atual.Nome}” tem alterações que ainda não foram salvas.", "Cancelar", "Descartar", "Salvar"));
                    if (r == null || r == "Salvar" && !await Unico()) return;
                }
                _recado.Fechar(); _j.Fechar(); if (_m.Aberto) Concluir(false);
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }
    }
}
