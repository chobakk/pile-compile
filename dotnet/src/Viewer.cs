// Phone viewer (1.9.5): the main PC (Windows user MAHMOODI) uploads a copy of the database within a minute of a change
// (1.9.20: checked every minute, and at once when the network comes back; a failed upload is retried on the next check),
// receipt scans left out (~1 MB instead of ~290 MB), as an asset of the release «viewer-data» in the usage repository.
// The Android viewer downloads the newest asset and reads it offline. Assets are replaced, not committed: the repo does not grow.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PileCompile
{
    public static class Viewer
    {
        const string MainUser = "MAHMOODI", Tag = "viewer-data";
        static DateTime sentStamp;
        static Timer timer;
        static int busy;

        public static bool IsMain { get { return string.Equals(Environment.UserName, MainUser, StringComparison.OrdinalIgnoreCase); } }

        /// <summary>Startup, real app only, main PC only: first upload after 15 s, then a check every minute (phone edits first, Phone.cs)
        /// (cheap: only the file time is read) and one as soon as Windows reports the network back.</summary>
        public static void Start()
        {
            if (!IsMain || !Usage.On || Workplace.IsNew(Api.Db)) return;  // the phone shows the first workplace only
            timer = new Timer(_ => Tick(), null, 15000, 60000);
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += (s, e) => { if (e.IsAvailable) timer.Change(5000, 60000); };
        }

        static void Tick()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                try { Phone.Pull(); } catch (Exception e) { Log.Write("phone edits: " + e.Message); }  // before the upload: the phone gets the result at once
                var stamp = File.GetLastWriteTimeUtc(Api.Db.Path);  // every commit rewrites the file (journal_mode DELETE)
                if (stamp == sentStamp) return;
                Publish(Api.Db.Path, Tag);
                sentStamp = stamp;
            }
            catch (Exception e) { Log.Write("viewer upload: " + e.Message); }
            finally { busy = 0; }
        }

        /// <summary>Copy of the DB without receipt file contents and sync bookkeeping, gzipped.</summary>
        public static byte[] Snapshot(string dbPath)
        {
            var dir = Path.Combine(App.Work, "tmp");
            Directory.CreateDirectory(dir);
            var tmp = Path.Combine(dir, "viewer-" + Guid.NewGuid().ToString("N") + ".db");
            File.WriteAllBytes(tmp, new byte[0]);  // an empty file is an empty SQLite database (Db never creates one)
            try
            {
                using (var v = new Db(tmp))
                {
                    v.Exec("PRAGMA foreign_keys=OFF");
                    v.Exec("ATTACH DATABASE ? AS src", dbPath);
                    v.Exec("BEGIN");  // one read transaction over src: a consistent copy while the app keeps working
                    var objs = v.Query(@"SELECT type, name, sql FROM src.sqlite_master WHERE sql IS NOT NULL AND type IN ('table','index')
                                         AND name NOT LIKE 'sync\_%' ESCAPE '\' AND name NOT LIKE 'sqlite\_%' ESCAPE '\'
                                         AND tbl_name NOT LIKE 'sync\_%' ESCAPE '\' ORDER BY type DESC");  // tables before indexes
                    foreach (var o in objs)
                    {
                        v.Exec((string)o["sql"]);
                        if ((string)o["type"] != "table") continue;
                        var t = (string)o["name"];
                        if (t == "receipt") v.Exec("INSERT INTO main.receipt SELECT id, owner, owner_id, file_name, '', size_bytes, created_at FROM src.receipt");
                        else v.Exec("INSERT INTO main.\"" + t + "\" SELECT * FROM src.\"" + t + "\"");
                    }
                    v.Exec("COMMIT");
                    v.Exec("DETACH DATABASE src");
                    // 1.9.75: the PC's own sums for the phone (ApiPhone.cs), worked out on the window's thread like phone edits
                    var w = MainForm.Instance;
                    var views = w != null && w.IsHandleCreated ? Sync.Ui(() => Api.PhoneViews()) : Api.PhoneViews();
                    v.Exec("CREATE TABLE phone_view (k TEXT PRIMARY KEY, v TEXT NOT NULL)");
                    foreach (var kv in views) v.Exec("INSERT INTO phone_view(k, v) VALUES(?, ?)", kv.Key, kv.Value);
                    v.Exec("VACUUM");
                }
                using (var ms = new MemoryStream())
                {
                    using (var z = new GZipStream(ms, CompressionLevel.Optimal, true)) using (var f = File.OpenRead(tmp)) f.CopyTo(z);
                    return ms.ToArray();
                }
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        /// <summary>Upload the snapshot as a new asset of release `tag` (made if missing), then remove the older assets.</summary>
        public static string Publish(string dbPath, string tag)
        {
            var gz = Snapshot(dbPath);
            var api = "https://api.github.com/repos/" + Usage.Repo;
            int code;
            var rel = Usage.Http("GET", api + "/releases/tags/" + tag, null, out code);
            if (code == 404)
            {
                rel = Usage.Http("POST", api + "/releases", Api.Json.Serialize(new Row {
                    { "tag_name", tag }, { "name", "Viewer data" }, { "prerelease", true },
                    { "body", "Database copy for the Android viewer, uploaded by the main PC. Do not edit." } }), out code);
            }
            if (code >= 300) throw new Exception("GitHub release: HTTP " + code);
            var r = (Row)Api.Json.DeserializeObject(rel);
            var name = "pile-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".db.gz";
            Usage.Http("POST", "https://uploads.github.com/repos/" + Usage.Repo + "/releases/" + r["id"] + "/assets?name=" + name, gz, "application/gzip", out code);
            if (code >= 300) throw new Exception("GitHub upload: HTTP " + code);
            foreach (Row a in ((System.Collections.IEnumerable)r["assets"]).Cast<Row>())
                if ((string)a["name"] != name) Usage.Http("DELETE", api + "/releases/assets/" + a["id"], null, out code);
            Log.Write("viewer upload: " + name + " (" + gz.Length / 1024 + " KB)");
            return name;
        }
    }
}
