using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Docs
{
    // Abrir e remover arquivos, tirar páginas da fila e exportar.
    sealed partial class UtiloDocsView
    {
        CancellationTokenSource _abre, _exporta;

        void EscolherArquivos()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Abrir documentos", Filter = DocumentLoader.Filtro, Multiselect = true };
            if (Dialogo(d)) Abrir(d.FileNames);
        }

        string PastaNova() => Pasta("Pasta para exportar", P.Pasta);
        string Pasta(string titulo, string de)
        {
            var d = new Microsoft.Win32.OpenFolderDialog { Title = titulo };
            if (de != null && Directory.Exists(de)) d.InitialDirectory = de;
            return Dialogo(d) ? d.FolderName : null;
        }

        string ImagemDaAssinatura()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Imagem da assinatura", Filter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.tif;*.tiff;*.heic;*.heif" };
            return Dialogo(d) ? d.FileName : null;
        }

        // ---------------- arrastar ----------------

        static string[] Arquivos(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
        static bool Serve(string f) => DocumentLoader.Serve(f) || Directory.Exists(f);

        /// <summary>Uma assinatura vinda do painel, em cima da página.</summary>
        Assinatura Assinando(DragEventArgs e) =>
            e.Data.GetDataPresent(SignPanel.Formato) && _vista.Modo != Modo.Original && _m.Atual is { Erro: null } && new Rect(_vista.Resultado.RenderSize).Contains(e.GetPosition(_vista.Resultado)) ? e.Data.GetData(SignPanel.Formato) as Assinatura : null;

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            bool arquivos = !Perguntando && Arquivos(e)?.Any(Serve) == true;
            e.Effects = arquivos || Assinando(e) != null ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true;
            _vista.Soltando(arquivos);
        }
        protected override void OnDragLeave(DragEventArgs e) { base.OnDragLeave(e); _vista.Soltando(false); }
        protected override void OnDrop(DragEventArgs e)
        {
            base.OnDrop(e);
            _vista.Soltando(false); e.Handled = true;
            if (Assinando(e) is { } a) { _assinar.Por(a, e.GetPosition(_vista.Resultado)); return; }
            if (!Perguntando && Arquivos(e) is { } f) Dispatcher.BeginInvoke(() => { _j.Atual?.Activate(); Abrir(f); });   // o Explorador só é liberado depois daqui
        }

        // ---------------- abrir ----------------

        /// <summary>
        /// Arquivos e pastas entram no fim da fila; a primeira página nova aparece assim que o arquivo dela responde, sem esperar os outros.
        /// </summary>
        async void Abrir(IReadOnlyList<string> caminhos)
        {
            _abre?.Cancel();
            var c = _abre = new CancellationTokenSource();
            Suspensa.Fechar(); if (_configuracoes.Aberta) Gaveta(false);
            try
            {
                var (arquivos, recusados) = await Task.Run(() =>
                {
                    var l = new List<string>(); int fora = 0;
                    foreach (var x in caminhos)
                        if (Directory.Exists(x))
                            try { l.AddRange(DocumentLoader.DaPasta(x)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); fora++; }
                        else if (DocumentLoader.Serve(x)) l.Add(x); else fora++;
                    return (l, fora);
                }, c.Token);
                if (arquivos.Count == 0)
                {
                    _recado.Dizer(caminhos.Count == 1 && Directory.Exists(caminhos[0]) ? "Nenhum documento nesta pasta. O Utilo Docs abre JPG, PNG, WebP, TIFF, BMP, HEIC e PDF." : "O Utilo Docs abre JPG, PNG, WebP, TIFF, BMP, HEIC e PDF.", true);
                    return;
                }
                bool primeira = true; var junto = new List<Pagina>(); var ultima = Stopwatch.StartNew();
                for (int i = 0; i < arquivos.Count; i++)
                {
                    junto.AddRange(await Task.Run(() => DocumentLoader.Paginas(arquivos[i], c.Token), c.Token));
                    // uma pasta grande entra aos poucos, sem refazer a tira a cada arquivo
                    if (!primeira && i < arquivos.Count - 1 && ultima.ElapsedMilliseconds < 200) continue;
                    c.Token.ThrowIfCancellationRequested();
                    _m.Juntar(junto, primeira); junto = new(); primeira = false; ultima.Restart();
                }
                if (recusados > 0) _recado.Dizer(recusados == 1 ? "1 arquivo de outro tipo ficou de fora." : recusados + " arquivos de outros tipos ficaram de fora.", true);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Falha.Registrar(ex); _recado.Dizer("Não deu para abrir. O motivo ficou no registro do Utilo.", true); }
            finally { if (_abre == c) _abre = null; c.Dispose(); }
        }

        void Remover(Pagina p)
        {
            int onde = _m.Paginas.ToList().IndexOf(p); if (onde < 0) return;
            _m.Remover(p); _linha.Esquecer(p);
            // sem pergunta: dá para voltar atrás
            if (p.Mexida) _recado.Dizer("Página tirada da fila.", false, "Desfazer", () => _m.Devolver(p, onde));
        }

        /// <summary>
        /// Solta o arquivo da página à vista, sem fechar o Utilo Docs: com um só, volta à tela de abrir; com vários, a pessoa diz se é só ele ou
        /// todos. Pergunta antes quando há mudanças que não foram exportadas.
        /// </summary>
        async void RemoverArquivo()
        {
            try
            {
                if (_m.Atual is not { } p || Perguntando) return;
                if (_exporta != null) { _recado.Lembrar(); return; }
                _vista.Original.Desistir(); _vista.Resultado.Desistir();
                var arquivo = p.Arquivo; int quantos = _m.Paginas.Select(x => x.Arquivo).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                const string Perde = "As alterações que ainda não foram exportadas serão perdidas. ", Fica = "Os originais no computador não são apagados.";
                if (quantos > 1)
                {
                    var todos = $"Todos os {quantos}";
                    var r = await Perguntar(new QuestionDialog("Remover qual arquivo?", $"Há {quantos} arquivos abertos. “{Path.GetFileName(arquivo)}” é o que está na tela. " + (_m.Paginas.Any(x => x.PorExportar) ? Perde : "") + Fica, todos, "Só este"));
                    if (r == null) return;
                    if (r == todos) arquivo = null;
                }
                else if (_m.Paginas.Any(x => x.PorExportar) && await Perguntar(new QuestionDialog("Remover arquivo?", $"“{Path.GetFileName(arquivo)}” sai do Utilo Docs. " + Perde + "O original no computador não é apagado.", "Remover")) == null) return;

                _recado.Fechar(); Suspensa.Fechar();
                if (arquivo == null || quantos == 1) _abre?.Cancel();
                foreach (var x in _m.Do(arquivo)) _linha.Esquecer(x);
                _m.RemoverArquivo(arquivo);
                if (_m.Paginas.Count == 0) Usar(Ferramenta.Nenhuma);
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        // ---------------- exportar ----------------

        static readonly (FormatoDeSaida F, string Nome, string Sub, string Glifo, Color Cor)[] Formatos =
        {
            (FormatoDeSaida.Pdf, "PDF pesquisável (.pdf)", "A imagem da página com o texto por baixo", "\uEA90", Color.FromRgb(0xE8, 0x5D, 0x54)),
            (FormatoDeSaida.Word, "Word (.docx)", "Texto e tabelas para editar", "\uE8A5", Color.FromRgb(0x4A, 0x8F, 0xE8)),
            (FormatoDeSaida.Excel, "Excel (.xlsx)", "Só as tabelas", "\uE80A", Color.FromRgb(0x3F, 0xA9, 0x6B)),
            (FormatoDeSaida.Csv, "CSV (.csv)", "Só as tabelas, com ponto e vírgula", "\uE80A", Color.FromRgb(0x8A, 0x9A, 0x5B)),
            (FormatoDeSaida.Png, "Imagem PNG (.png)", null, "\uEB9F", Color.FromRgb(0xA5, 0x7B, 0xE0)),
            (FormatoDeSaida.Jpg, "Imagem JPG (.jpg)", null, "\uEB9F", Color.FromRgb(0xE0, 0x9A, 0x4A)),
            (FormatoDeSaida.Texto, "Texto (.txt)", null, "\uE8D2", Color.FromRgb(0x8F, 0x9A, 0xA8)),
        };

        void MenuDeExportar(FrameworkElement botao)
        {
            if (_exporta != null) { _recado.Lembrar(); return; }
            Suspensa.Abrir(botao, 300, s =>
            {
                s.LetraNormal();
                if (_m.Paginas.Count > 1)
                {
                    var alcance = Peca.Partes<bool>("Alcance", 2, todas => { P.TodasAsPaginas = todas; UtiloDocsSettings.Touch(); }, (false, "Esta página", null), (true, "Todas as páginas", null));
                    alcance.Margin = new Thickness(0, 0, 0, Tokens.Respiro); Peca.Marcar(alcance, P.TodasAsPaginas);
                    s.Por(alcance);
                }
                foreach (var (f, nome, sub, glifo, cor) in Formatos)
                    s.Item(nome, false, () => Exportar(f), sub, Cores.Pintar(Kit.Glifo(glifo, 16), TextBlock.ForegroundProperty, cor));
            }, direita: true);
        }

        void ExportarDireto() { if (_exporta != null) _recado.Lembrar(); else Exportar(P.Formato); }

        async void Exportar(FormatoDeSaida f)
        {
            var paginas = (_m.Paginas.Count > 1 && P.TodasAsPaginas ? _m.Paginas : new[] { _m.Atual }).Where(p => p is { Erro: null }).ToList();
            if (paginas.Count == 0) { _recado.Dizer("Nenhuma página pôde ser aberta para exportar.", true); return; }
            int fora = _m.Paginas.Count > 1 && P.TodasAsPaginas ? _m.Paginas.Count - paginas.Count : 0;
            if (Destino(paginas, f) is not { } destino) return;

            var c = _exporta = new CancellationTokenSource();
            _recado.Andamento("Exportando " + (paginas.Count > 1 ? paginas.Count + " páginas" : Path.GetFileName(destino)), c.Cancel);
            var andou = new Progress<double>(x => { if (_exporta == c && !c.IsCancellationRequested) _recado.Andar(x); });
            try
            {
                var idioma = _ocr.Escolhido; var retratos = paginas.Select(p => p.Retrato).ToList();
                var feito = await Task.Run(() => ExportService.Exportar(paginas, f, destino, P, idioma, andou, c.Token));
                _exporta = null;
                // o OCR pode ter sido feito agora, para exportar
                foreach (var p in paginas) _m.Mexeram(p);
                for (int i = 0; i < paginas.Count; i++) if (paginas[i].PorExportar) paginas[i].Guardar(retratos[i]);
                bool semTexto = f == FormatoDeSaida.Pdf && idioma == null && paginas.Any(p => p.Leitura == null);
                _recado.Dizer((Directory.Exists(feito) ? $"{paginas.Count} imagens salvas em {Path.GetFileName(feito)}" : Path.GetFileName(feito) + " salvo") + (semTexto ? ", sem texto pesquisável" : "") + (fora > 0 ? fora == 1 ? " (1 página com erro ficou de fora)" : $" ({fora} páginas com erro ficaram de fora)" : ""), false, "Mostrar na pasta", () => Mostrar(feito));
            }
            catch (OperationCanceledException) { _exporta = null; _recado.Fechar(); }
            catch (ExportService.SemConteudo ex) { _recado.Dizer(ex.Message, true); }
            catch (Exception ex) { _recado.Dizer(Motivo(ex, destino), true); }
            finally { if (_exporta == c) _exporta = null; c.Dispose(); }
        }

        static string Motivo(Exception ex, string destino)
        {
            if (ex is ErroDeArquivo) return ex.Message;
            Falha.Registrar(ex);
            return ex switch
            {
                UnauthorizedAccessException => "Sem permissão para salvar nesta pasta, ou o arquivo está aberto em outro programa.",
                IOException { HResult: unchecked((int)0x80070020) or unchecked((int)0x80070021) } => Path.GetFileName(destino) + " está aberto em outro programa. Feche-o e tente de novo.",
                IOException { HResult: unchecked((int)0x80070070) or unchecked((int)0x80070027) } => "Não há espaço no disco para salvar.",
                IOException => "Não deu para salvar nesta pasta.",
                _ => "Não deu para exportar. O motivo ficou no registro do Utilo.",
            };
        }

        /// <summary>Onde salvar: um arquivo ou, para uma imagem por página, uma pasta. O aviso de trocar um que já existe é o do Windows.</summary>
        string Destino(List<Pagina> paginas, FormatoDeSaida f)
        {
            var primeira = paginas[0];
            var de = P.Pasta != null && Directory.Exists(P.Pasta) ? P.Pasta : Path.GetDirectoryName(primeira.Arquivo);
            if (ExportService.EhImagem(f) && paginas.Count > 1) return Pasta("Pasta para as " + paginas.Count + " imagens", de);
            var ext = ExportService.Extensao(f);
            var nome = Path.GetFileNameWithoutExtension(primeira.Arquivo) + (primeira.De > 1 && paginas.Count == 1 ? $" - página {primeira.Indice + 1}" : "");
            var d = new Microsoft.Win32.SaveFileDialog { Title = "Exportar", FileName = nome + (ext == Path.GetExtension(primeira.Arquivo).ToLowerInvariant() ? " - pronto" : ""), DefaultExt = ext, AddExtension = true, OverwritePrompt = true, Filter = ExportService.Nome(f) + "|*" + ext };
            if (Directory.Exists(de)) d.InitialDirectory = de;
            if (!Dialogo(d)) return null;
            // gravar por cima de um original aberto destruiria a foto de onde as outras páginas ainda saem
            if (_m.Paginas.Any(p => string.Equals(p.Arquivo, d.FileName, StringComparison.OrdinalIgnoreCase))) { _recado.Dizer("Este é o arquivo original que está aberto. Escolha outro nome.", true); return null; }
            return d.FileName;
        }

        static void Mostrar(string oque)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", Directory.Exists(oque) ? $"\"{oque}\"" : $"/select,\"{oque}\"") { UseShellExecute = false })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Falha.Registrar(ex); }
        }
    }
}
