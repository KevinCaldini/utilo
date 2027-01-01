using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Media;
using System.Windows.Threading;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Gamepad
{
    /// <summary>
    /// O estado que a tela mostra e o serviço cumpre: o controle da vez, o perfil de cada um, o botão escolhido e a demonstração. Vive na linha da
    /// interface e existe também sem janela, porque os perfis entram sozinhos com ela fechada.
    /// </summary>
    sealed class GamepadViewModel
    {
        readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
        readonly GamepadInputService _servico = new();
        readonly Dictionary<string, Perfil> _ativos = [];
        readonly Stopwatch _demo = new();
        Perfil _semControle;
        bool _visivel, _parou;
        string _escolhido;

        static Preferencias P => GamepadProfileStore.Valor;

        /// <summary>Entrou ou saiu um controle, trocou o perfil, o desenho ou a demonstração.</summary>
        public event Action Mudou;
        /// <summary>Outro botão escolhido no desenho.</summary>
        public event Action Selecionou;
        /// <summary>O conteúdo do perfil mudou.</summary>
        public event Action Editou;
        /// <summary>Um controle acabou de entrar, e este é o perfil dele.</summary>
        public event Action<Identidade, Perfil> Conectou;

        public Identidade[] Controles { get; private set; } = [];
        public Identidade Atual { get; private set; }
        public bool Demo { get; private set; }
        public Botao? Selecionado { get; private set; }
        public Familia Familia => Atual?.Familia ?? P.Desenho;
        /// <summary>Com um controle ou com a demonstração há o que mostrar se mexendo.</summary>
        public bool Vivo => Atual != null;
        public Perfil Perfil => Atual is { } q && !Demo && _ativos.TryGetValue(q.Id, out var p) ? p : _semControle ??= DaFamilia(Familia);

        public GamepadViewModel() => _servico.Mudou += () => _ui.BeginInvoke(Reler);

        static Perfil DaFamilia(Familia f) => P.Perfis.FirstOrDefault(p => p.Familia == f) ?? P.Perfis[0];

        // ---------------- vida ----------------

        public bool Visivel
        {
            get => _visivel;
            set
            {
                if (_visivel == value) return;
                _visivel = value;
                if (value) Acertar(); else { _demo.Stop(); if (Demo) Demonstrar(false); }
                _servico.Visivel = value;
            }
        }
        public bool JanelaEmUso { set => _servico.Suspenso = value; }

        /// <summary>O serviço só fica com a janela fechada se algum perfil tem trabalho: remapear ou pôr a cor da luz.</summary>
        public void Acertar()
        {
            _servico.Fundo = P.ComAJanelaFechada && P.Perfis.Any(p => P.Remapear && p.Remapeia || p.Luz != null);
            foreach (var (id, p) in _ativos) _servico.Planejar(id, P.Remapear && (_visivel || P.ComAJanelaFechada) ? new Plano(p) : null);
        }

        public void Parar() { _parou = true; _servico.Parar(); }
        public void Procurar() => _servico.Reler();

        // ---------------- controles ----------------

        void Reler()
        {
            if (_parou) return;
            var antes = Controles.Select(c => c.Id).ToHashSet();
            Controles = _servico.Lista();
            foreach (var id in _ativos.Keys.Where(id => Controles.All(c => c.Id != id)).ToList()) _ativos.Remove(id);
            Identidade novo = null;
            foreach (var c in Controles)
                // o mesmo lugar do XInput pode ter trocado de controle
                if (!antes.Contains(c.Id) || !_ativos.ContainsKey(c.Id)) { var p = GamepadProfileStore.Para(P, c); _ativos[c.Id] = p; Acender(c, p); novo = c; }
            Acertar();
            if (novo != null) { if (Demo) { Demo = false; _demo.Stop(); } _escolhido = novo.Id; }
            if (!Demo) Escolher();
            Mudou?.Invoke();
            if (novo != null) Conectou?.Invoke(novo, _ativos[novo.Id]);
        }

        void Escolher()
        {
            var era = Atual;
            Atual = Controles.FirstOrDefault(c => c.Id == _escolhido) ?? Controles.FirstOrDefault();
            if (Atual != null && Atual.Familia != P.Desenho) { P.Desenho = Atual.Familia; GamepadProfileStore.Touch(); }
            if (era != Atual) _semControle = null;
            if (Selecionado is { } b && !Desenhos.Tem(Familia, b, Palhetas)) Selecionado = null;
        }

        public bool Palhetas => Atual?.Palhetas == true;

        public void Usar(Identidade c) { _escolhido = c.Id; Demo = false; _demo.Stop(); Escolher(); Mudou?.Invoke(); }

        public void Demonstrar(bool sim, Familia? qual = null)
        {
            if (qual is { } f) { P.Desenho = f; GamepadProfileStore.Touch(); }
            Demo = sim; _semControle = null;
            if (sim) { Atual = DemoSource.Quem(P.Desenho); _demo.Start(); if (Selecionado is { } b && !Desenhos.Tem(Familia, b, Palhetas)) Selecionado = null; }
            else { _demo.Stop(); Escolher(); }
            Mudou?.Invoke();
        }

        public bool Ler(out Leitura l, out Bateria b)
        {
            if (Demo) { l = DemoSource.Ler(_demo.Elapsed.TotalSeconds); b = new(80, false); return true; }
            return _servico.Ler(Atual?.Id, out l, out b);
        }

        public void Selecionar(Botao? b) { if (Selecionado == b) return; Selecionado = b; Selecionou?.Invoke(); }

        // ---------------- perfil ----------------

        public void UsarPerfil(Perfil p)
        {
            if (Atual is { } q && !Demo) { _ativos[q.Id] = p; P.Ultimos[q.Modelo] = p.Id; GamepadProfileStore.Touch(); Acender(q, p); Acertar(); }
            else _semControle = p;
            Mudou?.Invoke();
        }

        /// <summary>Muda o perfil da vez, guarda e manda valer.</summary>
        public void Editar(Action<Perfil> faz) { faz(Perfil); GamepadProfileStore.Touch(); Acertar(); Editou?.Invoke(); }

        public Perfil Criar(string nome, bool copiando)
        {
            if (P.Perfis.Count >= Preferencias.MaximoDePerfis) return null;
            var p = copiando ? Perfil.Copia(GamepadProfileStore.NomeLivre(P, nome)) : new Perfil { Nome = GamepadProfileStore.NomeLivre(P, nome), Familia = Familia, Automatico = false };
            P.Perfis.Add(p); GamepadProfileStore.Touch(); UsarPerfil(p);
            return p;
        }

        public void Renomear(Perfil p, string nome) { nome = nome.Trim(); if (nome == "" || nome == p.Nome) return; p.Nome = nome.Length > Perfil.MaiorNome ? nome[..Perfil.MaiorNome] : nome; GamepadProfileStore.Touch(); Mudou?.Invoke(); }

        /// <summary>Falso: é o único, e sempre fica um.</summary>
        public bool Excluir(Perfil p)
        {
            if (P.Perfis.Count <= 1 || !P.Perfis.Remove(p)) return false;
            foreach (var k in P.Ultimos.Where(x => x.Value == p.Id).Select(x => x.Key).ToList()) P.Ultimos.Remove(k);
            if (_semControle == p) _semControle = null;
            foreach (var c in Controles) if (_ativos.GetValueOrDefault(c.Id) == p) { _ativos[c.Id] = GamepadProfileStore.Para(P, c); Acender(c, _ativos[c.Id]); }
            GamepadProfileStore.Touch(); Acertar(); Mudou?.Invoke();
            return true;
        }

        public void Prender(bool sim) { if (Atual == null || Demo) return; var p = Perfil; GamepadProfileStore.Prender(P, p, sim ? Atual : null); GamepadProfileStore.Touch(); Mudou?.Invoke(); }

        // ---------------- vibração e luz ----------------

        public const int DuracaoDoTeste = 700;
        public void Vibrar() { if (Atual is { Vibra: true } q && !Demo) _servico.Vibrar(q.Id, Perfil.Vibracao / 100.0, DuracaoDoTeste); }
        public void Acender() { if (Atual is { } q && !Demo) Acender(q, Perfil); }

        void Acender(Identidade q, Perfil p) { if (q.Luz && CorDaLuz(p) is { } c) _servico.Iluminar(q.Id, (c.R, c.G, c.B)); }

        /// <summary>A cor do perfil já com o brilho. Nulo: a luz fica como está.</summary>
        public static Color? CorDaLuz(Perfil p)
        {
            if (CorDoBotao.Ler(p.Luz) is not { } c) return null;
            byte B(byte v) => (byte)Math.Round(v * p.Brilho / 100.0);
            return Color.FromRgb(B(c.R), B(c.G), B(c.B));
        }
    }
}
