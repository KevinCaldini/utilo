using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Utilo.Addons.Atalhos
{
    /// <summary>Um atalho: digitar o código (ex.: /mcd) troca pelo texto, exatamente como foi escrito, e pela imagem se tiver.</summary>
    public sealed class Snippet
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Title { get; set; } = "";
        public string Code { get; set; } = "";
        public string Text { get; set; } = "";
        public bool HasImage { get; set; }
        public DateTime Created { get; set; } = DateTime.Now;
        [JsonIgnore] public string ImagePath => Path.Combine(Store.ImagesDir, Id + ".png");
    }

    /// <summary>Atalho que estava sendo escrito e não foi salvo. Some sozinho 24 horas depois da última mexida.</summary>
    public sealed class Draft
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        /// <summary>Atalho que estava sendo editado (null = era um atalho novo).</summary>
        public string ForId { get; set; }
        public string Title { get; set; } = "";
        public string Code { get; set; } = "";
        public string Text { get; set; } = "";
        public bool HasImage { get; set; }
        /// <summary>A imagem foi trocada ou tirada no rascunho (se não, vale a do atalho).</summary>
        public bool ImageChanged { get; set; }
        public DateTime Updated { get; set; } = DateTime.Now;
        [JsonIgnore] public string ImagePath => Path.Combine(Store.DraftsDir, Id + ".png");
    }

    public sealed class BlockedApp
    {
        /// <summary>Nome do processo, sem .exe (ex.: "WhatsApp").</summary>
        public string Process { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }
    }

    public sealed class SnipSettings
    {
        public List<BlockedApp> Blocked { get; set; } = new();
        public double PanelHeight { get; set; }
    }

    public static class Store
    {
        public static string Root => Disk.AppData("Atalhos");
        public static string ImagesDir => Path.Combine(Root, "imagens");
        public static string DraftsDir => Path.Combine(Root, "rascunhos");
        static string DraftsPath => Path.Combine(Root, "rascunhos.json");
        static string ListPath => Path.Combine(Root, "atalhos.json");
        public static List<Draft> Drafts { get; private set; } = new();
        static string ConfigPath => Path.Combine(Root, "config.json");

        public static List<Snippet> Items { get; private set; } = new();
        public static SnipSettings Settings { get; private set; } = new();
        public static event Action Changed;

        public static void Load()
        {
            try { if (File.Exists(ListPath)) Items = JsonSerializer.Deserialize<List<Snippet>>(File.ReadAllText(ListPath)) ?? new(); }
            catch (Exception ex) { Shell.Log("ler atalhos: " + ex.Message); Items = new(); }
            try { if (File.Exists(ConfigPath)) Settings = JsonSerializer.Deserialize<SnipSettings>(File.ReadAllText(ConfigPath)) ?? new(); }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); Settings = new(); }
            try { if (File.Exists(DraftsPath)) Drafts = JsonSerializer.Deserialize<List<Draft>>(File.ReadAllText(DraftsPath)) ?? new(); }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); Drafts = new(); }
            Directory.CreateDirectory(ImagesDir);
            PurgeDrafts();
        }

        /// <summary>Tira os rascunhos que ninguém mexeu nas últimas 24 horas.</summary>
        public static void PurgeDrafts()
        {
            var old = Drafts.Where(d => d.Updated < DateTime.Now.AddHours(-24)).ToList();
            foreach (var d in old) DeleteDraft(d, false);
            if (old.Count > 0) SaveDrafts();
        }

        public static void SaveDrafts()
        {
            try { Disk.WriteAtomic(DraftsPath, JsonSerializer.Serialize(Drafts, new JsonSerializerOptions { WriteIndented = true })); }
            catch (Exception ex) { Shell.Log("salvar rascunhos: " + ex.Message); }
        }

        public static void DeleteDraft(Draft d, bool save = true)
        {
            if (d == null) return;
            Drafts.Remove(d);
            try { if (File.Exists(d.ImagePath)) File.Delete(d.ImagePath); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            if (save) SaveDrafts();
        }

        public static void Save()
        {
            try { Disk.WriteAtomic(ListPath, JsonSerializer.Serialize(Items, new JsonSerializerOptions { WriteIndented = true })); }
            catch (Exception ex) { Shell.Log("salvar atalhos: " + ex.Message); }
            Changed?.Invoke();
        }

        public static void SaveSettings()
        {
            try { Disk.WriteAtomic(ConfigPath, JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true })); }
            catch (Exception ex) { Shell.Log("salvar config: " + ex.Message); }
            Changed?.Invoke();
        }

        public static void Delete(Snippet s)
        {
            Items.Remove(s);
            try { if (File.Exists(s.ImagePath)) File.Delete(s.ImagePath); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            Save();
        }

        /// <summary>Confere o código antes de salvar. Devolve o problema, ou null se está tudo certo.</summary>
        public static string Validate(string code, Snippet editing)
        {
            if (string.IsNullOrWhiteSpace(code)) return "Escolha um código.";
            if (code.Any(char.IsWhiteSpace)) return "O código não pode ter espaço.";
            if (code.Length < 2) return "Use pelo menos 2 caracteres.";
            var c = code.ToLowerInvariant();
            foreach (var o in Items)
            {
                if (o == editing) continue;
                var oc = (o.Code ?? "").ToLowerInvariant();
                if (oc == c) return $"Já existe um atalho com esse código ({o.Title}).";
                if (oc.StartsWith(c)) return $"O atalho \"{o.Title}\" ({o.Code}) começa com esse código. Escolha outro.";
                if (c.StartsWith(oc)) return $"Esse código começa com o do atalho \"{o.Title}\" ({o.Code}). Escolha outro.";
            }
            return null;
        }
    }
}
