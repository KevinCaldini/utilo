using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Utilo.Addons.Docs;
using Utilo.Addons.Sound;

namespace Utilo.Addons.Record
{
    /// <summary>Configurações: o tema, o que este PC grava, o x264 opcional e quanto o gravador está usando agora.</summary>
    sealed class SettingsDrawer : Gaveta
    {
        readonly UtiloRecordView _v; readonly TextBlock _pc = Peca.Fraco(), _x264 = Peca.Fraco(), _uso = Peca.Fraco(); readonly Button _testar, _baixar; readonly CheckBox _esconder;
        CancellationTokenSource _parar; string _antes;

        public SettingsDrawer(UtiloRecordView v) : base(esquerda: true)
        {
            _v = v; foreach (var t in new[] { _pc, _x264, _uso }) t.LineHeight = 17;
            _testar = Peca.Botao("BotaoLargo", "Testar de novo", "Grava alguns quadros com cada codificador e guarda os que funcionam", Motor.Testar); _testar.Margin = new Thickness(0, 10, 0, 0);
            _baixar = Peca.Botao("BotaoLargo", "", null, Baixar); _baixar.Margin = new Thickness(0, 10, 0, 0);
            _esconder = Pecas.Chave("Esconder esta janela na gravação", x => { Escolhas.Mudar(a => a.Esconder = x); v.Esconder(); }, out var l); l.Margin = default;
            var p = Peca.Pagina(Peca.Aparencia(), Peca.Cartao(Peca.Titulo("Gravação"), l), Peca.Cartao(Peca.Titulo("O que este PC grava"), _pc, _testar),
                Peca.Cartao(Pecas.Grupo(Kit.Fila(Peca.Titulo("Codificador x264"), Dele()), _x264, _baixar)), Peca.Cartao(Peca.Titulo("Uso agora"), _uso));
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            var topo = Topo("Configurações"); topo.Margin = new Thickness(16, 8, 8, 8);
            g.Children.Add(topo); g.Children.Add(Kit.Em(Peca.Rolagem(p), 0, 1));
            Child = g;
        }

        static TextBlock Dele()
        {
            var i = Pecas.Info("Codificador x264", "Um programa livre (licença GPL) que grava melhor pelo processador. Só faz diferença em PCs sem uma placa de vídeo que grave. Ele é baixado à parte, do projeto FFmpeg, e conferido antes de usar.");
            i.Margin = new Thickness(6, 0, 0, 8); return i;
        }

        async void Baixar()
        {
            if (_parar != null) { _parar.Cancel(); return; }
            if (X264.Instalado) { bool usa = !Escolhas.A.UsarX264; if (Motor.Fase != Fase.Parado) { _v.Dizer("Pare a gravação antes de trocar o codificador.", true); return; } Escolhas.Mudar(a => a.UsarX264 = usa); Motor.Reabrir(); return; }
            try
            {
                using var c = _parar = new CancellationTokenSource(); Atualizar();
                await X264.Baixar(new Progress<double>(p => { if (_parar != null) _x264.Text = $"Baixando… {Math.Floor(p * 100)}% de {X264.Peso}"; }), c.Token);
                Escolhas.Mudar(a => a.UsarX264 = true); Motor.Reabrir(); _v.Dizer("x264 pronto. Os codificadores estão sendo testados de novo.");
            }
            catch (OperationCanceledException) { _v.Dizer("O download foi cancelado."); }
            catch (X264.Recusado ex) { Falha.Registrar(ex); _v.Dizer(ex.Message, true); }
            catch (Exception ex) { Falha.Registrar(ex); _v.Dizer("Não foi possível guardar o x264. Veja se há espaço no disco.", true); }
            finally { _parar = null; Atualizar(); }
        }

        /// <summary>A extensão vai parar: um download pela metade é descartado.</summary>
        public void Soltar() => _parar?.Cancel();

        protected override void Abrindo() => Atualizar();

        public override void Atualizar()
        {
            _esconder.IsChecked = Escolhas.A.Esconder; var m = Motor.Maquina;
            _pc.Text = m == null || Motor.Testando ? "Testando os codificadores…" : string.Join("\n", m.Placas.Append($"{m.Nucleos} núcleos · {Math.Round(m.RamGB)} GB de memória")
                .Concat(m.Codificadores.GroupBy(c => c.Marca).Select(g => Maquina.NomeDa(g.Key) + ": " + string.Join(", ", g.Select(c => Maquina.NomeDoCodec(c.Codec)).Distinct()))));
            _testar.IsEnabled = !Motor.Testando && m != null && Motor.Fase == Fase.Parado;
            if (_parar == null) _x264.Text = !X264.Instalado ? "Opcional. O Utilo Record já grava sem ele." : Escolhas.A.UsarX264 ? "Instalado e em uso." : "Instalado, sem uso.";
            _baixar.Content = Kit.Meio(_parar != null ? "Cancelar" : !X264.Instalado ? $"Baixar ({X264.Peso})" : Escolhas.A.UsarX264 ? "Não usar" : "Usar");
        }

        /// <summary>Uma vez por segundo, com a gaveta aberta.</summary>
        public void Medir(string previa)
        {
            if (!Aberta) return;
            var t = $"Processador: {Quadros.Cpu:0.0}%\nMemória: {Quadros.RamMB:0} MB\nQuadros por segundo: {Quadros.Fps:0}" + (previa.Length > 0 ? $"\nPrévia: {previa}\nAtraso da prévia: {Quadros.Atraso:0} ms" : "") + (Motor.Metodo.Length > 0 ? "\nCaptura: " + Motor.Metodo.ToUpperInvariant() : "") + (Motor.Fase != Fase.Parado ? $"\nQuadros perdidos: {Quadros.Perdidos}\nArquivo: {Quadros.Bytes / 1048576.0:0} MB" : "");
            if (t != _antes) _uso.Text = _antes = t;
        }
    }
}
