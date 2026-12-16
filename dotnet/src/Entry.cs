// Daily entry: contractor reports, personnel piecework, attendance, project-control day.
// Port of production_service (save_report, save_piecework, attendance_month, set_attendance, set_lunch)
// and project_service (day_report, save_day, logo) from Python 0.3.5.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static class Entry
    {
        static Db Db { get { return Api.Db; } }
        static long L(object v) { return Money.L(v); }
        static double D(object v) { return Money.D(v); }
        public static string Now { get { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ".000000"; } }
        static string Ser(object o) { return Api.PyJson(o); }

        /// <summary>audit_service.audit with old/new: keep only the keys that changed.</summary>
        static void AuditDiff(string action, string module, string type, long? id, Row old, Row nw, string summary)
        {
            if (old != null && nw != null)
            {
                var keys = nw.Keys.Where(k => !Same(old.ContainsKey(k) ? old[k] : null, nw[k])).ToList();
                old = keys.ToDictionary(k => k, k => old.ContainsKey(k) ? old[k] : null);
                nw = keys.ToDictionary(k => k, k => nw[k]);
            }
            Api.AddAudit(action, module, type, id, old == null ? null : Ser(old), nw == null ? null : Ser(nw), null, summary);
        }
        static bool Same(object a, object b)
        {
            if (a == null || b == null) return a == null && b == null;
            if ((a is long || a is double || a is int || a is decimal) && (b is long || b is double || b is int || b is decimal)) return Convert.ToDouble(a) == Convert.ToDouble(b);
            var da = a as IDictionary<string, object>; var db = b as IDictionary<string, object>;
            if (da != null && db != null) return da.Count == db.Count && da.All(kv => db.ContainsKey(kv.Key) && Same(kv.Value, db[kv.Key]));  // Python dict ==: 25 == 25.0
            return a.Equals(b);
        }

        // ---------------------------------------------------------------- contractor daily reports
        public static readonly Dictionary<string, string[]> DailyGroups = new Dictionary<string, string[]> {
            { "basket", new[] { "basket", "consumption" } }, { "concrete", new[] { "concrete", "consumption" } } };

        public static long ServicesFor(long headcount) { return (headcount + 4) / 5; }  // ⌈نفر ÷ ۵⌉

        static Row Snapshot(long id)
        {
            var r = Db.Query("SELECT * FROM daily_report WHERE id=?", id)[0];
            var s = new Row();
            foreach (var kv in r) s[kv.Key] = kv.Value is string && (kv.Key == "created_at" || kv.Key == "updated_at") ? ((string)kv.Value).Substring(0, 19).Replace(' ', 'T') : kv.Value;
            var lines = new Row();
            foreach (var l in Db.Query("SELECT work_item_id, quantity FROM daily_report_line WHERE report_id=? ORDER BY id", id)) lines[l["work_item_id"].ToString()] = l["quantity"];
            s["lines"] = lines;
            return s;
        }

        public static Row GetReport(long id)
        {
            var r = Db.Query("SELECT * FROM daily_report WHERE id=?", id)[0];
            return new Row { { "id", r["id"] }, { "date", r["report_date"] }, { "contractor_id", r["contractor_id"] }, { "headcount", r["headcount"] },
                { "transport", r["transport_count"] }, { "notes", r["notes"] }, { "problems", r["problems"] },
                { "lines", Db.Query("SELECT work_item_id, quantity FROM daily_report_line WHERE report_id=? ORDER BY id", id).ToDictionary(l => L(l["work_item_id"]), l => D(l["quantity"])) } };
        }

        /// <summary>save_report: date, contractor_id, headcount, transport, notes, problems, lines {work_item_id: qty}.</summary>
        public static long SaveReport(string date, long? contractorId, object headcount, object transport, string notes, string problems, Dictionary<long, object> lines, long? reportId)
        {
            // values keep the caller's type (long from a typed integer, double from the DB or a spin box) so the audit JSON matches Python
            if (date == null) throw new ArgumentException("تاریخ گزارش الزامی است");
            if (contractorId == null) throw new ArgumentException("پیمانکار را انتخاب کنید");
            if (D(headcount) < 0 || D(transport) < 0) throw new ArgumentException("تعداد نمی‌تواند منفی باشد");
            if (lines.Values.Any(q => D(q) < 0)) throw new ArgumentException("مقدار منفی مجاز نیست");
            if (Db.Scalar("SELECT id FROM daily_report WHERE report_date=? AND contractor_id=? AND id != ?", date, contractorId, reportId ?? 0) != null)
                throw new ArgumentException("برای این پیمانکار در این تاریخ قبلاً گزارش ثبت شده؛ همان را ویرایش کنید");
            Row old = reportId.HasValue ? Snapshot(reportId.Value) : null;
            long id;
            if (reportId.HasValue)
            {
                id = reportId.Value;
                Db.Exec("UPDATE daily_report SET report_date=?, contractor_id=?, headcount=?, transport_count=?, notes=?, problems=? WHERE id=?",
                        date, contractorId, headcount, transport, notes, problems, id);
            }
            else
            {
                Db.Exec("INSERT INTO daily_report(report_date, contractor_id, headcount, transport_count, problems, notes, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?)",
                        date, contractorId, headcount, transport, problems, notes, Now, Now);
                id = L(Db.Scalar("SELECT last_insert_rowid()"));
            }
            var have = Db.Query("SELECT id, work_item_id FROM daily_report_line WHERE report_id=?", id).ToDictionary(l => L(l["work_item_id"]), l => L(l["id"]));
            foreach (var kv in lines)
            {
                if (D(kv.Value) != 0)
                {
                    if (have.ContainsKey(kv.Key)) Db.Exec("UPDATE daily_report_line SET quantity=? WHERE id=?", kv.Value, have[kv.Key]);
                    else Db.Exec("INSERT INTO daily_report_line(report_id, work_item_id, quantity) VALUES(?,?,?)", id, kv.Key, kv.Value);
                }
                else if (have.ContainsKey(kv.Key)) Db.Exec("DELETE FROM daily_report_line WHERE id=?", have[kv.Key]);
            }
            var nw = Snapshot(id);
            nw["headcount"] = headcount; nw["transport_count"] = transport;
            var nl = (Row)nw["lines"];
            foreach (var kv in lines) if (D(kv.Value) != 0) nl[kv.Key.ToString()] = kv.Value;
            // onupdate fires only when a report column really changed (line edits don't touch the report row)
            if (old != null && old.Keys.Any(k => k != "lines" && !Same(old[k], nw[k]))) {
                Db.Exec("UPDATE daily_report SET updated_at=? WHERE id=?", Now, id);
                nw["updated_at"] = Snapshot(id)["updated_at"];
            }
            AuditDiff(old != null ? "update" : "create", "production", "DailyReport", id, old, old != null ? nw : null, "گزارش روزانه " + date);
            return id;
        }

        public static void DeleteReport(long id)
        {
            var old = Snapshot(id);
            Db.Exec("DELETE FROM daily_report_line WHERE report_id=?", id);
            Db.Exec("DELETE FROM daily_report WHERE id=?", id);
            AuditDiff("delete", "production", "DailyReport", id, old, null, "حذف گزارش روزانه " + old["report_date"]);
        }

        /// <summary>ProductionPage: every day of the month, the report when there is one (contractor_sheet rows).</summary>
        public static object ProductionMonth(int y, int m)
        {
            var mr = Money.MonthRange(y, m);
            var outd = new Row();
            foreach (var kind in new[] { "basket", "concrete" })
            {
                var have = Money.ContractorSheet(mr[0], mr[1], kind).GroupBy(r => (string)r["date"]).ToDictionary(g => g.Key, g => g.First());
                var cid = Db.Query("SELECT id, workshop_label FROM contractor WHERE active = 1 ORDER BY id")
                    .Where(c => ((c["workshop_label"] as string) ?? "").Trim() == (kind == "basket" ? "سبد باف" : "بتن ریز")).Select(c => c["id"]).FirstOrDefault();
                var days = new List<Row>();
                for (var d = DateTime.Parse(mr[0]); d <= DateTime.Parse(mr[1]); d = d.AddDays(1))
                {
                    var iso = d.ToString("yyyy-MM-dd");
                    Row r;
                    if (!have.TryGetValue(iso, out r)) r = new Row { { "id", null }, { "date", iso }, { "contractor_id", cid } };
                    r["dateJ"] = Jalali.FromIso(iso);
                    days.Add(r);
                }
                outd[kind] = new Row { { "contractor_id", cid }, { "items", Money.KindItems(kind).Select(w => new Row { { "id", w.Id }, { "code", w.Code }, { "title", w.Title }, { "group", w.Group } }).ToList() }, { "rows", days } };
            }
            return outd;
        }

        // ---------------------------------------------------------------- piecework
        public static void SavePiecework(string workDate, long employeeId, Dictionary<long, object> q, string notes)
        {
            if (workDate == null || employeeId == 0) throw new ArgumentException("تاریخ و پرسنل الزامی است");
            if (q.Values.Any(v => D(v) < 0)) throw new ArgumentException("مقدار منفی مجاز نیست");
            var have = Db.Query("SELECT id, work_item_id, quantity FROM piecework_entry WHERE work_date=? AND employee_id=?", workDate, employeeId).ToDictionary(r => L(r["work_item_id"]));
            foreach (var kv in q)
            {
                Row h;
                if (have.TryGetValue(kv.Key, out h))
                {
                    if (D(kv.Value) != 0) Db.Exec("UPDATE piecework_entry SET quantity=?, notes=?, updated_at=? WHERE id=?", kv.Value, notes, Now, h["id"]);
                    else Db.Exec("DELETE FROM piecework_entry WHERE id=?", h["id"]);
                    AuditDiff("update", "piecework", "PieceworkEntry", L(h["id"]), new Row { { "quantity", h["quantity"] } }, new Row { { "quantity", kv.Value } }, null);
                }
                else if (D(kv.Value) != 0)
                {
                    Db.Exec("INSERT INTO piecework_entry(work_date, employee_id, work_item_id, quantity, notes, created_at, updated_at) VALUES(?,?,?,?,?,?,?)",
                            workDate, employeeId, kv.Key, kv.Value, notes, Now, Now);
                    Api.AddAudit("create", "piecework", "PieceworkEntry", L(Db.Scalar("SELECT last_insert_rowid()")), null, null, null, "تولید پرسنل " + workDate);
                }
            }
        }

        // ---------------------------------------------------------------- attendance
        public static Row AttendanceMonth(int y, int m, long? contractorId)
        {
            var mr = Money.MonthRange(y, m);
            var emps = Db.Query("SELECT id, first_name, last_name, national_id, job_title, contractor_id, active FROM employee WHERE (?1 IS NULL OR contractor_id = ?1) ORDER BY last_name", contractorId);
            var marks = new Dictionary<long, Row>();
            var lunch = new Dictionary<long, List<string>>();
            foreach (var a in Db.Query("SELECT employee_id, work_date, status, lunch FROM attendance WHERE work_date BETWEEN ? AND ? ORDER BY work_date, id", mr[0], mr[1]))
            {
                long e = L(a["employee_id"]);
                if (!marks.ContainsKey(e)) { marks[e] = new Row(); lunch[e] = new List<string>(); }
                marks[e][(string)a["work_date"]] = a["status"];
                if (L(a["lunch"]) != 0) lunch[e].Add((string)a["work_date"]);
            }
            var days = new List<Row>();
            for (var d = DateTime.Parse(mr[0]); d <= DateTime.Parse(mr[1]); d = d.AddDays(1))
                days.Add(new Row { { "iso", d.ToString("yyyy-MM-dd") }, { "wd", ((int)d.DayOfWeek + 1) % 7 } });
            var rows = emps.Where(e => L(e["active"]) != 0 || marks.ContainsKey(L(e["id"]))).Select(e => new Row {
                { "id", e["id"] }, { "name", (e["first_name"] + " " + e["last_name"]).Trim() }, { "national_id", e["national_id"] }, { "job", e["job_title"] },
                { "contractor_id", e["contractor_id"] }, { "marks", marks.ContainsKey(L(e["id"])) ? marks[L(e["id"])] : new Row() },
                { "lunch", lunch.ContainsKey(L(e["id"])) ? lunch[L(e["id"])] : new List<string>() } }).ToList();
            return new Row { { "days", days }, { "rows", rows } };
        }

        public static void SetAttendance(long employeeId, string date, string status)
        {
            if (status == "absent") status = null;  // two states only: a day without a «present» row is absent (1.9.5)
            if (status != null && status != "present") throw new ArgumentException("وضعیت حضور نامعتبر است");
            var a = Db.Query("SELECT id, status FROM attendance WHERE employee_id=? AND work_date=?", employeeId, date).FirstOrDefault();
            var old = a == null ? null : (string)a["status"];
            if (old == status) return;
            var cidv = Db.Scalar("SELECT contractor_id FROM employee WHERE id=?", employeeId);
            long? cid = cidv == null ? (long?)null : L(cidv);
            long? before = cid.HasValue ? PresentCount(date, cid.Value) : (long?)null;
            long id;
            if (a != null && status == null) { id = L(a["id"]); Db.Exec("DELETE FROM attendance WHERE id=?", id); }
            else if (a != null) { id = L(a["id"]); Db.Exec("UPDATE attendance SET status=?, updated_at=? WHERE id=?", status, Now, id); }
            else
            {
                Db.Exec("INSERT INTO attendance(work_date, employee_id, status, notes, lunch, created_at, updated_at) VALUES(?,?,?,NULL,0,?,?)", date, employeeId, status, Now, Now);
                id = L(Db.Scalar("SELECT last_insert_rowid()"));
            }
            AuditDiff("update", "attendance", "Attendance", id, new Row { { "status", old } }, new Row { { "status", status } }, "حضور " + date);
            if (cid.HasValue) SyncHeadcount(date, cid.Value, before);
        }

        // ---------------------------------------------------------------- headcount from attendance (1.9.10)
        // تولید پیمانکار «تعداد نفر» = the contractor's people marked present that day (employee.contractor_id = report contractor).
        // A number typed by hand wins: the report follows attendance only while its headcount is empty or still equals the old count.

        public static long PresentCount(string date, long contractorId)
        {
            return L(Db.Scalar("SELECT COUNT(a.id) FROM attendance a JOIN employee e ON e.id = a.employee_id WHERE a.work_date=? AND a.status='present' AND e.contractor_id=?", date, contractorId));
        }

        /// <summary>Present count per "date|contractor_id" for the production contractors in a date range.</summary>
        public static Dictionary<string, long> PresentCounts(string start, string end)
        {
            return Db.Query("SELECT a.work_date AS d, e.contractor_id AS c, COUNT(a.id) AS n FROM attendance a JOIN employee e ON e.id = a.employee_id " +
                            "WHERE a.work_date BETWEEN ? AND ? AND a.status='present' AND e.contractor_id IS NOT NULL GROUP BY a.work_date, e.contractor_id", start, end)
                .ToDictionary(r => (string)r["d"] + "|" + L(r["c"]), r => L(r["n"]));
        }

        /// <summary>After attendance changed: bring each touched day's headcount to the new count (before = counts taken before the change).</summary>
        public static int SyncHeadcounts(Dictionary<string, long> before, Dictionary<string, long> after)
        {
            int n = 0;
            foreach (var k in before.Keys.Union(after.Keys).ToList())
            {
                long b, a;
                before.TryGetValue(k, out b); after.TryGetValue(k, out a);
                if (a == b) continue;
                var p = k.Split('|');
                if (SyncHeadcount(p[0], long.Parse(p[1]), b)) n++;
            }
            return n;
        }

        /// <summary>Set the day's «تعداد نفر» from attendance. before = the count the report may still hold from an earlier sync
        /// (null: fill only an empty headcount). Creates the day's report when there is none. Returns true when something was written.</summary>
        public static bool SyncHeadcount(string date, long contractorId, long? before)
        {
            var kind = Api.KindOf(Db.Scalar("SELECT workshop_label FROM contractor WHERE id=?", contractorId));
            if (kind == null) return false;  // only the سبد باف / بتن ریز contractors have a production sheet
            long now = PresentCount(date, contractorId);
            var r = Db.Query("SELECT id, headcount, transport_count FROM daily_report WHERE report_date=? AND contractor_id=?", date, contractorId).FirstOrDefault();
            long cur = r == null ? 0 : L(r["headcount"]);
            if (cur == now) return false;
            if (cur != 0 && (before == null || cur != before.Value)) return false;  // typed by hand: keep it
            if (r == null && now == 0) return false;
            Row rep; Dictionary<long, object> lines; long? id = null;
            if (r != null)
            {
                id = L(r["id"]);
                rep = GetReport(id.Value);
                lines = ((Dictionary<long, double>)rep["lines"]).ToDictionary(kv => kv.Key, kv => (object)kv.Value);
            }
            else { rep = new Row { { "transport", null }, { "notes", null }, { "problems", null } }; lines = new Dictionary<long, object>(); }
            object transport = rep["transport"];
            if (kind == "basket" && (L(transport) == 0 || L(transport) == ServicesFor(cur)))  // services follow the headcount unless typed by hand
                transport = ServicesFor(now) == 0 ? null : (object)ServicesFor(now);
            SaveReport(date, contractorId, now == 0 ? null : (object)now, transport, (string)rep["notes"], (string)rep["problems"], lines, id);
            return true;
        }

        /// <summary>«تعداد نفر از حضور غیاب» on the production page: fill every empty headcount of the month from attendance.</summary>
        public static int FillHeadcounts(int y, int m)
        {
            var mr = Money.MonthRange(y, m);
            var cids = Db.Query("SELECT id, workshop_label FROM contractor ORDER BY id").Where(c => Api.KindOf(c["workshop_label"]) != null).Select(c => L(c["id"])).ToList();
            int n = 0;
            foreach (var kv in PresentCounts(mr[0], mr[1]))
            {
                var p = kv.Key.Split('|');
                if (cids.Contains(long.Parse(p[1])) && SyncHeadcount(p[0], long.Parse(p[1]), null)) n++;
            }
            return n;
        }

        public static void SetLunch(long employeeId, string date, bool on)
        {
            var a = Db.Query("SELECT id, lunch FROM attendance WHERE employee_id=? AND work_date=?", employeeId, date).FirstOrDefault();
            if (a == null) throw new ArgumentException("برای این روز حضور ثبت نشده است");
            bool cur = L(a["lunch"]) != 0;
            if (cur == on) return;
            AuditDiff("update", "attendance", "Attendance", L(a["id"]), new Row { { "lunch", cur } }, new Row { { "lunch", on } }, "ناهار " + date);
            Db.Exec("UPDATE attendance SET lunch=?, updated_at=? WHERE id=?", on, Now, a["id"]);
        }

        // ---------------------------------------------------------------- project control (project_service)
        static readonly string[][] WorkRows = {
            new[] { "basket_p1_12", "بافت کیج پارت 1 - 12 متری" }, new[] { "basket_p1_15", "بافت کیج پارت 1 - 15 متری" },
            new[] { "basket_p2_12", "بافت کیج پارت 2 - 12 متری" }, new[] { "basket_p2_15", "بافت کیج پارت 2 - 15 متری" },
            new[] { "pour_p1_12", "بتن ریزی پارت 1 - 12 متری" }, new[] { "pour_p1_15", "بتن ریزی پارت 1 - 15 متری" },
            new[] { "pour_p2_12", "بتن ریزی پارت 2 - 12 متری" }, new[] { "pour_p2_15", "بتن ریزی پارت 2 - 15 متری" } };
        static readonly object[][] StaffRows = {
            new object[] { "آرماتور بند", "basket", null }, new object[] { "قالب بند و بتن ریز", "concrete", null },
            new object[] { "جوشکار", null, new[] { "جوشکار" } }, new object[] { "خاموت زن", null, new[] { "خاموت" } }, new object[] { "فورمن", null, new[] { "فورمن" } },
            new object[] { "بویلر من", null, new[] { "بویلر" } }, new object[] { "برش کار", null, new[] { "برش" } },
            new object[] { "اداری و مالی", null, new[] { "اداری", "مالی", "منشی" } }, new object[] { "مدیریت", null, new[] { "مدیریت", "سرپرست" } },
            new object[] { "ایمنی", null, new[] { "ایمنی", "ايمني" } } };

        public static Row PlanSettings()
        {
            Func<string, object, object> g = (k, d) => Db.Scalar("SELECT 1 FROM app_setting WHERE key=?", k) != null ? Api.Setting(k) : d;
            return new Row { { "plan_daily_target", g("plan_daily_target", 40L) }, { "plan_baseline", g("plan_baseline", -576L) }, { "plan_baseline_date", g("plan_baseline_date", "2026-09-23") } };
        }

        static double[] PlanDeviation(string day)
        {
            var p = PlanSettings();
            double target = Convert.ToDouble(p["plan_daily_target"]), bse = Convert.ToDouble(p["plan_baseline"]);
            var days = Db.Query(@"SELECT r.report_date AS d, SUM(l.quantity) AS q FROM daily_report r JOIN daily_report_line l ON l.report_id = r.id
                    JOIN work_item w ON w.id = l.work_item_id WHERE w.""group"" = 'concrete' AND r.report_date BETWEEN ? AND ? GROUP BY r.report_date",
                    (string)p["plan_baseline_date"], day).ToDictionary(r => (string)r["d"], r => D(r["q"]));
            double today = days.ContainsKey(day) ? days[day] : 0;
            double overall = bse + days.Values.Where(q => q != 0).Sum(q => q - target);
            return new[] { today != 0 ? today - target : 0, overall };
        }

        static List<Row> MachinesOn(string day)
        {
            var saved = new Dictionary<long, long>();
            foreach (var pd in Db.Query("SELECT machines FROM project_day WHERE day <= ? AND machines IS NOT NULL ORDER BY day", day))
                foreach (var kv in (Dictionary<string, object>)Api.Json.DeserializeObject((string)pd["machines"])) saved[long.Parse(kv.Key)] = Convert.ToInt64(kv.Value);
            return Db.Query("SELECT * FROM machine WHERE active = 1 ORDER BY sort, id").Select(m =>
            {
                long act = saved.ContainsKey(L(m["id"])) ? saved[L(m["id"])] : L(m["default_active"]);
                return new Row { { "id", m["id"] }, { "name", m["name"] }, { "unit", m["unit"] }, { "kind", m["kind"] }, { "total", m["total"] }, { "active", act },
                                 { "ready", (string)m["kind"] == "equipment" ? (object)Math.Max(L(m["total"]) - act, 0) : null } };
            }).ToList();
        }

        public static Row DayReport(string day)
        {
            var codes = WorkRows.Select(w => "'" + w[0] + "'");
            Func<string, Dictionary<string, double>> qty = op => Db.Query(@"SELECT w.code, SUM(l.quantity) AS q FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id
                    JOIN work_item w ON w.id = l.work_item_id WHERE r.report_date " + op + " ? AND w.code IN (" + string.Join(",", codes) + ") GROUP BY w.code", day)
                .ToDictionary(r => (string)r["code"], r => D(r["q"]));
            var before = qty("<"); var today = qty("=");
            var work = WorkRows.Select(w => new Row { { "label", w[1] }, { "before", before.ContainsKey(w[0]) ? before[w[0]] : 0 },
                { "today", today.ContainsKey(w[0]) ? today[w[0]] : 0 }, { "unit", "عدد" } }).ToList();
            foreach (var w in work) w["total"] = D(w["before"]) + D(w["today"]);
            for (int i = 0; i < 4; i++) work[i]["stock"] = D(work[i]["total"]) - D(work[i + 4]["total"]);
            var kinds = new Dictionary<string, long>();
            foreach (var c in Db.Query("SELECT id, workshop_label FROM contractor ORDER BY id"))
            {
                var lbl = ((c["workshop_label"] as string) ?? "").Trim();
                var k = lbl == "سبد باف" ? "basket" : lbl == "بتن ریز" ? "concrete" : null;
                if (k != null) kinds[k] = L(c["id"]);
            }
            var heads = Db.Query("SELECT contractor_id, headcount FROM daily_report WHERE report_date=?", day).ToDictionary(r => L(r["contractor_id"]), r => r["headcount"]);
            var emps = Db.Query("SELECT id, contractor_id, job_title FROM employee WHERE active = 1");
            var present = new HashSet<long>(Db.Query("SELECT employee_id FROM attendance WHERE work_date=? AND status='present'", day).Select(r => L(r["employee_id"])));
            var staff = new List<Row>();
            foreach (var sr in StaffRows)
            {
                if (sr[1] != null)
                {
                    long pres = kinds.ContainsKey((string)sr[1]) && heads.ContainsKey(kinds[(string)sr[1]]) ? L(heads[kinds[(string)sr[1]]]) : 0;
                    staff.Add(new Row { { "role", sr[0] }, { "total", pres }, { "present", pres } });
                }
                else
                {
                    var who = emps.Where(e => !(e["contractor_id"] != null && kinds.Values.Contains(L(e["contractor_id"]))) && ((string[])sr[2]).Any(w => ((e["job_title"] as string) ?? "").Contains(w))).ToList();
                    staff.Add(new Row { { "role", sr[0] }, { "total", (long)who.Count }, { "present", (long)who.Count(e => present.Contains(L(e["id"]))) } });
                }
            }
            var pd = Db.Query("SELECT problems FROM project_day WHERE day=?", day).FirstOrDefault();
            double pb = work.Skip(4).Sum(w => D(w["before"])), pt = work.Skip(4).Sum(w => D(w["today"]));
            var dev = PlanDeviation(day);
            return new Row { { "day", day }, { "dayJ", Jalali.FromIso(day) }, { "work", work }, { "staff", staff }, { "machines", MachinesOn(day) },
                { "staff_total", staff.Sum(r => L(r["total"])) }, { "staff_present", staff.Sum(r => L(r["present"])) },
                { "pours_before", pb }, { "pours_today", pt }, { "pours_total", pb + pt }, { "dev_today", dev[0] }, { "dev_all", dev[1] },
                { "worked", pt != 0 }, { "problems", pd == null ? null : pd["problems"] }, { "plan", PlanSettings() },
                { "baseJ", Jalali.FromIso((string)PlanSettings()["plan_baseline_date"]) } };
        }

        public static void SaveDay(string day, string problems, long? machineId, long? active)
        {
            if (active < 0) throw new ArgumentException("تعداد نمی‌تواند منفی باشد");
            var pd = Db.Query("SELECT * FROM project_day WHERE day=?", day).FirstOrDefault();
            if (pd == null)
            {
                Db.Exec("INSERT INTO project_day(day, problems, machines, created_at, updated_at) VALUES(?,NULL,NULL,?,?)", day, Now, Now);
                pd = new Row { { "problems", null }, { "machines", null } };
            }
            var old = new Row { { "problems", pd["problems"] }, { "machines", pd["machines"] } };
            string p = (string)pd["problems"], m = (string)pd["machines"];
            if (machineId == null) p = string.IsNullOrWhiteSpace(problems) ? null : problems.Trim();
            else
            {
                var md = m == null ? new Dictionary<string, object>() : (Dictionary<string, object>)Api.Json.DeserializeObject(m);
                md[machineId.ToString()] = active;
                m = "{" + string.Join(", ", md.Select(kv => "\"" + kv.Key + "\": " + (kv.Value == null ? "null" : Convert.ToInt64(kv.Value).ToString()))) + "}";  // json.dumps format
            }
            Db.Exec("UPDATE project_day SET problems=?, machines=?, updated_at=? WHERE day=?", p, m, Now, day);
            AuditDiff("update", "project", "ProjectDay", null, old, new Row { { "problems", p }, { "machines", m } }, "گزارش روزانه کنترل پروژه " + day);
        }

        /// <summary>PDF header logo: stored in app_setting (base64), right side falls back to the built-in logo.</summary>
        public static string LogoDataUrl(string side)
        {
            return side == "right" ? "logo.jpg" : null;  // built-in logo on the right only; the picker buttons were removed
        }

        public static void SetLogo(string side, byte[] data)
        {
            if (data != null && data.Length > 2000000) throw new ArgumentException("تصویر لوگو بزرگ‌تر از ۲ مگابایت است");
            var key = "project_logo_" + side;
            var old = Api.Setting(key);
            var nw = data == null ? null : Convert.ToBase64String(data);
            if (Equals(old, nw)) return;
            Db.Exec("INSERT INTO app_setting(key, value) VALUES(?, ?) ON CONFLICT(key) DO UPDATE SET value=excluded.value", key, Ser(nw));
            Api.AddAudit("update", "settings", null, null, Ser(new Row { { key, old } }), Ser(new Row { { key, nw } }), null, "تنظیم " + key);
        }
    }
}
