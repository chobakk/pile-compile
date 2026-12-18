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

        // refuses while the Tamin program holds the file, then copies the .mdb beside it (fresh false: reuse the last copy)
        public static string Backup(bool fresh = true)
        {
            var ldb = Path.ChangeExtension(Mdb, ".ldb");
            if (File.Exists(ldb)) try { using (File.Open(ldb, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
                catch (IOException) { throw new InvalidOperationException("برنامه بیمه باز است: آن را ببندید و دوباره بزنید"); }
            var bak = !fresh && backup != null ? backup : Path.Combine(Path.GetDirectoryName(Mdb), "Manufactory2-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".mdb");
            if (bak != backup) { File.Copy(Mdb, bak); backup = bak; }
            return bak;
        }

        // Jet SQL literal: values come from this app's own database, quotes doubled; text cut to the column's size
        public static string Lit(object v, int size = 0)
        {
            if (v == null) return "Null";
            if (v is string) { var s = ((string)v).Trim(); if (s == "") return "Null"; if (size > 0 && s.Length > size) s = s.Substring(0, size); return "'" + s.Replace("'", "''") + "'"; }
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }
            // ---- disk files (DSKKAR00.DBF, DSKWOR00.DBF) for the Tamin website: dBase III, numbers as right-aligned text,
        //      Persian text in Iran System (the DOS code page: one byte per letter form, stored right to left)
        static readonly Dictionary<char, byte[]> Forms = new Dictionary<char, byte[]>();  // isolated, initial, final, medial
        const string NoLeft = "ءآأؤإادذرزژوة";  // letters that never join the next one
        static Tamin()
        {
            foreach (var f in ("پ148,149,148,149 چ156,157,156,157 ژ166 گ239,240,239,240 ک237,238,237,238 ك237,238,237,238 ،138 ؟140 ء143 آ141 أ144,144,145,145 إ144,144,145,145 "
                + "ا144,144,145,145 ؤ248 ئ252,142,252,142 ب146,147,146,147 ة249,251,249,250 ت150,151,150,151 ث152,153,152,153 ج154,155,154,155 ح158,159,158,159 خ160,161,160,161 "
                + "د162 ذ163 ر164 ز165 س167,168,167,168 ش169,170,169,170 ص171,172,171,172 ض173,174,173,174 ط175 ظ224 ع225,228,226,227 غ229,232,230,231 ـ139 ف233,234,233,234 "
                + "ق235,236,235,236 ل241,243,241,243 م244,245,244,245 ن246,247,246,247 ه249,251,249,250 و248 ی253,254,252,254 ي253,254,252,254 ى253,254,252,254").Split(' '))
            {
                var b = f.Substring(1).Split(',').Select(byte.Parse).ToArray();
                Forms[f[0]] = b.Length == 1 ? new[] { b[0], b[0], b[0], b[0] } : b;
            }
        }
        static bool JoinsNext(char c) { return Forms.ContainsKey(c) && NoLeft.IndexOf(c) < 0 && "،؟".IndexOf(c) < 0; }

        public static byte[] IranSystem(string s)
        {
            s = s ?? "";
            var o = new List<KeyValuePair<byte, bool>>();  // logical order; bool = digit
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i], n = i + 1 < s.Length ? s[i + 1] : ' ';
                if (c == '\u200c') continue;  // نیم‌فاصله: only breaks the joining
                int d = c >= '0' && c <= '9' ? c - '0' : c >= '۰' && c <= '۹' ? c - '۰' : c >= '٠' && c <= '٩' ? c - '٠' : -1;
                if (d >= 0) { o.Add(new KeyValuePair<byte, bool>((byte)(0x80 + d), true)); continue; }
                byte b;
                bool p = i > 0 && JoinsNext(s[i - 1]);
                if (c == 'ل' && (n == 'ا' || n == 'أ' || n == 'إ')) { b = 0xF2; i++; }  // لا is one glyph
                else if (Forms.ContainsKey(c)) b = Forms[c][(p ? 2 : 0) + (JoinsNext(c) && Forms.ContainsKey(n) && "،؟".IndexOf(n) < 0 ? 1 : 0)];
                else if (c < 128) b = (byte)("()[]{}".IndexOf(c) >= 0 ? ")(][}{"["()[]{}".IndexOf(c)] : c);
                else b = (byte)'?';
                o.Add(new KeyValuePair<byte, bool>(b, false));
            }
            // as the Tamin program's own files: digits stay where they are and split the text; each piece between them
            // is reversed whole, its edge spaces and tabs included
            var r = new List<byte>();
            for (int i = 0; i < o.Count; )
            {
                int j = i; while (j < o.Count && o[j].Value == o[i].Value) j++;
                if (o[i].Value) for (int k = i; k < j; k++) r.Add(o[k].Key);
                else for (int k = j - 1; k >= i; k--) r.Add(o[k].Key);
                i = j;
            }
            return r.ToArray();
        }

        // fields "NAME C10" / "NAME N12"; a row value is a string (ASCII as is), byte[] (already Iran System) or a number
        public static byte[] Dbf(byte[] date, string[] fields, List<object[]> rows)
        {
            var f = fields.Select(x => x.Split(' ')).Select(x => new { Name = x[0], Type = x[1][0], Len = int.Parse(x[1].Substring(1)) }).ToArray();
            int hl = 32 + 32 * f.Length + 1, rl = 1 + f.Sum(x => x.Len);
            var m = new MemoryStream();
            var h = new byte[32]; h[0] = 3; Array.Copy(date, 0, h, 1, 3);
            BitConverter.GetBytes(rows.Count).CopyTo(h, 4); BitConverter.GetBytes((short)hl).CopyTo(h, 8); BitConverter.GetBytes((short)rl).CopyTo(h, 10); h[29] = 0x7E;
            m.Write(h, 0, 32);
            foreach (var x in f) { var d = new byte[32]; Encoding.ASCII.GetBytes(x.Name).CopyTo(d, 0); d[11] = (byte)x.Type; d[16] = (byte)x.Len; m.Write(d, 0, 32); }
            m.WriteByte(0x0D);
            foreach (var row in rows)
            {
                m.WriteByte(0x20);
                for (int i = 0; i < f.Length; i++)
                {
                    var v = row[i];
                    var b = v is byte[] ? (byte[])v : Encoding.ASCII.GetBytes(v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture));
                    var cell = Enumerable.Repeat((byte)' ', f[i].Len).ToArray();
                    int n = Math.Min(b.Length, f[i].Len);
                    Array.Copy(b, 0, cell, f[i].Type == 'N' ? f[i].Len - n : 0, n);
                    m.Write(cell, 0, cell.Length);
                }
            }
            if (rows.Count == 0) m.WriteByte(0x1A);  // as the Tamin program writes them
            return m.ToArray();
        }
    }
}
