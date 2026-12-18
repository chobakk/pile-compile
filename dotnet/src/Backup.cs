// backup_service.py: one .pcbackup = zip of pile-compile.db + manifest.json (sha256 of the DB). Readable by the Python app too.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace PileCompile
{
    public class BackupInfo
    {
        public string Path, Computer, AppVersion, Revision, CreatedAt, LastChangeAt;
        public long Employees;
    }

    public static class Backup
    {
        public const string Ext = ".pcbackup", Member = "pile-compile.db";
        public static string Dir { get { return Path.Combine(App.Work, "backups"); } }
        static string Pc { get { return string.IsNullOrEmpty(Environment.MachineName) ? "pc" : Environment.MachineName; } }

        static string Sha(string f) { using (var s = File.OpenRead(f)) using (var h = SHA256.Create()) return string.Concat(h.ComputeHash(s).Select(b => b.ToString("x2"))); }

        static string TmpDir()
        {
            var d = Path.Combine(App.Work, "tmp", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static Dictionary<string, object> Facts(string db)
        {
            using (var c = new Db(db, true))
            {
                if ((string)c.Scalar("PRAGMA integrity_check") != "ok") throw new ArgumentException("فایل دیتابیس داخل پشتیبان خراب است (integrity check)");
                var names = new HashSet<string>(c.Query("SELECT name FROM sqlite_master WHERE type='table'").Select(r => (string)r["name"]));
                if (!new[] { "alembic_version", "employee", "audit_log" }.All(names.Contains)) throw new ArgumentException("این فایل پشتیبانِ برنامه PILE COMPILE نیست");
                return new Dictionary<string, object> {
                    { "revision", c.Scalar("SELECT version_num FROM alembic_version") },
                    { "last_change_at", c.Scalar("SELECT max(at) FROM audit_log WHERE action NOT IN ('backup','restore')") },
                    { "employees", c.Scalar("SELECT count(*) FROM employee") } };
            }
        }

        public static string LiveLastChange() { return Facts(Api.Db.Path)["last_change_at"] as string; }

        /// <summary>Consistent copy of the live DB (VACUUM INTO), zipped with its manifest, proven readable, then recorded.</summary>
        public static string Create(string kind, string destDir = null)
        {
            destDir = destDir ?? Dir;
            Directory.CreateDirectory(destDir);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var outp = Path.Combine(destDir, "PileCompile-" + Pc + "-" + stamp + "-" + kind + Ext);
            for (int n = 2; File.Exists(outp); n++) outp = Path.Combine(destDir, "PileCompile-" + Pc + "-" + stamp + "-" + kind + "-" + n + Ext);
            // the zip is written under a name no other run can pick (two copies of the app started in the same second both
            // made "<stamp>-pre_migration.partial" and the second failed with "already exists", 1.9.6), then moved into place
            var partial = Path.Combine(destDir, Path.GetFileNameWithoutExtension(outp) + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".partial");
            var tmp = TmpDir();
            try
            {
                var copy = Path.Combine(tmp, Member);
                Api.Db.Exec("VACUUM INTO ?", copy);
                var man = Facts(copy);
                man["app"] = "PILE COMPILE"; man["app_version"] = App.Version; man["kind"] = kind;
                man["created_at"] = DateTime.Now.ToString("yyyy-MM-dd'T'HH:mm:ss"); man["computer"] = Environment.MachineName;
                man["sha256"] = Sha(copy);
                using (var z = ZipFile.Open(partial, ZipArchiveMode.Create))
                {
                    z.CreateEntryFromFile(copy, Member, CompressionLevel.Optimal);
                    using (var w = new StreamWriter(z.CreateEntry("manifest.json").Open(), new UTF8Encoding(false))) w.Write(Api.Json.Serialize(man));
                }
                // File.Move never overwrites: if another run took this name meanwhile, take the next free "-n" name
                for (int n = 2; ; n++)
                {
                    try { File.Move(partial, outp); break; }
                    catch (IOException) { if (!File.Exists(outp) || n > 99) throw; }
                    outp = Path.Combine(destDir, "PileCompile-" + Pc + "-" + stamp + "-" + kind + "-" + n + Ext);
                }
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
                try { if (File.Exists(partial)) File.Delete(partial); } catch { }  // only this run's own unfinished file
            }
            Read(outp);  // prove it can be restored before reporting success
            Record(kind, outp, null);
            Log.Write("Backup written: " + outp);
            if (destDir == Dir)  // user, Dec 2026: backups must never pile up again; keep only the newest 5 in the app's own folder
                foreach (var f in new DirectoryInfo(Dir).GetFiles("*" + Ext).OrderByDescending(f => f.LastWriteTime).Skip(5))
                    try { f.Delete(); Log.Write("old backup removed: " + f.Name); } catch { }
            return outp;
        }

        /// <summary>Validate a backup and describe it; ArgumentException with a Persian message otherwise.</summary>
        public static BackupInfo Read(string path)
        {
            var tmp = TmpDir();
            try
            {
                Dictionary<string, object> man;
                var dbf = Path.Combine(tmp, Member);
                try
                {
                    using (var z = ZipFile.OpenRead(path))
                    {
                        var me = z.GetEntry("manifest.json"); var de = z.GetEntry(Member);
                        if (me == null || de == null) throw new InvalidDataException();
                        using (var r = new StreamReader(me.Open(), Encoding.UTF8)) man = (Dictionary<string, object>)Api.Json.DeserializeObject(r.ReadToEnd());
                        de.ExtractToFile(dbf);
                    }
                }
                catch (ArgumentException) { throw; }
                catch (Exception) { throw new ArgumentException("این فایل، پشتیبان معتبر PILE COMPILE نیست"); }
                object sha; man.TryGetValue("sha256", out sha);
                if (Sha(dbf) != sha as string) throw new ArgumentException("فایل پشتیبان دستکاری یا ناقص شده است (checksum)");
                var f = Facts(dbf);
                object v;
                return new BackupInfo { Path = path, CreatedAt = man.TryGetValue("created_at", out v) ? v as string : null,
                    Computer = man.TryGetValue("computer", out v) ? (string)v : "?", AppVersion = man.TryGetValue("app_version", out v) ? (string)v : "?",
                    Revision = f["revision"] as string, LastChangeAt = f["last_change_at"] as string, Employees = Convert.ToInt64(f["employees"]) };
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        /// <summary>The backup's DB unpacked into a new temp folder (returned; the caller deletes it). Call Read first.</summary>
        public static string Extract(string path)
        {
            var tmp = TmpDir();
            using (var z = ZipFile.OpenRead(path)) z.GetEntry(Member).ExtractToFile(Path.Combine(tmp, Member));
            return tmp;
        }

        /// <summary>restore_warning: text when this PC holds newer work than the backup.</summary>
        public static string Warning(BackupInfo info)
        {
            var live = LiveLastChange();
            if (live == null || info.LastChangeAt == null || string.CompareOrdinal(live.Replace('T', ' '), info.LastChangeAt.Replace('T', ' ')) <= 0) return null;
            return "اطلاعات این کامپیوتر جدیدتر از پشتیبان است!\nآخرین تغییر اینجا: " + Jalali.FromIso(live, true) +
                   "\nآخرین تغییر در پشتیبان: " + Jalali.FromIso(info.LastChangeAt, true) +
                   "\nبا بازیابی، تغییرات بعد از آن تاریخ روی این کامپیوتر کنار گذاشته می‌شوند (یک نسخه ایمنی از آن‌ها ذخیره می‌شود).";
        }

        /// <summary>Validate → safety backup → swap the file in → reopen. Returns the safety backup path.</summary>
        public static string Restore(string path)
        {
            var info = Read(path);
            // older backups are upgraded after the swap (like the Python app); a newer one needs a newer exe
            if (!Migrate.Known(info.Revision))
                throw new ArgumentException("نسخه ساختار اطلاعات پشتیبان (" + info.Revision + ") از این برنامه (" + App.Schema + ") جدیدتر یا ناشناخته است؛ اول برنامه را به‌روز کنید.");
            var live = Api.Db.Path;
            var safety = Create("pre_restore");
            var staged = Path.ChangeExtension(live, ".restoring");
            using (var z = ZipFile.OpenRead(path)) z.GetEntry(Member).ExtractToFile(staged, true);
            Api.Db.Dispose();
            try { File.Copy(staged, live, true); File.Delete(staged); }
            finally { Api.Db = new Db(live); }
            Migrate.Bring(Api.Db);
            Sync.AfterRestore();
            Log.Write("Restored " + path + " (from " + info.Computer + ", " + info.CreatedAt + ")");
            Record("restore", path, "from " + info.Computer);
            return safety;
        }

        /// <summary>A backup of this kind unless one was made today ("phone": before the first phone edit of the day).</summary>
        public static string IfDue(string kind)
        {
            var today = DateTime.Now.ToString("yyyyMMdd");
            DropStalePartials();
            if (Directory.Exists(Dir) && Directory.EnumerateFiles(Dir, "*" + Ext).Any(p => Path.GetFileName(p).Contains(today) && p.EndsWith("-" + kind + Ext))) return null;
            return Create(kind);
        }

        /// <summary>Unfinished .partial files left by a run that was cut off (power, crash). Never a .pcbackup: those are kept.</summary>
        static void DropStalePartials()
        {
            if (!Directory.Exists(Dir)) return;
            foreach (var p in Directory.EnumerateFiles(Dir, "*.partial"))
                try { if (p.EndsWith(".partial", StringComparison.OrdinalIgnoreCase) && File.GetLastWriteTime(p) < DateTime.Now.AddDays(-1)) { File.Delete(p); Log.Write("stale partial backup removed: " + p); } }
                catch (Exception e) { Log.Write("stale partial not removed: " + p + ": " + e.Message); }
        }

        public static List<string> List()
        {
            return Directory.Exists(Dir) ? Directory.EnumerateFiles(Dir, "*" + Ext).OrderByDescending(File.GetLastWriteTime).ToList() : new List<string>();
        }

        static void Record(string kind, string path, string message)
        {
            Api.Db.Exec("INSERT INTO backup_history(at, kind, file_path, size_bytes, status, message) VALUES(?,?,?,?,?,?)",
                Entry.Now, kind, path, new FileInfo(path).Length, "ok", message);
            Api.AddAudit(kind == "restore" ? "restore" : "backup", "backup", null, null, null, null, null, kind + ": " + Path.GetFileName(path));
        }
    }
}
