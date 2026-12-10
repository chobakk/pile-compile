// update_service.py: a newer GitHub Release's .exe is downloaded to %LOCALAPPDATA%\PileCompile\PileCompile.new.exe,
// then a batch file swaps it in after this process exits and starts it. The DB beside the exe is backed up first, never touched.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace PileCompile
{
    public static class Update
    {
        public const string DefaultRepo = "chobakk/pile-compile";
        public const string CheckerVersion = "1.2";  // shown in About; bump when this updater changes
        public static long Done, Total;  // download progress, read by the page
        public static string State = "idle";  // idle | checking | downloading | ready | error: <text>
        public static Dictionary<string, object> Found;

        static string Exe { get { return Application.ExecutablePath; } }
        static string Staged(string suffix) { return Path.Combine(App.Work, Path.GetFileNameWithoutExtension(Exe) + suffix); }

        static int[] Ver(string tag) { return tag.TrimStart('v', 'V').Split('.').Where(x => x.Length > 0 && x.All(char.IsDigit)).Select(int.Parse).ToArray(); }
        static int Cmp(int[] a, int[] b)
        {
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++) if (a[i] != b[i]) return a[i].CompareTo(b[i]);
            return a.Length.CompareTo(b.Length);
        }

        // update_repo is a synced setting: it may only switch updates off (""), never point them at another repo (that repo's exe would run here)
        public static string Repo { get { return ((Api.Setting("update_repo") as string) ?? (Api.Db.Scalar("SELECT 1 FROM app_setting WHERE key='update_repo'") == null ? DefaultRepo : "")).Trim() == "" ? "" : DefaultRepo; } }

        /// <summary>{version, url, notes} of a newer release, else null. Throws on network errors (caller decides).</summary>
        public static Dictionary<string, object> Check(int timeoutMs, string repo)
        {  // repo is read on the UI thread: the DB connection is not shared with worker threads
            if (repo == "") return null;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + repo + "/releases/latest");
            req.Accept = "application/vnd.github+json"; req.UserAgent = "PileCompile-updater"; req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs;
            Dictionary<string, object> rel;
            using (var r = req.GetResponse()) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) rel = (Dictionary<string, object>)Api.Json.DeserializeObject(s.ReadToEnd());
            object tag; rel.TryGetValue("tag_name", out tag);
            if (Cmp(Ver((tag as string) ?? ""), Ver(App.Version)) <= 0) return null;
            object assets; rel.TryGetValue("assets", out assets);
            var exe = ((assets as System.Collections.IEnumerable) ?? new object[0]).Cast<Dictionary<string, object>>().FirstOrDefault(x => ((string)x["name"]).ToLowerInvariant().EndsWith(".exe"));
            if (exe == null) return null;
            object body; rel.TryGetValue("body", out body);
            object digest; exe.TryGetValue("digest", out digest);  // "sha256:<hex>", set by GitHub for every uploaded asset
            return new Dictionary<string, object> { { "version", ((string)tag).TrimStart('v', 'V') }, { "url", exe["browser_download_url"] }, { "notes", (body as string) ?? "" },
                                                    { "sha256", ((digest as string) ?? "").StartsWith("sha256:") ? ((string)digest).Substring(7).ToLowerInvariant() : null } };
        }

        public static string Pending()
        {
            var n = Staged(".new.exe");
            return File.Exists(n) && new FileInfo(n).Length >= 1000000 ? n : null;
        }

        /// <summary>Download to a temp name, then rename: a half-finished, HTML or altered file is never installed.</summary>
        public static void Download(string url, string sha256)
        {
            if (!url.StartsWith("https://github.com/" + DefaultRepo + "/releases/download/", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("آدرس دانلود به‌روزرسانی نامعتبر است");
            if (string.IsNullOrEmpty(sha256)) throw new InvalidDataException("به‌روزرسانی بدون اثر انگشت (sha256) است؛ نصب نشد");
            var part = Staged(".download");
            Done = 0; Total = 0;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "PileCompile-updater"; req.Timeout = 30000; req.ReadWriteTimeout = 30000;
            using (var r = req.GetResponse())
            using (var s = r.GetResponseStream())
            using (var f = File.Create(part))
            {
                Total = Math.Max(0, r.ContentLength);
                var buf = new byte[256 * 1024]; int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) { f.Write(buf, 0, n); Done += n; if (State == "cancel") throw new OperationCanceledException("دانلود لغو شد"); }
            }
            if (new FileInfo(part).Length < 1000000)
            {
                File.Copy(part, Staged(".bad-download"), true); File.Delete(part);
                throw new InvalidDataException("فایل دانلود شده ناقص است");
            }
            string got;
            using (var fs = File.OpenRead(part)) using (var h = System.Security.Cryptography.SHA256.Create()) got = string.Concat(h.ComputeHash(fs).Select(b => b.ToString("x2")));
            if (got != sha256)
            {
                File.Copy(part, Staged(".bad-download"), true); File.Delete(part);
                throw new InvalidDataException("فایل دانلود شده با اثر انگشت نسخه منتشرشده یکی نیست؛ نصب نشد");
            }
            if (File.Exists(Staged(".new.exe"))) File.Delete(Staged(".new.exe"));
            File.Move(part, Staged(".new.exe"));
        }

        /// <summary>Back up the DB, write the swap batch file, start it; the caller exits the app.</summary>
        public static void InstallAndRestart()
        {
            var n = Pending();
            if (n == null) throw new InvalidOperationException("نسخه جدیدی برای نصب نیست");
            Backup.Create("pre_update");
            var bat = Staged("-update.bat");
            File.WriteAllText(bat, "@echo off\r\nchcp 65001 >nul\r\n:wait\r\ntimeout /t 1 /nobreak >nul\r\n" +
                "move /y \"" + Exe + "\" \"" + Staged(".old.exe") + "\" >nul 2>&1 || goto wait\r\n" +
                "move /y \"" + n + "\" \"" + Exe + "\" >nul\r\nstart \"\" \"" + Exe + "\"\r\n(goto) 2>nul & del \"%~f0\"\r\n", new UTF8Encoding(false));
            Process.Start(new ProcessStartInfo("cmd", "/c \"" + bat + "\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = App.Work });
        }

        /// <summary>Background: check, then download; the page installs it when no dialog is open (watch_updates).</summary>
        public static void CheckAndFetchAsync()
        {
            if (State == "checking" || State == "downloading" || Pending() != null) return;
            State = "checking";
            var repo = Repo;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    Found = Check(30000, repo);
                    if (Found == null) { State = "idle"; return; }
                    State = "downloading";
                    Download((string)Found["url"], Found["sha256"] as string);
                    State = "ready";
                }
                catch (Exception e) { Log.Write("update: " + e.Message); State = "error: " + e.Message; }
            });
        }
    }
}
