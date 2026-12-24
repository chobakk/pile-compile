// Pile Compile (.NET): one exe + pile-compile.db beside it. The page is served from memory to a WebView2 window
// at https://app.local/ (no TCP port). The WebView2 DLLs ride inside the exe and are unpacked to %LOCALAPPDATA%\PileCompile\bin.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("Pile Compile")]
[assembly: AssemblyProduct("Pile Compile")]
[assembly: AssemblyCompany("Mahmoodian")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.5.0.0")]

namespace PileCompile
{
    public static class Log
    {
        public static string Dir;
        public static void Write(string s)
        {
            try { File.AppendAllText(Path.Combine(Dir, "app.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + s + Environment.NewLine, Encoding.UTF8); } catch { }
        }
    }

    public static class App
    {
        public static readonly string Version = Environment.GetEnvironmentVariable("PILECOMPILE_FAKE_VERSION") ?? "1.9.77";  // env: test-only, to exercise the updater
        public const string Schema = "0014";  // Alembic revision this build reads and writes
        public static string Work, Bin;

        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);

        /// <summary>Kept tiny on purpose: the loading window must be the first thing on screen. The CLR compiles a whole
        /// method (and loads every type it names) before running its first line, so all real work is in Start.</summary>
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 0) Splash.Show();  // the real app (tests always pass switches): show at once that it is opening
            return Start(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Start(string[] args)
        {
            // Persian Windows (fa-IR) formats DateTime with the Persian calendar and "/" as the decimal point: every
            // ToString("yyyy-MM-dd") gave 1405-… (stored as if Gregorian, shown as year 784) in 1.0.0–1.0.1. Pin one culture.
            // env PILECOMPILE_CULTURE: test-only, runs under that culture instead (to reproduce the old bug).
            var cul = System.Globalization.CultureInfo.GetCultureInfo(Environment.GetEnvironmentVariable("PILECOMPILE_CULTURE") ?? "");
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = cul; System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = cul;
            System.Threading.Thread.CurrentThread.CurrentCulture = cul; System.Threading.Thread.CurrentThread.CurrentUICulture = cul;
            Work =Environment.GetEnvironmentVariable("PILECOMPILE_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PileCompile");  // HOME: tests
            Log.Dir = Path.Combine(Work, "logs");
            Directory.CreateDirectory(Log.Dir);
            var up = System.Diagnostics.Process.GetCurrentProcess().StartTime;
            Log.Write("start " + Version + ": process up " + (DateTime.Now - up).TotalMilliseconds.ToString("0") + " ms" +
                      (Splash.ShownAt.HasValue ? ", loading window shown at " + (Splash.ShownAt.Value - up).TotalMilliseconds.ToString("0") + " ms" : ""));
            // the real app runs once per Windows user: a second launch says so, brings the open copy forward and exits (1.9.9)
            if (args.Length == 0 && !OnlyInstance())
            {
                Fail("برنامه Pile Compile همین الان باز است.\nاز همان پنجره باز استفاده کنید؛ لازم نیست دوباره آن را باز کنید.");
                BringOtherForward();
                return 0;
            }
            try
            {
                // --db <path> is for tests on a copy; the real app always uses the DB beside the exe
                int i = Array.IndexOf(args, "--db");
                string db = i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1])
                          : Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "pile-compile.db");
                if (!File.Exists(db))
                {
                    // no DB = a new workplace (1.9.25): ask for its details, then build an empty DB beside the exe
                    // --new-workplace <info.json>: test-only, builds it without the window (with --db)
                    int wpArg = Array.IndexOf(args, "--new-workplace");
                    var wpInfo = wpArg >= 0 ? ((Dictionary<string, object>)Api.Json.DeserializeObject(File.ReadAllText(args[wpArg + 1], Encoding.UTF8))).ToDictionary(kv => kv.Key, kv => Convert.ToString(kv.Value))
                             : i < 0 ? Workplace.Ask(db) : null;
                    if (wpInfo == null) return i < 0 ? 0 : Fail("فایل اطلاعات پیدا نشد:\n" + db);
                    try { Workplace.Create(db, wpInfo); }
                    catch (UnauthorizedAccessException) { return Fail("در این پوشه نمی‌شود فایل ساخت:\n" + Path.GetDirectoryName(db) + "\n\nبرنامه را در پوشه‌ای مثل D:\\PileCompile بگذارید و دوباره باز کنید."); }
                }
                // one startup at a time per DB: two copies opened together both upgraded and backed up the same file (1.9.6)
                if (!StartupLock(db)) return Fail("برنامه Pile Compile در حال باز شدن است؛ چند لحظه صبر کنید و دوباره امتحان کنید.");
                Api.Db = new Db(db);
                var rev = Convert.ToInt64(Api.Db.Scalar("SELECT count(*) FROM sqlite_master WHERE name='alembic_version'")) == 0 ? null
                        : Api.Db.Scalar("SELECT version_num FROM alembic_version") as string;
                if (rev != Schema)
                {
                    // a newer exe already upgraded this DB (shared file, or this PC missed an update): fetch that exe first
                    if (Migrate.Newer(rev) && Array.IndexOf(args, "--db") < 0)
                        try { if (StartupUpdate()) return 0; } catch (Exception e) { Log.Write("update for newer DB failed: " + e); }
                    if (Migrate.Newer(rev))
                        return Fail("این دیتابیس با نسخه جدیدتر برنامه به‌روز شده (" + rev + ").\nبرنامه را به‌روز کنید (اینترنت را وصل کنید و دوباره باز کنید، یا فایل جدید PileCompile.exe را کنار دیتابیس بگذارید).");
                    if (rev == null || !Migrate.Known(rev))
                        return Fail("فایل " + Path.GetFileName(db) + " دیتابیس این برنامه نیست یا از نسخه‌ای ناشناخته است (" + (rev ?? "بدون نسخه") + ").");
                    // older Python DB: back up first (like init_database), then upgrade in one transaction
                    Log.Write("Migrating " + rev + " -> " + Schema);
                    Backup.Create("pre_migration");
                    Migrate.Upgrade(Api.Db, rev);
                }
                if (Migrate.NeedsDateRepair(Api.Db))  // dates saved by 1.0.0–1.0.1 on Persian Windows: back up, then fix
                {
                    Backup.Create("pre_migration");
                    Migrate.RepairDates(Api.Db);
                }
                Migrate.Seed(Api.Db);  // seed_defaults: only adds missing master data
                try { Money.RecalcOnce(); } catch (Exception e) { Log.Write("recalc once failed: " + e); }
                try { Money.RecalcAbanOnce(); } catch (Exception e) { Log.Write("recalc aban failed: " + e); }
                // --api <route> <json> <outfile>: test-only, writes one route's JSON (parity checks against the Python app)
                int q = Array.IndexOf(args, "--api");
                if (q >= 0) { File.WriteAllText(args[q + 3], Api.Call(args[q + 1], args[q + 2]), new UTF8Encoding(false)); return 0; }
                int vp = Array.IndexOf(args, "--viewer-publish");  // test-only: --viewer-publish <release tag> <outfile>, one upload of this DB
                if (vp >= 0) { File.WriteAllText(args[vp + 2], Viewer.Publish(Api.Db.Path, args[vp + 1])); return 0; }
                int vs = Array.IndexOf(args, "--viewer-snapshot");  // test-only: --viewer-snapshot <out.db.gz>, the copy the phone gets (no upload)
                if (vs >= 0) { File.WriteAllBytes(args[vs + 1], Viewer.Snapshot(Api.Db.Path)); return 0; }
                int pa = Array.IndexOf(args, "--phone-apply");  // test-only: --phone-apply <ops.json> <outfile>, applies one phone file (no backup), writes phone_op
                if (pa >= 0)
                {
                    Phone.ApplyFile((Dictionary<string, object>)Api.Json.DeserializeObject(File.ReadAllText(args[pa + 1], Encoding.UTF8)), false);
                    File.WriteAllText(args[pa + 2], Api.Json.Serialize(Api.Db.Query("SELECT * FROM phone_op ORDER BY applied_at, rowid")), new UTF8Encoding(false));
                    return 0;
                }
                int qb = Array.IndexOf(args, "--api-batch");  // test-only: [[route, args], ...] in one process, answers as a JSON list
                if (qb >= 0)
                {
                    var calls = ((System.Collections.IEnumerable)Api.Json.DeserializeObject(File.ReadAllText(args[qb + 1], Encoding.UTF8))).Cast<object>();
                    var answers = calls.Select(c => ((System.Collections.IEnumerable)c).Cast<object>().ToArray()).Select(c => Api.Call((string)c[0], Api.Json.Serialize(c[1])));
                    File.WriteAllText(args[qb + 2], "[" + string.Join(",\n", answers) + "]", new UTF8Encoding(false));
                    return 0;
                }
                int k = Array.IndexOf(args, "--shot");
                if (k >= 0) MainForm.ShotDir = args[k + 1];
                if (k < 0 && i < 0)  // the real app only: tests on a DB copy never back up or update
                {
                    if (Update.Pending() != null)  // a new version is waiting: install it before opening (it restarts by itself)
                        try { Update.InstallAndRestart(); Installing(); return 0; } catch (Exception e) { Log.Write("update install failed: " + e); }
                    try { DataPack.ApplyIfNew(null); } catch (Exception e) { Log.Write("data pack failed: " + e); Fail("ورود اطلاعات همراه این نسخه انجام نشد:\n" + e.Message); }
                }
                StartupUnlock();  // upgrade, backups, update and data pack are done: a second copy may start now
                if (Array.IndexOf(args, "--data-pack") >= 0) { DataPack.ApplyIfNew(null); return 0; }  // test-only, on a --db copy
                // sync only from the real app or a test home (a --db test copy must never reach the shared repository)
                if ((k < 0 && i < 0) || Environment.GetEnvironmentVariable("PILECOMPILE_HOME") != null)
                    try { Sync.Start(); } catch (Exception e) { Log.Write("sync start failed: " + e); }
                if (k < 0 && i < 0) { Usage.Start(); Viewer.Start(); }  // real app only, never a test copy
                UnpackWebView2();
                Run();
                return 0;
            }
            catch (Exception e) { Log.Write(e.ToString()); return Fail(e.Message); }
        }

        static System.Threading.Mutex startup, instance;

        /// <summary>True when no other copy of the real app runs for this Windows user. Held until the process exits; the OS
        /// frees it then (also after a crash), so the updater's restart, which waits for this process to end, is never refused.</summary>
        static bool OnlyInstance()
        {
            instance = new System.Threading.Mutex(false, @"Local\PileCompile-instance");
            try { if (instance.WaitOne(0)) return true; }
            catch (System.Threading.AbandonedMutexException) { return true; }  // the last copy crashed: the lock is ours
            Log.Write("second launch refused: the app is already open");
            return false;
        }

        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32")] static extern bool IsIconic(IntPtr h);

        static void BringOtherForward()
        {
            try
            {
                var me = System.Diagnostics.Process.GetCurrentProcess();
                foreach (var p in System.Diagnostics.Process.GetProcessesByName(me.ProcessName))
                {
                    if (p.Id == me.Id || p.MainWindowHandle == IntPtr.Zero) continue;
                    if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9);  // SW_RESTORE
                    SetForegroundWindow(p.MainWindowHandle);
                    return;
                }
            }
            catch (Exception e) { Log.Write("bring forward: " + e.Message); }
        }

        /// <summary>Waits (up to 2 minutes) while another copy of the app is starting on the same DB. The OS frees the lock if
        /// that copy exits or crashes; a copy that only opens its window afterwards finds the DB already upgraded and backed up.</summary>
        static bool StartupLock(string db)
        {
            string key;
            using (var h = System.Security.Cryptography.SHA256.Create())
                key = string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(db.ToLowerInvariant())).Take(8).Select(b => b.ToString("x2")));
            startup = new System.Threading.Mutex(false, @"Local\PileCompile-startup-" + key);
            try { if (startup.WaitOne(TimeSpan.FromMinutes(2))) return true; }
            catch (System.Threading.AbandonedMutexException) { return true; }  // the other copy died while starting: the lock is ours
            Log.Write("another copy is still starting on " + db);
            return false;
        }

        static void StartupUnlock()
        {
            if (startup == null) return;
            try { startup.ReleaseMutex(); } catch (Exception e) { Log.Write("startup unlock: " + e.Message); }
            startup.Dispose(); startup = null;
        }

        /// <summary>Before the window opens (like the Python splash): a small window asks GitHub (15 s, this office link is slow);
        /// a newer release is downloaded with progress, then installed and restarted. Offline or any error: open the app as it is.</summary>
        static bool StartupUpdate()
        {
            Splash.Close();  // this window says what is happening from here
            var repo = Update.Repo;  // read on this thread: the DB connection is not shared with workers
            var f = new Form { Text = "Pile Compile", ClientSize = new Size(420, 90), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen,
                               RightToLeft = RightToLeft.Yes, RightToLeftLayout = true, ControlBox = false, Font = new Font("Segoe UI", 10) };
            var lbl = new Label { Text = "بررسی نسخه جدید…", Bounds = new Rectangle(16, 14, 388, 26), TextAlign = ContentAlignment.MiddleCenter };
            var bar = new ProgressBar { Bounds = new Rectangle(16, 48, 388, 22), Maximum = 100, Style = ProgressBarStyle.Marquee };
            f.Controls.Add(lbl); f.Controls.Add(bar);
            Dictionary<string, object> found = null;
            bool ok = false;
            var t = new Timer { Interval = 200 };
            t.Tick += (s, e) =>
            {  // percent and megabytes on the label too, not just the bar
                if (found == null || Update.Done == 0) return;
                var mb = Update.Done / 1048576.0;
                if (Update.Total > 0)
                {
                    int pct = (int)Math.Min(100, Update.Done * 100 / Update.Total);
                    bar.Style = ProgressBarStyle.Continuous; bar.Value = pct;
                    lbl.Text = Fa("نسخه جدید " + found["version"] + " در حال دریافت… " + pct + "٪ (" + mb.ToString("0.0") + " از " + (Update.Total / 1048576.0).ToString("0.0") + " مگابایت)");
                }
                else lbl.Text = Fa("نسخه جدید " + found["version"] + " در حال دریافت… " + mb.ToString("0.0") + " مگابایت");
            };
            f.Shown += (s, e) =>
            {
                t.Start();
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        found = Update.Check(15000, repo);
                        if (found != null && !Update.Tried((string)found["version"]))  // a version whose install already failed: open as is
                        {
                            f.BeginInvoke((Action)(() => lbl.Text = "نسخه جدید " + found["version"] + " در حال دریافت…"));
                            Update.Download((string)found["url"], (string)found["version"]);
                            ok = true;
                        }
                    }
                    catch (Exception x) { Log.Write("startup update: " + x.Message); }
                    f.BeginInvoke((Action)f.Close);
                });
            };
            Application.Run(f);
            t.Stop();
            if (!ok) return false;
            Update.InstallAndRestart();
            Installing();
            return true;
        }

        static string Fa(string s) { return new string(s.Select(c => c >= '0' && c <= '9' ? (char)('۰' + c - '0') : c).ToArray()); }

        /// <summary>A short "installing" window while the swap batch file waits for this process to exit (it starts the new exe itself).</summary>
        static void Installing()
        {
            Splash.Close();
            var f = new Form { Text = "Pile Compile", ClientSize = new Size(420, 90), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen,
                               RightToLeft = RightToLeft.Yes, RightToLeftLayout = true, ControlBox = false, Font = new Font("Segoe UI", 10) };
            f.Controls.Add(new Label { Text = "در حال نصب نسخه جدید… برنامه چند ثانیه دیگر دوباره باز می‌شود", Bounds = new Rectangle(16, 14, 388, 26), TextAlign = ContentAlignment.MiddleCenter });
            f.Controls.Add(new ProgressBar { Bounds = new Rectangle(16, 48, 388, 22), Style = ProgressBarStyle.Marquee });
            var t = new Timer { Interval = 1500 };
            t.Tick += (s, e) => { t.Stop(); f.Close(); };
            f.Shown += (s, e) => t.Start();
            Application.Run(f);
        }

        static int Fail(string msg)
        {
            Splash.Close();
            MessageBox.Show(msg, "Pile Compile", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            return 1;
        }

        static Stream Res(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

        static void UnpackWebView2()
        {
            Bin = Path.Combine(Work, "bin", Version);
            Directory.CreateDirectory(Bin);
            foreach (var n in new[] { "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll" })
            {
                var path = Path.Combine(Bin, n);
                using (var s = Res("lib/" + n))
                {
                    if (File.Exists(path) && new FileInfo(path).Length == s.Length) continue;
                    using (var f = File.Create(path)) s.CopyTo(f);
                }
            }
            LoadLibrary(Path.Combine(Bin, "WebView2Loader.dll"));
            AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
            {
                var p = Path.Combine(Bin, new AssemblyName(e.Name).Name + ".dll");
                return File.Exists(p) ? Assembly.LoadFrom(p) : null;
            };
        }

        [MethodImpl(MethodImplOptions.NoInlining)]  // WebView2 types load only after AssemblyResolve is hooked
        static void Run() { Application.Run(new MainForm()); }
    }

    public class MainForm : Form
    {
        readonly WebView2 web = new WebView2 { Dock = DockStyle.Fill };
        /// <summary>Run a line of script in the page (UI thread).</summary>
        public void Js(string script) { if (web.CoreWebView2 != null) web.CoreWebView2.ExecuteScriptAsync(script); }
        const string Host = "https://app.local/";

        public static string ShotDir;
        public static MainForm Instance;

        /// <summary>Save dialog owned by the window; null when cancelled. Default folder = Documents (config.exports_dir).</summary>
        public static string SaveAs(string name, string filter)
        {
            var test = Environment.GetEnvironmentVariable("PILECOMPILE_SAVE_DIR");  // test-only: save there without the dialog
            if (test != null) return Path.Combine(test, name);
            using (var d = new SaveFileDialog { FileName = name, Filter = filter, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), OverwritePrompt = true })
                return d.ShowDialog(Instance) == DialogResult.OK ? d.FileName : null;
        }

        public static string[] OpenFiles(string filter, bool multi)
        {
            var tp = Environment.GetEnvironmentVariable("PILECOMPILE_TEST_PICK");  // test-only: '|'-separated paths instead of the dialog
            if (tp != null) return tp.Split('|');
            using (var d = new OpenFileDialog { Filter = filter, Multiselect = multi })
                return d.ShowDialog(Instance) == DialogResult.OK ? d.FileNames : null;
        }

        public static string PickFolder(string title)
        {
            using (var d = new FolderBrowserDialog { Description = title, ShowNewFolderButton = false })
                return d.ShowDialog(Instance) == DialogResult.OK ? d.SelectedPath : null;
        }  // --shot <dir>: test-only, saves every built page as PNG then exits

        public MainForm()
        {
            Instance = this;
            Text = "PILE COMPILE — سامانه مدیریت تولید شمع بتنی" + (Workplace.Name(Api.Db) != null ? " — " + Workplace.Name(Api.Db) : "");
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico")) Icon = new Icon(s);
            MinimumSize = new Size(1100, 700);
            Size = new Size(1440, 900);
            WindowState = FormWindowState.Maximized;
            BackColor = Color.FromArgb(0xF4, 0xF3, 0xF1);  // same as --bg: light only
            Controls.Add(web);
            Shown += (o, e) => { Splash.Close(); Activate(); };
            Load += async (o, e) =>
            {
                try
                {
                    var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(App.Work, "webview"));
                    await web.EnsureCoreWebView2Async(env);
                }
                catch (Exception ex)
                {
                    Log.Write(ex.ToString());
                    MessageBox.Show("Microsoft Edge WebView2 Runtime روی این کامپیوتر نیست یا باز نشد.\n" + ex.Message, "Pile Compile");
                    Close();
                    return;
                }
                var c = web.CoreWebView2;
                c.Settings.IsStatusBarEnabled = false;
                c.Settings.AreDevToolsEnabled = Environment.GetEnvironmentVariable("PILECOMPILE_DEV") == "1";
                c.Settings.IsZoomControlEnabled = true;
                c.AddWebResourceRequestedFilter(Host + "*", CoreWebView2WebResourceContext.All);
                c.WebResourceRequested += Serve;
                c.NewWindowRequested += (s2, e2) => e2.Handled = true;  // no stray browser windows
                if (ShotDir != null) c.NavigationCompleted += async (s3, e3) =>
                {
                    WindowState = FormWindowState.Normal; Size = new Size(1440, 900);
                    var pre = Environment.GetEnvironmentVariable("PILECOMPILE_SHOT_JS");  // test-only setup, e.g. load import files
                    if (pre != null) { await c.ExecuteScriptAsync(pre); await System.Threading.Tasks.Task.Delay(int.Parse(Environment.GetEnvironmentVariable("PILECOMPILE_SHOT_WAIT") ?? "3000")); }  // WAIT: long test scripts
                    foreach (var id in (Environment.GetEnvironmentVariable("PILECOMPILE_SHOTS") ?? "employees,contractors,prices,audit").Split(','))
                    {
                        await System.Threading.Tasks.Task.Delay(800);
                        await c.ExecuteScriptAsync("go('" + id + "')");
                        await System.Threading.Tasks.Task.Delay(1500);
                        using (var f = File.Create(Path.Combine(ShotDir, id + ".png"))) await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, f);
                    }
                    Close();
                };
                c.Navigate(Host + "index.html");
            };
        }

        static readonly Dictionary<string, string> Types = new Dictionary<string, string> {
            { ".html", "text/html; charset=utf-8" }, { ".css", "text/css; charset=utf-8" }, { ".js", "text/javascript; charset=utf-8" },
            { ".ttf", "font/ttf" }, { ".ico", "image/x-icon" }, { ".svg", "image/svg+xml" }, { ".jpg", "image/jpeg" }, { ".png", "image/png" },
            { ".mjs", "text/javascript; charset=utf-8" }, { ".gz", "application/octet-stream" } };

        /// <summary>The page has put the print HTML in #print (shown only by @media print); save it as a PDF.</summary>
        async System.Threading.Tasks.Task<string> PrintPdf(string body)
        {
            var a = (Dictionary<string, object>)Api.Json.DeserializeObject(body);
            var path = SaveAs((string)a["name"] + ".pdf", "PDF (*.pdf)|*.pdf");
            if (path == null) return "{\"data\":null}";
            bool land = Equals(a["landscape"], true);
            var ps = web.CoreWebView2.Environment.CreatePrintSettings();
            ps.Orientation = land ? CoreWebView2PrintOrientation.Landscape : CoreWebView2PrintOrientation.Portrait;
            ps.ShouldPrintBackgrounds = true;
            ps.PageWidth = 8.27; ps.PageHeight = 11.69;  // A4 (the default was US Letter)
            ps.ShouldPrintHeaderAndFooter = false;
            ps.MarginTop = ps.MarginBottom = ps.MarginLeft = ps.MarginRight = 0.3;
            bool ok = await web.CoreWebView2.PrintToPdfAsync(path, ps);
            if (!ok) return Api.Json.Serialize(new { error = "ذخیره نشد (فایل باز است؟): " + path });
            if (Equals(a["open"], true)) System.Diagnostics.Process.Start(path);
            else if (Environment.GetEnvironmentVariable("PILECOMPILE_SAVE_DIR") == null)  // show the saved PDF in its folder (not in tests)
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\"");
            return Api.Json.Serialize(new { data = path });
        }

        void Serve(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            var path = new Uri(e.Request.Uri).AbsolutePath.TrimStart('/');
            var env = web.CoreWebView2.Environment;
            if (path.StartsWith("api/"))
            {
                string body = null;
                if (e.Request.Content != null) using (var r = new StreamReader(e.Request.Content, Encoding.UTF8)) body = r.ReadToEnd();
                // answered later on the UI thread, so a route may open a file dialog or await a PDF
                var deferral = e.GetDeferral();
                var name = path.Substring(4);
                BeginInvoke(new Action(async () =>
                {
                    string json;
                    try { json = name == "print_pdf" ? await PrintPdf(body) : Api.Call(name, body); }
                    catch (Exception ex) { Log.Write(name + ": " + ex); json = Api.Json.Serialize(new { error = "خطا: " + ex.Message }); }
                    e.Response = env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(json)), 200, "OK",
                        "Content-Type: application/json; charset=utf-8\nCache-Control: no-store");
                    deferral.Complete();
                }));
                return;
            }
            if (path.StartsWith("doc/"))  // a contract PDF (ApiContract.cs)
            {
                long id; byte[] pdf;
                e.Response = long.TryParse(Path.GetFileNameWithoutExtension(path), out id) && (pdf = Api.ContractPdf(id)) != null
                    ? env.CreateWebResourceResponse(new MemoryStream(pdf), 200, "OK", "Content-Type: application/pdf\nCache-Control: no-store")
                    : env.CreateWebResourceResponse(null, 404, "Not Found", "");
                return;
            }
            var res = Assembly.GetExecutingAssembly().GetManifestResourceStream("web/" + path);
            if (res == null) { e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", ""); return; }
            string type;
            Types.TryGetValue(Path.GetExtension(path), out type);
            e.Response = env.CreateWebResourceResponse(res, 200, "OK", "Content-Type: " + (type ?? "application/octet-stream"));
        }
    }
}
