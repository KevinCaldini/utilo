using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SharpGen.Runtime;

namespace Utilo.Addons.Record
{
    /// <summary>
    /// O laço do motor. Uma linha só desenha, decide os tempos e guarda o estado; os pedidos da tela entram na fila dela e são feitos entre um quadro e
    /// outro. Sem prévia, gravação ou replay, ela solta tudo e dorme até o próximo pedido: não há timer nem laço rodando.
    /// </summary>
    sealed class Gravador : IDisposable
    {
        readonly ConcurrentQueue<Action> _pedidos = new();
        readonly AutoResetEvent _acorda = new(false);
        readonly string _pasta; readonly Painel _painel; readonly Aparelhos _ap = new();
        readonly IntPtr _timer;
        Ajustes _a = new Ajustes().Conferir();
        Gpu _g; Compositor _comp; Tela _tela; string _telaDe, _gpuDe; double _telaDeNovo;
        FonteDeSom _mic, _som;
        Sessao _s; Maquina _maq; Task _sonda;
        bool _previa, _replay, _gravar, _sair, _foto, _avisouPerda; string _semFonte; int _pw = 1280, _ph = 720;
        double _t0 = Relogio.Segundos, _ultimaPrevia, _umSegundo; long _n; int _quadros; long _perdidosAntes;
        string _motivo; int _embalando;

        public Gravador(string mural, string pasta)
        {
            _pasta = pasta; _painel = new Painel(mural);
            _timer = CreateWaitableTimerEx(IntPtr.Zero, null, 2, 0x1F0003); if (_timer == IntPtr.Zero) _timer = CreateWaitableTimerEx(IntPtr.Zero, null, 0, 0x1F0003);
        }

        // ---------------- pedidos (de qualquer linha) ----------------

        void Pedir(Action a) { _pedidos.Enqueue(a); _acorda.Set(); }

        public void Ajustar(Ajustes a) => Pedir(() =>
        {
            a.Conferir(); var antes = _a; _a = a;
            if (_comp != null && antes.CenaAtual != a.CenaAtual) _comp.Trocar(a, a.Cenas.FirstOrDefault(c => c.Id == antes.CenaAtual), Relogio.Segundos);
            if (_replay && _s?.Replay != null && antes.ReplaySeg != a.ReplaySeg) { AcabarReplay(); LigarReplay(true); }
        });
        public void Previa(bool sim, int w, int h) => Pedir(() => { _previa = sim; if (w > 0) (_pw, _ph) = (w, h); if (!sim) _painel.Soltar(); });
        public void Gravar() => Pedir(() => { if (_s?.Atual == null) { _gravar = true; _motivo = null; } });
        public void Parar() => Pedir(() => Acabar(null));
        public void Pausar(bool sim) => Pedir(() =>
        {
            if (_s?.Atual == null || _s.Pausada == sim) return;
            _s.Pausada = sim; if (sim) _s.Atual.Pausar(_s.Proximo); else { _s.PedirChave = true; _s.Atual.Continuar(_s.Proximo); }
            Estado();
        });
        public void LigarReplay(bool sim) => Pedir(() => { _replay = sim; if (!sim) AcabarReplay(); else if (_a.ReplaySeg == 0) _a.ReplaySeg = 60; Estado(); });
        public void SalvarReplay() => Pedir(() =>
        {
            if (_s?.Replay == null) { Fala.Aviso("O replay está desligado."); return; }
            var c = Nomes.Novo(_a, ".mkv", "Replay");
            if (!_s.Replay.Salvar(c, x => Pronto(x, null, "replay", x.Segundos, x.Bytes))) Fala.Aviso("O replay ainda não tem nada guardado. Espere alguns segundos.");
        });
        public void Fotografar() => Pedir(() => _foto = true);
        public void Testar() => Pedir(() => { _maq = null; _sonda = null; Sondar(true); });
        public void Listar() => _ap.Ja();
        public void Recuperar(string mkv) => Task.Run(() => { if (File.Exists(mkv)) { var m = Embalar.ParaMp4(mkv); Fala.Dizer(new { e = "arquivo", tipo = "recuperada", caminho = m ?? mkv, motivo = "" }); } });
        public void Sair() => Pedir(() => _sair = true);

