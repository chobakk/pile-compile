// New workplace (1.9.25): the exe started with no pile-compile.db beside it = a new workplace. Instead of refusing, the app asks
// for the workplace's details, then builds a fresh DB beside the exe: schema 0001 (fresh.sql, Alembic's own output) upgraded to
// App.Schema, the standard master data (Migrate.Seed), and the details in app_setting "workplace".
// Menu «اطلاعات کارگاه» (1.9.26) shows and edits the details on any DB. A workplace DB never takes the company data package, never publishes to the phone (Viewer) and keeps its own contractor names.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PileCompile
{
    public static class Workplace
    {
        /// <summary>key, label, required. Contractor keys are the workshop_label the rest of the app finds each role by.</summary>
        static readonly string[][] Fields = {
            new[] { "name", "نام کارگاه / پروژه *", "1" }, new[] { "company", "شرکت / کارفرما", "" }, new[] { "address", "نشانی کارگاه", "" },
            new[] { "manager", "سرپرست کارگاه", "" }, new[] { "phone", "تلفن", "" },
            new[] { "c_main", "پیمانکار اصلی (تولید شمع) *", "1" }, new[] { "c_basket", "پیمانکار سبدبافی", "" }, new[] { "c_concrete", "پیمانکار بتن‌ریزی", "" },
            new[] { "daily_target", "هدف روزانه تولید (تعداد شمع)", "" } };
        static readonly Dictionary<string, string> Labels = new Dictionary<string, string> { { "c_main", "محمودیان" }, { "c_basket", "سبد باف" }, { "c_concrete", "بتن ریز" } };

        /// <summary>Built by Create (its data_pack mark), not the first workplace. Not the "workplace" key: the first workplace may fill
        /// in its details too (menu «اطلاعات کارگاه», 1.9.26) and must keep its phone upload.</summary>
        public static bool IsNew(Db db) { return db.Scalar("SELECT 1 FROM app_setting WHERE key='data_pack' AND value='\"new workplace\"'") != null; }

        static Dictionary<string, object> Info(Db db)
        {
            var v = db.Scalar("SELECT value FROM app_setting WHERE key='workplace'") as string;
            return (v == null ? null : Api.Json.DeserializeObject(v) as Dictionary<string, object>) ?? new Dictionary<string, object>();
        }

        public static string Name(Db db)
        {
            var n = Info(db).ContainsKey("name") ? Info(db)["name"] as string : null;
            return string.IsNullOrWhiteSpace(n) ? null : n;
        }

        /// <summary>Menu «اطلاعات کارگاه»: the details from the setup window (empty on the first workplace until filled in).</summary>
        public static object Get()
        {
            var w = Info(Api.Db);
            return Fields.Where(fl => !Labels.ContainsKey(fl[0]) && fl[0] != "daily_target")
                         .Select(fl => new Dictionary<string, object> { { "key", fl[0] }, { "label", fl[1].TrimEnd(' ', '*') }, { "value", w.ContainsKey(fl[0]) ? w[fl[0]] : "" } }).ToList();
        }

        public static object Save(Dictionary<string, object> a)
        {
            var w = Info(Api.Db);
            foreach (var fl in Fields.Where(x => !Labels.ContainsKey(x[0]) && x[0] != "daily_target"))
                if (a.ContainsKey(fl[0])) w[fl[0]] = Regex.Replace(Convert.ToString(a[fl[0]]) ?? "", @"\s+", " ").Trim();
            Ops.SetSetting("workplace", w);
            return Get();
        }

        /// <summary>The setup window. null = the user closed it (nothing is created).</summary>
        public static Dictionary<string, string> Ask(string db)
        {
            Splash.Close();
            const int W = 460, row = 34;
            var f = new Form { Text = "Pile Compile - کارگاه جدید", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen,
                               RightToLeft = RightToLeft.Yes, RightToLeftLayout = true, MaximizeBox = false, MinimizeBox = false,
                               BackColor = Color.White, Font = new Font("Segoe UI", 10) };
            try { using (var ico = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico")) f.Icon = new Icon(ico); } catch { }
            f.Controls.Add(new Label { Text = "کارگاه جدید", Bounds = new Rectangle(16, 12, W - 32, 28), Font = new Font("Segoe UI", 13, FontStyle.Bold) });
            f.Controls.Add(new Label { Text = "کنار برنامه فایل اطلاعات نیست. مشخصات این کارگاه را وارد کنید تا یک دیتابیس خالی برای آن ساخته شود.\n" + Path.GetDirectoryName(db),
                                       Bounds = new Rectangle(16, 42, W - 32, 58), ForeColor = Color.DimGray });
            var boxes = new Dictionary<string, TextBox>();
            int y = 106;
            foreach (var fl in Fields)
            {
                f.Controls.Add(new Label { Text = fl[1], Bounds = new Rectangle(16, y + 4, 190, 24) });
                var tb = new TextBox { Bounds = new Rectangle(210, y, W - 226, 26) };
                f.Controls.Add(tb); boxes[fl[0]] = tb;
                y += row;
            }
            var err = new Label { Bounds = new Rectangle(16, y + 2, W - 32, 22), ForeColor = Color.Firebrick };
            f.Controls.Add(err);
            var ok = new Button { Text = "ساخت دیتابیس و شروع", Bounds = new Rectangle(16, y + 30, 200, 32), BackColor = Color.FromArgb(0x1F, 0x5F, 0x8B), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            var no = new Button { Text = "انصراف", Bounds = new Rectangle(226, y + 30, 100, 32), DialogResult = DialogResult.Cancel };
            f.Controls.Add(ok); f.Controls.Add(no);
            f.AcceptButton = ok; f.CancelButton = no;
            f.ClientSize = new Size(W, y + 76);
            Dictionary<string, string> info = null;
            ok.Click += (s, e) =>
            {
                var v = boxes.ToDictionary(b => b.Key, b => Regex.Replace(b.Value.Text, @"\s+", " ").Trim());
                var why = Check(v);
                if (why != null) { err.Text = why; return; }
                info = v; f.DialogResult = DialogResult.OK;
            };
            return f.ShowDialog() == DialogResult.OK ? info : null;
        }

        static string Check(Dictionary<string, string> v)
        {
            foreach (var fl in Fields) if (fl[2] == "1" && v[fl[0]] == "") return "«" + fl[1].TrimEnd(' ', '*') + "» را وارد کنید";
            var cs = Labels.Keys.Select(k => v[k]).Where(n => n != "").ToList();
            if (cs.Distinct().Count() != cs.Count) return "نام پیمانکارها باید با هم فرق داشته باشد";
            long target;
            if (v["daily_target"] != "" && (!long.TryParse(Jalali.En(v["daily_target"]), out target) || target < 0)) return "هدف روزانه باید یک عدد باشد";
            return null;
        }

        /// <summary>Builds the DB at path (from a temp file, so a failure leaves nothing half-made beside the exe).</summary>
        public static void Create(string path, Dictionary<string, string> info)
        {
            foreach (var fl in Fields) info[fl[0]] = info.ContainsKey(fl[0]) && info[fl[0]] != null ? info[fl[0]].Trim() : "";
            var why = Check(info);
            if (why != null) throw new ArgumentException(why);
            var tmp = path + ".new";
            if (File.Exists(tmp)) File.Delete(tmp);  // our own leftover from a failed try (the name is ours alone)
            string sql;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("fresh.sql"))
            using (var r = new StreamReader(s, Encoding.UTF8)) sql = r.ReadToEnd();
            string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.ffffff");
            using (var db = new Db(tmp, create: true))
            {
                db.Exec("BEGIN");
                foreach (var st in Regex.Split(sql, @";[ \t]*\r?\n")) if (Regex.Replace(st, @"--.*", "").Trim() != "") db.Exec(st);
                db.Exec("INSERT INTO alembic_version(version_num) VALUES('0001')");
                db.Exec("COMMIT");
                Migrate.Upgrade(db, "0001");
                Migrate.Seed(db);
                db.Exec("BEGIN");
                foreach (var kv in Labels)
                    if (info[kv.Key] != "") db.Exec("UPDATE contractor SET name=?, updated_at=? WHERE workshop_label=?", info[kv.Key], now, kv.Value);
                Action<string, object> set = (k, val) => db.Exec("INSERT INTO app_setting(key, value) VALUES(?, ?) ON CONFLICT(key) DO UPDATE SET value=excluded.value", k, Api.Json.Serialize(val));
                set("workplace", Fields.Where(fl => !Labels.ContainsKey(fl[0]) && fl[0] != "daily_target").ToDictionary(fl => fl[0], fl => info[fl[0]]));
                set("data_pack", "new workplace");  // the company data package belongs to the first workplace: never ask for it here
                if (info["daily_target"] != "") set("plan_daily_target", long.Parse(Jalali.En(info["daily_target"])));
                set("plan_baseline", 0L);  // the built-in baseline (-576 from 1405/07/01) is the first workplace's
                set("plan_baseline_date", DateTime.Today.ToString("yyyy-MM-dd"));
                db.Exec("COMMIT");
            }
            File.Move(tmp, path);
            Log.Write("new workplace DB created: " + path);
        }
    }
}
