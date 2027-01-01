using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Utilo.Addons.Teletexto
{
    /// <summary>
    /// Os dados, em %AppData%\Utilo\Teletexto: o índice (pastas e nomes), as opções e, para cada roteiro, uma pasta com o texto e as imagens dele. Mover ou
    /// apagar a imagem original não quebra nada. Toda gravação é num arquivo à parte que só toma o lugar no fim, com a cópia anterior ao lado.
    /// </summary>
    static class TeletextoStore
    {
        static readonly JsonSerializerOptions Formato = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        static readonly object Disco = new();
        // gravações que ainda não foram para o disco: o arquivo e como escrever o que vale na hora
        static readonly Dictionary<string, Func<string>> Falta = new();
        static DispatcherTimer _espera;

        static string Raiz => Disk.AppData("Teletexto");
        static string ArquivoIndice => Path.Combine(Raiz, "indice.json");
        static string ArquivoAjustes => Path.Combine(Raiz, "config.json");
        static string Do(string id) => Path.Combine(Raiz, "roteiros", id);
        static string ArquivoTexto(string id) => Path.Combine(Do(id), "roteiro.json");
        public static string Midia(string id) => Path.Combine(Do(id), "midia");

        static Indice _i = new();
        public static Ajustes Ajustes { get; private set; } = new();
        public static IReadOnlyList<Pasta> Pastas => _i.Pastas;
        public static IReadOnlyList<Roteiro> Roteiros => _i.Roteiros;

        /// <summary>As pastas ou os nomes mudaram: as listas se refazem.</summary>
        public static event Action Mudou;
        /// <summary>Uma opção do teleprompter mudou, nas Configurações ou nele mesmo.</summary>
        public static event Action MudouAjuste;

        public static void Load()
        {
            _i = Disk.Load<Indice>(ArquivoIndice, Formato) ?? new Indice();
            _i.Pastas = (_i.Pastas ?? new()).Where(p => p != null && IdCerto(p.Id)).DistinctBy(p => p.Id).ToList();
            _i.Roteiros = (_i.Roteiros ?? new()).Where(r => r != null && IdCerto(r.Id)).DistinctBy(r => r.Id).ToList();
            foreach (var p in _i.Pastas) { p.Nome = Nome(p.Nome, "Pasta"); p.Cor = DesligarPC.Paleta.Texto(DesligarPC.Paleta.De(p.Cor)); }
            foreach (var r in _i.Roteiros) { r.Nome = Nome(r.Nome, "Roteiro"); if (Pasta(r.Pasta) == null) r.Pasta = null; }
            foreach (var r in _i.Roteiros) if (r.Criado == default) r.Criado = Directory.Exists(Do(r.Id)) ? Directory.GetCreationTime(Do(r.Id)) : r.Editado;
            Ajustes = Disk.Load<Ajustes>(ArquivoAjustes, Formato) ?? new Ajustes(); Ajustes.Conferir();
        }

        // o id vira nome de pasta no disco: nada que saia daqui
        static bool IdCerto(string id) => id is { Length: 32 } && id.All(char.IsAsciiHexDigit);
        static string NovoId() => Guid.NewGuid().ToString("N");
        static string Nome(string n, string vazio) => string.IsNullOrWhiteSpace(n) ? vazio : n.Trim() is { Length: > 120 } longo ? longo[..120] : n.Trim();

        // ---------------- pastas e roteiros ----------------

        public static Pasta Pasta(string id) => id == null ? null : _i.Pastas.Find(p => p.Id == id);
        public static Roteiro Roteiro(string id) => id == null ? null : _i.Roteiros.Find(r => r.Id == id);
        public static IEnumerable<Roteiro> De(string pasta) => _i.Roteiros.Where(r => r.Pasta == pasta).OrderByDescending(r => r.Editado);

        public static Pasta CriarPasta()
        {
            // cada pasta nova nasce com uma cor que ainda não está em uso
            var cor = DesligarPC.Paleta.Prontas.Select(c => c.Cor).FirstOrDefault(c => _i.Pastas.All(p => p.Cor != c)) ?? DesligarPC.Paleta.Padrao;
            var nova = new Pasta { Id = NovoId(), Nome = Livre("Nova pasta", _i.Pastas.Select(p => p.Nome)), Cor = cor };
            _i.Pastas.Add(nova); GravarIndice();
            return nova;
        }

        /// <summary>Um roteiro que ainda não existe para ninguém: só entra nas listas e no disco com <see cref="Salvar"/>.</summary>
        public static Roteiro Rascunho(string pasta) => new() { Id = NovoId(), Nome = Livre("Novo roteiro", _i.Roteiros.Select(r => r.Nome)), Pasta = pasta };

        public static void Salvar(Roteiro rascunho, string nome, Conteudo c)
        {
            rascunho.Nome = Nome(nome, rascunho.Nome); rascunho.Pasta = Pasta(rascunho.Pasta)?.Id; rascunho.Criado = DateTime.Now;
            _i.Roteiros.Add(rascunho); GravarTexto(rascunho, c);
            Mudou?.Invoke();
        }

        /// <summary>O rascunho foi embora: as imagens que já estavam copiadas vão junto.</summary>
        public static void Descartar(Roteiro rascunho) => Apagar(rascunho.Id);

        static string Livre(string nome, IEnumerable<string> usados)
        {
            var u = usados.ToHashSet(StringComparer.CurrentCultureIgnoreCase);
            if (!u.Contains(nome)) return nome;
            int n = 2; while (u.Contains($"{nome} {n}")) n++;
            return $"{nome} {n}";
        }

        /// <param name="avisar">Falso com o nome e a cor abertos embaixo da pasta: refazer a lista tiraria a tela de baixo do mouse.</param>
        public static void Renomear(Pasta p, string nome, bool avisar = true) { nome = Nome(nome, p.Nome); if (nome == p.Nome) return; p.Nome = nome; GravarIndice(avisar); }
        public static void Renomear(Roteiro r, string nome) { nome = Nome(nome, r.Nome); if (nome == r.Nome) return; r.Nome = nome; GravarIndice(); }
        public static void Pintar(Pasta p, System.Windows.Media.Color c, bool avisar = true) { p.Cor = DesligarPC.Paleta.Texto(c); GravarIndice(avisar); }
        public static void Favoritar(Roteiro r) { r.Favorito = !r.Favorito; GravarIndice(); }
        public static void Mover(Roteiro r, string pasta) { r.Pasta = Pasta(pasta)?.Id; GravarIndice(); }

        /// <summary>Os roteiros de dentro não somem: ficam sem pasta.</summary>
        public static void Excluir(Pasta p)
        {
            foreach (var r in _i.Roteiros) if (r.Pasta == p.Id) r.Pasta = null;
            _i.Pastas.Remove(p); GravarIndice();
        }

        public static void Excluir(Roteiro r)
        {
            _i.Roteiros.Remove(r); GravarIndice();
            lock (Falta) Falta.Remove(ArquivoTexto(r.Id));
            Apagar(r.Id);
        }

        static void Apagar(string id) => Task.Run(() =>
        {
            lock (Disco)
                try { if (Directory.Exists(Do(id))) Directory.Delete(Do(id), true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
        });

        static void GravarIndice(bool avisar = true) { Gravar(ArquivoIndice, () => JsonSerializer.Serialize(_i, Formato)); if (avisar) Mudou?.Invoke(); }

        // ---------------- o texto ----------------

        public static Conteudo Ler(string id)
        {
            Descarregar();      // o que ainda estava por gravar deste roteiro
            var c = Disk.Load<Conteudo>(ArquivoTexto(id), Formato) ?? new Conteudo();
            c.Linhas = (c.Linhas ?? new()).Where(l => l != null).ToList();
            foreach (var l in c.Linhas)
            {
                l.Vel = Ritmo.Certa(l.Vel);
                // uma imagem é um nome de arquivo da pasta do roteiro, nunca um caminho
                l.T = (l.T ?? new()).Where(t => t != null && (t.Img == null ? !string.IsNullOrEmpty(t.T) : Path.GetFileName(t.Img) == t.Img)).ToList();
            }
            return c;
        }

        /// <summary>Grava daqui a pouco, uma vez só para uma série de mudanças.</summary>
        public static void GravarTexto(Roteiro r, Conteudo c)
        {
            r.Editado = DateTime.Now;
            Gravar(ArquivoTexto(r.Id), () => JsonSerializer.Serialize(c, Formato));
            GravarIndice(false);
        }

        // ---------------- imagens ----------------

        static readonly string[] Tipos = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tif", ".tiff" };
        public static bool EhImagem(string arquivo) => Tipos.Contains(Path.GetExtension(arquivo).ToLowerInvariant());
        public static string FiltroDeImagens => "Imagens|" + string.Join(";", Tipos.Select(t => "*" + t));

        /// <summary>Copia a imagem para dentro do roteiro. O nome é o conteúdo: a mesma imagem duas vezes ocupa um lugar só.</summary>
        public static string GuardarImagem(string id, byte[] dados, string tipo)
        {
            var nome = Convert.ToHexString(SHA256.HashData(dados))[..24].ToLowerInvariant() + tipo.ToLowerInvariant();
            var destino = Path.Combine(Midia(id), nome);
            lock (Disco)
            {
                Directory.CreateDirectory(Midia(id));
                if (!File.Exists(destino)) { File.WriteAllBytes(destino + ".tmp", dados); File.Move(destino + ".tmp", destino, true); }
            }
            return nome;
        }

        /// <summary>Apaga as imagens que o texto não usa mais. Só na abertura do roteiro, quando não há desfazer que as traga de volta.</summary>
        public static void VarrerImagens(string id, Conteudo c)
        {
            var usadas = c.Linhas.SelectMany(l => l.T).Where(t => t.Img != null).Select(t => t.Img).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Task.Run(() =>
            {
                lock (Disco)
                    try
                    {
                        if (!Directory.Exists(Midia(id))) return;
                        foreach (var f in Directory.GetFiles(Midia(id))) if (!usadas.Contains(Path.GetFileName(f)) && File.GetLastWriteTime(f) < DateTime.Now.AddMinutes(-5)) File.Delete(f);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); }
            });
        }

        // ---------------- opções ----------------

        /// <summary>Uma opção mudou. Quem mostra a mesma opção em outro lugar se acerta pelo aviso.</summary>
        public static void Ajustou() { Ajustes.Conferir(); GravarAjustes(); MudouAjuste?.Invoke(); }
        /// <summary>Mudou só o jeito de ver as listas ou o tamanho do teleprompter: ninguém precisa saber.</summary>
        public static void GravarAjustes() => Gravar(ArquivoAjustes, () => JsonSerializer.Serialize(Ajustes, Formato));

        // ---------------- disco ----------------

        static void Gravar(string arquivo, Func<string> texto)
        {
            lock (Falta) Falta[arquivo] = texto;
            if (_espera == null)
            {
                _espera = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(700) };
                _espera.Tick += (_, __) => { _espera.Stop(); var t = Tirar(); Task.Run(() => Escrever(t)); };
            }
            _espera.Stop(); _espera.Start();
        }

        // o texto sai na linha da interface, que é quem mexe nos dados; só o disco fica para a outra
        static (string Arquivo, string Texto, long N)[] Tirar()
        {
            lock (Falta) { var t = Falta.Select(f => (f.Key, f.Value(), ++_pedido)).ToArray(); Falta.Clear(); return t; }
        }
        static long _pedido;
        static readonly Dictionary<string, long> Gravados = new();

        static void Escrever((string Arquivo, string Texto, long N)[] tudo)
        {
            lock (Disco)
                foreach (var (arquivo, texto, n) in tudo)
                {
                    if (Gravados.TryGetValue(arquivo, out var ja) && ja > n) continue;      // uma gravação mais nova já passou na frente
                    try { Disk.WriteAtomic(arquivo, texto); Gravados[arquivo] = n; }
                    // disco cheio ou arquivo preso: fica na fila, para a próxima gravação tentar de novo
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Falha.Registrar(ex); lock (Falta) Falta.TryAdd(arquivo, () => texto); }
                }
        }

        /// <summary>Grava já o que falta: outro roteiro vai abrir, o painel fechou ou a extensão vai parar.</summary>
        public static void Descarregar() { _espera?.Stop(); Escrever(Tirar()); }
    }
}