        // ---------------- o laço ----------------

        public void Rodar()
        {
            int falhas = 0;
            while (true)
            {
                try
                {
                    Laco();
                    return;
                }
                catch (Exception ex) when (ex is SharpGenException or FfErro or COMException)
                {
                    // driver trocado, placa em falha ou área de trabalho remota: fecha a gravação inteira e começa de novo com uma placa nova
                    Fala.Falha("motor", ex); bool gravava = _s?.Atual != null; if (gravava) _motivo = "placa";
                    try { AcabarSessao(); } catch (Exception e) when (e is SharpGenException or FfErro or COMException) { Fala.Falha("fechar a sessão", e); _s = null; }
                    SoltarPlaca();
                    if (gravava) Fala.Aviso("A placa de vídeo parou de responder. O que já estava gravado foi salvo.");
                    if (++falhas > 5) { Fala.Dizer(new { e = "erro", texto = "A captura não funcionou neste PC. Veja se o driver da placa de vídeo está em dia." }); _previa = _gravar = _replay = false; falhas = 0; }
                    Estado(); Thread.Sleep(300);
                }
            }
        }

        void Laco()
        {
            while (true)
            {
                while (_pedidos.TryDequeue(out var a)) a();
                if (_sair) { Acabar(null); AcabarReplay(); AcabarSessao(); SoltarPlaca(); Audio(false); return; }
                if (!_previa && !_gravar && !_replay && _s == null && !_foto) { Dormir(); _acorda.WaitOne(); continue; }
                _ap.Acordar(true);
                Fonte(); Audio(true);
                if (_maq == null) Sondar(false);
                else if (_s == null && (_gravar || _replay)) Comecar();
                else if (_gravar && _s is { Atual: null }) Abrir();
                if (_s != null && _replay && _s.Replay == null) _s.Por(() => { _s.Replay = new Replay(_s.Fluxos, _s.Plano.Fps, _a.ReplaySeg, _maq.RamGB); _s.PedirChave = true; });
                if (Esperar()) continue;
                Quadro();
            }
        }

        /// <summary>Dorme até a hora do próximo quadro. Verdadeiro: chegou um pedido antes.</summary>
        bool Esperar()
        {
            double alvo = _s != null ? _s.T0 + _s.Proximo / (double)_s.Plano.Fps : _t0 + _n / 30.0, falta = alvo - Relogio.Segundos;
            if (falta <= 0.0002) return false;
            if (_timer == IntPtr.Zero) return _acorda.WaitOne((int)Math.Ceiling(falta * 1000));
            long quando = -(long)(falta * 1e7); SetWaitableTimer(_timer, in quando, 0, IntPtr.Zero, IntPtr.Zero, false);
            return WaitForMultipleObjects(2, new[] { _acorda.SafeWaitHandle.DangerousGetHandle(), _timer }, false, 1000) == 0;
        }

