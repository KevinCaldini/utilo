using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Fotos
{
    // Abrir, criar molduras, exportar, a IA e fechar.
    sealed partial class UtiloFotosView
    {
        /// <summary>O que está em andamento e demora: uma exportação ou um trabalho da IA, nunca os dois.</summary>
        CancellationTokenSource _abre, _ocupado; Composicao _exportada;

        static string Lista(IEnumerable<string> e) => string.Join(";", e.Select(x => "*" + x));
        void EscolherFotos()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = _m.Aberto ? "Adicionar fotos" : "Abrir fotos", Multiselect = true, Filter = $"Imagens|{Lista(ImageCodecs.Comuns.Concat(ImageCodecs.DoWindows).Concat(ImageCodecs.Raw))}|Todos os arquivos|*.*" }; if (Dialogo(d)) Abrir(d.FileNames);
        }
        string Pasta(string titulo, string de) { var d = new Microsoft.Win32.OpenFolderDialog { Title = titulo }; if (de != null && Directory.Exists(de)) d.InitialDirectory = de; return Dialogo(d) ? d.FolderName : null; }

        // ---------------- arrastar ----------------

        static string[] Arquivos(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
        protected override void OnDragOver(DragEventArgs e) { base.OnDragOver(e); bool sim = _dialogo == null && Arquivos(e)?.Any(ImageCodecs.Aceita) == true; e.Effects = sim ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; _canvas.Soltando(sim); }
        protected override void OnDragLeave(DragEventArgs e) { base.OnDragLeave(e); _canvas.Soltando(false); }
        protected override void OnDrop(DragEventArgs e) { base.OnDrop(e); _canvas.Soltando(false); e.Handled = true; if (_dialogo == null && Arquivos(e) is { } f) Dispatcher.BeginInvoke(() => { _j.Atual?.Activate(); Abrir(f); }); }      // o Explorador só é liberado depois daqui

        // ---------------- abrir ----------------

        /// <summary>Cada foto vira uma moldura. As que não abrem ficam de fora, com o motivo.</summary>
        async void Abrir(IReadOnlyList<string> caminhos)
        {
            if (_ocupado != null) { _recado.Lembrar(); return; } _abre?.Cancel(); var c = _abre = new CancellationTokenSource(); Suspensa.Fechar(); if (_configuracoes.Aberta) Gaveta(false); var fotos = _m.Fotos; var erros = new List<string>(); var boas = new List<ImageStore.Ficha>(); var lista = caminhos.Where(ImageCodecs.Aceita).ToList(); int fora = caminhos.Count - lista.Count;
            var espera = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; espera.Tick += (_, __) => { espera.Stop(); _recado.Andamento("Abrindo", c.Cancel); }; espera.Start();
            try
            {
                for (int i = 0; i < lista.Count; i++)
                {
                    var a = lista[i]; try { boas.Add(await Task.Run(() => fotos.Importar(a, c.Token), c.Token)); }
                    catch (ErroDeFoto ex) { if (ex.InnerException != null) Falha.Registrar(ex.InnerException); erros.Add(ex.Message); } catch (OutOfMemoryException ex) { Falha.Registrar(ex); erros.Add($"“{Path.GetFileName(a)}” é grande demais para a memória livre agora."); }
                    _recado.Andar((i + 1.0) / lista.Count);
                }
                espera.Stop(); c.Token.ThrowIfCancellationRequested(); if (fotos != _m.Fotos) return; _recado.Fechar(); if (_parada) return; _m.Entrar(boas);
                if (fora > 0) erros.Add(fora == caminhos.Count ? "O Utilo Fotos abre só imagens." : fora == 1 ? "1 arquivo de outro tipo ficou de fora." : fora + " arquivos de outros tipos ficaram de fora."); if (erros.Count > 0) _recado.Dizer(erros.Count == 1 ? erros[0] : $"{erros[0]} Mais {erros.Count - 1} não abriram.", true);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException) { _recado.Fechar(); }
            catch (Exception ex) { Falha.Registrar(ex); _recado.Dizer("Não deu para abrir. O motivo ficou no registro do Utilo.", true); }
            finally { espera.Stop(); if (_abre == c) _abre = null; c.Dispose(); }
        }

        /// <summary>Uma moldura que não é foto. Sem projeto aberto, ela começa um de 1920 x 1080.</summary>
        void Criar(TipoDeCamada t)
        {
            var tela = _m.Aberto ? _m.Atual.Tela : new Caixa(0, 0, 1920, 1080); double menor = Math.Min(tela.W, tela.H); var c = new Camada { Tipo = t, Nome = Montar.Nome(t) };
            c = t switch { TipoDeCamada.Cor => c with { Cor = "#FFFFFF" }, TipoDeCamada.Gradiente => c with { Gradiente = new Gradiente() }, TipoDeCamada.Moldura => c with { Borda = "#FFFFFF", Espessura = Math.Max(1, Math.Round(menor * 0.02)) }, _ => c };
            if (t == TipoDeCamada.Texto) { var l = new Letra { Corpo = Math.Max(8, Math.Round(menor * 0.08)), Raio = Math.Round(menor * 0.02) }; double w = Math.Round(tela.W * 0.7), h = TextLayout.Altura(l, w); c = c with { Letra = l, W = w, H = h, X = tela.X + Math.Round((tela.W - w) / 2), Y = tela.Y + Math.Round((tela.H - h) / 2) }; } _m.Por(c);
        }

        async void Automatico()
        {
            try
            {
                if (_m.FotoPrincipal is not { } c) { _recado.Dizer("Escolha uma foto.", true); return; } _m.Escolher(c.Id); var p = await _minis.Crua(c with { Ajustes = Ajustes.Nenhum, Mascaras = Serie<Mascara>.Vazia, Censuras = Serie<Censura>.Vazia, SemFundo = null }, 256); if (p == null || _m.Atual.De(c.Id) is not { } agora) return; _m.Mudar(agora, null, x => x with { Ajustes = AutoAdjust.De(p, x.Ajustes) });
            }
            catch (Exception ex) { Falha.Registrar(ex); _recado.Dizer("Não deu para medir esta foto.", true); }
        }

        async void ImportarLut()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Importar LUT", Filter = "LUT|*.cube" }; if (!Dialogo(d)) return; var a = d.FileName;
            try { var nome = await Task.Run(() => LutStore.Importar(a)); _gavetas.Filtros_.Listar(); _recado.Dizer($"“{nome}” está nos filtros.", false); } catch (ErroDeFoto ex) { _recado.Dizer(ex.Message, true); } catch (Exception ex) { Falha.Registrar(ex); _recado.Dizer("Não deu para ler este arquivo .cube.", true); }
        }

        // ---------------- IA ----------------

        /// <summary>O fundo da foto: com o recorte pronto, muda na hora; sem ele, a IA o faz antes.</summary>
        void Fundo(UsoDoFundo uso)
        {
            if (_ocupado != null) { _recado.Lembrar(); _gavetas.Situar(); return; } if (_m.FotoPrincipal is not { } c) { _gavetas.Situar(); return; } _m.Escolher(c.Id); if (_m.Mao != Mao.Mover) _m.Pegar(Mao.Mover); var mapa = _m.Recortada(c, Aparelho.Leve) ?? (uso == UsoDoFundo.Nenhum ? c.SemFundo : null);
            if (uso == UsoDoFundo.Nenhum || mapa != null) { _m.UsarFundo(c, mapa, uso); _gavetas.Situar(); } else Inteligencia(Modulo.Fundo, 1, uso);
        }
        async void FotoDeFundo()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Foto para o fundo", Filter = $"Imagens|{Lista(ImageCodecs.Comuns.Concat(ImageCodecs.DoWindows).Concat(ImageCodecs.Raw))}|Todos os arquivos|*.*" }; if (_m.NovoFundo(_m.FotoPrincipal) == null || !Dialogo(d)) return; var fotos = _m.Fotos; var a = d.FileName;
            try { var f = await Task.Run(() => fotos.Importar(a, default)); if (fotos == _m.Fotos && _m.FotoPrincipal is { } c) { _m.Escolher(c.Id); _m.FotoNoFundo(f); } }
            catch (ErroDeFoto ex) { if (ex.InnerException != null) Falha.Registrar(ex.InnerException); _recado.Dizer(ex.Message, true); } catch (Exception ex) { Falha.Registrar(ex); _recado.Dizer("Não deu para abrir esta foto.", true); }
        }

        async void Inteligencia(Modulo q, int fator, UsoDoFundo uso = UsoDoFundo.Remover)
        {
            if (_ocupado != null) { _recado.Lembrar(); return; } if (_m.FotoPrincipal is not { } c) return; var tracos = _m.Apagar; if (q == Modulo.Apagador && tracos.Count == 0) return;
            var fim = _ocupado = new CancellationTokenSource(); var fotos = _m.Fotos; _gavetas.IA.Ocupada = true; _gavetas.Situar(); _recado.Andamento(q switch { Modulo.Fundo => "Separando o fundo", Modulo.Apagador => "Apagando", _ => $"Ampliando {fator}x" }, fim.Cancel); var anda = new Progress<double>(x => { if (_ocupado == fim && !fim.IsCancellationRequested) _recado.Andar(x); });
            try
            {
                bool cpu; string mapa = null; ImageStore.Ficha foto = null;
                bool leve = Aparelho.Leve, pediuPreciso = !leve; if (q == Modulo.Fundo) { (mapa, cpu, leve) = await LocalAiService.Fundo(fotos, c.Imagem, leve, P.IA, anda, fim.Token); } else if (q == Modulo.Apagador) (foto, cpu) = await LocalAiService.Apagar(fotos, c.Imagem, tracos, P.IA, anda, fim.Token); else (foto, cpu) = await LocalAiService.Ampliar(fotos, c.Imagem, fator, P.IA, anda, fim.Token);
                _ocupado = null; if (fotos != _m.Fotos) return; string feito, acao = "Comparar"; Action faz = _canvas.Comparar;
                // a moldura pode ter mudado de lugar, de foto ou sumido enquanto a IA trabalhava
                if (_m.Atual.De(c.Id) is not { } agora || agora.Imagem != c.Imagem) { _m.Enxugar(); _recado.Dizer("A foto mudou enquanto a IA trabalhava, e o resultado foi descartado.", true); return; }
                switch (q)
                {
                    case Modulo.Fundo:
                        _m.Recortou(c.Imagem, leve, mapa); _m.Escolher(agora.Id); _m.UsarFundo(agora, mapa, uso); feito = uso switch { UsoDoFundo.Desfocar => "Fundo desfocado.", UsoDoFundo.Trocar => "Fundo trocado. Escolha a cor ou a foto na gaveta da IA.", _ => "Fundo removido." };
                        if (leve && pediuPreciso) feito += " Faltou memória para o modo preciso, e o leve fez o trabalho."; break;
                    case Modulo.Apagador: _m.MarcarApagar(Serie<Traco>.Vazia); _m.Mudar(agora, null, x => x with { Imagem = foto.Chave, Original = x.Original ?? x.Imagem }); feito = "Apagado."; break;
                    default:
                        var nova = agora with { Imagem = foto.Chave, Original = agora.Original ?? agora.Imagem }; bool toda = agora.Giro == 0 && UtiloFotosViewModel.Caixa(agora).Perto(_m.Atual.Tela, 1); var t = _m.Atual.Tela;
                        // a foto é o projeto: ele cresce junto, com tudo o que está em cima no lugar
                        if (toda && Math.Max(t.W, t.H) * fator <= 30000) { nova = nova with { X = t.X, Y = t.Y, W = t.W, H = t.H }; _m.Historico.Trocar(_m.Atual.Com(nova).Seguir(agora, nova).Escalar(fator)); var depois = _m.Atual; acao = "Desfazer"; faz = () => { if (_m.Atual.Equals(depois)) _m.Historico.Desfazer(null); }; feito = $"Foto ampliada para {foto.W} × {foto.H}."; } else { _m.Mudar(agora, null, x => x with { Imagem = foto.Chave, Original = x.Original ?? x.Imagem }); feito = $"Foto ampliada para {foto.W} × {foto.H}, no mesmo lugar do projeto."; } break;
                }
                _m.Enxugar(); _recado.Dizer(cpu ? feito + " A placa de vídeo não deu conta, e o processador fez o trabalho." : feito, false, acao, faz);
            }
            catch (Exception ex) when (ex is OperationCanceledException || fim.IsCancellationRequested) { _ocupado = null; _recado.Dizer("Cancelado. Nada mudou.", false); }
            catch (ErroDeFoto ex) { _ocupado = null; if (ex.InnerException != null) Falha.Registrar(ex.InnerException); _recado.Dizer(ex.Message, true); }
            catch (Exception ex) { _ocupado = null; _recado.Dizer(Motivo(ex, null), true); }
            finally { if (_ocupado == fim) _ocupado = null; fim.Dispose(); _gavetas.IA.Ocupada = false; _gavetas.Situar(); if (_parada) SoltarMemoria(); }
        }

        // ---------------- exportar ----------------

        string PastaInicial() => P.Pasta != null && Directory.Exists(P.Pasta) ? P.Pasta : _m.Atual.Camadas.Select(c => _m.Fotos.De(c.Imagem)?.Origem).FirstOrDefault(o => o != null) is { } a && Path.GetDirectoryName(a) is { } d && Directory.Exists(d) ? d : null;
        bool EhOriginal(string arquivo) => _m.Atual.Camadas.Any(c => string.Equals(_m.Fotos.De(c.Imagem)?.Origem, arquivo, StringComparison.OrdinalIgnoreCase));

        async void Exportar(bool? separadas) { try { await Sair(separadas); } catch (Exception ex) { Falha.Registrar(ex); } }

        /// <returns>Verdadeiro: os arquivos foram gravados.</returns>
        async Task<bool> Sair(bool? separadas)
        {
            if (!_m.Aberto || _dialogo != null) return false; if (_ocupado != null) { _recado.Lembrar(); return false; } if (_m.Mao == Mao.Recortar) _m.AplicarRecorte();
            var de = PastaInicial(); var d = new ExportDialog(_m, separadas ?? P.Separadas, de, x => Pasta("Pasta para as molduras", x)); if (await Perguntar(d) == null) return false; var p = d.Pedido; var c = _m.Atual; var fotos = _m.Fotos;
            if (P.Separadas) return await Exportar("molduras", a => PhotoExportService.Separadas(c, p, fotos, a.Item1, a.Item2), l => (l.Count == 1 ? "1 moldura exportada para " : l.Count + " molduras exportadas para ") + Path.GetFileName(Path.GetDirectoryName(l[0])), p.Pasta, c);
            string ext = ImageCodecs.Extensao(p.Formato), nome = PhotoExportService.NomeLimpo(c.Nome, "Foto"); if (de != null && File.Exists(Path.Combine(de, nome + ext))) nome += " - editada";      // a sugestão nunca é a própria original
            var s = new Microsoft.Win32.SaveFileDialog { Title = "Exportar imagem única", FileName = nome, DefaultExt = ext, AddExtension = true, OverwritePrompt = true, Filter = p.Formato switch { Formato.Png => "PNG|*.png", Formato.Webp => "WebP|*.webp", _ => "JPG|*.jpg;*.jpeg" } }; if (de != null) s.InitialDirectory = de; if (!Dialogo(s)) return false; var arquivo = s.FileName;
            if (EhOriginal(arquivo) && await Perguntar(InnerDialog.Cuidado("Substituir a foto original?", $"“{Path.GetFileName(arquivo)}” é a foto que você abriu. A versão de antes não fica guardada.", "Substituir")) == null) return false;
            return await Exportar(Path.GetFileName(arquivo), a => { PhotoExportService.Unica(c, p, arquivo, fotos, a.Item1, a.Item2); return new List<string> { arquivo }; }, l => Path.GetFileName(arquivo) + " exportada (" + Montar.Tamanho(new FileInfo(arquivo).Length) + ")", arquivo, c);
        }

        async Task<bool> Exportar(string oque, Func<(IProgress<double>, CancellationToken), List<string>> faz, Func<List<string>, string> feito, string destino, Composicao qual)
        {
            var c = _ocupado = new CancellationTokenSource(); _recado.Andamento("Exportando " + oque, c.Cancel); var anda = new Progress<double>(x => { if (_ocupado == c && !c.IsCancellationRequested) _recado.Andar(x); });
            try { var l = await Task.Run(() => faz((anda, c.Token))); _ocupado = null; _exportada = qual; _recado.Dizer(feito(l), false, "Mostrar na pasta", () => Mostrar(l[0])); return true; }
            catch (Exception ex) when (ex is OperationCanceledException || c.IsCancellationRequested) { _ocupado = null; _recado.Dizer("Exportação cancelada.", false); return false; }
            catch (ErroDeFoto ex) { _ocupado = null; _recado.Dizer(ex.Message, true); return false; }
            catch (Exception ex) { _ocupado = null; _recado.Dizer(Motivo(ex, destino), true); return false; }
            finally { if (_ocupado == c) _ocupado = null; c.Dispose(); if (_parada) SoltarMemoria(); }
        }

        static string Motivo(Exception ex, string destino)
        {
            Falha.Registrar(ex); return ex switch
            {
                UnauthorizedAccessException => "Sem permissão para gravar nesta pasta, ou o arquivo está aberto em outro programa.",
                IOException { HResult: unchecked((int)0x80070020) or unchecked((int)0x80070021) or unchecked((int)0x80070497) or unchecked((int)0x80070498) } => (destino == null ? "O arquivo" : Path.GetFileName(destino)) + " está aberto em outro programa. Feche-o e tente de novo.",
                IOException { HResult: unchecked((int)0x80070070) or unchecked((int)0x80070027) } => "Não há espaço no disco.", IOException => "Não deu para gravar nesta pasta.",
                OutOfMemoryException => "O projeto é grande demais para a memória livre agora. Feche outros programas ou diminua o tamanho.", _ => "Não deu para terminar. O motivo ficou no registro do Utilo.",
            };
        }

        static void Mostrar(string oque) { try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{oque}\"") { UseShellExecute = false })?.Dispose(); } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Falha.Registrar(ex); } }

        // ---------------- fechar ----------------

        void Concluir() { _abre?.Cancel(); _canvas.Editor.Desistir(); _exportada = null; _m.Fechar(); _minis.Limpar(); _gavetas.Filtros_.Soltar(); SoltarMemoria(); }

        /// <summary>Fecha o projeto e volta à tela de abrir. Só pergunta se algo foi editado.</summary>
        async void Remover()
        {
            try
            {
                if (!_m.Aberto || _dialogo != null) return; if (_ocupado != null) { _recado.Lembrar(); return; } if (_m.Sujo && await Perguntar(InnerDialog.Cuidado("Remover arquivo?", "As molduras, as versões e as edições deste projeto serão perdidas. As fotos no computador não serão apagadas.", "Remover")) == null) return; _recado.Fechar(); Concluir(); _canvas.Focus();
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        /// <summary>O X da janela. Com edições que ainda não foram exportadas, pergunta antes; depois o projeto é solto e nada fica na memória.</summary>
        public async void FecharJanela()
        {
            try
            {
                if (_dialogo != null) return; if (_ocupado != null) { _recado.Lembrar(); return; }
                if (_m.Sujo && !_m.Atual.Equals(_exportada)) { var r = await Perguntar(InnerDialog.Pergunta("Exportar antes de fechar?", $"“{_m.Atual.Nome}” tem edições que ainda não foram exportadas.", "Cancelar", "Descartar", "Exportar")); if (r == null || r == "Exportar" && !await Sair(null)) return; }
                _recado.Fechar(); _j.Fechar(); if (_m.Aberto) Concluir();
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }
    }
}
