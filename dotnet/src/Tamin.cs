// The Tamin (بیمه تامین اجتماعی) program's Access database, read and written in place. Only works on the PC where that program is
// installed (user, 2026-12-17: insurance is done on one PC only); everywhere else Available is false and nothing is touched.
// Jet 4.0 is 32-bit only and this exe is x64, so every call runs in the 32-bit Windows PowerShell with System.Data.OleDb.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static class Tamin
    {
        // the 32-bit Tamin program writes under Program Files (x86), which Windows redirects here; «انتخاب فایل» can point elsewhere (tamin-mdb.txt, per PC)
        static string PickedFile { get { return Path.Combine(App.Work, "tamin-mdb.txt"); } }
        public static string Mdb { get {
            return Environment.GetEnvironmentVariable("PILECOMPILE_TAMIN_MDB")  // env: test-only, a copy of the database
                ?? (File.Exists(PickedFile) ? File.ReadAllText(PickedFile).Trim() : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"VirtualStore\Program Files (x86)\Tamin\DataBase\Manufactory2.mdb")); } }
        public static void Pick(string path) { File.WriteAllText(PickedFile, path); }
        public static bool Available { get { return File.Exists(Mdb); } }

        const string Script = @"param($in, $out)
$ErrorActionPreference = 'Stop'
$j = [IO.File]::ReadAllText($in, [Text.Encoding]::UTF8) | ConvertFrom-Json
$c = New-Object System.Data.OleDb.OleDbConnection(""Provider=Microsoft.Jet.OLEDB.4.0;Data Source=$($j.db)"")
$c.Open()
try {
  if ($j.query) {
    $cmd = $c.CreateCommand(); $cmd.CommandText = $j.query; $r = $cmd.ExecuteReader(); $rows = New-Object System.Collections.ArrayList
    while ($r.Read()) { $h = [ordered]@{}; for ($i = 0; $i -lt $r.FieldCount; $i++) { $v = $r.GetValue($i); if ($v -is [DBNull]) { $v = $null }; $h[$r.GetName($i)] = $v }; [void]$rows.Add($h) }
    $r.Close(); $res = ConvertTo-Json -InputObject @($rows) -Depth 3 -Compress
  } else {
    $t = $c.BeginTransaction()
    try { foreach ($s in $j.exec) { $cmd = $c.CreateCommand(); $cmd.Transaction = $t; $cmd.CommandText = $s; [void]$cmd.ExecuteNonQuery() }; $t.Commit() } catch { $t.Rollback(); throw }
    $res = 'true'
  }
  [IO.File]::WriteAllText($out, $res, (New-Object Text.UTF8Encoding($false)))
} finally { $c.Close() }";

        static object Run(object job)
        {
            string dir = Path.Combine(Path.GetTempPath(), "pc-tamin-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            try
            {
                string ps1 = Path.Combine(dir, "t.ps1"), inp = Path.Combine(dir, "in.json"), outp = Path.Combine(dir, "out.json");
                File.WriteAllText(ps1, Script, new UTF8Encoding(true));
                File.WriteAllText(inp, Api.Json.Serialize(job), new UTF8Encoding(false));
                var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), @"WindowsPowerShell\v1.0\powershell.exe");
                var psi = new ProcessStartInfo(exe, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + ps1 + "\" \"" + inp + "\" \"" + outp + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, StandardErrorEncoding = Encoding.UTF8 };
                using (var p = Process.Start(psi))
                {
                    var err = p.StandardError.ReadToEndAsync(); p.StandardOutput.ReadToEnd(); p.WaitForExit();
                    if (p.ExitCode != 0 || !File.Exists(outp)) throw new InvalidOperationException("دیتابیس بیمه: " + err.Result.Trim());
                }
                return Api.Json.DeserializeObject(File.ReadAllText(outp, Encoding.UTF8));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        public static List<Row> Query(string sql)
        {
            var r = Run(new Dictionary<string, object> { { "db", Mdb }, { "query", sql } }) as object[];
            return r == null ? new List<Row>() : r.Cast<Row>().ToList();
        }

        static string backup;  // the last copy: a single-cell edit (fresh false) reuses it instead of copying 17 MB each time
        // all statements in one transaction, after a full copy of the .mdb beside it; returns the backup's path
        public static string Exec(List<string> sqls, bool fresh = true)
        {
            var bak = Backup(fresh);
            Run(new Dictionary<string, object> { { "db", Mdb }, { "exec", sqls } });
            return bak;
        }

        // checks the Tamin program is closed, then copies the .mdb (or, fresh false, reuses the last copy); its own step on «ثبت در بیمه»
        public static string Backup(bool fresh = true)
        {
            var ldb = Path.ChangeExtension(Mdb, ".ldb");
            if (File.Exists(ldb)) try { using (File.Open(ldb, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
                catch (IOException) { throw new InvalidOperationException("برنامه بیمه باز است: آن را ببندید و دوباره بزنید"); }
            var bak = !fresh && backup != null ? backup : Path.Combine(Path.GetDirectoryName(Mdb), "Manufactory2-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".mdb");
            if (bak != backup) { File.Copy(Mdb, bak); backup = bak; }
            return bak;
        }
        public static string LastBackup { get { return backup; } }

        // Jet SQL literal: values come from this app's own database, quotes doubled; text cut to the column's size
        public static string Lit(object v, int size = 0)
        {
            if (v == null) return "Null";
            if (v is string) { var s = ((string)v).Trim(); if (s == "") return "Null"; if (size > 0 && s.Length > size) s = s.Substring(0, size); return "'" + s.Replace("'", "''") + "'"; }
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }
    }
}