        void Quadro()
        {
            double agora = Relogio.Segundos; int vezes = 1; long este = 0;
            if (_s != null)
            {
                este = _s.Proximo; int fps = _s.Plano.Fps; long atras = Math.Max(0, (long)Math.Floor((agora - _s.T0) * fps) - este);
                if (atras > fps / 2) { este += atras; _s.PedirChave = true; }       // o PC dormiu
                else if (atras > 0) { if (_s.Video.Apertado) { _s.Perdidos += atras; este += atras; } else { vezes = (int)atras + 1; _s.Repetidos += atras; } }
                _s.Proximo = este + vezes;
            }
            else { _n++; if ((agora - _t0) * 30 - _n > 2) { _t0 = agora; _n = 1; } }

            _tela?.Atualizar();
            if (_tela is { Perdida: true }) Perdeu();
            var plano = _s?.Plano; int w, h;
            if (plano != null) (w, h) = (plano.Largura, plano.Altura);
            else
            {
                var p = Plano.Fazer(_a, _maq ?? new Maquina { Nucleos = 8, RamGB = 8 }, _tela?.W ?? 1920, _tela?.H ?? 1080);
                // só a prévia: a mesma imagem, em tamanho menor
                double k = _foto ? 1 : Math.Min(1, 720.0 / Math.Min(p.Largura, p.Altura)); (w, h) = ((int)(p.Largura * k) & ~1, (int)(p.Altura * k) & ~1);
            }
            _comp.Tamanho(w, h);
            _comp.Desenhar(_a, _tela, agora, _ap.Lido ? _ap.Cameras : null);

            if (_s != null)
            {
                if (_s.Video.Morreu) { _motivo = "codificador"; Fala.Aviso("O codificador de vídeo parou. O que já estava gravado foi salvo."); AcabarSessao(); Testar(); _replay = false; Estado(); return; }
                bool precisa = _s.Replay != null || _s.Atual != null && !_s.Pausada;
                if (precisa && _s.Video.Cheio) _s.Perdidos += vezes;
                else if (precisa) { _s.Video.Por(_comp.Imagem, este, _s.PedirChave, vezes); _s.PedirChave = false; }
                Vigiar();
            }
            if (_foto) { _foto = false; TirarFoto(); }
            if (_previa && agora - _ultimaPrevia > 1 / 32.0)
            {
                _ultimaPrevia = agora; _painel.Mostrar(_g, _comp.Imagem, _pw, _ph);
                _painel.Num(Mural.NivelMic, _mic?.Pico ?? 0); _painel.Num(Mural.NivelSaida, _som?.Pico ?? 0);
                _painel.Num(Mural.FonteW, _tela?.W ?? 0); _painel.Num(Mural.FonteH, _tela?.H ?? 0); _painel.Num(Mural.TemCam, _comp.TemCam ? 1 : 0);
                if (_s?.Atual is { } arq) _painel.Num(Mural.Tempo, _s.SegundosAntes + arq.Segundos);
            }
            _quadros += vezes;
            if (agora - _umSegundo >= 1) UmSegundo(agora);
        }

        TimeSpan _cpuAntes; double _fpsMedido;
        void UmSegundo(double agora)
        {
            double dt = agora - _umSegundo; _umSegundo = agora; _fpsMedido = _quadros / dt; _quadros = 0;
            using var p = Process.GetCurrentProcess(); var cpu = p.TotalProcessorTime;
            _painel.Num(Mural.Cpu, (float)((cpu - _cpuAntes).TotalSeconds / dt / Environment.ProcessorCount * 100)); _cpuAntes = cpu;
            _painel.Num(Mural.RamMB, (float)(p.PrivateMemorySize64 / 1048576.0)); _painel.Num(Mural.Fps, (float)_fpsMedido);
            _painel.Num(Mural.Bytes, _s == null ? 0L : _s.BytesAntes + (_s.Atual?.Bytes ?? 0)); _painel.Num(Mural.Perdidos, (int)(_s?.Perdidos ?? 0));
            _painel.Num(Mural.ReplaySeg, (int)(_s?.Replay?.Segundos ?? 0)); _painel.Num(Mural.ReplayMB, (int)((_s?.Replay?.Bytes ?? 0) >> 20));
            if (_s?.Atual == null) return;
            if (!_avisouPerda && _s.Perdidos - _perdidosAntes > _s.Plano.Fps / 4) { _avisouPerda = true; Fala.Aviso("O PC não está dando conta desta qualidade e alguns quadros foram pulados. Experimente a qualidade Leve."); }
            _perdidosAntes = _s.Perdidos;
        }

        // ---------------- fonte e som ----------------

