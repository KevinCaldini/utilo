using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Utilo.Addons.Rgb
{
    /// <summary>
    /// A conversa com o servidor do OpenRGB, escrita a partir do protocolo publicado por ele (até a versão 5, a última em que os aparelhos são
    /// chamados pela posição; servidores novos aceitam a antiga). Só fala com este PC. É usada por uma linha só, a do <see cref="RgbEffectEngine"/>.
    /// </summary>
    sealed class OpenRgbClient : IDisposable
    {
        public const int Porta = 6742;
        const int Versao = 5, Cabeca = 16, Maior = 8 << 20;
        const int PedeQuantos = 0, PedeAparelho = 1, PedeVersao = 40, DizNome = 50, ListaMudou = 100, ProcuraDeNovo = 140, MudaZona = 1000, MandaLeds = 1050, MudaModo = 1101, SalvaModo = 1102;

        readonly Socket _s = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, SendTimeout = 2000, ReceiveTimeout = 4000 };
        readonly byte[] _cabeca = new byte[Cabeca];
        byte[] _corpo = new byte[4096];

        /// <summary>A combinada com o servidor.</summary>
        public int Protocolo { get; private set; }
        /// <summary>O servidor avisou que a lista de aparelhos é outra: tudo o que foi lido dela perdeu o valor.</summary>
        public bool Desatualizado { get; private set; }

        /// <summary>Conecta e se apresenta. Lança <see cref="SocketException"/> se não houver servidor.</summary>
        public void Conectar()
        {
            _s.Connect(IPAddress.Loopback, Porta);
            Span<byte> v = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(v, Versao);
            Mandar(0, PedeVersao, v);
            // o servidor da versão 0 não responde a esta pergunta
            _s.ReceiveTimeout = 1500;
            try { Protocolo = Math.Min(Versao, BinaryPrimitives.ReadInt32LittleEndian(Esperar(PedeVersao))); }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut) { Protocolo = 0; }
            _s.ReceiveTimeout = 4000;
            Mandar(0, DizNome, "Utilo RGB\0"u8);
        }

        public void Dispose() => _s.Dispose();

        // ---------------- pedidos ----------------

        public List<Aparelho> Ler()
        {
            Span<byte> v = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(v, Protocolo);
            // a lista pode mudar no meio da leitura (o OpenRGB ainda procurando as peças): começa de novo
            for (int vez = 0; ; vez++)
            {
                Desatualizado = false;
                Mandar(0, PedeQuantos, []);
                int n = BinaryPrimitives.ReadInt32LittleEndian(Esperar(PedeQuantos));
                if (n is < 0 or > 512) throw new InvalidDataException("aparelhos: " + n);
                var todos = new List<Aparelho>(n);
                for (int i = 0; i < n && !Desatualizado; i++)
                {
                    Mandar(i, PedeAparelho, Protocolo == 0 ? [] : v);
                    todos.Add(new Leitor(Esperar(PedeAparelho), Protocolo).Aparelho(i));
                }
                if (!Desatualizado || vez >= 4) return todos;
                System.Threading.Thread.Sleep(300);
            }
        }

        public void Procurar() { if (Protocolo >= 5) Mandar(0, ProcuraDeNovo, []); }

        /// <summary>Quantos LEDs tem a fita ligada numa saída.</summary>
        public void Redimensionar(Aparelho a, Zona z, int leds)
        {
            Span<byte> d = stackalloc byte[8];
            BinaryPrimitives.WriteInt32LittleEndian(d, z.Indice); BinaryPrimitives.WriteInt32LittleEndian(d[4..], leds);
            Mandar(a.Indice, MudaZona, d);
        }

        /// <summary>Põe o aparelho num modo dele. "Salvar": pede para guardar na memória da própria peça.</summary>
        public void EscolherModo(Aparelho a, Modo m, bool salvar = false)
        {
            using var ms = new MemoryStream(); using var w = new BinaryWriter(ms);
            w.Write(0); w.Write(m.Indice);
            var nome = Encoding.UTF8.GetBytes(m.Nome);
            w.Write((ushort)(nome.Length + 1)); w.Write(nome); w.Write((byte)0);
            w.Write(m.Valor); w.Write((uint)m.Aceita); w.Write(m.VelMin); w.Write(m.VelMax);
            if (Protocolo >= 3) { w.Write(m.BriMin); w.Write(m.BriMax); }
            w.Write(m.CoresMin); w.Write(m.CoresMax); w.Write(m.Vel);
            if (Protocolo >= 3) w.Write(m.Bri);
            w.Write(m.Direcao); w.Write((uint)m.Uso);
            w.Write((ushort)m.Cores.Length); foreach (var c in m.Cores) w.Write(c);
            w.Flush();
            var d = ms.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(d, d.Length);
            Mandar(a.Indice, salvar ? SalvaModo : MudaModo, d);
        }

        /// <summary>
        /// Grava na memória da peça a luz que está nela. O servidor grava na hora, mas troca de modo numa linha à parte: chame depois de dar tempo
        /// à troca, senão a peça guarda a luz de antes.
        /// </summary>
        public void Salvar(Aparelho a, Modo m) { if (Protocolo >= 3) EscolherModo(a, m, true); }

        // ---------------- quadros ----------------

        /// <summary>
        /// O pacote de um quadro inteiro de um aparelho, montado uma vez só: a cada quadro mudam as cores, no lugar delas, e nada novo é criado.
        /// </summary>
        public sealed class Quadro
        {
            const int Cores = Cabeca + 6;
            readonly byte[] _pacote;
            public Quadro(Aparelho a)
            {
                _pacote = new byte[Cores + a.Leds * 4];
                Cabecalho(_pacote, a.Indice, MandaLeds, _pacote.Length - Cabeca);
                BinaryPrimitives.WriteInt32LittleEndian(_pacote.AsSpan(Cabeca), _pacote.Length - Cabeca);
                BinaryPrimitives.WriteUInt16LittleEndian(_pacote.AsSpan(Cabeca + 4), (ushort)a.Leds);
            }
            /// <summary>Copia as cores (0x00BBGGRR). Falso: são as mesmas do quadro anterior.</summary>
            public bool Por(ReadOnlySpan<uint> cores)
            {
                var d = _pacote.AsSpan(Cores); bool mudou = false;
                for (int i = 0; i < cores.Length; i++)
                {
                    var lugar = d.Slice(i * 4, 4);
                    if (BinaryPrimitives.ReadUInt32LittleEndian(lugar) == cores[i]) continue;
                    BinaryPrimitives.WriteUInt32LittleEndian(lugar, cores[i]); mudou = true;
                }
                return mudou;
            }
            public ReadOnlySpan<byte> Pacote => _pacote;
        }

        public void Mandar(Quadro q) => Tudo(q.Pacote);

        // ---------------- pacotes ----------------

        static void Cabecalho(Span<byte> p, int aparelho, int tipo, int tamanho)
        {
            "ORGB"u8.CopyTo(p);
            BinaryPrimitives.WriteInt32LittleEndian(p[4..], aparelho); BinaryPrimitives.WriteInt32LittleEndian(p[8..], tipo); BinaryPrimitives.WriteInt32LittleEndian(p[12..], tamanho);
        }

        void Mandar(int aparelho, int tipo, ReadOnlySpan<byte> dados)
        {
            Span<byte> c = stackalloc byte[Cabeca];
            Cabecalho(c, aparelho, tipo, dados.Length);
            Tudo(c);
            if (dados.Length > 0) Tudo(dados);
        }

        void Tudo(ReadOnlySpan<byte> d) { while (d.Length > 0) d = d[_s.Send(d)..]; }

        ReadOnlySpan<byte> Esperar(int tipo)
        {
            while (true)
            {
                var (t, n) = Receber();
                if (t == tipo) return n >= 4 ? _corpo.AsSpan(0, n) : throw new InvalidDataException("resposta curta");
            }
        }

        /// <summary>Lê o que o servidor mandou por conta própria. Lança se ele fechou a conexão.</summary>
        public void Escutar()
        {
            while (_s.Poll(0, SelectMode.SelectRead))
            {
                if (_s.Available == 0) throw new SocketException((int)SocketError.ConnectionReset);
                Receber();
            }
        }

        (int Tipo, int Tamanho) Receber()
        {
            Encher(_cabeca, Cabeca);
            if (!_cabeca.AsSpan(0, 4).SequenceEqual("ORGB"u8)) throw new InvalidDataException("não é o OpenRGB");
            int tipo = BinaryPrimitives.ReadInt32LittleEndian(_cabeca.AsSpan(8)), n = BinaryPrimitives.ReadInt32LittleEndian(_cabeca.AsSpan(12));
            if (n is < 0 or > Maior) throw new InvalidDataException("pacote de " + n);
            if (_corpo.Length < n) _corpo = new byte[n];
            Encher(_corpo, n);
            if (tipo == ListaMudou) Desatualizado = true;
            return (tipo, n);
        }

        void Encher(byte[] d, int n)
        {
            for (int i = 0; i < n;)
            {
                int k = _s.Receive(d, i, n - i, SocketFlags.None);
                if (k == 0) throw new SocketException((int)SocketError.ConnectionReset);
                i += k;
            }
        }

        // ---------------- a descrição de um aparelho ----------------

        /// <summary>Lê os dados na ordem do protocolo. Um tamanho que não cabe no pacote lança em vez de ler lixo.</summary>
        ref struct Leitor(ReadOnlySpan<byte> d, int versao)
        {
            ReadOnlySpan<byte> _d = d;

            ReadOnlySpan<byte> Pega(int n)
            {
                if (n < 0 || n > _d.Length) throw new InvalidDataException("descrição cortada");
                var p = _d[..n]; _d = _d[n..]; return p;
            }
            int I() => BinaryPrimitives.ReadInt32LittleEndian(Pega(4));
            uint U() => BinaryPrimitives.ReadUInt32LittleEndian(Pega(4));
            int S() => BinaryPrimitives.ReadUInt16LittleEndian(Pega(2));
            string T() => Encoding.UTF8.GetString(Pega(S())).TrimEnd('\0').Trim();

            public Aparelho Aparelho(int indice)
            {
                _ = I();        // o tamanho, repetido
                int tipo = I();
                string nome = T(), dono = versao >= 1 ? T() : "", _descricao = T(), _versao = T(), _serie = T(), local = T();
                int nModos = S(), ativo = I();
                var modos = new Modo[nModos];
                for (int i = 0; i < nModos; i++) modos[i] = Modo(i);
                var zonas = new Zona[S()];
                int inicio = 0;
                for (int i = 0; i < zonas.Length; i++) { zonas[i] = Zona(i, inicio); inicio += zonas[i].Leds; }
                int leds = S();
                for (int i = 0; i < leds; i++) { T(); U(); }
                // o que vem depois (as cores de agora e os apelidos dos LEDs) não interessa
                return new Aparelho { Indice = indice, Tipo = (TipoDeAparelho)tipo, Nome = nome, Fabricante = dono, Local = local, Ativo = ativo, Modos = modos, Zonas = zonas, Leds = leds };
            }

            Modo Modo(int i)
            {
                string nome = T(); int valor = I(); var aceita = (Aceita)U(); uint vmin = U(), vmax = U(), bmin = 0, bmax = 0, bri = 0;
                if (versao >= 3) { bmin = U(); bmax = U(); }
                uint cmin = U(), cmax = U(), vel = U();
                if (versao >= 3) bri = U();
                uint direcao = U(); var uso = (UsoDaCor)U();
                var cores = new uint[S()]; for (int k = 0; k < cores.Length; k++) cores[k] = U();
                return new Modo { Nome = nome, Indice = i, Valor = valor, Aceita = aceita, VelMin = vmin, VelMax = vmax, BriMin = bmin, BriMax = bmax, CoresMin = cmin, CoresMax = cmax, Vel = vel, Bri = bri, Direcao = direcao, Uso = uso, Cores = cores };
            }

            Zona Zona(int i, int inicio)
            {
                string nome = T(); I(); int min = I(), max = I(), leds = I();
                Pega(S());      // o desenho em grade (teclados)
                if (versao >= 4) for (int n = S(); n > 0; n--) { T(); I(); I(); I(); }
                uint sinais = versao >= 5 ? U() : 0;
                return new Zona { Nome = nome, Indice = i, Min = min, Max = max, Leds = leds, Inicio = inicio, Ajustavel = versao >= 5 ? (sinais & 3) != 0 : min != max };
            }
        }
    }
}
