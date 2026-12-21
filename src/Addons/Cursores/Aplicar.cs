using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Utilo.Addons.Cursores
{
    /// <summary>
    /// Põe os cursores no Windows: gera os arquivos, confere se todos saíram, troca os caminhos em
    /// HKCU\Control Panel\Cursors e pede ao Windows para recarregar. Antes da primeira troca guarda os caminhos que a
    /// pessoa usava; qualquer falha no meio volta para eles.
    /// </summary>
    static class Aplicar
    {
        const string Key = @"Control Panel\Cursors";
        const string SchemeName = "Utilo";
        static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo", "Cursores");
        static string BackupFile => Path.Combine(Disk.AppData("Cursores"), "originais.json");
        static readonly SemaphoreSlim _gate = new(1, 1);
        static int _seq;

        sealed class Backup
        {
            public Dictionary<string, string> Values { get; set; } = new();
            public string Scheme { get; set; }
            public int? SchemeSource { get; set; }
        }

        /// <summary>Gera e aplica (fora da tela: leva um instante). Só o pedido mais novo chega ao Windows.</summary>
        public static Task<bool> ApplyAsync(string style, Palette p, double shrink = 1, double outline = 0)
        {
            int my = Interlocked.Increment(ref _seq);
            var done = new TaskCompletionSource<bool>();
            var t = new Thread(() =>
            {
                _gate.Wait();
                try
                {
                    if (my != _seq) { done.SetResult(false); return; } // já veio outro pedido depois deste
                    done.SetResult(Apply(style, p, shrink, outline));
                }
                catch (Exception ex) { Shell.Log("aplicar: " + ex.Message); done.TrySetResult(false); }
                finally { _gate.Release(); }
            });
            t.SetApartmentState(ApartmentState.STA); // o desenho usa WPF
            t.IsBackground = true;
            t.Start();
            return done.Task;
        }

        static bool Apply(string style, Palette p, double shrink, double outline)
        {
            var dir = Path.Combine(Root, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Dictionary<string, string> paths;
            try
            {
                paths = Arquivos.Build(dir, style, p, shrink, outline);
                // todos os estados têm que existir antes de qualquer troca no Windows
                foreach (var role in Roles.All)
                    if (!paths.TryGetValue(role, out var f) || !File.Exists(f) || new FileInfo(f).Length < 100)
                        throw new IOException("faltou o cursor " + role);
            }
            catch (Exception ex)
            {
                Shell.Log("gerar cursores: " + ex.Message + " (o Windows ficou como estava)");
                TryDelete(dir);
                return false;
            }

            SaveBackup();
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(Key, true);
                foreach (var role in Roles.All) k.SetValue(role, paths[role], RegistryValueKind.ExpandString);
                k.SetValue("", SchemeName, RegistryValueKind.String);
                k.SetValue("Scheme Source", 1, RegistryValueKind.DWord);
            }
            catch (Exception ex)
            {
                Shell.Log("gravar cursores: " + ex.Message + " (voltando para os de antes)");
                Restore();
                return false;
            }
            Reload();
            Cleanup(dir);
            Shell.Log($"cursores aplicados ({style})");
            return true;
        }

        /// <summary>Os cursores do Utilo estão no Windows agora.</summary>
        public static bool Active()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(Key);
                var arrow = k?.GetValue("Arrow", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                return arrow != null && arrow.StartsWith(Root, StringComparison.OrdinalIgnoreCase) && File.Exists(arrow);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }

        /// <summary>Guarda os cursores da pessoa (só se os de agora não forem os do Utilo).</summary>
        static void SaveBackup()
        {
            try
            {
                if (File.Exists(BackupFile) && Active()) return;
                using var k = Registry.CurrentUser.OpenSubKey(Key);
                if (k == null) return;
                var b = new Backup
                {
                    Scheme = k.GetValue("") as string,
                    SchemeSource = k.GetValue("Scheme Source") is int i ? i : null,
                };
                foreach (var role in Roles.All)
                    if (k.GetValue(role, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string v) b.Values[role] = v;
                if (b.Values.Values.Any(v => v.StartsWith(Root, StringComparison.OrdinalIgnoreCase))) return; // já eram os nossos
                Disk.WriteAtomic(BackupFile, JsonSerializer.Serialize(b, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) { Shell.Log("guardar cursores originais: " + ex.Message); }
        }

        /// <summary>Volta para os cursores que a pessoa usava antes (ou os padrão do Windows, se não houver cópia).</summary>
        public static void Restore()
        {
            try
            {
                Backup b = null;
                if (File.Exists(BackupFile)) b = JsonSerializer.Deserialize<Backup>(File.ReadAllText(BackupFile));
                using var k = Registry.CurrentUser.CreateSubKey(Key, true);
                foreach (var role in Roles.All)
                {
                    if (b != null && b.Values.TryGetValue(role, out var v)) k.SetValue(role, v, RegistryValueKind.ExpandString);
                    else k.SetValue(role, "", RegistryValueKind.ExpandString); // vazio = cursor padrão do Windows
                }
                k.SetValue("", b?.Scheme ?? "Windows Default", RegistryValueKind.String);
                if (b?.SchemeSource is int s) k.SetValue("Scheme Source", s, RegistryValueKind.DWord);
                else k.SetValue("Scheme Source", 2, RegistryValueKind.DWord);
                Reload();
                Shell.Log("cursores do Windows de volta");
            }
            catch (Exception ex) { Shell.Log("voltar cursores: " + ex.Message); }
        }

        /// <summary>
        /// Recarrega os cursores. O aviso para todas as janelas (SENDCHANGE) espera cada programa responder: numa linha
        /// própria, para um programa travado no sistema nunca congelar os painéis do Utilo (todos dividem a mesma linha).
        /// </summary>
        static void Reload() => System.Threading.Tasks.Task.Run(() =>
        {
            if (!SystemParametersInfo(0x0057 /*SPI_SETCURSORS*/, 0, IntPtr.Zero, 0x01 | 0x02 /*UPDATEINIFILE | SENDCHANGE*/))
                Shell.Log("recarregar cursores: " + Marshal.GetLastWin32Error());
        });

        /// <summary>Apaga os conjuntos antigos (o Windows pode estar usando o novo).</summary>
        static void Cleanup(string keep)
        {
            try
            {
                foreach (var d in Directory.GetDirectories(Root))
                    if (!d.Equals(keep, StringComparison.OrdinalIgnoreCase)) TryDelete(d);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        static void TryDelete(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SystemParametersInfo(uint action, uint param, IntPtr pv, uint winIni);
    }
}
