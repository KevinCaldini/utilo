using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Xml.Linq;

namespace Utilo.Addons.TempoReverso
{
    /// <summary>
    /// Notificações: lê (só leitura) o banco de notificações do próprio Windows a cada poucos segundos e guarda
    /// uma cópia de cada aviso. Quando um aviso some de lá (foi dispensado), a cópia entra na linha do tempo.
    /// Usa o SQLite que já vem no Windows (winsqlite3.dll), sem instalar nada.
    /// </summary>
    public sealed class NotificationTracker
    {
        sealed class Note { public string Title, Body, Aumid; public DateTime Time; }

        readonly Dictionary<long, Note> _seen = new();
        CancellationTokenSource _cts;
        Dispatcher _ui;
        bool _first = true;

        static string DbPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Notifications", "wpndatabase.db");

        public void Start()
        {
            _ui = Dispatcher.CurrentDispatcher;
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            Task.Run(async () =>
            {
                int failures = 0;
                while (!ct.IsCancellationRequested)
                {
                    try { Scan(); failures = 0; }
                    catch (Exception ex) { if (failures++ == 0) Shell.Log("notificações: " + ex.Message); }
                    try { await Task.Delay(failures > 5 ? 30000 : 4000, ct); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); break; }
                }
            });
        }

        public void Stop() => _cts?.Cancel();

        void Scan()
        {
            if (!File.Exists(DbPath)) return;
            var now = new Dictionary<long, Note>();
            using (var db = new Sqlite(DbPath))
            {
                foreach (var row in db.Query("SELECT n.Id, n.Payload, n.ArrivalTime, h.PrimaryId FROM Notification n LEFT JOIN NotificationHandler h ON n.HandlerId = h.RecordId WHERE n.Type = 'toast'"))
                {
                    long id = row.Long(0);
                    if (_seen.TryGetValue(id, out var known)) { now[id] = known; continue; }
                    var (title, body) = Parse(row.Blob(1));
                    if (title == null && body == null) continue;
                    DateTime t;
                    try { t = DateTime.FromFileTime(row.Long(2)); } catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); t = DateTime.Now; }
                    now[id] = new Note { Title = title, Body = body, Aumid = row.Text(3), Time = t };
                }
            }
            if (!_first)
            {
                foreach (var kv in _seen.Where(kv => !now.ContainsKey(kv.Key)))
                {
                    var n = kv.Value;
                    _ui.BeginInvoke(new Action(() => History.Add(new Ev
                    {
                        Kind = "notificacao", Title = n.Title ?? "Notificação", Body = n.Body, Aumid = n.Aumid, App = AppName(n.Aumid), Key = kv.Key.ToString()
                    })));
                }
            }
            _first = false;
            _seen.Clear();
            foreach (var kv in now) _seen[kv.Key] = kv.Value;
        }

        static (string, string) Parse(byte[] payload)
        {
            if (payload == null || payload.Length == 0) return (null, null);
            try
            {
                var x = XDocument.Parse(Encoding.UTF8.GetString(payload).TrimEnd('\0'));
                var texts = x.Descendants().Where(e => e.Name.LocalName == "text").Select(e => e.Value.Trim()).Where(s => s.Length > 0).ToList();
                if (texts.Count == 0) return (null, null);
                return (texts[0], texts.Count > 1 ? string.Join("\n", texts.Skip(1)) : null);
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return (null, null); }
        }

        /// <summary>Nome amigável do app a partir da identidade (ex.: "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App" vira "Terminal").</summary>
        static string AppName(string aumid)
        {
            if (string.IsNullOrEmpty(aumid)) return "Notificação";
            try
            {
                var type = Type.GetTypeFromProgID("Shell.Application");
                dynamic shell = Activator.CreateInstance(type);
                dynamic folder = shell.NameSpace("shell:AppsFolder");
                dynamic item = folder?.ParseName(aumid);
                string n = item?.Name;
                if (!string.IsNullOrWhiteSpace(n)) return n;
            }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); }
            var s = aumid.Split('!')[0];
            s = s.Split('_')[0];
            var parts = s.Split('.', '\\');
            return parts.Length > 0 ? parts[^1] : aumid;
        }

        public static bool OpenApp(Ev e)
        {
            if (string.IsNullOrEmpty(e.Aumid)) return false;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + e.Aumid) { UseShellExecute = true }); return true; }
            catch (System.Exception falha) { global::Utilo.Addons.Falha.Registrar(falha); return false; }
        }
    }

    /// <summary>Leitura mínima de SQLite pelo winsqlite3.dll do Windows.</summary>
    public sealed class Sqlite : IDisposable
    {
        IntPtr _db;

        public Sqlite(string path)
        {
            var name = Encoding.UTF8.GetBytes(path + "\0");
            int rc = sqlite3_open_v2(name, out _db, 0x00000001 /*READONLY*/, IntPtr.Zero);
            if (rc != 0) { var msg = "abrir banco: " + rc; Dispose(); throw new IOException(msg); }
            sqlite3_busy_timeout(_db, 800);
        }

        public sealed class Row
        {
            readonly IntPtr _s;
            public Row(IntPtr s) { _s = s; }
            public long Long(int i) => sqlite3_column_int64(_s, i);
            public string Text(int i) { var p = sqlite3_column_text16(_s, i); return p == IntPtr.Zero ? null : Marshal.PtrToStringUni(p); }
            public byte[] Blob(int i)
            {
                var p = sqlite3_column_blob(_s, i);
                int n = sqlite3_column_bytes(_s, i);
                if (p == IntPtr.Zero || n <= 0) return null;
                var b = new byte[n];
                Marshal.Copy(p, b, 0, n);
                return b;
            }
        }

        public IEnumerable<Row> Query(string sql)
        {
            if (sqlite3_prepare16_v2(_db, sql, -1, out var stmt, IntPtr.Zero) != 0) throw new IOException("consulta");
            try
            {
                var row = new Row(stmt);
                while (true)
                {
                    int rc = sqlite3_step(stmt);
                    if (rc == 100) yield return row;
                    else break;
                }
            }
            finally { sqlite3_finalize(stmt); }
        }

        public void Dispose()
        {
            if (_db != IntPtr.Zero) { sqlite3_close(_db); _db = IntPtr.Zero; }
        }

        const string Lib = "winsqlite3.dll";
        [DllImport(Lib)] static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Lib)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Lib, CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int n, out IntPtr stmt, IntPtr tail);
        [DllImport(Lib)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Lib)] static extern long sqlite3_column_int64(IntPtr stmt, int i);
        [DllImport(Lib)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int i);
        [DllImport(Lib)] static extern IntPtr sqlite3_column_blob(IntPtr stmt, int i);
        [DllImport(Lib)] static extern int sqlite3_column_bytes(IntPtr stmt, int i);
        [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
    }
}
