using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Threading;

namespace Utilo.Addons.MesaLimpa
{
    /// <summary>Um widget na tela: ligado ou não, em que posição e de que lado.</summary>
    public sealed class WidgetCfg
    {
        public string Id { get; set; }
        public bool Ligado { get; set; } = true;
        public int Ordem { get; set; }
        /// <summary>Formato antigo (até a versão 3): "esquerda", "centro" ou "direita". Só lido para migrar.</summary>
        public string Lado { get; set; } = "esquerda";
        /// <summary>
        /// Célula da grade 3x3 da tela: linha (t topo, m meio, b base) + coluna (l esquerda, c centro, r direita),
        /// por exemplo "tl", "mc", "br".
        /// </summary>
        public string Celula { get; set; }

        public static readonly string[] Celulas = { "tl", "tc", "tr", "ml", "mc", "mr", "bl", "bc", "br" };

        /// <summary>A célula na linha de baixo, do lado do formato antigo (widget novo, sem célula salva).</summary>
        public static string DoLado(string lado, string vertical = "embaixo") =>
            (vertical switch { "topo" => "t", "meio" => "m", _ => "b" }) + (lado switch { "direita" => "r", "centro" => "c", _ => "l" });
    }

    /// <summary>Gravado em %APPDATA%\Utilo\MesaLimpa\mesalimpa.json.</summary>
    public sealed class ProtetorAnterior
    {
        public string Arquivo { get; set; }
        public bool Ativo { get; set; }
        public int Segundos { get; set; }
        public bool Seguro { get; set; }
    }

    public sealed class Config
    {
        /// <summary>Aparece sozinha quando o PC fica parado.</summary>
        public bool Ocioso { get; set; } = true;
        /// <summary>Quanto tempo parado (segundos) até aparecer.</summary>
        public int OciosoSegundos { get; set; } = 300;
        /// <summary>Não aparece sozinha sobre jogos, vídeos em tela cheia e apresentações.</summary>
        public bool RespeitarTelaCheia { get; set; } = true;
        /// <summary>Não aparece nem bloqueia sozinha enquanto um vídeo está tocando (o atalho continua abrindo).</summary>
        public bool IgnorarVideo { get; set; } = true;
        /// <summary>Com IgnorarVideo: qualquer música ou áudio tocando também conta (Spotify, abas minimizadas).</summary>
        public bool IncluirAudio { get; set; }
        /// <summary>Atalho de teclado para mostrar e esconder.</summary>
        public bool AtalhoLigado { get; set; } = true;
        /// <summary>"modificadores:tecla" (1 Alt, 2 Ctrl, 4 Shift, 8 Windows). Padrão: Alt + L.</summary>
        public string Atalho { get; set; } = "1:76";
        /// <summary>Animação de entrada e saída (id de Animacoes.Presets).</summary>
        public string Animacao { get; set; } = "fade";
        /// <summary>"papel" (papel de parede atual, também o do Wallpaper Engine), "tela" (a tela de agora), "imagem" ou "gif".</summary>
        public string Fundo { get; set; } = "papel";
        /// <summary>Como sair: "mouse" (mexer o mouse) ou "teclado" (qualquer tecla ou clique na tela; o mouse andando não sai). Esc e o atalho sempre saem.</summary>
        public string Saida { get; set; } = "mouse";
        /// <summary>Versão do formato (para ajustar opções de versões anteriores).</summary>
        public int Versao { get; set; }
        public string Imagem { get; set; }
        public string Gif { get; set; }
        /// <summary>Vidro fosco (desfoque) por cima do fundo.</summary>
        public bool Vidro { get; set; } = true;
        public List<WidgetCfg> Widgets { get; set; } = new();
        /// <summary>Formato antigo (até a versão 3): altura de todos os widgets juntos. Só lido para migrar.</summary>
        public string WidgetsVertical { get; set; } = "embaixo";
        /// <summary>Espaço embaixo de cada widget quando vários dividem a mesma célula (0 a 32 px; nunca depois do último).</summary>
        public int Espacamento { get; set; } = 20;
        /// <summary>Formato antigo (até a versão 4): o interruptor "Integrar com o bloqueio do Windows". Só lido para migrar.</summary>
        public bool Bloqueio { get; set; }
        /// <summary>Tempo total parado até bloquear o Windows com a Tela de Descanso aberta (segundos). 0: não bloqueia.</summary>
        public int BloqueioSegundos { get; set; }
        /// <summary>O protetor de tela do Windows de antes da integração antiga (1.1.0): só lido para devolver.</summary>
        public ProtetorAnterior Anterior { get; set; }