        void Fonte()
        {
            // trocar de placa no meio de uma gravação derrubaria o codificador: a nova tela entra pela placa que já está em uso
            if (_g == null)
            {
                _gpuDe = _a.Fonte == "teste" ? null : Tela.MonitorDe(_a); _g = new Gpu(_gpuDe); _comp = new Compositor(_g); _telaDe = null;
                Fala.Registro("placa: " + _g.Nome + (_g.PeloProcessador ? " (pelo processador)" : ""));
            }
            var quer = _a.Fonte switch { "janela" => "j" + _a.Janela, "regiao" => $"r{_a.RX},{_a.RY},{_a.RW},{_a.RH}", _ => _a.Fonte + _a.Monitor } + _a.Metodo + _a.Cursor;
            if (quer == _telaDe && (_tela != null || Relogio.Segundos < _telaDeNovo)) return;
            if (_s == null && quer != _telaDe && _telaDe != null && _a.Fonte != "teste" && Tela.MonitorDe(_a) is { } m && m != _gpuDe) { SoltarPlaca(); Fonte(); return; }
            _telaDe = quer; _tela?.Dispose(); _tela = null; _telaDeNovo = Relogio.Segundos + 2;
            if (_a.Fonte == "janela" && _a.Janela == 0) { SemFonte("Escolha a janela que quer gravar."); return; }
            try { _tela = Tela.Abrir(_g, _a); _semFonte = null; Fala.Dizer(new { e = "fonte", texto = "", metodo = _tela.Metodo }); }
            catch (Exception ex) when (ex is SharpGenException or COMException or ArgumentException or NotSupportedException)
            {
                Fala.Falha("abrir a fonte", ex); SemFonte(_a.Fonte == "janela" ? "A janela escolhida não está mais aberta." : "O Windows não deixou capturar esta tela. O Utilo Record tenta de novo sozinho.");
            }
        }

        void SemFonte(string texto) { if (_semFonte == texto) return; _semFonte = texto; Fala.Dizer(new { e = "fonte", texto, metodo = "" }); }

        void Perdeu()
        {
            _tela.Dispose(); _tela = null;
            if (_a.Fonte != "janela") { _telaDe = null; return; }        // o monitor saiu: abre o que houver
            SemFonte("A janela foi fechada.");
            if (_s?.Atual != null) { _motivo = "janela"; Acabar("A janela gravada foi fechada. A gravação foi salva."); }
        }

        void Audio(bool ligado)
        {
            bool mic = ligado && _a.Mic != "" && (_s != null || !_ap.Bluetooth(_a.Mic)) && _ap.Lido, som = ligado && _a.Saida != "";
            Uma(ref _mic, mic, _a.Mic, false); Uma(ref _som, som, _a.Saida, true);
            if (_mic != null) { _mic.Ganho = _a.MicMudo ? 0 : (float)Math.Pow(10, _a.GanhoMic / 20); _mic.Porta = _a.Porta <= -80 ? 0 : (float)Math.Pow(10, _a.Porta / 20); }
            if (_som != null) _som.Ganho = _a.SaidaMuda ? 0 : (float)Math.Pow(10, _a.GanhoSaida / 20);
        }

        static void Uma(ref FonteDeSom f, bool quer, string id, bool saida)
        {
            if (f != null && (!quer || f.Id != id)) { f.Dispose(); f = null; }
            if (f == null && quer) f = new FonteDeSom(id, saida);
        }

        // ---------------- sessão ----------------

        void Sondar(bool denovo)
        {
            if (_sonda != null) return;
            _sonda = Task.Run(() =>
            {
                try
                {
                    using var g = new Gpu(_a.Fonte == "teste" ? null : Tela.MonitorDe(_a)); var m = Sonda.Fazer(Path.Combine(_pasta, "codificadores.json"), g, denovo);
                    Fala.Dizer(new { e = "maquina", maquina = m }); Pedir(() => _maq = m);
                }
                catch (Exception ex) { Fala.Falha("teste dos codificadores", ex); Pedir(() => _maq = new Maquina { Nucleos = Environment.ProcessorCount, RamGB = 8 }); }
            });
        }

