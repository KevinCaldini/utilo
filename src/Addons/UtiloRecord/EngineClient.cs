using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Utilo.Addons.Record
{
    enum Fase { Parado, Gravando, Pausado }

    /// <summary>Um microfone ou uma saída de som, como o motor os vê.</summary>
    sealed record Som(string Id, string Nome, bool Padrao, bool Bluetooth);

    /// <summary>
    /// A conversa com o Utilo.Record.Motor.exe: um pedido em JSON por linha na entrada dele, um aviso por linha na saída. O processo nasce no primeiro
    /// uso e acaba sozinho pouco depois de a janela sumir, se nada grava e o replay está desligado. Tudo aqui é da linha da interface; quem escreve e
    /// quem lê os canos são tarefas à parte, então um motor lento nunca prende a tela.
    /// </summary>
    static class Motor
    {
        static readonly string Programa = Path.Combine(Path.GetDirectoryName(typeof(Motor).Assembly.Location) ?? "", "Utilo.Record.Motor.exe");
        static readonly string PastaLocal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Record");
        static readonly TimeSpan Descanso = TimeSpan.FromSeconds(8);

        static Process _p; static Channel<string> _fila;
        static DispatcherTimer _sono;
        static bool _vista, _mandando; static int _w, _h, _quedas, _hz; static bool _placa; static long _ultimaQueda;

        public static Fase Fase { get; private set; }
        public static bool Replay { get; private set; }
        /// <summary>A pessoa mandou gravar e o motor ainda está abrindo tudo.</summary>
        public static bool Comecando { get; private set; }
        /// <summary>"1080p · 60 fps · H.264 · NVIDIA NVENC", enquanto grava.</summary>
        public static string Plano { get; private set; } = "";
        public static string Metodo { get; private set; } = "";
        /// <summary>Por que a fonte não aparece; vazio: aparece.</summary>
        public static string Fonte { get; private set; } = "";
        public static string Webcam { get; private set; } = "";
        public static string AvisoDoMic { get; private set; } = "";
        public static string AvisoDaSaida { get; private set; } = "";
        public static Maquina Maquina { get; private set; }
        public static List<Som> Mics { get; private set; } = new();
        public static List<Som> Saidas { get; private set; } = new();
        public static List<string> Webcams { get; private set; }
        public static bool Aberto => _p != null;
        public static bool Testando { get; private set; }

        /// <summary>O estado acima mudou.</summary>
        public static event Action Mudou;
        /// <summary>Um recado para a pessoa: o texto, se é um problema e o arquivo de que ele fala (ou nulo).</summary>
        public static event Action<string, bool, string> Recado;

        // ---------------- pedidos da tela ----------------

        /// <summary>A janela apareceu, mudou de tamanho ou sumiu. O tamanho é o da prévia, em pixels.</summary>
        public static void Tela(bool vista, int w = 0, int h = 0, int hz = 0, bool placa = false)
        {
            _vista = vista; if (w > 0) (_w, _h, _hz, _placa) = (w, h, hz, placa);
            if (vista) Acordar();
            if (_p != null) Dizer(new { c = "previa", on = vista, w = _w, h = _h, hz = _hz, placa = _placa });
            Conferir();
        }

        /// <summary>As escolhas mudaram: vão juntas, uma vez só, mesmo quando um arraste as muda cem vezes por segundo.</summary>
        public static void Mandar()
        {
            if (_p == null || _mandando) return;
            _mandando = true;
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { _mandando = false; if (_p != null) MandarJa(); });
        }

        static void MandarJa() => Dizer(new { c = "ajustes", a = Escolhas.A });

        public static void Gravar()
        {
            if (Fase != Fase.Parado || Comecando) return;
            var a = Escolhas.A; Janelas.Garantir(a);
            if (a.Atual.Tela && a.Fonte is { Tipo: "janela", Janela: 0 } && !a.QuadroLivre) { Recado?.Invoke("Escolha a janela que quer gravar.", true, null); return; }
            Acordar(); if (_p == null) return;
            MandarJa(); Comecando = true; Dizer(new { c = "gravar" });
            Mudou?.Invoke();
        }

        public static void Parar() { if (Fase == Fase.Parado && !Comecando) return; Comecando = false; Dizer(new { c = "parar" }); Mudou?.Invoke(); }
        public static void Alternar() { if (Fase == Fase.Parado && !Comecando) Gravar(); else Parar(); }
        public static void Pausar() { if (Fase != Fase.Parado) Dizer(new { c = "pausar", on = Fase == Fase.Gravando }); }

        public static void LigarReplay(bool sim)
        {
            if (sim) { Acordar(); MandarJa(); }
            Replay = sim; if (_p != null) Dizer(new { c = "replay", on = sim });
            Conferir(); Mudou?.Invoke();
        }

        public static void SalvarReplay()
        {
            if (!Replay) { Recado?.Invoke("O replay está desligado. Ligue na aba Saída.", true, null); return; }
            Dizer(new { c = "salvarReplay" });
        }

        public static void Fotografar() { Acordar(); if (_p != null) Dizer(new { c = "foto" }); Conferir(); }

        public static void Testar() { Acordar(); if (_p == null) return; Testando = true; Dizer(new { c = "testar" }); Mudou?.Invoke(); }

        /// <summary>Mostra na prévia a entrada da cena de agora, vinda de outra.</summary>
        public static void Ensaiar(string de) { if (_p == null) return; MandarJa(); Dizer(new { c = "ensaiar", de }); }

        /// <summary>Lê de novo as webcams: as de programa (OBS, NVIDIA Broadcast) aparecem sem o Windows avisar.</summary>
        public static void Listar() { if (_p != null) Dizer(new { c = "aparelhos" }); }

        /// <summary>O motor abre de novo com outro FFmpeg (o pacote do x264 entrou ou saiu). Nunca no meio de uma gravação.</summary>
        public static void Reabrir()
        {
            if (Fase != Fase.Parado || Comecando) return;
            bool replay = Replay; Fechar(); Maquina = null;
            if (_vista || replay) Acordar();
            if (replay) LigarReplay(true);
            Mudou?.Invoke();
        }

        // ---------------- o processo ----------------

        static void Acordar()
        {
            _sono?.Stop();
            if (_p != null) return;
            var i = new ProcessStartInfo(Programa) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            var mural = "Local\\Utilo.Record." + Environment.ProcessId + "." + Environment.TickCount64;
            foreach (var a in new[] { "--mural", mural, "--pasta", PastaLocal }) i.ArgumentList.Add(a);
            if (Escolhas.A.UsarX264 && X264.Instalado) { i.ArgumentList.Add("--ffmpeg"); i.ArgumentList.Add(X264.Pasta); }
            i.Environment["SVT_LOG"] = "1";      // o codificador AV1 fala demais sozinho
            var p = new Process { StartInfo = i };
            Quadros.Abrir(mural);
            try { p.Start(); }
            catch (Win32Exception ex)
            {
                Falha.Registrar(ex); p.Dispose(); Quadros.Fechar();
                Recado?.Invoke("Falta uma parte do Utilo Record, ou o antivírus a bloqueou. Instale a extensão de novo.", true, null); return;
            }
            _p = p; var fila = _fila = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
            _ = Task.Run(() => Escrever(p, fila.Reader)); _ = Task.Run(() => Ler(p)); _ = Task.Run(() => Registro(p));
            Janelas.Garantir(Escolhas.A);
            MandarJa();
            if (_vista) Dizer(new { c = "previa", on = true, w = _w, h = _h, hz = _hz, placa = _placa });
            if (Replay) Dizer(new { c = "replay", on = true });
            Recuperar();
        }

        /// <summary>Ninguém olha, nada grava e o replay está desligado: o motor acaba daqui a pouco, e com ele a câmera, o som e a memória.</summary>
        static void Conferir()
        {
            _sono?.Stop();
            if (_p == null || _vista || Replay || Comecando || Fase != Fase.Parado) return;
            if (_sono == null) { _sono = new DispatcherTimer(DispatcherPriority.Background) { Interval = Descanso }; _sono.Tick += (_, __) => { _sono.Stop(); if (!_vista && !Replay && Fase == Fase.Parado && !Comecando) Fechar(); }; }
            _sono.Start();
        }

        /// <summary>Fecha a entrada: o motor salva o que estiver gravando, termina de embalar e acaba sozinho.</summary>
        static void Fechar()
        {
            if (_p == null) return;
            _fila.Writer.TryComplete(); _p = null; _fila = null;
            Quadros.Fechar(); Fase = Fase.Parado; Comecando = false; Plano = "";
        }

        public static void Encerrar() { _sono?.Stop(); _sono = null; Replay = false; _vista = false; Fechar(); }

        static void Dizer(object pedido) => _fila?.Writer.TryWrite(JsonSerializer.Serialize(pedido));

        static async Task Escrever(Process p, ChannelReader<string> fila)
        {
            try
            {
                await foreach (var l in fila.ReadAllAsync().ConfigureAwait(false)) { await p.StandardInput.WriteLineAsync(l).ConfigureAwait(false); await p.StandardInput.FlushAsync().ConfigureAwait(false); }
                p.StandardInput.Close();
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { Falha.Registrar(ex); /* o motor caiu: quem trata é o Ler */ }
        }

        static async Task Registro(Process p)
        {
            try { while (await p.StandardError.ReadLineAsync().ConfigureAwait(false) is { } l) if (l.Length > 0) Shell.Log("motor: " + l); }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { Falha.Registrar(ex); }
        }

        static async Task Ler(Process p)
        {
            try
            {
                while (await p.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } l)
                {
                    if (l.Length == 0) continue;
                    JsonElement r;
                    try { using var d = JsonDocument.Parse(l); r = d.RootElement.Clone(); } catch (JsonException ex) { Falha.Registrar(ex); continue; }
                    _ = Application.Current?.Dispatcher.BeginInvoke(() => Ouvir(p, r));
                }
                await p.WaitForExitAsync().ConfigureAwait(false);
                int codigo = p.ExitCode;
                _ = Application.Current?.Dispatcher.BeginInvoke(() => Acabou(p, codigo));
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { Falha.Registrar(ex); }
        }

        /// <summary>O processo acabou. Se ninguém pediu, foi uma falha nativa: ele abre de novo e recupera a gravação que estava no meio.</summary>
        static void Acabou(Process p, int codigo)
        {
            bool caiu = p == _p; p.Dispose();
            if (!caiu) return;
            Shell.Log($"o motor acabou sozinho: código 0x{codigo:X8}");
            bool gravava = Fase != Fase.Parado; Fechar();
            if (Environment.TickCount64 - _ultimaQueda > 60000) _quedas = 0;
            _ultimaQueda = Environment.TickCount64;
            if (++_quedas > 3)
            {
                Replay = false; Fonte = "O gravador parou várias vezes seguidas. Feche e abra a janela para tentar de novo.";
                Recado?.Invoke("O gravador parou várias vezes seguidas. Veja se o driver da placa de vídeo está em dia.", true, null);
            }
            else
            {
                if (gravava) Recado?.Invoke("O gravador parou por uma falha. O que já estava gravado está sendo recuperado.", true, null);
                if (_vista || Replay || gravava) Acordar();
                Conferir();
            }
            Mudou?.Invoke();
        }

        /// <summary>Uma gravação que ficou pelo meio (queda do motor, do Utilo ou da energia) vira um arquivo normal.</summary>
        static async void Recuperar()
        {
            var a = Escolhas.A; if (a.NoMeio is not { } mkv) return;
            try
            {
                bool ha = await Task.Run(() => File.Exists(mkv));
                if (a.NoMeio != mkv || Fase != Fase.Parado) return;
                a.NoMeio = null; Escolhas.Guardar();
                if (ha && _p != null) Dizer(new { c = "recuperar", mkv });
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        // ---------------- o que o motor diz ----------------

        static string T(JsonElement r, string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";

        static void Ouvir(Process p, JsonElement r)
        {
            // um motor que já foi fechado ainda termina de embalar: só o arquivo pronto interessa
            var e = T(r, "e"); if (p != _p && e is not ("arquivo" or "aviso")) return;
            switch (e)
            {
                case "aparelhos":
                    static List<Som> Lista(JsonElement l) => l.EnumerateArray().Select(x => new Som(T(x, "id"), T(x, "nome"), x.GetProperty("padrao").GetBoolean(), x.GetProperty("bt").GetBoolean())).ToList();
                    Mics = Lista(r.GetProperty("mics")); Saidas = Lista(r.GetProperty("saidas")); Webcams = r.GetProperty("webcams").EnumerateArray().Select(x => x.GetString()).ToList();
                    break;
                case "maquina": Maquina = r.GetProperty("maquina").Deserialize<Maquina>(); Testando = false; break;
                case "fonte": Fonte = T(r, "texto"); Metodo = T(r, "metodo"); break;
                case "webcam": Webcam = T(r, "texto"); break;
                case "som": if (T(r, "qual") == "mic") AvisoDoMic = T(r, "texto"); else AvisoDaSaida = T(r, "texto"); break;
                case "estado":
                    var antes = Fase; Plano = T(r, "plano");
                    Fase = T(r, "estado") switch { "gravando" => Fase.Gravando, "pausado" => Fase.Pausado, _ => Fase.Parado };
                    Replay = r.GetProperty("replay").GetBoolean();
                    if (Fase != Fase.Parado) { Comecando = false; if (antes == Fase.Parado && !_vista) Recado?.Invoke("Gravando a tela", false, null); }
                    else if (antes != Fase.Parado) Conferir();
                    break;
                case "comecou": Escolhas.A.NoMeio = T(r, "caminho"); Escolhas.Guardar(); Comecando = false; break;
                case "arquivo": Chegou(r); break;
                case "foto": Recado?.Invoke("Captura salva: " + Path.GetFileName(T(r, "caminho")), false, T(r, "caminho")); break;
                case "aviso": Recado?.Invoke(T(r, "texto"), true, null); break;
                case "erro": Comecando = false; Recado?.Invoke(T(r, "texto"), true, null); Conferir(); break;
            }
            Mudou?.Invoke();
        }

        static void Chegou(JsonElement r)
        {
            var c = T(r, "caminho"); var a = Escolhas.A; var tipo = T(r, "tipo");
            if (tipo == "gravacao" && a.NoMeio != null && (c == "" ? Fase == Fase.Parado : Path.ChangeExtension(a.NoMeio, null) == Path.ChangeExtension(c, null))) { a.NoMeio = null; Escolhas.Guardar(); }
            if (c == "") { if (Fase == Fase.Parado && tipo == "gravacao") Recado?.Invoke("A gravação foi parada antes do primeiro quadro. Nada foi salvo.", true, null); return; }
            var nome = Path.GetFileName(c);
            Recado?.Invoke(tipo switch { "replay" => "Replay salvo: ", "recuperada" => "Gravação interrompida recuperada: ", _ => "Gravação salva: " } + nome, false, c);
        }
    }
}
