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
        Gpu _g; Compositor _comp; readonly FontesDasCenas _fontes = new(); string _fonteDe; (int W, int H) _medida; double _medidaEm = -9;
        FonteDeSom _mic, _som;
        Sessao _s; Maquina _maq; Task _sonda;
        bool _previa, _replay, _gravar, _sair, _foto, _avisouPerda; string _semFonte, _metodo; int _pw = 1280, _ph = 720; bool _placa, _chegou; double _ritmo = 60;
        double _t0 = Relogio.Segundos, _ultimaPrevia, _umSegundo, _mexidaAte; long _n; int _quadros; long _perdidosAntes;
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
            a.Conferir(); var antes = _a; _a = a; Mexida();
            if (_comp != null && antes.CenaAtual != a.CenaAtual) _comp.Trocar(a, a.Cenas.FirstOrDefault(c => c.Id == antes.CenaAtual), Relogio.Segundos);
            if (_replay && _s?.Replay != null && antes.ReplaySeg != a.ReplaySeg) { AcabarReplay(); LigarReplay(true); }
        });
        /// <summary>Mostra a entrada da cena de agora, vinda de outra, sem trocar nada do que está escolhido.</summary>
        public void Ensaiar(string de) => Pedir(() => { if (_comp != null && _a.Cenas.FirstOrDefault(c => c.Id == de) is { } c) _comp.Trocar(_a, c, Relogio.Segundos); });
        public void Previa(bool sim, int w, int h, int hz, bool placa) => Pedir(() =>
        {
            _previa = sim; _placa = placa; if (w > 0) (_pw, _ph) = (w, h);
            // um número inteiro de atualizações do monitor por imagem (165 Hz: 82,5 por segundo; 144: 72; 60 e 120: 60): numa conta quebrada, umas imagens ficariam mais tempo que outras
            if (hz >= 24) _ritmo = hz / (double)Math.Max(1, (hz + 2) / 60);
            Mexida(); if (!sim) _painel.Soltar();
        });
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

        /// <summary>Algo foi escolhido: a prévia desenha mesmo que a tela gravada esteja parada.</summary>
        void Mexida() => _mexidaAte = Relogio.Segundos + 0.4;

        // ---------------- o laço ----------------

        /// <summary>Quantas vezes por segundo a prévia olha se há algo novo, sem gravação: metade quando quem desenha é o processador.</summary>
        double Livre => _g is { PeloProcessador: true } ? 30 : _ritmo;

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
            bool livre = _s == null; double alvo = livre ? _t0 + _n / Livre : _s.T0 + _s.Proximo / (double)_s.Plano.Fps;
            while (true)
            {
                double agora = Relogio.Segundos, falta = alvo - agora;
                // só com a prévia, quem dá o ritmo é a própria captura: a imagem que chega é desenhada já, e não na batida seguinte. Com um relógio à parte, umas imagens apareciam
                // duas vezes e outras nenhuma, e a janela arrastada pulava
                if (livre && _chegou)
                {
                    falta = Math.Min(falta, _ultimaPrevia + (_g is { PeloProcessador: true } ? 0.95 : 0.55) / Livre - agora);
                    if (falta <= 0.0002) { _t0 = agora + 0.25 / Livre; _n = 0; }
                }
                if (falta <= 0.0002) return false;
                // a prévia pedida à placa fica pronta em um ou dois milésimos: é entregue assim que dá, em vez de esperar a volta seguinte
                bool espia = !_painel.Entregar(_g); if (espia) falta = Math.Min(falta, 0.001);
                if (_timer == IntPtr.Zero) { if (_acorda.WaitOne((int)Math.Ceiling(falta * 1000))) return true; continue; }
                long quando = -(long)(falta * 1e7); SetWaitableTimer(_timer, in quando, 0, IntPtr.Zero, IntPtr.Zero, false);
                _alcas[0] = _acorda.SafeWaitHandle.DangerousGetHandle(); _alcas[1] = _timer; _alcas[2] = Tela.Nova.SafeWaitHandle.DangerousGetHandle();
                switch (WaitForMultipleObjects(livre && !_chegou ? 3u : 2u, _alcas, false, 1000)) { case 0: return true; case 2: _chegou = true; break; }
            }
        }

        readonly IntPtr[] _alcas = new IntPtr[3];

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
            else { _n++; if ((agora - _t0) * Livre - _n > 2) { _t0 = agora; _n = 1; } }

            _chegou = false; if (_fontes.Atualizar()) Fechou();
            bool mudou = _comp.Andar(_a, _fontes, agora, _ap.Lido ? _ap.Cameras : null) || _fontes.Mudou || agora < _mexidaAte;
            var plano = _s?.Plano; int w, h; _comp.ParaVer = plano == null && !_foto; bool placa = _placa && !_g.PeloProcessador;
            if (plano != null) (w, h) = (plano.Largura, plano.Altura);
            else
            {
                var (fw, fh) = Medida(agora); var p = Plano.Fazer(_a, _maq ?? new Maquina { Nucleos = 8, RamGB = 8 }, fw, fh);
                // só a prévia: a mesma imagem, já montada no tamanho exato em que aparece na tela
                (w, h) = _foto ? (p.Largura, p.Altura) : Mural.Caber(p.Largura, p.Altura, _pw, _ph, placa);
            }
            mudou |= _comp.Sinalizar(!_a.IconeDeGravador ? Sinal.Nenhum : _s?.Atual == null ? Sinal.Pronto : _s.Pausada ? Sinal.Pausado : Sinal.Gravando, agora);
            // nada se mexeu e ninguém grava: a imagem que já está na tela é esta mesma
            if (_s == null && !_foto && !mudou && w == _comp.W && h == _comp.H && agora - _ultimaPrevia < 0.5) { Medidores(); if (agora - _umSegundo >= 1) UmSegundo(agora); return; }
            if (_s != null && _comp.CamSaiu) _s.PedirChave = true;
            _comp.Tamanho(w, h);
            _comp.Desenhar(_a, _fontes, agora);
            // a prévia leva a imagem antes do ícone do vídeo e põe o dela por cima. Gravando a 120, um quadro sim e outro não: ninguém vê mais que isso
            if (_previa && (_s == null || agora - _ultimaPrevia > 0.75 / Livre))
            {
                _ultimaPrevia = agora; var (vw, vh) = !_comp.ParaVer ? Mural.Caber(w, h, _pw, _ph, placa) : (w, h);
                _painel.Pedir(_g, _comp, vw, vh, placa, agora);
            }
            _comp.SinalDoVideo();

            if (_s != null)
            {
                if (_s.Video.Morreu) { _motivo = "codificador"; Fala.Aviso("O codificador de vídeo parou. O que já estava gravado foi salvo."); AcabarSessao(); Testar(); _replay = false; Estado(); return; }
                bool precisa = _s.Replay != null || _s.Atual != null && !_s.Pausada;
                if (precisa && _s.Video.Cheio) _s.Perdidos += vezes;
                else if (precisa) { _s.Video.Por(_comp.Imagem, este, _s.PedirChave, vezes); _s.PedirChave = false; }
                Vigiar();
            }
            if (_foto) { _foto = false; TirarFoto(); }
            Medidores();
            _quadros += vezes;
            if (agora - _umSegundo >= 1) UmSegundo(agora);
        }

        void Medidores()
        {
            if (!_previa) return;
            var t = _fontes.De(_a, _a.Atual);
            _painel.Num(Mural.NivelMic, _mic?.Pico ?? 0); _painel.Num(Mural.NivelSaida, _som?.Pico ?? 0);
            _painel.Num(Mural.FonteW, _medida.W); _painel.Num(Mural.FonteH, _medida.H); _painel.Num(Mural.TelaW, t?.W ?? 0); _painel.Num(Mural.TelaH, t?.H ?? 0); _painel.Num(Mural.TemCam, _comp.TemCam ? 1 : 0); _painel.Num(Mural.CamW, _comp.TamanhoDaCam.W); _painel.Num(Mural.CamH, _comp.TamanhoDaCam.H);
            if (_s?.Atual is { } arq) _painel.Num(Mural.Tempo, _s.SegundosAntes + arq.Segundos);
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
            var cena = _a.Atual; double agora = Relogio.Segundos;
            if (_g == null)
            {
                _g = new Gpu(Tela.MonitorDe(cena.Fonte)); _comp = new Compositor(_g); _fonteDe = cena.Fonte.Chave(); Mexida();
                Fala.Registro("placa: " + _g.Nome + (_g.PeloProcessador ? " (pelo processador)" : ""));
            }
            // a tela escolhida está ligada em outra placa: melhor desenhar por ela, para a imagem não ir e voltar. Nunca gravando, nem com a webcam no ar, que
            // cairia junto
            else if (_s == null && !_a.WebcamLigada && cena.Tela && cena.Fonte.Chave() is var de && de != _fonteDe)
            {
                _fonteDe = de; long placa = Tela.MonitorDe(cena.Fonte) is { } m ? Gpu.PlacaDe(m) : 0;
                if (placa != 0 && placa != _g.Luid) { SoltarPlaca(); Fonte(); return; }
            }
            _g.Pressa(_s != null);
            _fontes.Preparar(_g, _a, _comp.Sai, agora, _s != null ? 0.5 / _s.Plano.Fps : 0.85 / Livre);
            var erro = _fontes.Erro(_a, cena); var metodo = _fontes.De(_a, cena)?.Metodo ?? "";
            if (erro == _semFonte && metodo == _metodo) return;
            _semFonte = erro; _metodo = metodo; Mexida(); Fala.Dizer(new { e = "fonte", texto = erro, metodo });
        }

        /// <summary>
        /// O tamanho da imagem antes da qualidade: o da fonte, quando ela é uma só e ocupa tudo; o da tela principal, quando as cenas têm fontes diferentes, para a
        /// imagem não mudar de forma no meio de uma troca.
        /// </summary>
        (int W, int H) Medida(double agora)
        {
            var c = _a.Atual.Tela ? _a.Atual : _a.Cenas.FirstOrDefault(x => x.Tela) ?? _a.Atual;
            if (!_a.QuadroLivre && _a.Atual.Tela && _fontes.De(_a, c) is { W: > 0 } t) { _medidaEm = -9; return _medida = (t.W, t.H); }
            if (agora - _medidaEm < 1) return _medida;
            _medidaEm = agora; return _medida = _a.QuadroLivre ? c.Fonte.DeTeste ? (1920, 1080) : Tela.Principal() : Tela.Medida(c.Fonte);
        }

        /// <summary>
        /// A janela da cena à vista foi fechada. Se o vídeo é só ela, acabou; com outras cenas para onde ir, a gravação continua.
        /// </summary>
        void Fechou()
        {
            if (_s?.Atual == null) return;
            if (_a.QuadroLivre) { Fala.Aviso("A janela desta cena foi fechada. A gravação continua sem ela."); return; }
            _motivo = "janela"; Acabar("A janela gravada foi fechada. A gravação foi salva.");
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
                    using var g = new Gpu(Tela.MonitorDe(_a.Fonte)); var m = Sonda.Fazer(Path.Combine(_pasta, "codificadores.json"), g, denovo);
                    Fala.Dizer(new { e = "maquina", maquina = m }); Pedir(() => _maq = m);
                }
                catch (Exception ex) { Fala.Falha("teste dos codificadores", ex); Pedir(() => _maq = new Maquina { Nucleos = Environment.ProcessorCount, RamGB = 8 }); }
            });
        }

        void Comecar()
        {
            var tela = _fontes.De(_a, _a.Atual);
            if (_a.Atual.Tela && tela?.Imagem == null)
            {
                // ainda abrindo; ou a janela não está aberta, e sem outra cena com outra fonte não há o que gravar
                if (_a.Fonte.Tipo != "janela" || _fontes.Erro(_a, _a.Atual) == "") return;
                if (!_a.QuadroLivre) { _gravar = _replay = false; Fala.Dizer(new { e = "erro", texto = _fontes.Erro(_a, _a.Atual) }); Estado(); return; }
            }
            var (fw, fh) = Medida(Relogio.Segundos); var plano = Plano.Fazer(_a, _maq, fw, fh);
            var tentar = new List<Testado>(); if (plano.Com != null) tentar.Add(plano.Com); tentar.AddRange(_maq.Codificadores.Where(c => c != plano.Com).OrderBy(c => c.Codec == plano.Com?.Codec ? 0 : c.Codec == "h264" ? 1 : 2));
            // em 2K e 4K todos podem recusar (memória da placa, limite do driver): a gravação começa assim mesmo, no maior tamanho que abrir
            foreach (var p in new[] { plano, Menor(plano, 1440), Menor(plano, 1080) })
            {
                if (p == null || _s != null) continue;
                foreach (var com in tentar)
                    try
                    {
                        _s = new Sessao(_g, p with { Com = com }, _a.Trilhas, _a.KbpsAudio, () => _mic, () => _som);
                        if (p != plano) Fala.Aviso($"Este PC não conseguiu gravar em {plano.Linhas}p agora. O vídeo sai em {p.Linhas}p.");
                        else if (com != plano.Com) Fala.Aviso($"{Maquina.NomeDa(plano.Com.Marca)} não abriu agora. A gravação usa {Maquina.NomeDa(com.Marca)} ({Maquina.NomeDoCodec(com.Codec)}).");
                        break;
                    }
                    catch (Exception ex) when (ex is FfErro or NotSupportedException or SharpGenException) { Fala.Falha($"abrir {com.Nome} em {p.Largura}x{p.Altura}", ex); }
            }
            if (_s == null) { _gravar = _replay = false; Fala.Dizer(new { e = "erro", texto = "Nenhum codificador de vídeo abriu neste PC. Veja se o driver da placa de vídeo está em dia." }); Estado(); return; }
            Fala.Registro($"sessão: {_s.Plano.Largura}x{_s.Plano.Altura} {_s.Plano.Fps} fps {_s.Plano.Com.Nome}{(_s.Plano.Com.NaPlaca ? " direto" : "")} {_s.Plano.Kbps} kbps, {tela?.Metodo ?? "sem tela"}, trilhas {_s.Som.Trilhas}");
            _avisouPerda = false; _perdidosAntes = 0;
        }

        /// <summary>O mesmo plano com menos linhas, ou nulo se ele já não passa disso.</summary>
        static Plano Menor(Plano p, int linhas)
        {
            if (p.Linhas <= linhas) return null;
            var (w, h) = Plano.Medida(p.Largura, p.Altura, linhas, false); return p with { Largura = w, Altura = h, Fps = Math.Min(p.Fps, 60), Kbps = (int)Math.Max(1500, p.Kbps * ((double)w * h / ((double)p.Largura * p.Altura))) };
        }

        void Abrir()
        {
            _gravar = false;
            var c = Nomes.Novo(_a, ".mkv");
            if (Arquivo.Livre(c) < 1L << 30) { Fala.Dizer(new { e = "erro", texto = "Falta espaço no disco: a gravação precisa de pelo menos 1 GB livre." }); if (!_replay) AcabarSessao(); Estado(); return; }
            try { Directory.CreateDirectory(Path.GetDirectoryName(c)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Fala.Falha("pasta", ex); Fala.Dizer(new { e = "erro", texto = "Não foi possível usar a pasta das gravações. Escolha outra na aba Saída." }); if (!_replay) AcabarSessao(); Estado(); return; }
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
            _painel.Soltar(); _fontes.Dispose(); _comp?.Dispose(); _comp = null; _g?.Dispose(); _g = null; _semFonte = null;
        }

        public void Dispose() { _ap.Dispose(); _painel.Dispose(); if (_timer != IntPtr.Zero) CloseHandle(_timer); }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerEx(IntPtr a, string n, uint f, uint acesso);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h, in long quando, int periodo, IntPtr f, IntPtr p, bool acordar);
        [DllImport("kernel32.dll")] static extern uint WaitForMultipleObjects(uint n, IntPtr[] h, bool todos, uint ms);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    }
}