        void Comecar()
        {
            if (_tela == null || _tela.Imagem == null) { if (_a.Fonte != "janela" || _tela != null) return; _gravar = _replay = false; Fala.Dizer(new { e = "erro", texto = "Escolha a janela que quer gravar." }); Estado(); return; }
            var plano = Plano.Fazer(_a, _maq, _tela.W, _tela.H);
            var tentar = new List<Testado>(); if (plano.Com != null) tentar.Add(plano.Com); tentar.AddRange(_maq.Codificadores.Where(c => c != plano.Com).OrderBy(c => c.Codec == plano.Com?.Codec ? 0 : c.Codec == "h264" ? 1 : 2));
            foreach (var com in tentar)
                try
                {
                    _s = new Sessao(_g, plano with { Com = com }, _a.Trilhas, _a.KbpsAudio, () => _mic, () => _som);
                    if (com != plano.Com) Fala.Aviso($"{Maquina.NomeDa(plano.Com.Marca)} não abriu agora. A gravação usa {Maquina.NomeDa(com.Marca)} ({Maquina.NomeDoCodec(com.Codec)}).");
                    break;
                }
                catch (Exception ex) when (ex is FfErro or NotSupportedException or SharpGenException) { Fala.Falha("abrir " + com.Nome, ex); }
            if (_s == null) { _gravar = _replay = false; Fala.Dizer(new { e = "erro", texto = "Nenhum codificador de vídeo abriu neste PC. Veja se o driver da placa de vídeo está em dia." }); Estado(); return; }
            Fala.Registro($"sessão: {_s.Plano.Largura}x{_s.Plano.Altura} {_s.Plano.Fps} fps {_s.Plano.Com.Nome}{(_s.Plano.Com.NaPlaca ? " direto" : "")} {_s.Plano.Kbps} kbps, {_tela.Metodo}, trilhas {_s.Som.Trilhas}");
            _avisouPerda = false; _perdidosAntes = 0;
        }

