// update_service.py: a newer GitHub Release's .exe is downloaded to %LOCALAPPDATA%\PileCompile\PileCompile.new.exe,
// then a batch file swaps it in after this process exits and starts it. The DB beside the exe is never touched (no backup: user 2026-12-17, it cost ~50 s per update).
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
        public const string CheckerVersion = "1.4";  // shown in About; bump when this updater changes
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

        public static string Repo { get { return ((Api.Setting("update_repo") as string) ?? (Api.Db.Scalar("SELECT 1 FROM app_setting WHERE key='update_repo'") == null ? DefaultRepo : "")).Trim(); } }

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
            return new Dictionary<string, object> { { "version", ((string)tag).TrimStart('v', 'V') }, { "url", exe["browser_download_url"] }, { "notes", (body as string) ?? "" } };
        }

        public static string Pending()
        {
            var n = Staged(".new.exe"); var v = Staged(".new.version");
            // only a staged exe tagged with a version newer than this one: a leftover or same-version file would reinstall on every start
            return File.Exists(n) && new FileInfo(n).Length >= 1000000 && File.Exists(v) && Cmp(Ver(File.ReadAllText(v).Trim()), Ver(App.Version)) > 0 && !Tried(File.ReadAllText(v)) ? n : null;
        }

        // one install try per version: if the swap never happens (1.9.46-47 on one PC), later starts open the app instead of looping
        static string TriedFile { get { return Staged(".tried"); } }
        public static bool Tried(string version) { return File.Exists(TriedFile) && File.ReadAllText(TriedFile).Trim() == version.Trim(); }

        /// <summary>Download to a temp name, then rename: a half-finished or HTML file is never installed.</summary>
        public static void Download(string url, string version)
        {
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
            if (File.Exists(Staged(".new.exe"))) File.Delete(Staged(".new.exe"));
            File.Move(part, Staged(".new.exe"));
            File.WriteAllText(Staged(".new.version"), version);
        }

        /// <summary>Back up the DB, write the swap batch file, start it; the caller exits the app.</summary>
        public static void InstallAndRestart()
        {
            var n = Pending();
            if (n == null) throw new InvalidOperationException("نسخه جدیدی برای نصب نیست");
            File.WriteAllText(TriedFile, File.ReadAllText(Staged(".new.version")).Trim());
            // old copy stays beside the exe (a same-drive rename, not a move to C:); a failed swap drops .new.version so the next start opens instead of looping
            var bat = Staged("-update.bat"); var old = Exe + ".old";
            File.WriteAllText(bat, "@echo off\r\nchcp 65001 >nul\r\n:wait\r\ntimeout /t 1 /nobreak >nul\r\n" +
                "move /y \"" + Exe + "\" \"" + old + "\" >nul 2>&1 || goto wait\r\n" +
                "move /y \"" + n + "\" \"" + Exe + "\" >nul || (move /y \"" + old + "\" \"" + Exe + "\" >nul & del /q \"" + Staged(".new.version") + "\")\r\nstart \"\" \"" + Exe + "\"\r\n(goto) 2>nul & del \"%~f0\"\r\n", new UTF8Encoding(false));
            Process.Start(new ProcessStartInfo("cmd", "/c \"" + bat + "\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = App.Work });
        }

        /// <summary>Background: check, then download; the page installs it when no dialog is open (watch_updates).</summary>
        // this version runs, so the update files behind it are no longer needed (user, 2026-12-18: remove old updates);
        // .tried stays only while it names a newer version, so a failed install still isn't retried in a loop
        static bool cleaned;
        static void Cleanup()
        {
            var t = File.Exists(TriedFile) ? File.ReadAllText(TriedFile).Trim() : null;
            var gone = new List<string> { Exe + ".old", Staged(".new.exe"), Staged(".new.version"), Staged(".download"), Staged(".bad-download"), Staged("-update.bat") };
            if (t != null && Cmp(Ver(t), Ver(App.Version)) <= 0) gone.Add(TriedFile);
            foreach (var f in gone) if (File.Exists(f)) try { File.Delete(f); Log.Write("update leftover removed: " + f); } catch (Exception e) { Log.Write("update leftover kept: " + f + " " + e.Message); }
        }

        public static void CheckAndFetchAsync()
        {
            if (State == "checking" || State == "downloading" || Pending() != null) return;
            if (!cleaned) { cleaned = true; Cleanup(); }  // first check of this run, a few seconds after the window opened fine
            State = "checking";
            var repo = Repo;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    Found = Check(30000, repo);
                    if (Found == null) { State = "idle"; return; }
                    if (Tried((string)Found["version"])) { State = "error: نصب خودکار نسخه " + Found["version"] + " قبلاً انجام نشد؛ فایل جدید را دستی جایگزین کنید"; return; }
                    State = "downloading";
                    Download((string)Found["url"], (string)Found["version"]);
                    State = "ready";
                }
                catch (Exception e) { Log.Write("update: " + e.Message); State = "error: " + e.Message; }
            });
        }
    }
}
