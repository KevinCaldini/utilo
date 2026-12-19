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
        /// <summary>"esquerda" ou "direita".</summary>
        public string Lado { get; set; } = "esquerda";
    }

    /// <summary>Gravado em %APPDATA%\Utilo\MesaLimpa\mesalimpa.json.</summary>
    public sealed class Config
    {
        /// <summary>Aparece sozinha quando o PC fica parado.</summary>
        public bool Ocioso { get; set; } = true;
        /// <summary>Quanto tempo parado (segundos) até aparecer.</summary>
        public int OciosoSegundos { get; set; } = 300;
        /// <summary>Não aparece sozinha sobre jogos, vídeos em tela cheia e apresentações.</summary>
        public bool RespeitarTelaCheia { get; set; } = true;
        /// <summary>Atalho de teclado para mostrar e esconder.</summary>
        public bool AtalhoLigado { get; set; } = true;
        /// <summary>"modificadores:tecla" (1 Alt, 2 Ctrl, 4 Shift, 8 Windows). Padrão: Alt + L.</summary>
        public string Atalho { get; set; } = "1:76";
        /// <summary>Animação de entrada e saída (id de Animacoes.Presets).</summary>
        public string Animacao { get; set; } = "fade";
        /// <summary>"tela" (a tela de agora), "papel" (papel de parede atual), "imagem" ou "gif".</summary>
        public string Fundo { get; set; } = "tela";
        public string Imagem { get; set; }
        public string Gif { get; set; }
        /// <summary>Vidro fosco (desfoque) por cima do fundo.</summary>
        public bool Vidro { get; set; } = true;
        public List<WidgetCfg> Widgets { get; set; } = new();

        public void Clamp()
        {
            OciosoSegundos = Math.Clamp(OciosoSegundos, 30, 4 * 3600);
            if (Fundo is not ("papel" or "imagem" or "gif")) Fundo = "tela";
            if (!Animacoes.Presets.ContainsKey(Animacao ?? "")) Animacao = "fade";
            Widgets ??= new();
            Widgets.RemoveAll(w => w == null || string.IsNullOrEmpty(w.Id));
            // widgets novos (de outras extensões, por exemplo) entram no fim da lista
            foreach (var w in WidgetRegistry.All)
                if (!Widgets.Any(x => x.Id == w.Id))
                    Widgets.Add(new WidgetCfg { Id = w.Id, Ligado = true, Ordem = Widgets.Count, Lado = w.LadoPadrao });
            var ord = Widgets.OrderBy(w => w.Ordem).ToList();
            for (int i = 0; i < ord.Count; i++) { ord[i].Ordem = i; if (ord[i].Lado is not "direita") ord[i].Lado = "esquerda"; }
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
            try { if (File.Exists(FilePath)) Current = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath), Json) ?? new(); }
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
