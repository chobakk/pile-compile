// Step 5 services: employee_service (save, activate, contractor, merge), person_history, set_price, settings,
// checks_service.run and production_service.dashboard. Same rules and audit rows as the Python app.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static class Ops
    {
        static Db Db { get { return Api.Db; } }
        static string Iso(DateTime d) { return d.ToString("yyyy-MM-dd"); }
        static DateTime Day(object iso) { return DateTime.ParseExact(((string)iso).Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture); }

        /// <summary>audit_service.snapshot: every column in table order; bools as bools, JSON parsed, datetimes ISO.</summary>
        static Row Snap(string table, long id, params string[] bools)
        {
            var r = Db.Query("SELECT * FROM " + table + " WHERE id=?", id)[0];
            var s = new Row();
            foreach (var kv in r)
            {
                object v = kv.Value;
                if (bools.Contains(kv.Key) && v != null) v = Convert.ToInt64(v) != 0;
                else if (kv.Key == "extra" && v is string) v = Api.Json.DeserializeObject((string)v);
                else if (v is string && (kv.Key == "created_at" || kv.Key == "updated_at")) v = ((string)v).Substring(0, 19).Replace(' ', 'T');
                s[kv.Key] = v;
            }
            return s;
        }

        static void Audit(string action, string module, string type, long? id, Row old, Row nw, string reason, string summary)
        {
            if (old != null && nw != null)
            {
                var keys = nw.Keys.Where(k => !Eq(old.ContainsKey(k) ? old[k] : null, nw[k])).ToList();
                old = keys.ToDictionary(k => k, k => old.ContainsKey(k) ? old[k] : null);
                nw = keys.ToDictionary(k => k, k => nw[k]);
            }
            Api.AddAudit(action, module, type, id, old == null ? null : Api.PyJson(old), nw == null ? null : Api.PyJson(nw), reason, summary);
        }
        static bool Eq(object a, object b)
        {
            if (a == null || b == null) return a == null && b == null;
            if ((a is long || a is int || a is double || a is decimal) && (b is long || b is int || b is double || b is decimal)) return Convert.ToDouble(a) == Convert.ToDouble(b);
            if (a is bool || b is bool) return Equals(a, b);
            var da = a as IDictionary<string, object>; var db = b as IDictionary<string, object>;
            if (da != null && db != null) return da.Count == db.Count && da.All(kv => db.ContainsKey(kv.Key) && Eq(kv.Value, db[kv.Key]));
            return a.Equals(b);
        }

        // ---------------------------------------------------------------- employees
        public static readonly string[] Editable = { "national_id", "personnel_no", "first_name", "last_name", "father_name", "gender", "birth_date",
            "birth_place", "job_title", "contractor_id", "mobile", "education", "field_of_study", "marital_status", "children", "address", "postal_code",
            "hire_date", "termination_date", "referrer", "card_no", "iban", "insurance_no", "notes" };

        static string Name(Row e) { return ((string)e["first_name"] + " " + (string)e["last_name"]).Trim(); }

        public static long SaveEmployee(Row data, long? id)
        {
            if (string.IsNullOrWhiteSpace(data["first_name"] as string) || string.IsNullOrWhiteSpace(data["last_name"] as string)) throw new ArgumentException("نام و نام خانوادگی الزامی است");
            var nid = Text.NormalizeNid(data["national_id"]);
            if (nid == "") throw new ArgumentException("کد ملی الزامی است");
            if (nid.Length != 10 || !Text.NidChecksumOk(nid)) throw new ArgumentException("کد ملی " + nid + " معتبر نیست");
            var other = Db.Query("SELECT first_name, last_name FROM employee WHERE national_id=? AND id<>?", nid, id ?? 0);
            if (other.Count > 0) throw new ArgumentException("کد ملی " + nid + " قبلاً برای «" + Name(other[0]) + "» ثبت شده است");
            data["national_id"] = nid;
            Db.Exec("BEGIN");
            try
            {
                Row old = null;
                if (id.HasValue) old = Snap("employee", id.Value, "active");
                else id = Db.Insert("INSERT INTO employee(national_id, name_key, first_name, last_name, active, created_at, updated_at) VALUES(?, '', ?, ?, 1, ?, ?)",
                                  nid, data["first_name"], data["last_name"], Entry.Now, Entry.Now);
                var before = Snap("employee", id.Value, "active");
                var full = ((string)data["first_name"] + " " + (string)data["last_name"]).Trim();
                var set = Editable.Where(data.ContainsKey).ToList();
                Db.Exec("UPDATE employee SET " + string.Join(", ", set.Select(k => k + "=?")) + ", name_key=? WHERE id=?",
                        set.Select(k => data[k]).Concat(new object[] { Text.NameKey(full), id.Value }).ToArray());
                if (old != null && !Eq(Strip(before), Strip(Snap("employee", id.Value, "active")))) Db.Exec("UPDATE employee SET updated_at=? WHERE id=?", Entry.Now, id.Value);
                Audit(old != null ? "update" : "create", "employees", "Employee", id, old, old != null ? Snap("employee", id.Value, "active") : null, null,
                      (old != null ? "ویرایش" : "افزودن") + " پرسنل " + full);
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            return id.Value;
        }
        static Row Strip(Row r) { var c = new Row(r); c.Remove("updated_at"); return c; }

        public static void SetActive(long id, bool active, string reason)
        {
            var e = Db.Query("SELECT * FROM employee WHERE id=?", id)[0];
            if ((Convert.ToInt64(e["active"]) != 0) == active) return;
            if (!active && e["termination_date"] == null) Db.Exec("UPDATE employee SET active=0, termination_date=?, updated_at=? WHERE id=?", Iso(DateTime.Today), Entry.Now, id);
            else Db.Exec("UPDATE employee SET active=?, updated_at=? WHERE id=?", active ? 1 : 0, Entry.Now, id);
            Audit(active ? "activate" : "deactivate", "employees", "Employee", id, null, null, reason, (active ? "فعال‌سازی" : "غیرفعال‌سازی") + " " + Name(e));
        }

        /// <summary>لیست هفتگی by hand: extra "weekly" true = on the list, false = off it, whatever «فعال» says.</summary>
        public static void SetWeekly(long id, bool on) { SetExtra(id, new Row { { "weekly", on } }, on ? "افزودن به لیست هفتگی: " : "حذف از لیست هفتگی: "); }

        /// <summary>Values of employee.extra; nothing is written when they are the same already.</summary>
        public static void SetExtra(long id, Row set, string what)
        {
            var e = Db.Query("SELECT * FROM employee WHERE id=?", id)[0];
            var s = e["extra"] as string;
            var x = (s == null ? null : Api.Json.DeserializeObject(s) as Row) ?? new Row();
            if (set.All(kv => { object v; return (x.TryGetValue(kv.Key, out v) ? Convert.ToString(v) : "") == Convert.ToString(kv.Value) && (v != null || kv.Value == null); })) return;
            foreach (var kv in set) x[kv.Key] = kv.Value;
            Db.Exec("UPDATE employee SET extra=?, updated_at=? WHERE id=?", Api.PyJson(x), Entry.Now, id);
            Audit("update", "employees", "Employee", id, null, null, null, what + Name(e));
        }

        public static long SaveContractor(Row data, long? id)
        {
            var name = ((data["name"] as string) ?? "").Trim();
            if (name == "") throw new ArgumentException("نام پیمانکار الزامی است");
            if (Db.Query("SELECT 1 FROM contractor WHERE name=? AND id<>?", name, id ?? 0).Count > 0) throw new ArgumentException("پیمانکار «" + name + "» قبلاً ثبت شده است");
            var label = ((data["workshop_label"] as string) ?? "").Trim();
            Row old = null;
            if (id.HasValue)
            {
                old = Snap("contractor", id.Value, "active");
                var before = Strip(old);
                Db.Exec("UPDATE contractor SET name=?, workshop_label=?, role=?, notes=?, active=? WHERE id=?", name, label == "" ? null : label, data["role"], data["notes"], (bool)data["active"] ? 1 : 0, id.Value);
                if (!Eq(before, Strip(Snap("contractor", id.Value, "active")))) Db.Exec("UPDATE contractor SET updated_at=? WHERE id=?", Entry.Now, id.Value);
            }
            else id = Db.Insert("INSERT INTO contractor(name, workshop_label, role, notes, active, created_at, updated_at) VALUES(?,?,?,?,?,?,?)",
                              name, label == "" ? null : label, data["role"], data["notes"], (bool)data["active"] ? 1 : 0, Entry.Now, Entry.Now);
            Audit(old != null ? "update" : "create", "contractors", "Contractor", id, old, old != null ? Snap("contractor", id.Value, "active") : null, null, "پیمانکار " + name);
            return id.Value;
        }

        /// <summary>merge_employees: drop's records move to keep unless that day/month is already on keep; drop is deactivated.</summary>
        public static Row Merge(long keep, long drop)
        {
            if (keep == drop) throw new ArgumentException("دو نفر متفاوت انتخاب کنید");
            var keys = new[] { new[] { "attendance", "work_date" }, new[] { "piecework_entry", "work_date,work_item_id" }, new[] { "payroll_record", "year,month" },
                               new[] { "advance", null }, new[] { "wage_rate", null } };
            int moved = 0, kept = 0;
            Db.Exec("BEGIN");
            try
            {
                var k = Db.Query("SELECT national_id FROM employee WHERE id=?", keep)[0];
                var d = Db.Query("SELECT national_id, notes FROM employee WHERE id=?", drop)[0];
                foreach (var t in keys)
                {
                    var cols = t[1] == null ? null : t[1].Split(',');
                    Func<Row, string> tag = r => string.Join("|", cols.Select(c => Convert.ToString(r[c], CultureInfo.InvariantCulture)));
                    var taken = cols == null ? new HashSet<string>() : new HashSet<string>(Db.Query("SELECT * FROM " + t[0] + " WHERE employee_id=?", keep).Select(tag));
                    bool stamped = t[0] != "wage_rate";
                    foreach (var r in Db.Query("SELECT * FROM " + t[0] + " WHERE employee_id=? ORDER BY id", drop))
                    {
                        if (cols != null && taken.Contains(tag(r))) { kept++; continue; }
                        Db.Exec("UPDATE " + t[0] + " SET employee_id=?" + (stamped ? ", updated_at=?" : "") + " WHERE id=?",
                                stamped ? new object[] { keep, Entry.Now, r["id"] } : new object[] { keep, r["id"] });
                        moved++;
                    }
                }
                Db.Exec("UPDATE employee SET active=0, notes=?, updated_at=? WHERE id=?", (((d["notes"] as string) ?? "") + "\nادغام شده در " + k["national_id"]).Trim(), Entry.Now, drop);
                Audit("merge", "employees", "Employee", keep, null, null, null,
                      "ادغام " + d["national_id"] + " در " + k["national_id"] + ": " + moved + " سابقه منتقل، " + kept + " تکراری ماند");
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            return new Row { { "moved", moved }, { "duplicates_left", kept } };
        }

        /// <summary>person_history: everything about one national ID, newest first.</summary>
        public static Row PersonHistory(long id)
        {
            var months = new SortedDictionary<int, Row>();
            foreach (var r in Db.Query("SELECT work_date, status FROM attendance WHERE employee_id=?", id))
            {
                var ym = Money.YM((string)r["work_date"]); int key = ym[0] * 100 + ym[1];
                Row m;
                if (!months.TryGetValue(key, out m)) months[key] = m = new Row { { "present", 0L }, { "absent", 0L } };
                m["present"] = (long)m["present"] + 1;
            }
            foreach (var kv in months)  // absent = the month's days up to today that have no present mark
            {
                var mr = Money.MonthRange(kv.Key / 100, kv.Key % 100);
                var end = DateTime.Parse(mr[1]) < DateTime.Today ? DateTime.Parse(mr[1]) : DateTime.Today;
                kv.Value["absent"] = Math.Max(0L, (long)(end - DateTime.Parse(mr[0])).TotalDays + 1 - (long)kv.Value["present"]);
            }
            var att = months.Reverse().Select(kv => { var o = new Row { { "month", (kv.Key / 100) + "/" + (kv.Key % 100).ToString("00") } }; foreach (var x in kv.Value) o[x.Key] = x.Value; return o; }).ToList();
            var adv = Db.Query("SELECT paid_on AS date, amount, account, receipt, notes FROM advance WHERE employee_id=? ORDER BY paid_on DESC", id);
            var nid = (string)Db.Scalar("SELECT national_id FROM employee WHERE id=?", id);
            var pay = new List<Row>();
            foreach (var ym in Db.Query("SELECT year, month FROM payroll_record WHERE employee_id=?", id).Select(r => new[] { (int)Money.L(r["year"]), (int)Money.L(r["month"]) })
                         .OrderByDescending(x => x[0]).ThenByDescending(x => x[1]))
                foreach (var r in Money.PayrollMonth(ym[0], ym[1]).Where(r => (string)r["national_id"] == nid))
                { var o = new Row { { "month", ym[0] + "/" + ym[1].ToString("00") } }; foreach (var x in r) o[x.Key] = x.Value; pay.Add(o); }
            var piece = Db.Query(@"SELECT p.work_date AS date, w.""group"" AS ""group"", w.title AS item, p.quantity, p.notes FROM piecework_entry p
                JOIN employee e ON e.id = p.employee_id JOIN work_item w ON w.id = p.work_item_id WHERE p.employee_id=? ORDER BY p.work_date DESC, e.last_name", id);
            return new Row { { "attendance", att }, { "piecework", piece }, { "payroll", pay }, { "advances", adv } };
        }

        // ---------------------------------------------------------------- prices
        /// <summary>set_price: a price for [start, end]; overlapped rows are voided (to &lt; from) and their kept parts re-added.</summary>
        public static void SetPrice(List<long> ids, long? price, string start, string end, string notes)
        {
            if (ids.Count == 0 || start == null) throw new ArgumentException("کار و تاریخ شروع الزامی است");
            if (end != null && string.CompareOrdinal(end, start) < 0) throw new ArgumentException("تاریخ پایان قبل از تاریخ شروع است");
            if (price == null || price < 0) throw new ArgumentException("قیمت نمی‌تواند منفی باشد");
            var s0 = Day(start);
            Db.Exec("BEGIN");
            try
            {
                foreach (var wid in ids)
                {
                    var item = Db.Query("SELECT title, \"group\" AS grp FROM work_item WHERE id=?", wid)[0];
                    var rows = Db.Query("SELECT * FROM price WHERE work_item_id=? AND (effective_to IS NULL OR effective_to >= effective_from) ORDER BY effective_from, id", wid);
                    DateTime? stop = end != null ? Day(end) : rows.Where(r => Day(r["effective_from"]) > s0).Select(r => (DateTime?)Day(r["effective_from"]).AddDays(-1)).FirstOrDefault();
                    var basis = rows.Count > 0 ? (string)rows[0]["basis"] : ((string)item["grp"] == "basket" || (string)item["grp"] == "concrete" ? "per_meter" : "per_piece");
                    foreach (var r in rows)
                    {
                        var f = Day(r["effective_from"]); DateTime? t = r["effective_to"] == null ? (DateTime?)null : Day(r["effective_to"]);
                        if (f > (stop ?? DateTime.MaxValue) || (t.HasValue && t < s0)) continue;
                        if (f < s0) Db.Exec("INSERT INTO price(work_item_id, unit_price, basis, effective_from, effective_to, notes, created_at) VALUES(?,?,?,?,?,?,?)",
                                            wid, r["unit_price"], r["basis"], r["effective_from"], Iso(s0.AddDays(-1)), r["notes"], Entry.Now);
                        if (stop.HasValue && (t == null || t > stop)) Db.Exec("INSERT INTO price(work_item_id, unit_price, basis, effective_from, effective_to, notes, created_at) VALUES(?,?,?,?,?,?,?)",
                                            wid, r["unit_price"], r["basis"], Iso(stop.Value.AddDays(1)), r["effective_to"], r["notes"], Entry.Now);
                        Db.Exec("UPDATE price SET effective_to=? WHERE id=?", Iso(f.AddDays(-1)), r["id"]);
                    }
                    var pid = Db.Insert("INSERT INTO price(work_item_id, unit_price, basis, effective_from, effective_to, notes, created_at) VALUES(?,?,?,?,?,?,?)",
                                      wid, price.Value, basis, start, stop.HasValue ? Iso(stop.Value) : null, notes, Entry.Now);
                    Api.AddAudit("create", "prices", "Price", pid, null, null, null,
                                 "قیمت " + item["title"] + ": " + Py.Comma(price.Value) + " ریال از " + start + (stop.HasValue ? " تا " + Iso(stop.Value) : ""));
                }
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
        }

        /// <summary>Correct or delete one existing period of a price or a base pay (1.9.78). A neighbour that touched it moves with it, so no day is left without a value.</summary>
        public static void EditRate(string kind, long id, bool del, long value, string start, string end, string notes)
        {
            bool wage = kind == "wage";
            string t = wage ? "wage_rate" : "price", col = wage ? "daily_wage" : "unit_price", own = wage ? "employee_id" : "work_item_id";
            var r = Db.Query("SELECT * FROM " + t + " WHERE id=?", id).FirstOrDefault();
            if (r == null) throw new ArgumentException("این بازه دیگر نیست؛ صفحه را تازه کنید");
            var all = Db.Query("SELECT * FROM " + t + " WHERE " + own + "=? AND (effective_to IS NULL OR effective_to >= effective_from) ORDER BY effective_from, id", r[own]);
            int i = all.FindIndex(x => Money.L(x["id"]) == id);
            if (i < 0) throw new ArgumentException("این بازه دیگر نیست؛ صفحه را تازه کنید");
            Row prev = i > 0 ? all[i - 1] : null, next = i + 1 < all.Count ? all[i + 1] : null;
            var from = Day(r["effective_from"]);
            bool joinPrev = prev != null && (prev["effective_to"] == null || Day(prev["effective_to"]) >= from.AddDays(-1));
            bool joinNext = next != null && (r["effective_to"] == null || Day(r["effective_to"]) >= Day(next["effective_from"]).AddDays(-1));
            if (del && all.Count == 1) throw new ArgumentException("این تنها مبلغ ثبت‌شده است؛ آن را ویرایش کنید");
            if (!del)
            {
                if (start == null) throw new ArgumentException("تاریخ شروع را بنویسید");
                if (end != null && string.CompareOrdinal(end, start) < 0) throw new ArgumentException("تاریخ پایان قبل از تاریخ شروع است");
                if (prev != null && Day(start) <= (joinPrev ? Day(prev["effective_from"]) : Day(prev["effective_to"]))) throw new ArgumentException("تاریخ شروع روی بازه قبلی می‌افتد");
                if (next != null && (end == null || (joinNext ? next["effective_to"] != null && Day(end) >= Day(next["effective_to"]) : Day(end) >= Day(next["effective_from"])))) throw new ArgumentException("تاریخ پایان روی بازه بعدی می‌افتد");
            }
            Db.Exec("BEGIN");
            try
            {
                if (del)
                {
                    Db.Exec("UPDATE " + t + " SET effective_to=? WHERE id=?", Iso(from.AddDays(-1)), id);  // voided, as SetPrice does
                    if (joinPrev) Db.Exec("UPDATE " + t + " SET effective_to=? WHERE id=?", r["effective_to"], prev["id"]);
                    else if (joinNext) Db.Exec("UPDATE " + t + " SET effective_from=? WHERE id=?", r["effective_from"], next["id"]);
                }
                else
                {
                    Db.Exec("UPDATE " + t + " SET " + col + "=?, effective_from=?, effective_to=?, notes=? WHERE id=?", value, start, end, notes, id);
                    if (joinPrev) Db.Exec("UPDATE " + t + " SET effective_to=? WHERE id=?", Iso(Day(start).AddDays(-1)), prev["id"]);
                    if (joinNext) Db.Exec("UPDATE " + t + " SET effective_from=? WHERE id=?", Iso(Day(end).AddDays(1)), next["id"]);
                }
                var name = wage ? Db.Scalar("SELECT first_name || ' ' || last_name FROM employee WHERE id=?", r[own]) : Db.Scalar("SELECT title FROM work_item WHERE id=?", r[own]);
                Api.AddAudit(del ? "delete" : "update", "prices", wage ? "WageRate" : "Price", id, null, null, null, (del ? "حذف " : "ویرایش ") + (wage ? "حقوق پایه " : "قیمت ") + name + ": " + Py.Comma(Money.L(r[col])) + " ریال از " + r["effective_from"]
                             + (del ? "" : " → " + Py.Comma(value) + " ریال از " + start + (end == null ? "" : " تا " + end)));
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
        }

        // ---------------------------------------------------------------- settings
        public static void SetSetting(string key, object value)
        {
            var old = Api.Setting(key);
            if (Eq(old, value) && (old == null) == (value == null)) return;
            Db.Exec("INSERT INTO app_setting(key, value) VALUES(?, ?) ON CONFLICT(key) DO UPDATE SET value=excluded.value", key, Api.PyJson(value));
            Api.AddAudit("update", "settings", null, null, Api.PyJson(new Row { { key, old } }), Api.PyJson(new Row { { key, value } }), null, "تنظیم " + key);
        }

        // ---------------------------------------------------------------- checks
        public static List<Row> Checks()
        {
            var outp = new List<Row>();
            var byName = new Dictionary<string, List<Row>>();
            foreach (var e in Db.Query("SELECT id, first_name, last_name, national_id, name_key, contractor_id, active FROM employee ORDER BY id"))
            {
                bool act = Convert.ToInt64(e["active"]) != 0;
                var nid = (string)e["national_id"];
                if (act) { List<Row> g; if (!byName.TryGetValue((string)e["name_key"], out g)) byName[(string)e["name_key"]] = g = new List<Row>(); g.Add(e); }
                if (act && !Text.NidChecksumOk(nid))
                    outp.Add(new Row { { "kind", "کد ملی نامعتبر" }, { "sev", "warn" }, { "name", Name(e) }, { "national_id", nid }, { "detail", "رقم کنترل کد ملی درست نیست؛ کد را با کارت ملی چک کنید" }, { "ids", new[] { e["id"] } } });
                if (act && e["contractor_id"] == null)
                    outp.Add(new Row { { "kind", "بدون پیمانکار" }, { "sev", "info" }, { "name", Name(e) }, { "national_id", nid }, { "detail", "پیمانکار این نفر مشخص نیست" }, { "ids", new[] { e["id"] } } });
            }
            foreach (var g in byName.Values.Where(g => g.Count > 1))
            {
                var s = g.OrderBy(e => Text.NidChecksumOk((string)e["national_id"]) ? 0 : 1).ToList();
                outp.Add(new Row { { "kind", "نفر تکراری" }, { "sev", "bad" }, { "name", Name(s[0]) }, { "national_id", string.Join(" / ", s.Select(e => e["national_id"])) },
                    { "detail", "یک نام با چند کد ملی؛ اگر یک نفر است «ادغام» کنید" }, { "ids", s.Select(e => e["id"]).ToArray() } });
            }
            var today = Iso(DateTime.Today);
            // whole database: every date column of every table (not the system time stamps), then broken links and a damaged file
            var titles = Api.PeriodTables.ToDictionary(x => x[0], x => x[1]);
            foreach (var kv in new Dictionary<string, string> { { "employee", "پرسنل" }, { "price", "قیمت‌ها" }, { "wage_rate", "مزد" }, { "exit_item", "اقلام خروج کالا" },
                         { "entry_item", "اقلام ورود کالا" }, { "pile", "شمع" }, { "curing_record", "بخاردهی" }, { "production_event", "رویداد تولید" }, { "daily_report_line", "ردیف گزارش روزانه" } })
                titles[kv.Key] = kv.Value;
            Func<string, string> title = t => { string v; return titles.TryGetValue(t, out v) ? v : t; };
            var system = new HashSet<string> { "alembic_version", "audit_log", "backup_history", "import_batch" };
            var mayBeFuture = new HashSet<string> { "effective_to", "termination_date", "back_date", "deducted_on" };  // planned ends and returns
            Action<string, string, string, string, object, string> add = (kind, sev, t, col, date, detail) =>
                outp.Add(new Row { { "kind", kind }, { "sev", sev }, { "name", title(t) }, { "national_id", "" }, { "date", date }, { "detail", detail + " (جدول " + t + "، ستون " + col + ")" }, { "ids", new object[0] } });
            foreach (var t in Db.Query("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE 'sync_%' ORDER BY name").Select(r => (string)r["name"]).Where(t => !system.Contains(t)))
                foreach (var c in Db.Query("PRAGMA table_info(\"" + t + "\")").Where(c => ((string)c["type"] ?? "").ToUpperInvariant().Contains("DATE")).Select(c => (string)c["name"]))
                {
                    if (c == "created_at" || c == "updated_at") continue;
                    var q = "SELECT COUNT(*) AS n, MIN(\"" + c + "\") AS first, MAX(\"" + c + "\") AS last FROM \"" + t + "\" WHERE \"" + c + "\" IS NOT NULL AND \"" + c + "\" != '' AND ";
                    var r = Db.Query(q + "NOT (\"" + c + "\" GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]*')")[0];
                    if (Money.L(r["n"]) > 0) add("تاریخ نامعتبر", "bad", t, c, null, Money.L(r["n"]) + " ردیف تاریخ خراب دارد، مثلاً «" + r["first"] + "»");
                    r = Db.Query(q + "\"" + c + "\" < '2000'")[0];
                    if (Money.L(r["n"]) > 0) add("سال اشتباه", "bad", t, c, null, Money.L(r["n"]) + " ردیف سال قبل از ۲۰۰۰ میلادی دارد (احتمالاً سال شمسی به‌جای میلادی ذخیره شده)، مثلاً «" + r["first"] + "»");
                    if (mayBeFuture.Contains(c)) continue;
                    r = Db.Query(q + "\"" + c + "\" > ?", today)[0];
                    if (Money.L(r["n"]) > 0) add("تاریخ آینده", "bad", t, c, r["last"], Money.L(r["n"]) + " ردیف با تاریخ بعد از امروز (احتمالاً اشتباه تایپی سال)");
                }
            foreach (var g in Db.Query("PRAGMA foreign_key_check").GroupBy(r => (string)r["table"] + "→" + (string)r["parent"]))
            {
                var f = g.First();
                add("ارتباط شکسته", "bad", (string)f["table"], "→ " + f["parent"], null, g.Count() + " ردیف به «" + title((string)f["parent"]) + "»ی اشاره می‌کند که دیگر وجود ندارد");
            }
            var ok = Convert.ToString(Db.Scalar("PRAGMA quick_check"));
            if (ok != "ok") add("خرابی فایل اطلاعات", "bad", "pile-compile.db", "-", null, "فایل اطلاعات آسیب دیده: " + ok + " — از «پشتیبان‌گیری» یک پشتیبان سالم را بازیابی کنید");
            foreach (var r in Db.Query("SELECT report_date, headcount, transport_count FROM daily_report WHERE transport_count IS NOT NULL AND headcount IS NOT NULL ORDER BY id"))
            {
                long h = Money.L(r["headcount"]), t = Money.L(r["transport_count"]);
                if (t != Entry.ServicesFor(h))
                    outp.Add(new Row { { "kind", "سرویس نامطابق" }, { "sev", "info" }, { "name", "خوشرو" }, { "national_id", "" }, { "date", r["report_date"] },
                        { "detail", h + " نفر باید " + Entry.ServicesFor(h) + " سرویس باشد، " + t + " ثبت شده" }, { "ids", new object[0] } });
            }
            foreach (var ym in Money.PayrollMonths())
                foreach (var r in Money.PayrollMonth(ym[0], ym[1]).Where(r => Money.L(r["net_pay"]) < 0))
                    outp.Add(new Row { { "kind", "خالص منفی" }, { "sev", "warn" }, { "name", r["name"] }, { "national_id", r["national_id"] },
                        { "detail", "ماه " + ym[0] + "/" + ym[1].ToString("00") + ": " + Py.Comma(-Money.L(r["net_pay"])) + " ریال بدهکار (به ماه بعد منتقل می‌شود)" }, { "ids", new object[0] } });
            var order = new Dictionary<string, int> { { "bad", 0 }, { "warn", 1 }, { "info", 2 } };
            return outp.OrderBy(r => order[(string)r["sev"]]).ToList();  // LINQ OrderBy is stable, like sorted()
        }

        // ---------------------------------------------------------------- dashboard
        public static Row Dashboard(string start, string end)
        {
            Func<string, Row> qty = prefix => Db.Query(@"SELECT w.code, SUM(l.quantity) AS q FROM daily_report_line l JOIN work_item w ON w.id = l.work_item_id
                    JOIN daily_report r ON r.id = l.report_id WHERE r.report_date BETWEEN ? AND ? AND w.code LIKE ? GROUP BY w.code", start, end, prefix + "%")
                .ToDictionary(r => (string)r["code"], r => r["q"]);
            var heads = Db.Query(@"SELECT c.name, SUM(r.headcount) AS n FROM daily_report r JOIN contractor c ON c.id = r.contractor_id
                    WHERE r.report_date BETWEEN ? AND ? GROUP BY c.name", start, end).ToDictionary(r => (string)r["name"], r => r["n"]);
            var series = new SortedDictionary<int, Row>();
            foreach (var r in Db.Query(@"SELECT r.report_date, w.code, l.quantity FROM daily_report r JOIN daily_report_line l ON l.report_id = r.id
                    JOIN work_item w ON w.id = l.work_item_id WHERE w.code LIKE 'pour_%' AND r.report_date BETWEEN ? AND ?", start, end))
            {
                var ym = Money.YM((string)r["report_date"]); int k = ym[0] * 100 + ym[1];
                Row m; if (!series.TryGetValue(k, out m)) series[k] = m = new Row();
                m[(string)r["code"]] = (m.ContainsKey((string)r["code"]) ? Money.D(m[(string)r["code"]]) : 0) + Money.D(r["quantity"]);
            }
            var last = string.CompareOrdinal(end, Iso(DateTime.Today)) < 0 ? end : Iso(DateTime.Today);
            var first30 = Iso(Day(last).AddDays(-29));
            var from = string.CompareOrdinal(start, first30) > 0 ? start : first30;
            var perDay = Db.Query("SELECT work_date, COUNT(id) AS n FROM attendance WHERE work_date BETWEEN ? AND ? AND status='present' GROUP BY work_date", from, last)
                .ToDictionary(r => (string)r["work_date"], r => r["n"]);
            var points = new List<object[]>();
            for (var d = Day(from); d <= Day(last); d = d.AddDays(1)) { object n; points.Add(new object[] { Iso(d), perDay.TryGetValue(Iso(d), out n) ? n : 0L }); }
            return new Row {
                { "pours", qty("pour_") }, { "baskets", qty("basket_") }, { "headcount_days", heads },
                { "transport", Db.Scalar("SELECT SUM(transport_count) FROM daily_report WHERE report_date BETWEEN ? AND ?", start, end) ?? 0L },
                { "present_person_days", Db.Scalar("SELECT COUNT(id) FROM attendance WHERE work_date BETWEEN ? AND ? AND status='present'", start, end) },
                { "workforce", Db.Query("SELECT c.name, COUNT(e.id) AS n FROM contractor c JOIN employee e ON e.contractor_id = c.id WHERE e.active = 1 GROUP BY c.name")
                    .ToDictionary(r => (string)r["name"], r => r["n"]) },
                { "active_employees", Db.Scalar("SELECT COUNT(id) FROM employee WHERE active = 1") },
                { "monthly_pours", series.Select(kv => new object[] { kv.Key / 100, kv.Key % 100, kv.Value }).ToList() },
                { "recent", Db.Query("SELECT at, COALESCE(summary, action || ' ' || module) AS text FROM audit_log ORDER BY id DESC LIMIT 12").Select(r => { r["text"] = Jalali.ShamsiText(r["text"]); return r; }).ToList() },
                { "present_per_day", points },
                // same rule as the daily form (dailyFormHtml): everyone present eats, the basket crew only when ticked
                { "meals", Db.Query(@"SELECT a.work_date AS date, COUNT(a.id) AS present,
                    SUM(CASE WHEN a.lunch = 1 OR (COALESCE(c.name, '') <> 'خوشرو' AND COALESCE(c.workshop_label, '') <> 'سبد باف') THEN 1 ELSE 0 END) AS lunch
                    FROM attendance a JOIN employee e ON e.id = a.employee_id LEFT JOIN contractor c ON c.id = e.contractor_id
                    WHERE a.work_date BETWEEN ? AND ? AND a.status = 'present' GROUP BY a.work_date ORDER BY a.work_date DESC", start, end) },
                { "top_piecework", Db.Query(@"SELECT e.first_name || ' ' || e.last_name AS name, e.job_title AS job, COUNT(DISTINCT p.work_date) AS n
                    FROM employee e JOIN piecework_entry p ON p.employee_id = e.id WHERE p.work_date BETWEEN ? AND ?
                    GROUP BY e.id ORDER BY n DESC LIMIT 6", start, end) },
                { "today_present", Db.Scalar("SELECT COUNT(id) FROM attendance WHERE work_date = ? AND status='present'", Iso(DateTime.Today)) } };
        }
    }
}
