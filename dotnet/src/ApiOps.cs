// Step 5 routes: dashboard, employee/contractor dialogs, person file, price change, checks + merge, backup page, settings, updates.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        static readonly string[] DateFields = { "birth_date", "hire_date", "termination_date" };

        static string Jiso(string label, string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var iso = Jalali.ToIso(s.Trim());
            if (iso == null) throw new ArgumentException(label + ": تاریخ «" + s + "» نامعتبر است (نمونه درست: ۱۴۰۵/۰۸/۰۱)");
            return iso;
        }

        // ---------------------------------------------------------------- dashboard
        static object DashboardRoute(Dictionary<string, object> a)
        {
            var t = Money.TodayYM(); var today = DateTime.Today.ToString("yyyy-MM-dd");
            string[] r;
            switch (S(a, "preset") ?? "year")
            {
                case "today": r = new[] { today, today }; break;
                case "yesterday": var yd = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"); r = new[] { yd, yd }; break;
                case "month": r = Money.MonthRange(t[0], t[1]); break;
                case "last_month": r = t[1] > 1 ? Money.MonthRange(t[0], t[1] - 1) : Money.MonthRange(t[0] - 1, 12); break;
                case "year": r = new[] { Jalali.ToDate(t[0], 1, 1).ToString("yyyy-MM-dd"), today }; break;
                default: r = new[] { "2000-01-01", "2100-01-01" }; break;
            }
            var d = Ops.Dashboard(r[0], r[1]);
            d["range"] = S(a, "preset") == "all" ? "" : Jalali.FromIso(r[0]) + " تا " + Jalali.FromIso(r[1]);
            foreach (var x in (List<Row>)d["recent"]) x["at"] = Jalali.FromIso(x["at"], true);
            foreach (var p in (List<object[]>)d["present_per_day"]) p[0] = Jalali.FromIso(p[0]);
            d["money"] = Fin.Dash();
            var last = Db.Scalar("SELECT MAX(report_date) FROM daily_report");  // the last day any daily report was entered
            d["last_day"] = last == null ? null : Jalali.FromIso(last);
            return d;
        }

        // ---------------------------------------------------------------- employees / contractors
        static object EmployeeGet(Dictionary<string, object> a)
        {
            var ex = Setting("employee_contractor_exclusions") as System.Collections.IEnumerable;
            var excluded = new HashSet<string>(ex == null ? new string[0] : ex.Cast<object>().Select(Convert.ToString));
            var choices = Db.Query("SELECT id, name, workshop_label FROM contractor WHERE active=1 ORDER BY id")
                .Where(c => !excluded.Contains((string)c["name"]) && !excluded.Contains((c["workshop_label"] as string) ?? ""))
                .Select(c => new Row { { "id", c["id"] }, { "name", c["workshop_label"] != null && (string)c["workshop_label"] != "" && (string)c["workshop_label"] != (string)c["name"] ? c["name"] + " (" + c["workshop_label"] + ")" : c["name"] } }).ToList();
            Row e = null;
            var id = N(a, "id");
            if (id.HasValue)
            {
                e = Db.Query("SELECT * FROM employee WHERE id=?", id)[0];
                foreach (var k in DateFields) e[k] = Jalali.FromIso(e[k]);
                e.Remove("extra");
            }
            return new Row { { "employee", e }, { "contractors", choices } };
        }

        static object EmployeeSave(Dictionary<string, object> a)
        {
            var data = new Row();
            foreach (var k in Ops.Editable)
            {
                var v = S(a, k);
                if (k == "contractor_id" || k == "children") { var n = string.IsNullOrWhiteSpace(v) ? (long?)null : long.Parse(Jalali.En(v).Trim()); data[k] = k == "children" && n == 0 ? null : n; }
                else if (DateFields.Contains(k)) data[k] = Jiso(k == "birth_date" ? "تاریخ تولد" : k == "hire_date" ? "تاریخ استخدام" : "تاریخ ترک کار", v);
                else data[k] = string.IsNullOrWhiteSpace(v) ? null : v.Trim();
            }
            return Ops.SaveEmployee(data, N(a, "id"));
        }

        static object EmployeeActive(Dictionary<string, object> a)
        {
            var r = S(a, "reason");
            Ops.SetActive(N(a, "id").Value, S(a, "active") == "True", string.IsNullOrEmpty(r) ? null : r);
            return true;
        }

        static object ContractorSave(Dictionary<string, object> a)
        {
            Func<string, string> orNull = k => string.IsNullOrEmpty(S(a, k)) ? null : S(a, k);
            return Ops.SaveContractor(new Row { { "name", S(a, "name") }, { "workshop_label", S(a, "workshop_label") }, { "role", orNull("role") },
                { "notes", orNull("notes") }, { "active", S(a, "active") != "False" } }, N(a, "id"));
        }

        static object PersonRoute(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value;
            var e = Db.Query(@"SELECT e.*, c.name AS contractor FROM employee e LEFT JOIN contractor c ON c.id = e.contractor_id WHERE e.id=?", id)[0];
            var h = Ops.PersonHistory(id);
            foreach (var r in (List<Row>)h["advances"]) r["date"] = Jalali.FromIso(r["date"]);
            foreach (var r in (List<Row>)h["piecework"]) r["date"] = Jalali.FromIso(r["date"]);
            var name = ((string)e["first_name"] + " " + (string)e["last_name"]).Trim();
            h["name"] = name;
            h["info"] = "کد ملی " + e["national_id"] + " · " + ((e["job_title"] as string) ?? "—") + " · " + ((e["contractor"] as string) ?? "بدون پیمانکار") + " · " +
                        (True(e["active"]) ? "فعال" : "غیرفعال") + " · موبایل " + ((e["mobile"] as string) ?? "—") + " · استخدام " + (e["hire_date"] != null ? Jalali.FromIso(e["hire_date"]) : "—");
            return h;
        }

        /// <summary>person_jobs (جستجوی نفر): one person's attendance and production day by day in [from, to] (either may be empty), plus totals per job.</summary>
        static object PersonJobs(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value;
            string from = Jalali.ToIso(S(a, "from")), to = Jalali.ToIso(S(a, "to"));
            if (from != null && to != null && string.CompareOrdinal(to, from) < 0) throw new ArgumentException("تاریخ «تا» قبل از «از» است");
            const string Range = " AND (?2 IS NULL OR {0} >= ?2) AND (?3 IS NULL OR {0} <= ?3)";
            var status = new Dictionary<string, string> { { "present", "حاضر" } };
            var groups = PriceGroups.ToDictionary(g => g[0], g => g[1]);
            var days = new SortedDictionary<string, Row>(StringComparer.Ordinal);
            Func<string, Row> day = d => { Row r; if (!days.TryGetValue(d, out r)) days[d] = r = new Row { { "iso", d }, { "status", "غایب" }, { "jobs", new List<string>() }, { "notes", new List<string>() } }; return r; };
            var counts = new Dictionary<string, long> { { "present", 0L }, { "absent", 0L } };
            foreach (var r in Db.Query("SELECT work_date, status, notes FROM attendance WHERE employee_id=?1" + string.Format(Range, "work_date"), id, from, to))
            {
                var st = (string)r["status"]; var d = day((string)r["work_date"]);
                d["status"] = status.ContainsKey(st) ? status[st] : st;
                if (counts.ContainsKey(st)) counts[st]++;
                var n = r["notes"] as string; if (!string.IsNullOrEmpty(n)) ((List<string>)d["notes"]).Add(n);
            }
            var piece = Db.Query(@"SELECT p.work_date, w.""group"" AS grp, w.title AS item, w.unit, p.quantity, p.notes FROM piecework_entry p
                JOIN work_item w ON w.id = p.work_item_id WHERE p.employee_id=?1" + string.Format(Range, "p.work_date") + " ORDER BY p.work_date, w.sort, w.id", id, from, to);
            var totals = new Dictionary<string, Row>();
            foreach (var r in piece)
            {
                var grp = groups.ContainsKey((string)r["grp"]) ? groups[(string)r["grp"]] : (string)r["grp"];
                var q = Convert.ToDouble(r["quantity"] ?? 0); var d = day((string)r["work_date"]);
                ((List<string>)d["jobs"]).Add(r["item"] + " " + q.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                var n = r["notes"] as string; if (!string.IsNullOrEmpty(n)) ((List<string>)d["notes"]).Add(n);
                var key = grp + "|" + r["item"];
                Row t; if (!totals.TryGetValue(key, out t)) totals[key] = t = new Row { { "group", grp }, { "item", r["item"] }, { "unit", r["unit"] }, { "quantity", 0.0 }, { "days", new HashSet<string>() } };
                t["quantity"] = (double)t["quantity"] + q; ((HashSet<string>)t["days"]).Add((string)r["work_date"]);
            }
            // absent = days in the range (no «from» = the person's first record, «to» capped at today) without a present mark
            var first = from ?? days.Keys.FirstOrDefault(); var today = DateTime.Today.ToString("yyyy-MM-dd");
            var last = to == null || string.CompareOrdinal(to, today) > 0 ? today : to;
            if (first != null && string.CompareOrdinal(first, last) <= 0)
                counts["absent"] = Math.Max(0L, (long)(DateTime.Parse(last) - DateTime.Parse(first)).TotalDays + 1 - counts["present"]);
            var e = Db.Query("SELECT first_name, last_name, national_id, job_title FROM employee WHERE id=?", id)[0];
            return new Row {
                { "name", ((string)e["first_name"] + " " + (string)e["last_name"]).Trim() },
                { "info", "کد ملی " + e["national_id"] + " · " + ((e["job_title"] as string) ?? "—") },
                { "from", from == null ? "" : Jalali.FromIso(from) }, { "to", to == null ? "" : Jalali.FromIso(to) },
                { "counts", counts }, { "entries", (long)piece.Count },
                { "days", days.Values.Select(d => new Row { { "date", Jalali.FromIso(d["iso"]) }, { "status", d["status"] },
                    { "jobs", string.Join("، ", (List<string>)d["jobs"]) }, { "job_count", (long)((List<string>)d["jobs"]).Count },
                    { "notes", string.Join(" · ", (List<string>)d["notes"]) } }).ToList() },
                { "totals", totals.Values.Select(t => new Row { { "group", t["group"] }, { "item", t["item"] }, { "unit", t["unit"] },
                    { "quantity", t["quantity"] }, { "days", (long)((HashSet<string>)t["days"]).Count } }).ToList() } };
        }

        static object PriceSet(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value;
            var ids = new List<long> { id };
            if (S(a, "group") == "True")
            {
                var grp = Db.Scalar("SELECT \"group\" FROM work_item WHERE id=?", id);
                ids = Db.Query("SELECT id FROM work_item WHERE active=1 AND \"group\"=? ORDER BY sort, id", grp).Select(r => Money.L(r["id"])).ToList();
            }
            var p = S(a, "price");
            Ops.SetPrice(ids, string.IsNullOrWhiteSpace(p) ? (long?)null : (long)Math.Round(double.Parse(Jalali.En(p).Replace(",", "").Replace("٬", "")), MidpointRounding.ToEven),
                         Jiso("از تاریخ", S(a, "start")), Jiso("تا تاریخ", S(a, "end")), string.IsNullOrWhiteSpace(S(a, "notes")) ? null : S(a, "notes").Trim());
            return true;
        }

        // ---------------------------------------------------------------- base pay (حقوق پایه) of محمودیان personnel
        // One wage_rate per period, as the import writes it; payroll reads «مزد روزانه» from it. Hourly = daily ÷ 10 (a pay day is 10 hours).
        static object Wages(Dictionary<string, object> a)
        {
            var on = DateTime.Today.ToString("yyyy-MM-dd");
            var rows = Db.Query(@"SELECT e.id, e.national_id, e.first_name || ' ' || e.last_name AS name, e.job_title AS job, w.daily_wage AS daily, w.effective_from AS since
                FROM employee e JOIN contractor c ON c.id = e.contractor_id AND c.workshop_label = 'محمودیان'
                LEFT JOIN wage_rate w ON w.id = (SELECT id FROM wage_rate q WHERE q.employee_id = e.id AND q.effective_from <= ?1
                    AND (q.effective_to IS NULL OR q.effective_to >= ?1) ORDER BY q.effective_from DESC, q.id DESC LIMIT 1)
                WHERE e.active = 1 ORDER BY e.last_name, e.first_name", on);
            foreach (var r in rows) WageRow(r);
            return rows;
        }

        static Row WageRow(Row r)
        {
            r["name"] = ((string)r["name"]).Trim();
            r["hourly"] = r["daily"] == null ? null : (object)Money.Round(Money.L(r["daily"]) / 10.0);
            r["since"] = Jalali.FromIso(r["since"]);
            return r;
        }

        /// <summary>employee_id, key daily|hourly, value, start (Shamsi): the new wage applies from start until the next later wage.</summary>
        static object WageSet(Dictionary<string, object> a)
        {
            var eid = N(a, "employee_id").Value;
            var start = Jiso("از تاریخ", S(a, "start"));
            if (start == null) throw new ArgumentException("تاریخ شروع مزد جدید را بنویسید");
            var v = Jalali.En(S(a, "value") ?? "").Replace(",", "").Replace("٬", "").Trim();
            double x;
            if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out x) || x <= 0) throw new ArgumentException("مبلغ را به ریال و بزرگ‌تر از صفر بنویسید");
            long daily = S(a, "key") == "hourly" ? Money.Round(x * 10) : Money.Round(x);
            var rows = Db.Query("SELECT id, daily_wage, effective_from, effective_to FROM wage_rate WHERE employee_id=? AND (effective_to IS NULL OR effective_to >= effective_from) ORDER BY effective_from, id", eid);
            var same = rows.LastOrDefault(r => (string)r["effective_from"] == start);
            if (same != null) Db.Exec("UPDATE wage_rate SET daily_wage=? WHERE id=?", daily, same["id"]);
            else
            {
                var next = rows.FirstOrDefault(r => string.CompareOrdinal((string)r["effective_from"], start) > 0);
                string dayBefore = DateTime.Parse(start, CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyy-MM-dd");
                foreach (var r in rows.Where(r => string.CompareOrdinal((string)r["effective_from"], start) < 0 && (r["effective_to"] == null || string.CompareOrdinal((string)r["effective_to"], start) >= 0)))
                    Db.Exec("UPDATE wage_rate SET effective_to=? WHERE id=?", dayBefore, r["id"]);
                Db.Exec("INSERT INTO wage_rate(employee_id, daily_wage, effective_from, effective_to, notes, created_at) VALUES(?,?,?,?,?,?)", eid, daily, start,
                        next == null ? null : DateTime.Parse((string)next["effective_from"], CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyy-MM-dd"), "حقوق پایه (قیمت‌ها)", Entry.Now);
            }
            var nm = Db.Query("SELECT first_name || ' ' || last_name AS n FROM employee WHERE id=?", eid)[0]["n"];
            AddAudit("update", "prices", "WageRate", eid, null, null, null, "حقوق پایه " + nm + ": روزانه " + PileCompile.Py.Comma(daily) + " ریال از " + start);
            return WageRow(Db.Query(@"SELECT e.id, e.national_id, e.first_name || ' ' || e.last_name AS name, e.job_title AS job, w.daily_wage AS daily, w.effective_from AS since
                FROM employee e LEFT JOIN wage_rate w ON w.id = (SELECT id FROM wage_rate q WHERE q.employee_id = e.id AND q.effective_from <= ?2
                    AND (q.effective_to IS NULL OR q.effective_to >= ?2) ORDER BY q.effective_from DESC, q.id DESC LIMIT 1) WHERE e.id = ?1", eid, DateTime.Today.ToString("yyyy-MM-dd"))[0]);
        }

        // ---------------------------------------------------------------- checks
        static object ChecksRoute(Dictionary<string, object> a)
        {
            var rows = Ops.Checks();
            foreach (var r in rows) if (r.ContainsKey("date")) r["date"] = Jalali.FromIso(r["date"]);
            return rows;
        }

        /// <summary>Empties تاریخچه تغییرات after a backup; leaves one row saying when and how many.</summary>
        static object AuditClear(Dictionary<string, object> a)
        {
            Backup.Create("pre_audit_clear");
            var n = Money.L(Db.Scalar("SELECT COUNT(*) FROM audit_log"));
            Db.Exec("DELETE FROM audit_log");
            AddAudit("delete", "audit", null, null, null, null, null, "تاریخچه تغییرات پاک شد (" + n + " ردیف)");
            return n;
        }

        static object MergeRoute(Dictionary<string, object> a)
        {
            var ids = Arr(a["ids"]).Select(x => Convert.ToInt64(x)).ToList();
            try { if (S(a, "no_backup") != "True") Backup.Create("pre_merge"); }  // no_backup: tests only
            catch (Exception e) { throw new ArgumentException("ادغام انجام نشد:\n" + e.Message); }
            return ids.Skip(1).Sum(d => (int)Ops.Merge(ids[0], d)["moved"]);
        }

        // ---------------------------------------------------------------- delete a period (to enter it again)
        // [key/table, title, date column, child table, child fk]; the user ticks which keys to delete.
        internal static readonly string[][] PeriodTables = {
            new[] { "attendance", "حضور و غیاب", "work_date" }, new[] { "piecework_entry", "کارکرد پرسنل (تولید پرسنل)", "work_date" },
            new[] { "daily_report", "کنترات / آمار روزانه پیمانکاران (شمع)", "report_date", "daily_report_line", "report_id" },
            new[] { "project_day", "کنترل پروژه (روز)", "day" }, new[] { "advance", "مساعده", "paid_on" },
            new[] { "payroll_record", "حقوق ماهانه (فقط ماه‌های کامل بازه)", null },
            new[] { "expense", "هزینه", "spent_on" }, new[] { "income", "درآمد", "received_on" }, new[] { "payment", "پرداخت", "paid_on" },
            new[] { "letter", "نامه‌ها", "letter_date" }, new[] { "exit_form", "فرم خروج کالا", "form_date", "exit_item", "form_id" },
            new[] { "entry_form", "فرم ورود کالا", "form_date", "entry_item", "form_id" }, new[] { "gp_request", "درخواست گیت‌پاس", "req_date" } };
        static readonly HashSet<string> ReceiptTables = new HashSet<string> { "expense", "income", "advance", "payment", "letter" };

        /// <summary>from/to Shamsi. Without go: [{key, title, count}]. With go + keys: pre_delete backup, then one transaction.</summary>
        static object PeriodDelete(Dictionary<string, object> a)
        {
            var f = Jiso("از تاریخ", S(a, "from")); var t = Jiso("تا تاریخ", S(a, "to"));
            if (f == null || t == null) throw new ArgumentException("هر دو تاریخ «از» و «تا» را بنویسید");
            if (string.CompareOrdinal(f, t) > 0) throw new ArgumentException("«از تاریخ» بعد از «تا تاریخ» است");
            // payroll is per Shamsi month: only months wholly inside the period
            int y, m, d; Jalali.FromDate(DateTime.Parse(f), out y, out m, out d);
            long pFrom = d == 1 ? y * 100 + m : (m == 12 ? (y + 1) * 100 + 1 : y * 100 + m + 1);
            Jalali.FromDate(DateTime.Parse(t), out y, out m, out d);
            long pTo = d == Jalali.MonthDays(y, m) ? y * 100 + m : (m == 1 ? (y - 1) * 100 + 12 : y * 100 + m - 1);
            Func<string[], string> where = p => p[2] == null ? " WHERE year * 100 + month BETWEEN ?1 AND ?2" : " WHERE " + p[2] + " BETWEEN ?1 AND ?2";
            Func<string[], object[]> args = p => p[2] == null ? new object[] { pFrom, pTo } : new object[] { f, t };
            var rows = PeriodTables.Select(p => new Row { { "key", p[0] }, { "title", p[1] },
                { "count", Convert.ToInt64(Db.Scalar("SELECT count(*) FROM " + p[0] + where(p), args(p))) } }).ToList();
            if (S(a, "go") != "True") return rows;
            var keys = new HashSet<string>(a.ContainsKey("keys") ? Arr(a["keys"]).Select(x => x.ToString()) : Enumerable.Empty<string>());
            var pick = PeriodTables.Where(p => keys.Contains(p[0])).ToList();
            if (pick.Count == 0) throw new ArgumentException("چیزی برای حذف انتخاب نشده");
            try { if (S(a, "no_backup") != "True") Backup.Create("pre_delete"); }  // no_backup: tests only
            catch (Exception e) { throw new ArgumentException("حذف انجام نشد (پشتیبان گرفته نشد):\n" + e.Message); }
            Db.Exec("BEGIN");
            try
            {
                foreach (var p in pick)
                {
                    var ids = "(SELECT id FROM " + p[0] + where(p) + ")";
                    if (p.Length > 3) Db.Exec("DELETE FROM " + p[3] + " WHERE " + p[4] + " IN " + ids, args(p));
                    if (ReceiptTables.Contains(p[0])) Db.Exec("DELETE FROM receipt WHERE owner = '" + p[0] + "' AND owner_id IN " + ids, args(p));
                    Db.Exec("DELETE FROM " + p[0] + where(p), args(p));
                }
                var sum = string.Join("، ", rows.Where(r => keys.Contains((string)r["key"])).Select(r => r["title"] + " " + r["count"]));
                AddAudit("delete", "period", null, null, null, null, null, "حذف اطلاعات " + Jalali.FromIso(f) + " تا " + Jalali.FromIso(t) + ": " + sum);
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            return rows.Where(r => keys.Contains((string)r["key"])).Sum(r => (long)r["count"]);
        }

        /// <summary>Right-click «کپی»: the Windows clipboard (routes run on the window thread; navigator.clipboard needs focus + a real click).</summary>
        static object Clip(Dictionary<string, object> a) { var t = S(a, "text"); if (!string.IsNullOrEmpty(t)) System.Windows.Forms.Clipboard.SetText(t); return true; }

        // ---------------------------------------------------------------- backup page
        static readonly string[][] BackupKinds = { new[] { "manual", "دستی" }, new[] { "auto", "خودکار روزانه" }, new[] { "pre_restore", "ایمنی قبل از بازیابی" },
            new[] { "pre_migration", "قبل از به‌روزرسانی" }, new[] { "pre_import", "قبل از ورود اکسل" }, new[] { "pre_delete", "قبل از حذف بازه" }, new[] { "phone", "قبل از تغییرات گوشی" } };

        static object BackupsRoute(Dictionary<string, object> a)
        {
            var last = Backup.LiveLastChange();
            return new Row {
                { "computer", Environment.MachineName }, { "db", Db.Path }, { "last", last == null ? "—" : Jalali.FromIso(last, true) },
                { "rows", Backup.List().Select(p => { var n = Path.GetFileNameWithoutExtension(p); var k = BackupKinds.FirstOrDefault(x => n.EndsWith(x[0]));
                    return new Row { { "path", p }, { "name", Path.GetFileName(p) }, { "at", Jalali.FromIso(File.GetLastWriteTime(p).ToString("yyyy-MM-dd HH:mm:ss"), true) },
                        { "kind", k == null ? "" : k[1] }, { "size", (long)Math.Round(new FileInfo(p).Length / 1024.0, MidpointRounding.ToEven) } }; }).ToList() } };
        }

        static object BackupMake(Dictionary<string, object> a)
        {
            var d = S(a, "dir") ?? MainForm.PickFolder("پوشه مقصد (مثلاً فلش)");  // dir: tests
            if (d == null) return null;
            try { return Path.GetFileName(Backup.Create("manual", d)); }
            catch (Exception e) { throw new ArgumentException("پشتیبان گرفته نشد:\n" + e.Message); }
        }

        /// <summary>BackupPage.restore, first half: pick and validate, return the confirmation text.</summary>
        static object BackupInfo(Dictionary<string, object> a)
        {
            var path = S(a, "path");
            if (path == null) { var f = MainForm.OpenFiles("PILE COMPILE (*" + Backup.Ext + ")|*" + Backup.Ext, false); if (f == null) return null; path = f[0]; }
            var info = Backup.Read(path);
            var text = "بازیابی از:\n" + Path.GetFileName(path) + "\n\nکامپیوتر: " + info.Computer + "\nزمان پشتیبان: " + (info.CreatedAt != null ? Jalali.FromIso(info.CreatedAt.Replace('T', ' '), true) : "?") +
                       "\nآخرین تغییر در آن: " + (info.LastChangeAt != null ? Jalali.FromIso(info.LastChangeAt, true) : "?") + "\nتعداد پرسنل: " + info.Employees + "\n\n";
            var warn = Backup.Warning(info);
            if (warn != null) text += "⚠ " + warn + "\n\n";
            return new Row { { "path", path }, { "text", text + "همه اطلاعات فعلی این کامپیوتر با این فایل جایگزین شود؟" } };
        }

        static object BackupRestore(Dictionary<string, object> a)
        {
            try { var s = Backup.Restore(S(a, "path")); return Path.GetFileName(s); }
            catch (Exception e) { Log.Write("restore: " + e); throw new ArgumentException("بازیابی انجام نشد؛ اطلاعات فعلی دست‌نخورده است:\n" + e.Message); }
        }

        static object OpenFolder(Dictionary<string, object> a)
        {
            var w = S(a, "which");
            var p = w == "backups" ? Backup.Dir : w == "logs" ? Log.Dir : w == "exports" ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) : Path.GetDirectoryName(Db.Path);
            Directory.CreateDirectory(p);
            Process.Start(p);
            return true;
        }

        // ---------------------------------------------------------------- settings + updates
        static object SettingsRoute(Dictionary<string, object> a)
        {
            return new Row { { "db", Db.Path }, { "backups", Backup.Dir }, { "logs", Log.Dir }, { "exports", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
                { "repo", Update.Repo }, { "service_price", Money.ServicePrice() }, { "version", App.Version } };
        }

        static object SettingsSave(Dictionary<string, object> a)
        {
            // each page saves only its own keys: settings sends repo, prices sends service_price
            if (a.ContainsKey("repo")) Ops.SetSetting("update_repo", (S(a, "repo") ?? "").Trim().Trim('/'));
            if (!a.ContainsKey("service_price")) return true;
            var p = Jalali.En(S(a, "service_price") ?? "0").Replace(",", "").Replace("٬", "").Trim();
            Ops.SetSetting("service_price", (long)Math.Round(double.Parse(p == "" ? "0" : p)));
            return true;
        }

        static object UpdateCheck(Dictionary<string, object> a)  // manual check: runs on a worker, the page polls update_state
        {
            if (Update.Repo == "") return "no_repo";
            Update.State = "idle"; Update.Found = null;
            Update.CheckAndFetchAsync();
            return true;
        }

        static object UpdateState(Dictionary<string, object> a)
        {
            if (S(a, "cancel") == "True" && Update.State == "downloading") Update.State = "cancel";
            if (S(a, "auto") == "True" && Update.State == "idle" && (DateTime.Now - lastAuto).TotalMinutes >= 60) { lastAuto = DateTime.Now; Update.CheckAndFetchAsync(); }
            return new Row { { "state", Update.Pending() != null && !Update.State.StartsWith("checking") ? "ready" : Update.State }, { "done", Update.Done }, { "total", Update.Total },
                { "found", Update.Found }, { "current", App.Version } };
        }
        static DateTime lastAuto = DateTime.MinValue;

        static object UpdateInstall(Dictionary<string, object> a)
        {
            Update.InstallAndRestart();
            MainForm.Instance.BeginInvoke(new Action(() => System.Windows.Forms.Application.Exit()));
            return true;
        }
    }
}
