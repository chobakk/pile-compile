// Sync between PCs through a PRIVATE GitHub repository (1.1.0).
//  * Triggers write (table, key, op) of every local change to sync_log. A round = pull, then push:
//    pull  - download log/*.json.gz files not in sync_seen and apply them (upsert / delete by primary key);
//    push  - upload the current content of every logged row as one new log/<stamp>-<pc>.json.gz, then clear the log.
//  * New ids: each PC owns the block [pc*1e12, (pc+1)*1e12). A row this PC inserted outside its block is renumbered into it
//    (children and receipts follow) before anything is pulled or pushed, so ids made on two PCs never meet.
//  * Same row changed on two PCs: a change not pushed yet wins locally; otherwise the later push stamp wins (sync_ver),
//    so every PC ends with the same row. Two rows that clash on a UNIQUE key (same person, same attendance day) are merged
//    into the one with the smaller id, on every PC alike (sync_alias remembers the merge for rows that arrive later).
//  * The first PC uploads base/base.db.gz; another PC joins by downloading it (after a backup of its own DB).
//  * Repo + token stay on this PC only (App.Work\sync.key, encrypted with Windows DPAPI for this Windows user).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PileCompile
{
    public static class Sync
    {
        const long Block = 1000000000000L;
        static readonly HashSet<string> LocalOnly = new HashSet<string> { "phone_op", "phone_seen", "alembic_version", "backup_history", "sync_log", "sync_state", "sync_seen", "sync_ver", "sync_alias" };
        static readonly HashSet<string> ReceiptOwners = new HashSet<string> { "expense", "income", "advance", "payment", "letter" };
        static Db Db { get { return Api.Db; } }
        static string KeyFile { get { return Path.Combine(App.Work, "sync.key"); } }

        static string repo, token;
        static long pc;
        static volatile bool running;
        static string lastError, lastOk;
        static System.Threading.Timer timer;

        public static bool Configured { get { return repo != null && token != null && pc > 0; } }

        // ---------------------------------------------------------------- settings file
        static void Load()
        {
            repo = token = null; pc = 0;
            if (!File.Exists(KeyFile)) return;
            try
            {
                var plain = System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
                var p = Encoding.UTF8.GetString(plain).Split('\n');
                repo = p[0]; token = p[1]; pc = long.Parse(p[2]);
            }
            catch (Exception e) { Log.Write("sync.key unreadable: " + e.Message); }
        }

        static void Save()
        {
            Directory.CreateDirectory(App.Work);
            var plain = Encoding.UTF8.GetBytes(repo + "\n" + token + "\n" + pc);
            File.WriteAllBytes(KeyFile, System.Security.Cryptography.ProtectedData.Protect(plain, null, System.Security.Cryptography.DataProtectionScope.CurrentUser));
        }

        /// <summary>Startup (real window only): triggers in place and a round every minute.</summary>
        public static void Start()
        {
            Load();
            if (!Configured) return;
            Install(Db);
            timer = new System.Threading.Timer(_ => Kick(), null, 15000, 60000);
        }

        public static void Forget()
        {
            if (timer != null) { timer.Dispose(); timer = null; }
            if (File.Exists(KeyFile)) File.Delete(KeyFile);
            Drop(Db);
            Db.Exec("DELETE FROM sync_log");
            repo = token = null; pc = 0; lastOk = lastError = null;
        }

        /// <summary>After a backup restore: the restored log would push old rows over everyone's newer data, so it is dropped;
        /// logs newer than the backup are pulled again (sync_seen came back older), which brings the shared data back.</summary>
        public static void AfterRestore()
        {
            if (!Configured) return;
            Install(Db);
            Db.Exec("DELETE FROM sync_log");
        }

        public static object Status()
        {
            long pending = Configured ? Money.L(Db.Scalar("SELECT count(*) FROM (SELECT DISTINCT tbl, rid FROM sync_log)")) : 0;
            return new { configured = Configured, repo, pc, pending, running, last_ok = lastOk, error = lastError, machine = Environment.MachineName };
        }

        // ---------------------------------------------------------------- setup
        /// <summary>mode "create": this PC's data becomes the shared data (the repo is made private if missing).
        /// mode "join": this PC takes the shared data (its own DB is backed up first).</summary>
        public static void Setup(string repoName, string tok, string mode)
        {
            repoName = (repoName ?? "").Trim().Trim('/');
            if (repoName.StartsWith("https://github.com/")) repoName = repoName.Substring(19);
            tok = (tok ?? "").Trim();
            if (repoName.Split('/').Length != 2 || repoName.Split('/').Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("نام مخزن باید به شکل owner/name باشد");
            if (tok.Length < 20) throw new ArgumentException("توکن GitHub را وارد کنید");
            if (mode != "create" && mode != "join") throw new ArgumentException("حالت نامعتبر");
            string oldRepo = repo, oldTok = token; long oldPc = pc;
            repo = repoName; token = tok; pc = 0;
            try
            {
                int code;
                var info = Http("GET", "https://api.github.com/repos/" + repo, null, out code);
                if (code == 404)
                {
                    if (mode == "join") throw new ArgumentException("مخزن «" + repo + "» پیدا نشد (یا توکن به آن دسترسی ندارد)");
                    var me = (Row)Api.Json.DeserializeObject(Http("GET", "https://api.github.com/user", null, out code));
                    if (!string.Equals((string)me["login"], repo.Split('/')[0], StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("مخزن پیدا نشد؛ برای ساختن خودکار، صاحب مخزن باید همان حساب توکن (" + me["login"] + ") باشد");
                    Http("POST", "https://api.github.com/user/repos", Api.Json.Serialize(new { name = repo.Split('/')[1], @private = true, auto_init = true,
                         description = "Pile Compile shared data (private)" }), out code);
                    if (code >= 300) throw new ArgumentException("ساخت مخزن نشد (کد " + code + ")؛ توکن باید اجازه ساخت مخزن داشته باشد");
                    info = Http("GET", "https://api.github.com/repos/" + repo, null, out code);
                }
                if (code >= 300) throw new ArgumentException("دسترسی به مخزن نشد (کد " + code + "). توکن را بررسی کنید");
                if (!Equals(((Row)Api.Json.DeserializeObject(info))["private"], true)) throw new ArgumentException("این مخزن عمومی است. اطلاعات مالی و کد ملی فقط در مخزن خصوصی (Private) گذاشته می‌شود");
                var files = Tree();
                bool hasBase = files.Contains("base/base.db.gz");
                if (mode == "create")
                {
                    if (hasBase) throw new ArgumentException("این مخزن از قبل اطلاعات مشترک دارد؛ «اتصال و دریافت اطلاعات» را بزنید");
                    pc = Register(files);
                    Install(Db);
                    UploadBase();
                }
                else
                {
                    if (!hasBase) throw new ArgumentException("این مخزن هنوز اطلاعات مشترک ندارد؛ روی رایانه اصلی «شروع با اطلاعات این رایانه» را بزنید");
                    var gz = GetBytes("base/base.db.gz");
                    Backup.Create("pre_sync");
                    var live = Db.Path;
                    var staged = Path.ChangeExtension(live, ".syncing");
                    using (var i = new GZipStream(new MemoryStream(gz), CompressionMode.Decompress))
                    using (var o = File.Create(staged)) i.CopyTo(o);
                    using (var check = new Db(staged, true))
                    {
                        var rev = check.Scalar("SELECT version_num FROM alembic_version") as string;
                        if (!Migrate.Known(rev)) throw new ArgumentException("اطلاعات مشترک با نسخه جدیدتر برنامه ساخته شده؛ اول برنامه را به‌روز کنید");
                    }
                    Api.Db.Dispose();
                    try { File.Copy(staged, live, true); File.Delete(staged); }
                    finally { Api.Db = new Db(live); }
                    Migrate.Bring(Api.Db);
                    pc = Register(files);
                    Db.Exec("DELETE FROM sync_log");
                    Install(Db);
                    Api.AddAudit("restore", "sync", null, null, null, null, null, "دریافت اطلاعات مشترک از " + repo);
                }
                Save();
                lastError = null;
                if (timer == null) timer = new System.Threading.Timer(_ => Kick(), null, 2000, 60000);
                else Kick();
            }
            catch
            {
                if (pc == 0) { repo = oldRepo; token = oldTok; pc = oldPc; }
                throw;
            }
        }

        static long Register(List<string> files)
        {
            long n = files.Where(f => f.StartsWith("pcs/") && f.EndsWith(".json")).Select(f => { long x; return long.TryParse(f.Substring(4, f.Length - 9), out x) ? x : 0; })
                          .DefaultIfEmpty(0).Max() + 1;
            for (int tries = 0; tries < 20; tries++, n++)
            {
                int code;
                Put("pcs/" + n + ".json", Encoding.UTF8.GetBytes(Api.Json.Serialize(new { machine = Environment.MachineName, at = DateTime.UtcNow.ToString("o") })), "register PC " + n, out code);
                if (code < 300) return n;
                if (code != 422 && code != 409) throw new Exception("ثبت این رایانه در مخزن نشد (کد " + code + ")");
            }
            throw new Exception("ثبت این رایانه در مخزن نشد");
        }

        static void UploadBase()
        {
            var tmp = Path.Combine(App.Work, "sync-base.db");
            if (File.Exists(tmp)) File.Delete(tmp);
            Db.Exec("DELETE FROM sync_log");
            Db.Exec("VACUUM INTO ?", tmp);
            byte[] gz;
            using (var ms = new MemoryStream())
            {
                using (var z = new GZipStream(ms, CompressionLevel.Optimal, true)) using (var f = File.OpenRead(tmp)) f.CopyTo(z);
                gz = ms.ToArray();
            }
            File.Delete(tmp);
            int code;
            Put("base/base.db.gz", gz, "shared base from " + Environment.MachineName, out code);
            if (code >= 300) throw new Exception("بارگذاری اطلاعات پایه نشد (کد " + code + ")");
        }

        // ---------------------------------------------------------------- triggers
        public static void Install(Db db)
        {
            foreach (var t in Tables(db))
            {
                var pk = Pk(db, t);
                if (pk == null) continue;
                const string When = " WHEN NOT EXISTS (SELECT 1 FROM sync_state WHERE k = 'mute') BEGIN INSERT INTO sync_log(tbl, rid, op) VALUES('";
                db.Exec("CREATE TRIGGER IF NOT EXISTS \"sync_i_" + t + "\" AFTER INSERT ON \"" + t + "\"" + When + t + "', NEW.\"" + pk + "\", 'i'); END");
                db.Exec("CREATE TRIGGER IF NOT EXISTS \"sync_u_" + t + "\" AFTER UPDATE ON \"" + t + "\"" + When + t + "', NEW.\"" + pk + "\", 'u'); END");
                db.Exec("CREATE TRIGGER IF NOT EXISTS \"sync_d_" + t + "\" AFTER DELETE ON \"" + t + "\"" + When + t + "', OLD.\"" + pk + "\", 'd'); END");
            }
        }

        static void Drop(Db db)
        {
            foreach (var r in db.Query("SELECT name FROM sqlite_master WHERE type = 'trigger' AND name LIKE 'sync\\_%' ESCAPE '\\'"))
                db.Exec("DROP TRIGGER \"" + r["name"] + "\"");
        }

        static List<string> Tables(Db db)
        {
            return db.Query("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name").Select(r => (string)r["name"])
                     .Where(t => !LocalOnly.Contains(t)).ToList();
        }

        static readonly Dictionary<string, string> PkCache = new Dictionary<string, string>();
        static string Pk(Db db, string t)
        {
            string pk;
            if (PkCache.TryGetValue(t, out pk)) return pk;
            var cols = db.Query("PRAGMA table_info(\"" + t + "\")").Where(c => Money.L(c["pk"]) > 0).ToList();
            return PkCache[t] = cols.Count == 1 ? (string)cols[0]["name"] : null;
        }

        static List<string> Cols(Db db, string t) { return db.Query("PRAGMA table_info(\"" + t + "\")").Select(c => (string)c["name"]).ToList(); }

        /// <summary>parent table -> (child table, column) of every declared foreign key.</summary>
        static Dictionary<string, List<string[]>> Children(Db db)
        {
            var d = new Dictionary<string, List<string[]>>();
            foreach (var t in Tables(db))
                foreach (var fk in db.Query("PRAGMA foreign_key_list(\"" + t + "\")"))
                {
                    var p = (string)fk["table"];
                    if (!d.ContainsKey(p)) d[p] = new List<string[]>();
                    d[p].Add(new[] { t, (string)fk["from"] });
                }
            return d;
        }

        static void Mute(bool on) { if (on) Db.Exec("INSERT OR REPLACE INTO sync_state(k, v) VALUES('mute', '1')"); else Db.Exec("DELETE FROM sync_state WHERE k = 'mute'"); }

        /// <summary>Point children (and receipts) of t.from at t.to. Not muted: the moved rows are pushed like any change.</summary>
        static void Repoint(Dictionary<string, List<string[]>> kids, string t, object from, object to)
        {
            List<string[]> list;
            if (kids.TryGetValue(t, out list))
                foreach (var c in list) Db.Exec("UPDATE \"" + c[0] + "\" SET \"" + c[1] + "\" = ? WHERE \"" + c[1] + "\" = ?", to, from);
            if (ReceiptOwners.Contains(t)) Db.Exec("UPDATE receipt SET owner_id = ? WHERE owner = ? AND owner_id = ?", to, t, from);
        }

        /// <summary>Rows this PC inserted outside its id block move into it (see header).</summary>
        static void Renumber()
        {
            long lo = pc * Block, hi = lo + Block;
            var kids = Children(Db);
            foreach (var r in Db.Query("SELECT DISTINCT tbl, rid FROM sync_log WHERE op = 'i'"))
            {
                var t = (string)r["tbl"];
                if (!(r["rid"] is long)) continue;
                long old = (long)r["rid"];
                if (old >= lo && old < hi) continue;
                var pk = Pk(Db, t);
                if (pk == null || Db.Scalar("SELECT 1 FROM \"" + t + "\" WHERE \"" + pk + "\" = ?", old) == null) continue;
                long nid = Math.Max(Money.L(Db.Scalar("SELECT max(\"" + pk + "\") FROM \"" + t + "\" WHERE \"" + pk + "\" >= ? AND \"" + pk + "\" < ?", lo, hi)), lo) + 1;
                Db.Exec("UPDATE \"" + t + "\" SET \"" + pk + "\" = ? WHERE \"" + pk + "\" = ?", nid, old);
                Repoint(kids, t, old, nid);
                Undo.Forget();  // undo SQL points at the old id
                Db.Exec("DELETE FROM sync_log WHERE tbl = ? AND rid = ?", t, old);
            }
        }

        // ---------------------------------------------------------------- one round
        public static void Kick()
        {
            if (!Configured || running) return;
            running = true;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { Round(); lastError = null; lastOk = Jalali.FromIso(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), true); }
                catch (Exception e) { lastError = e is WebException ? "اینترنت یا GitHub در دسترس نیست" : e.Message; Log.Write("sync: " + e); }
                finally { running = false; }
            });
        }

        internal static T Ui<T>(Func<T> f)
        {
            var w = MainForm.Instance;
            if (w == null || !w.IsHandleCreated) throw new Exception("window not ready");
            return (T)w.Invoke(f);
        }

        static void Round()
        {
            var files = Tree();
            var seen = Ui(() => new HashSet<string>(Db.Query("SELECT file FROM sync_seen").Select(r => (string)r["file"])));
            var fresh = files.Where(f => f.StartsWith("log/") && f.EndsWith(".json.gz") && !seen.Contains(f)).OrderBy(f => f, StringComparer.Ordinal).ToList();
            var got = new List<KeyValuePair<string, Row>>();
            foreach (var f in fresh)
            {
                using (var z = new GZipStream(new MemoryStream(GetBytes(f)), CompressionMode.Decompress))
                using (var rd = new StreamReader(z, Encoding.UTF8))
                    got.Add(new KeyValuePair<string, Row>(f, (Row)Api.Json.DeserializeObject(rd.ReadToEnd())));
            }
            int changed = got.Count > 0 ? Ui(() => { var n = Apply(got); if (n > 0) Undo.Forget(); return n; }) : 0;

            var snap = Ui(() => Snapshot());
            if (snap != null)
            {
                var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + "-" + pc.ToString("D4");
                var path = "log/" + stamp + ".json.gz";
                byte[] gz;
                using (var ms = new MemoryStream())
                {
                    using (var z = new GZipStream(ms, CompressionLevel.Optimal, true))
                    {
                        var b = Encoding.UTF8.GetBytes(Api.Json.Serialize(new Row { { "pc", pc }, { "machine", Environment.MachineName }, { "stamp", stamp }, { "rows", snap.Item2 } }));
                        z.Write(b, 0, b.Length);
                    }
                    gz = ms.ToArray();
                }
                int code;
                Put(path, gz, "changes from PC " + pc, out code);
                if (code >= 300) throw new Exception("ارسال تغییرات نشد (کد " + code + ")");
                Ui(() => { Commit(snap.Item1, snap.Item2, stamp, path); return 0; });
            }
            if (changed > 0) Ui(() => { MainForm.Instance.Js("window.onSync && onSync(" + changed + ")"); return 0; });
        }

        /// <summary>Renumber, then the current content of every logged row (null = deleted). Null when nothing is pending.</summary>
        static Tuple<long, List<Row>> Snapshot()
        {
            Db.Exec("PRAGMA foreign_keys=OFF");
            Db.Exec("BEGIN");
            try { Renumber(); Db.Exec("COMMIT"); }
            catch { Db.Exec("ROLLBACK"); throw; }
            finally { Db.Exec("PRAGMA foreign_keys=ON"); }
            var max = Db.Scalar("SELECT max(seq) FROM sync_log");
            if (max == null) return null;
            var rows = new List<Row>();
            foreach (var k in Db.Query("SELECT tbl, rid FROM sync_log WHERE seq <= ? GROUP BY tbl, rid", max))
            {
                var t = (string)k["tbl"];
                var pk = Pk(Db, t);
                if (pk == null) continue;
                var row = Db.Query("SELECT * FROM \"" + t + "\" WHERE \"" + pk + "\" = ?", k["rid"]).FirstOrDefault();
                rows.Add(new Row { { "t", t }, { "k", k["rid"] }, { "row", row } });
            }
            return Tuple.Create((long)max, rows);
        }

        static void Commit(long maxSeq, List<Row> rows, string stamp, string file)
        {
            Db.Exec("BEGIN");
            try
            {
                Db.Exec("DELETE FROM sync_log WHERE seq <= ?", maxSeq);
                foreach (var r in rows) Db.Exec("INSERT OR REPLACE INTO sync_ver(tbl, rid, stamp) VALUES(?,?,?)", r["t"], r["k"], stamp);
                Db.Exec("INSERT OR IGNORE INTO sync_seen(file) VALUES(?)", file);
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
        }

        static int Cmp(object a, object b)
        {
            if (a is string || b is string) return string.CompareOrdinal(Convert.ToString(a), Convert.ToString(b));
            return Convert.ToInt64(a).CompareTo(Convert.ToInt64(b));
        }

        static object Norm(object v) { return v is decimal ? (object)Convert.ToDouble(v) : v is int ? (object)Convert.ToInt64(v) : v; }

        /// <summary>Apply downloaded files in stamp order (see header for who wins). Returns rows changed.</summary>
        static int Apply(List<KeyValuePair<string, Row>> files)
        {
            int n = 0;
            var tables = new HashSet<string>(Tables(Db));
            var kids = Children(Db);
            var fks = tables.ToDictionary(t => t, t => Db.Query("PRAGMA foreign_key_list(\"" + t + "\")").Select(f => new[] { (string)f["from"], (string)f["table"] }).ToList());
            var uniques = tables.ToDictionary(t => t, t => Db.Query("PRAGMA index_list(\"" + t + "\")").Where(i => Money.L(i["unique"]) == 1 && (string)i["origin"] != "pk")
                .Select(i => Db.Query("PRAGMA index_info(\"" + i["name"] + "\")").Select(c => (string)c["name"]).ToList()).ToList());
            var cols = tables.ToDictionary(t => t, t => new HashSet<string>(Cols(Db, t)));
            Func<string, object, object> alias = (t, k) => Db.Scalar("SELECT to_id FROM sync_alias WHERE tbl = ? AND from_id = ?", t, k);

            Db.Exec("PRAGMA foreign_keys=OFF");
            Db.Exec("BEGIN");
            try
            {
                Renumber();
                foreach (var f in files)
                {
                    var stamp = (string)f.Value["stamp"];
                    foreach (Row e in (object[])f.Value["rows"])
                    {
                        var t = (string)e["t"];
                        if (!tables.Contains(t)) { Log.Write("sync: unknown table " + t + " in " + f.Key); continue; }
                        var pk = Pk(Db, t);
                        var k = Norm(e["k"]);
                        if (pk == null || alias(t, k) != null) continue;
                        if (Db.Scalar("SELECT 1 FROM sync_log WHERE tbl = ? AND rid = ?", t, k) != null) continue;  // changed here, not pushed yet: ours wins
                        var ver = Db.Scalar("SELECT stamp FROM sync_ver WHERE tbl = ? AND rid = ?", t, k) as string;
                        if (ver != null && string.CompareOrdinal(ver, stamp) >= 0) continue;
                        var row = e["row"] as Row;
                        if (row == null)
                        {
                            Mute(true); Db.Exec("DELETE FROM \"" + t + "\" WHERE \"" + pk + "\" = ?", k); Mute(false);
                        }
                        else
                        {
                            var vals = row.Where(kv => cols[t].Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => Norm(kv.Value));
                            foreach (var fk in fks[t])
                            {
                                object to;
                                if (vals.ContainsKey(fk[0]) && vals[fk[0]] != null && (to = alias(fk[1], vals[fk[0]])) != null) vals[fk[0]] = to;
                            }
                            if (t == "receipt" && vals.ContainsKey("owner") && vals.ContainsKey("owner_id"))
                            {
                                var to = alias((string)vals["owner"], vals["owner_id"]);
                                if (to != null) vals["owner_id"] = to;
                            }
                            bool lost = false;
                            foreach (var u in uniques[t])
                            {
                                if (u.Any(c => !vals.ContainsKey(c) || vals[c] == null)) continue;
                                var other = Db.Scalar("SELECT \"" + pk + "\" FROM \"" + t + "\" WHERE " + string.Join(" AND ", u.Select(c => "\"" + c + "\" = ?")) + " AND \"" + pk + "\" <> ?",
                                                      u.Select(c => vals[c]).Concat(new[] { k }).ToArray());
                                if (other == null) continue;
                                if (Cmp(k, other) < 0)
                                {   // the incoming row has the smaller id: the local twin merges into it
                                    Repoint(kids, t, other, k);
                                    Db.Exec("DELETE FROM \"" + t + "\" WHERE \"" + pk + "\" = ?", other);
                                    Db.Exec("INSERT OR REPLACE INTO sync_alias(tbl, from_id, to_id) VALUES(?,?,?)", t, other, k);
                                }
                                else
                                {   // ours is smaller: the incoming one is merged into ours (the other PC does the same with ours)
                                    Db.Exec("INSERT OR REPLACE INTO sync_alias(tbl, from_id, to_id) VALUES(?,?,?)", t, k, other);
                                    lost = true; break;
                                }
                            }
                            if (lost) continue;
                            var names = vals.Keys.ToList();
                            Mute(true);
                            Db.Exec("INSERT INTO \"" + t + "\"(" + string.Join(", ", names.Select(c => "\"" + c + "\"")) + ") VALUES(" + string.Join(", ", names.Select(c => "?")) + ")" +
                                    " ON CONFLICT(\"" + pk + "\") DO UPDATE SET " + string.Join(", ", names.Where(c => c != pk).Select(c => "\"" + c + "\" = excluded.\"" + c + "\"")),
                                    names.Select(c => vals[c]).ToArray());
                            Mute(false);
                        }
                        Db.Exec("INSERT OR REPLACE INTO sync_ver(tbl, rid, stamp) VALUES(?,?,?)", t, k, stamp);
                        n++;
                    }
                    Db.Exec("INSERT OR IGNORE INTO sync_seen(file) VALUES(?)", f.Key);
                }
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            finally { Db.Exec("PRAGMA foreign_keys=ON"); }
            return n;
        }

        // ---------------------------------------------------------------- GitHub REST
        static HttpWebRequest Req(string method, string url, string accept)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.UserAgent = "PileCompile/" + App.Version;
            req.Accept = accept ?? "application/vnd.github+json";
            req.Headers["Authorization"] = "Bearer " + token;
            req.Headers["X-GitHub-Api-Version"] = "2022-11-28";
            req.Timeout = req.ReadWriteTimeout = 120000;
            return req;
        }

        static string Http(string method, string url, string body, out int code)
        {
            var req = Req(method, url, null);
            if (body != null)
            {
                var b = Encoding.UTF8.GetBytes(body);
                req.ContentType = "application/json";
                using (var s = req.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            HttpWebResponse res;
            try { res = (HttpWebResponse)req.GetResponse(); }
            catch (WebException e) { if (e.Response == null) throw; res = (HttpWebResponse)e.Response; }
            using (res) using (var rd = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) { code = (int)res.StatusCode; return rd.ReadToEnd(); }
        }

        static string Url(string path) { return "https://api.github.com/repos/" + repo + "/contents/" + string.Join("/", path.Split('/').Select(Uri.EscapeDataString)); }

        static byte[] GetBytes(string path)
        {
            using (var res = (HttpWebResponse)Req("GET", Url(path), "application/vnd.github.raw").GetResponse())
            using (var ms = new MemoryStream()) { res.GetResponseStream().CopyTo(ms); return ms.ToArray(); }
        }

        static void Put(string path, byte[] data, string message, out int code)
        {
            Http("PUT", Url(path), Api.Json.Serialize(new { message, content = Convert.ToBase64String(data) }), out code);
        }

        static List<string> Tree()
        {
            int code;
            var j = Http("GET", "https://api.github.com/repos/" + repo + "/git/trees/HEAD?recursive=1", null, out code);
            if (code == 409 || code == 404) return new List<string>();  // empty repository
            if (code >= 300) throw new Exception("خواندن فهرست مخزن نشد (کد " + code + ")");
            var d = (Row)Api.Json.DeserializeObject(j);
            if (Equals(d["truncated"], true)) Log.Write("sync: repo tree truncated");  // shortcut: past ~100k log files the listing is cut; compact logs into a new base then
            return ((object[])d["tree"]).Cast<Row>().Where(x => (string)x["type"] == "blob").Select(x => (string)x["path"]).ToList();
        }
    }
}