        void Abrir()
        {
            _gravar = false;
            var c = Nomes.Novo(_a, ".mkv");
            if (Arquivo.Livre(c) < 1L << 30) { Fala.Dizer(new { e = "erro", texto = "Falta espaço no disco: a gravação precisa de pelo menos 1 GB livre." }); if (!_replay) AcabarSessao(); Estado(); return; }
            try { Directory.CreateDirectory(Path.GetDirectoryName(c)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Fala.Falha("pasta", ex); Fala.Dizer(new { e = "erro", texto = "Não foi possível usar a pasta das gravações. Escolha outra em Saída & Atalhos." }); if (!_replay) AcabarSessao(); Estado(); return; }
            _s.Parte = 1; _s.SegundosAntes = 0; _s.BytesAntes = 0; _s.Perdidos = 0; _perdidosAntes = 0; _s.Pausada = false; _base = c;
            NovoArquivo(c); Estado();
        }

        string _base;
        void NovoArquivo(string c)
        {
            var s = _s; int parte = s.Parte;
            s.Abrir(c, x => { s.Largar(x); var m = _motivo; Pronto(x, m, "gravacao", x.Segundos, x.Bytes); });
            Fala.Dizer(new { e = "comecou", caminho = c, parte });
        }

        /// <summary>Um arquivo fechou. A embalagem em MP4 é feita noutra linha: a pessoa já pode gravar de novo.</summary>
        void Pronto(Arquivo x, string motivo, string tipo, double seg, long bytes)
        {
            Interlocked.Increment(ref _embalando); bool mp4 = _a.Arquivo == "mp4";
            new Thread(() =>
            {
                try
                {
                    if (!File.Exists(x.Mkv) || seg <= 0) { try { if (File.Exists(x.Mkv)) File.Delete(x.Mkv); } catch (IOException ex) { Fala.Falha("apagar gravação vazia", ex); } Fala.Dizer(new { e = "arquivo", tipo, caminho = "", seg = 0, bytes = 0, motivo = x.Erro ?? "vazia" }); return; }
                    var final = mp4 ? Embalar.ParaMp4(x.Mkv) ?? x.Mkv : x.Mkv;
                    Fala.Dizer(new { e = "arquivo", tipo, caminho = final, seg = Math.Round(seg, 2), bytes, motivo = motivo ?? x.Parou ?? "" });
                }
                catch (Exception ex) { Fala.Falha("fechar o arquivo", ex); Fala.Dizer(new { e = "arquivo", tipo, caminho = x.Mkv, seg, bytes, motivo = "" }); }
                finally { Interlocked.Decrement(ref _embalando); }
            }) { IsBackground = false, Name = "embalar", Priority = ThreadPriority.BelowNormal }.Start();
        }

        /// <summary>Divisão do arquivo, disco cheio e erros de escrita.</summary>
        void Vigiar()
        {
            var a = _s.Atual; if (a == null) return;
            if (a.Parou is { } por)
            {
                _motivo = por;
                Acabar(por switch { "disco" => "O disco está quase cheio. A gravação foi parada e salva.", "lento" => "O disco não acompanhou a gravação. O que já estava gravado foi salvo.", _ => "Não deu para continuar escrevendo o arquivo. O que já estava gravado foi salvo." });
                return;
            }
            if (_s.Pausada) return;
            if (_a.DividirMB > 0 && a.Bytes >= (long)_a.DividirMB << 20 || _a.DividirMin > 0 && a.Segundos >= _a.DividirMin * 60)
            {
                _s.SegundosAntes += a.Segundos; _s.BytesAntes += a.Bytes; _s.Parte++;
                _s.Fechar(); NovoArquivo(Nomes.Livre(Path.Combine(Path.GetDirectoryName(_base), Path.GetFileNameWithoutExtension(_base) + " - parte " + _s.Parte + ".mkv")));
            }
        }

        void Acabar(string aviso)
        {
            _gravar = false; if (_s?.Atual == null) return;
            if (aviso != null) Fala.Aviso(aviso);
            _s.Fechar(); if (!_replay) AcabarSessao();
            Estado();
        }

        void AcabarReplay() { _replay = false; if (_s == null) return; _s.Por(() => { _s.Replay?.Dispose(); _s.Replay = null; }); if (_s.Atual == null && !_gravar) AcabarSessao(); }

        void AcabarSessao() { var s = _s; if (s == null) return; Fala.Registro($"sessão: {s.Proximo} quadros, {s.Repetidos} repetidos por atraso, {s.Perdidos} pulados"); try { s.Dispose(); } finally { _s = null; _t0 = Relogio.Segundos; _n = 0; } }

        void Estado() => Fala.Dizer(new { e = "estado", estado = _s?.Atual == null ? "parado" : _s.Pausada ? "pausado" : "gravando", replay = _replay, plano = _s?.Plano.Resumo ?? "" });

        void TirarFoto()
        {
            var im = _comp.Imagem; var b = Foto.Trazer(_g, im); int w = im.W, h = im.H; var c = Nomes.Novo(_a, ".png", "Captura");
            Task.Run(() =>
            {
                try { Foto.Gravar(b, w, h, c); Fala.Dizer(new { e = "foto", caminho = c }); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FfErro) { Fala.Falha("foto", ex); Fala.Dizer(new { e = "erro", texto = "Não foi possível salvar a foto. Veja a pasta das gravações." }); }
            });
        }

        // ---------------- soltar tudo ----------------

        void Dormir()
        {
            _ap.Acordar(false); Audio(false); SoltarPlaca(); _painel.Soltar();
            for (int i = 0; i < 2; i++) { GC.Collect(2, GCCollectionMode.Aggressive, true, true); GC.WaitForPendingFinalizers(); }
        }

        void SoltarPlaca()
        {
            _painel.Soltar(); _tela?.Dispose(); _tela = null; _telaDe = null; _comp?.Dispose(); _comp = null; _g?.Dispose(); _g = null; _semFonte = null;
        }

        public void Dispose() { _ap.Dispose(); _painel.Dispose(); if (_timer != IntPtr.Zero) CloseHandle(_timer); }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerEx(IntPtr a, string n, uint f, uint acesso);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h, in long quando, int periodo, IntPtr f, IntPtr p, bool acordar);
        [DllImport("kernel32.dll")] static extern uint WaitForMultipleObjects(uint n, IntPtr[] h, bool todos, uint ms);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    }
}