        public void Clamp()
        {
            OciosoSegundos = Math.Clamp(OciosoSegundos, TempoPicker.Minimo, 120 * 60 + 59);
            // até a versão 1 o padrão era a tela de agora; o padrão passou a ser o papel de parede
            if (Versao < 2) { if (Fundo is null or "tela") Fundo = "papel"; Versao = 2; }
            if (Fundo is not ("tela" or "imagem" or "gif")) Fundo = "papel";
            // "Clicar na tela" (até a versão 3) virou "Teclado ou clique na tela"
            if (Saida is "clique") Saida = "teclado";
            if (Saida is not "teclado") Saida = "mouse";
            Espacamento = Math.Clamp(Espacamento, 0, 32);
            // até a versão 4 havia o interruptor "Integrar com o bloqueio do Windows": desligado vira "não bloqueia" (0);
            // ligado mantém o tempo escolhido (ou o do Windows, se ainda não tinha sido lido)
            bool migrarBloqueio = Versao < 5;
            if (migrarBloqueio)
            {
                if (!Bloqueio) BloqueioSegundos = 0;
                else if (BloqueioSegundos <= 0) BloqueioSegundos = Energia.TempoDoWindows();
                Bloqueio = false;
            }
            BloqueioSegundos = BloqueioSegundos <= 0 ? 0 : Math.Clamp(BloqueioSegundos, TempoPicker.Minimo, 120 * 60 + 59);
            if (WidgetsVertical is not ("topo" or "meio")) WidgetsVertical = "embaixo";
            if (!Animacoes.Presets.ContainsKey(Animacao ?? "")) Animacao = "fade";
            Widgets ??= new();
            Widgets.RemoveAll(w => w == null || string.IsNullOrEmpty(w.Id));
            // até a versão 2 o "timer" era o relógio com a data e o tempo parado juntos: vira "Relógio e Data" no
            // mesmo lugar (mesmo lado, mesma ordem, ligado do mesmo jeito) e o "Timer" novo logo abaixo
            if (Versao < 3)
            {
                var ord0 = Widgets.OrderBy(w => w.Ordem).ToList();
                int i = ord0.FindIndex(w => w.Id == "timer");
                if (i >= 0 && !ord0.Any(w => w.Id == "relogio"))
                {
                    var t = ord0[i];
                    ord0.Insert(i, new WidgetCfg { Id = "relogio", Ligado = t.Ligado, Lado = t.Lado });
                    for (int k = 0; k < ord0.Count; k++) ord0[k].Ordem = k;
                    Widgets = ord0;
                }
                Versao = 3;
            }
            // até a versão 3: lado por widget + altura de todos juntos; vira a célula 3x3 de cada um (nada se perde)
            if (Versao < 4)
            {
                foreach (var w in Widgets) if (string.IsNullOrEmpty(w.Celula)) w.Celula = WidgetCfg.DoLado(w.Lado, WidgetsVertical);
                Versao = 4;
            }
            if (migrarBloqueio) Versao = 5;
            // widgets novos (de outras extensões, por exemplo) entram no fim da lista
            foreach (var w in WidgetRegistry.All)
                if (!Widgets.Any(x => x.Id == w.Id))
                    Widgets.Add(new WidgetCfg { Id = w.Id, Ligado = true, Ordem = Widgets.Count, Lado = w.LadoPadrao, Celula = WidgetCfg.DoLado(w.LadoPadrao) });
            var ord = Widgets.OrderBy(w => w.Ordem).ToList();
            for (int i = 0; i < ord.Count; i++)
            {
                ord[i].Ordem = i;
                if (Array.IndexOf(WidgetCfg.Celulas, ord[i].Celula) < 0)
                    ord[i].Celula = WidgetCfg.DoLado(WidgetRegistry.Find(ord[i].Id)?.LadoPadrao ?? ord[i].Lado);
            }
            Widgets = ord;
        }
    }

    public static class Settings
    {
        static string FilePath => Path.Combine(Disk.AppData("MesaLimpa"), "mesalimpa.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
        static DispatcherTimer _save;

        public static Config Current { get; private set; } = new();
        public static event Action Changed;

        public static void Load()
        {
            try { var txt = Disk.ReadWithBackup(FilePath, t => { try { return JsonSerializer.Deserialize<Config>(t, Json) != null; } catch (JsonException) { return false; } });
                if (txt != null) Current = JsonSerializer.Deserialize<Config>(txt, Json) ?? new(); /* gravação interrompida: usa a cópia .bak */ }
            catch (Exception ex) { Shell.Log("ler opções: " + ex.Message); Current = new(); }
            Current.Clamp();
        }

        public static void Touch()
        {
            Current.Clamp();
            Changed?.Invoke();
            if (_save == null)
            {
                _save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _save.Tick += (_, __) => { _save.Stop(); SaveNow(); };
            }
            _save.Stop();
            _save.Start();
        }

        public static void Flush()
        {
            if (_save == null || !_save.IsEnabled) return;
            _save.Stop();
            SaveNow();
        }

        static void SaveNow()
        {
            try { Disk.WriteAtomic(FilePath, JsonSerializer.Serialize(Current, Json)); }
            catch (Exception ex) { Shell.Log("gravar opções: " + ex.Message); }
        }
    }
}
