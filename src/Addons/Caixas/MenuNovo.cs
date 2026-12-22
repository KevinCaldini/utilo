using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Caixas
{
    /// <summary>"Pasta do Utilo" no menu Novo do botão direito do Windows (só para o usuário atual, sem pedir administrador).</summary>
    static class NewMenu
    {
        public const string Ext = ".pastautilo";
        const string ProgId = "Utilo.Pasta";

        public static void Register()
        {
            // tira o "Gaveteiro" da versão de teste
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\.gaveteiro", false); Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Utilo.Gaveteiro", false); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            try
            {
                bool mudou = false;
                using var ext = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Ext);
                if (ext.GetValue("") as string != ProgId) { ext.SetValue("", ProgId); mudou = true; }
                using (var sn = ext.CreateSubKey("ShellNew")) if (sn.GetValue("NullFile") == null) { sn.SetValue("NullFile", ""); mudou = true; }
                using var pid = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId);
                if (pid.GetValue("") as string != "Pasta do Utilo") { pid.SetValue("", "Pasta do Utilo"); mudou = true; }
                // ícone próprio com todos os tamanhos (16 a 256): o imageres,-3 de antes era borrado no menu Novo
                string ico = Icone() ?? @"%SystemRoot%\System32\imageres.dll,-3";
                using var icon = pid.CreateSubKey("DefaultIcon");
                if (icon.GetValue("", null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) as string != ico)
                {
                    icon.SetValue("", ico, Microsoft.Win32.RegistryValueKind.ExpandString);
                    mudou = true;
                }
                // avisa o Explorer só quando algo mudou (o aviso é um broadcast para o shell todo)
                if (mudou) SHChangeNotify(0x08000000 /*SHCNE_ASSOCCHANGED*/, 0x0000 /*SHCNF_IDLIST*/, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex) { Shell.Log("menu Novo: " + ex.Message); }
        }

        /// <summary>Tira "Pasta do Utilo" do menu Novo (desinstalação). Chave que não existe é ignorada.</summary>
        public static void Unregister()
        {
            foreach (var nome in new[] { Ext, ProgId, ".gaveteiro", "Utilo.Gaveteiro" })
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + nome, false);
            SHChangeNotify(0x08000000 /*SHCNE_ASSOCCHANGED*/, 0x0000 /*SHCNF_IDLIST*/, IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>Grava o .ico embutido em %LocalAppData%\Utilo (só se faltar ou mudou) e devolve o caminho.</summary>
        static string Icone()
        {
            try
            {
                using var res = typeof(NewMenu).Assembly.GetManifestResourceStream("Utilo.Caixas.pasta-utilo.ico");
                if (res == null) return null;
                using var ms = new MemoryStream();
                res.CopyTo(ms);
                var bytes = ms.ToArray();
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Utilo");
                Directory.CreateDirectory(dir);
                string f = Path.Combine(dir, "pasta-utilo.ico");
                if (!File.Exists(f) || !File.ReadAllBytes(f).AsSpan().SequenceEqual(bytes)) File.WriteAllBytes(f, bytes);
                return f;
            }
            catch (IOException ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            catch (UnauthorizedAccessException ex) { global::Utilo.Addons.Falha.Registrar(ex); }
            return null;
        }

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
    }
}
