using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Utilo.Addons.Sound
{
    /// <summary>
    /// Os arquivos dos botões do Stream Deck Virtual, na pasta do próprio Utilo Sound (ao lado do config.json):
    /// %AppData%\Utilo\Sound\StreamDeck\Audio e \Images. O arquivo escolhido é copiado para lá e o original fica onde está, então o
    /// botão continua funcionando se a pessoa mover ou apagar o dela.
    ///
    /// O nome no disco é "&lt;começo do SHA-256&gt;_&lt;nome&gt;": dois "som.mp3" diferentes não se misturam e o mesmo arquivo em dois botões é
    /// um só. Na tela vale sempre o nome original, guardado no botão. Quem lê e muda a mesa é a linha da interface; o disco, sempre
    /// numa tarefa de fundo.
    /// </summary>
    static class MidiaDoDeck
    {
        /// <summary>O que voltou de uma cópia: o caminho e o nome original, ou o erro para mostrar.</summary>
        public sealed record Guardado(string Caminho, string Nome, string Erro = null);

        static readonly string Raiz = Path.Combine(Disk.AppData("Sound"), "StreamDeck");
        public static readonly string Audios = Path.Combine(Raiz, "Audio"), Imagens = Path.Combine(Raiz, "Images");
        /// <summary>Onde as imagens ficavam até dezembro de 2026.</summary>
        static readonly string ImagensAntigas = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "assets", "edv");

        const int Prefixo = 16, MaxNome = 60;
        static readonly object _trava = new();
        // copiados que ainda não chegaram ao botão: uma limpeza que passe nessa hora não os leva
        static readonly Dictionary<string, int> _chegando = new(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> _sumidos = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Um botão mudou por conta própria (migração) ou um arquivo sumiu: a tela se acerta.</summary>
        public static event Action Mudou;

        // ---------------- nomes ----------------

        public static bool Dentro(string caminho) => EstaEm(caminho, Raiz);
        static bool EstaEm(string caminho, string pasta) => caminho != null && caminho.StartsWith(pasta + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        /// <summary>O nome do arquivo sem o prefixo que só serve para o disco.</summary>
        public static string NomeDe(string caminho)
        {
            if (caminho == null) return null;
            string n = Path.GetFileName(caminho);
            return Dentro(caminho) && n.Length > Prefixo + 1 && n[Prefixo] == '_' && n.Take(Prefixo).All(Uri.IsHexDigit) ? n[(Prefixo + 1)..] : n;
        }

        static string Limpo(string nome)
        {
            var s = new StringBuilder();
            foreach (char c in nome) s.Append(char.IsLetterOrDigit(c) || " -_()".Contains(c) ? c : '_');
            var r = s.ToString(0, Math.Min(s.Length, MaxNome)).Trim();
            return r.Length == 0 ? "arquivo" : r;
        }

        // ---------------- guardar ----------------

        /// <summary>
        /// Copia um arquivo como ele é. "Nome": o original, quando já se sabe. A cópia fica reservada até <see cref="Chegou"/>.
        /// </summary>
        public static Task<Guardado> GuardarAudio(string origem, string nome = null) => Task.Run(() => Tentar(() => Copiar(origem, Audios, nome)));

        /// <summary>Guarda a imagem já reduzida, ou copia uma que veio da pasta antiga (que já é a reduzida).</summary>
        public static Task<Guardado> GuardarImagem(string origem) => Task.Run(() => Tentar(() =>
        {
            if (!File.Exists(origem)) throw new FileNotFoundException(null, origem);
            if (EstaEm(origem, Imagens) || EstaEm(origem, ImagensAntigas)) return Copiar(origem, Imagens, null);
            if (ImagensDoDeck.Reduzir(origem) is not { } png) return new Guardado(null, null, "Não deu para abrir esta imagem");
            using var m = new MemoryStream(png);
            return Gravar(m, Imagens, Path.GetFileNameWithoutExtension(origem), ".png", Path.GetFileName(origem));
        }));

        static Guardado Copiar(string origem, string pasta, string nome)
        {
            origem = Path.GetFullPath(origem);
            // escolheram um arquivo que já é nosso: não se copia para cima dele mesmo
            if (EstaEm(origem, pasta) && File.Exists(origem)) { lock (_trava) Reservar(origem); return new Guardado(origem, nome ?? NomeDe(origem)); }
            using var de = new FileStream(origem, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            // a imagem antiga tinha só o código no nome: não há nome original para mostrar
            return Gravar(de, pasta, EstaEm(origem, ImagensAntigas) ? "imagem" : Path.GetFileNameWithoutExtension(origem), Path.GetExtension(origem).ToLowerInvariant(),
                EstaEm(origem, ImagensAntigas) ? null : nome ?? Path.GetFileName(origem));
        }

        static Guardado Gravar(Stream de, string pasta, string nome, string extensao, string original)
        {
            Directory.CreateDirectory(pasta);
            string meio = Path.Combine(pasta, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using var conta = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long tamanho = 0;
                using (var para = new FileStream(meio, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    para.SetLength(de.Length);      // sem espaço no disco, falha já aqui
                    var b = new byte[1 << 18];
                    for (int n; (n = de.Read(b, 0, b.Length)) > 0; tamanho += n) { para.Write(b, 0, n); conta.AppendData(b, 0, n); }
                    para.SetLength(tamanho);
                    para.Flush(true);
                }
                string codigo = Convert.ToHexString(conta.GetHashAndReset())[..Prefixo].ToLowerInvariant();
                lock (_trava)
                {
                    // o mesmo conteúdo já guardado, mesmo com outro nome: vale a cópia que existe
                    var destino = Directory.EnumerateFiles(pasta, codigo + "_*" + extensao).FirstOrDefault(f => new FileInfo(f).Length == tamanho);
                    if (destino == null) { destino = Path.Combine(pasta, codigo + "_" + Limpo(nome) + extensao); File.Move(meio, destino, true); }
                    Reservar(destino);
                    return new Guardado(destino, original);
                }
            }
            finally { if (File.Exists(meio)) File.Delete(meio); }
        }

        static void Reservar(string caminho) => _chegando[caminho] = _chegando.GetValueOrDefault(caminho) + 1;

        /// <summary>A cópia já está no botão, ou foi descartada: daqui em diante só fica se alguém a usa.</summary>
        public static void Chegou(Guardado g)
        {
            if (g.Caminho == null) return;
            lock (_trava) if (--_chegando[g.Caminho] == 0) _chegando.Remove(g.Caminho);
            _sumidos.Remove(g.Caminho);
        }

        /// <summary>Um arquivo que tinha sumido foi copiado de novo e já está em uso num rascunho.</summary>
        public static void Apareceu(string caminho) => _sumidos.Remove(caminho);

        static Guardado Tentar(Func<Guardado> f)
        {
            try { return f(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
            {
                Falha.Registrar(ex);
                return new Guardado(null, null, Porque(ex));
            }
        }

        internal static string Porque(Exception ex) => ex switch
        {
            FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException => "O arquivo não foi encontrado",
            UnauthorizedAccessException or System.Security.SecurityException => "O Windows não deixou ler este arquivo",
            PathTooLongException => "O caminho deste arquivo é longo demais",
            IOException => (ex.HResult & 0xFFFF) switch
            {
                0x70 or 0x27 => "Sem espaço no disco para guardar a cópia",
                0x20 or 0x21 => "O arquivo está em uso por outro programa",
                _ => "Não deu para copiar o arquivo",
            },
            _ => "Não deu para copiar o arquivo",
        };

        // ---------------- apagar o que ninguém usa ----------------

        /// <summary>Algum botão de qualquer deck (também os que a grade ou o Modo Simples esconderam) ou mini-player usa este arquivo?</summary>
        static bool Usado(string caminho) => Store.Mesa.Canais.Any(c => Mesmo(c.Arquivo, caminho) || c.Lista.Any(x => Mesmo(x, caminho)) || c.Botoes.Any(b => Mesmo(b.Audio, caminho) || Mesmo(b.Imagem, caminho)));
        static bool Mesmo(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Um botão largou este arquivo. Se era o último, a cópia é apagada, mas só depois de a configuração nova estar no disco e de o
        /// player soltar o arquivo.
        /// </summary>
        public static async void Soltar(string caminho)
        {
            try
            {
                if (!Dentro(caminho)) return;
                for (int i = 0; i < 30; i++)
                {
                    await Task.Delay(1500);
                    if (Usado(caminho)) return;
                    if (FonteArquivo.Aberto(caminho) || !await Task.Run(() => Apagar(caminho))) continue;
                    ImagensDoDeck.Esquecer(caminho);
                    return;
                }
            }
            catch (Exception ex) { Falha.Registrar(ex); }     // a varrida da próxima abertura leva
        }

        /// <summary>Falso: outro programa está com o arquivo; dá para tentar de novo.</summary>
        static bool Apagar(string caminho)
        {
            lock (_trava)
            {
                if (_chegando.ContainsKey(caminho)) return true;
                try { File.Delete(caminho); return true; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); return false; }
            }
        }

        // ---------------- ao abrir ----------------

        /// <summary>O arquivo deste botão não está mais lá?</summary>
        public static bool Sumiu(string caminho) => caminho != null && _sumidos.Contains(caminho);
        public static void Marcar(string caminho) { if (caminho != null && _sumidos.Add(caminho)) Mudou?.Invoke(); }

        /// <summary>
        /// Traz para a pasta os arquivos dos botões de antes, que só apontavam para Downloads ou outra pasta, em todos os decks, com os
        /// botões escondidos. O que já não existe continua no botão, marcado, para a pessoa escolher de novo. Com a configuração lida
        /// inteira ("leu"), varre as cópias que sobraram.
        /// </summary>
        public static async void Acolher(bool leu)
        {
            try
            {
                var decks = Store.Mesa.Canais.Where(c => c.Tipo == TipoCanal.Deck).ToList();
                bool antigas = decks.Any(c => c.Botoes.Any(b => EstaEm(b.Imagem, ImagensAntigas)));
                int trazidos = 0;
                foreach (var c in decks)
                    foreach (var b in c.Botoes.ToList())
                    {
                        if (b.Audio != null && !Dentro(b.Audio) && await GuardarAudio(b.Audio, b.AudioNome) is { Erro: null } a)
                        {
                            trazidos += Trocar(c, b.Numero, x => Mesmo(x.Audio, b.Audio) ? x with { Audio = a.Caminho, AudioNome = a.Nome } : x);
                            Chegou(a);
                        }
                        if (b.Imagem != null && !Dentro(b.Imagem) && await GuardarImagem(b.Imagem) is { Erro: null } i)
                        {
                            trazidos += Trocar(c, b.Numero, x => Mesmo(x.Imagem, b.Imagem) ? x with { Imagem = i.Caminho, ImagemNome = i.Nome } : x);
                            Chegou(i);
                        }
                    }
                if (trazidos > 0) { Shell.Log($"deck: {trazidos} arquivos copiados para a pasta do Utilo Sound"); Store.Touch(); Motor.Aplicar(Store.Mesa); }

                var todos = decks.SelectMany(c => c.Botoes).SelectMany(b => new[] { b.Audio, b.Imagem }).Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                foreach (var x in await Task.Run(() => todos.Where(x => !File.Exists(x)).ToList())) _sumidos.Add(x);
                if (trazidos > 0 || _sumidos.Count > 0) Mudou?.Invoke();
                if (leu) await Varrer(!antigas);
            }
            catch (Exception ex) { Falha.Registrar(ex); }
        }

        static int Trocar(Canal c, int numero, Func<BotaoDoDeck, BotaoDoDeck> f)
        {
            int i = c.Botoes.FindIndex(b => b.Numero == numero);
            if (i < 0) return 0;
            var antes = c.Botoes[i]; var depois = f(antes);
            if (antes == depois) return 0;
            c.Botoes[i] = depois;
            // o player continua no mesmo ponto: só o caminho mudou
            if (c.BotaoDaVez == numero) c.Arquivo = depois.Audio;
            return 1;
        }

        /// <summary>
        /// As cópias que sobraram (o Utilo fechou antes de apagar) e as inteiras pela metade. A pasta antiga das imagens só sai quando a
        /// configuração lida do disco já não aponta para ela.
        /// </summary>
        static async Task Varrer(bool antigas)
        {
            var nossos = await Task.Run(() => new[] { Audios, Imagens }.Where(Directory.Exists).SelectMany(Directory.EnumerateFiles).ToList());
            foreach (var f in nossos)
            {
                if (Usado(f)) continue;
                await Task.Run(() => { if (Path.GetExtension(f) != ".tmp" || File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddHours(-1)) Apagar(f); });
            }
            if (antigas) await Task.Run(() =>
            {
                try { if (Directory.Exists(ImagensAntigas)) Directory.Delete(ImagensAntigas, true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            });
        }
    }
}
