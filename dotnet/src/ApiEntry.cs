// Step 3 routes: تولید پیمانکاری، تولید پرسنل، حضور و غیاب، فرم آمار روزانه، کنترل پروژه.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        /// <summary>production._parse_num: Persian/English digits, separators allowed, empty = 0; int when whole.</summary>
        public static object ParseNum(string text)
        {
            var t = Jalali.En((text ?? "").Trim()).Replace(",", "").Replace("٬", "");
            double v = 0;
            if (t != "" && !double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) throw new ArgumentException("فقط عدد وارد کنید");
            if (v < 0) throw new ArgumentException("مقدار منفی مجاز نیست");
            return v == Math.Floor(v) && Math.Abs(v) < 1e15 ? (object)(long)v : v;
        }
        static bool Truthy(object v) { return v != null && !(v is string && (string)v == "") && Money.D(v is string ? 1 : v) != 0; }
        static string Iso(Dictionary<string, object> a, string k) { var s = S(a, k); return s == null ? null : s.Contains("-") ? s : Jalali.ToIso(s); }
        static Dictionary<string, object> Obj(object v) { return v as Dictionary<string, object> ?? new Dictionary<string, object>(); }

        // ------------------------------------------------ تولید پیمانکاری
        static object ProductionMonthRoute(Dictionary<string, object> a)
        {
            var ym = Ym(a, "month");
            return Entry.ProductionMonth(ym[0], ym[1]);
        }

        /// <summary>«تعداد نفر از حضور غیاب»: empty headcounts of the month ← people present (1.9.10).</summary>
        static object ProductionFillHeadcount(Dictionary<string, object> a)
        {
            var ym = Ym(a, "month");
            return Entry.FillHeadcounts(ym[0], ym[1]);
        }

        /// <summary>New report dialog: people of the contractor present on the date (Shamsi or ISO).</summary>
        static object PresentCountRoute(Dictionary<string, object> a)
        {
            var cid = N(a, "contractor_id");
            string date;
            try { date = Iso(a, "date"); } catch (Exception) { return 0L; }
            return cid == null || date == null ? 0L : Entry.PresentCount(date, cid.Value);
        }

        /// <summary>ProductionPage.save_cell: one typed cell → the day's report (created on first entry).</summary>
        static object ReportCell(Dictionary<string, object> a)
        {
            var kind = S(a, "kind");
            var cid = N(a, "contractor_id");
            if (cid == null) throw new ArgumentException("پیمانکار این بخش تعریف نشده");
            var id = N(a, "id");
            string key = S(a, "key"), text = S(a, "text") ?? "", date = Iso(a, "date");  // the entry row sends Shamsi, cell edits ISO
            Row rep;
            Dictionary<long, object> lines;
            if (id != null)
            {
                rep = Entry.GetReport(id.Value);
                lines = ((Dictionary<long, double>)rep["lines"]).ToDictionary(kv => kv.Key, kv => (object)kv.Value);
            }
            else { rep = new Row { { "date", date }, { "contractor_id", cid } }; lines = new Dictionary<long, object>(); }
            object val = key == "notes" ? (text.Trim() == "" ? null : text.Trim()) : ParseNum(text);
            if (!Truthy(val) && id == null) return new Row();
            var outr = new Row { { key, Truthy(val) ? val : null } };
            if (key.StartsWith("q_"))
            {
                var code = key.Substring(2);
                lines[Money.Items().Values.First(w => w.Code == code).Id] = val;
            }
            else rep[key] = val;
            if (key == "headcount" && kind == "basket")
            {
                long sv = (long)Math.Ceiling(Money.D(val) / 5.0);  // services_for: -(-n // 5)
                rep["transport"] = sv == 0 ? null : (object)sv;
                outr["transport"] = rep["transport"];
            }
            outr["id"] = Entry.SaveReport((string)rep["date"], Money.L(rep["contractor_id"]), Get(rep, "headcount"), Get(rep, "transport"),
                                          (string)Get(rep, "notes"), (string)Get(rep, "problems"), lines, id);
            return outr;
        }
        static object Get(Row r, string k) { object v; return r.TryGetValue(k, out v) ? v : null; }

        static object ReportForm(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            Row rep = null;
            if (id != null)
            {
                rep = Entry.GetReport(id.Value);
                rep["dateJ"] = Jalali.FromIso(rep["date"]);
                rep["lines"] = ((Dictionary<long, double>)rep["lines"]).ToDictionary(kv => kv.Key.ToString(), kv => (object)kv.Value);
            }
            var cs = Db.Query("SELECT id, name, workshop_label FROM contractor WHERE active = 1 ORDER BY id")
                .Select(c => new Row { { "id", c["id"] }, { "name", c["name"] }, { "label", c["workshop_label"] }, { "kind", KindOf(c["workshop_label"]) } })
                .Where(c => c["kind"] != null).ToList();
            var items = new Row();
            foreach (var k in new[] { "basket", "concrete" })
                items[k] = Money.Items().Values.Where(w => w.Active && !w.PerPerson && Entry.DailyGroups[k].Contains(w.Group)).OrderBy(w => w.Sort)
                    .Select(w => new Row { { "id", w.Id }, { "title", w.Title }, { "group", w.Group }, { "unit", w.Unit } }).ToList();
            return new Row { { "report", rep }, { "contractors", cs }, { "items", items } };
        }
        public static string KindOf(object label)
        {
            var l = ((label as string) ?? "").Trim();
            return l == "سبد باف" ? "basket" : l == "بتن ریز" ? "concrete" : null;
        }

        /// <summary>ReportDialog.save: spin boxes give floats, headcount an int.</summary>
        static object ReportSave(Dictionary<string, object> a)
        {
            var lines = Obj(a["lines"]).ToDictionary(kv => long.Parse(kv.Key), kv => (object)Money.D(kv.Value));
            var notes = (S(a, "notes") ?? "").Trim(); var problems = (S(a, "problems") ?? "").Trim();
            string date;
            try { date = Iso(a, "date"); } catch (ArgumentException) { throw; }
            return Entry.SaveReport(date, N(a, "contractor_id"), N(a, "headcount") ?? 0, N(a, "transport"),
                                    notes == "" ? null : notes, problems == "" ? null : problems, lines, N(a, "id"));
        }

        /// <summary>«حذف» on تولید پیمانکاری: the day's report and its lines (1.9.30).</summary>
        static object ReportDelete(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            if (id == null) throw new ArgumentException("برای این روز گزارشی ثبت نشده");
            InTx(() => Entry.DeleteReport(id.Value));
            return true;
        }

        /// <summary>Several writes as one: all or nothing (route = one undo step anyway).</summary>
        static void InTx(Action f)
        {
            Db.Exec("BEGIN");
            try { f(); Db.Exec("COMMIT"); }
            catch { Db.Exec("ROLLBACK"); throw; }
        }

        // ------------------------------------------------ تولید پرسنل
        static object PieceMonth(Dictionary<string, object> a)
        {
            var ym = Ym(a, "month");
            var mr = Money.MonthRange(ym[0], ym[1]);
            var sheets = Money.PersonnelSheets(mr[0], mr[1]);
            var outd = new List<Row>();
            foreach (var g in Money.PersonSheets)
                outd.Add(new Row { { "title", g[0] }, { "group", g[1] }, { "rows", J(sheets[g[0]], "date") },
                    { "items", Money.SheetItems(g[1]).Select(w => new Row { { "id", w.Id }, { "code", w.Code }, { "title", w.Title }, { "group", w.Group } }).ToList() } });
            outd.Add(new Row { { "title", "کل" }, { "group", null }, { "rows", sheets["کل"] } });
            return outd;
        }

        /// <summary>PieceworkPage.save_cell.</summary>
        static object PieceCell(Dictionary<string, object> a)
        {
            string key = S(a, "key"), text = S(a, "text") ?? "", date = Iso(a, "date");
            long emp = N(a, "employee_id").Value;
            var ids = Money.Items().Values.ToDictionary(w => w.Code, w => w.Id);
            if (key == "notes")
            {
                var q = Obj(a["q"]).Where(kv => Truthy(kv.Value)).ToDictionary(kv => ids[kv.Key.Substring(2)], kv => Money.D(kv.Value));
                if (q.Count == 0) throw new ArgumentException("اول عدد کار را وارد کنید، بعد توضیحات");
                var n = text.Trim() == "" ? null : text.Trim();
                Entry.SavePiecework(date, emp, q.ToDictionary(kv => kv.Key, kv => (object)kv.Value), n);
                return new Row { { "notes", n } };
            }
            var val = ParseNum(text);
            Entry.SavePiecework(date, emp, new Dictionary<long, object> { { ids[key.Substring(2)], val } }, S(a, "notes"));
            return new Row { { key, Truthy(val) ? val : null } };
        }

        /// <summary>«تکی» or «روز مزد» on/off for one person, day and task (sheet group): all his rows of that task that day.
        /// The two are independent (user 2026-12-11: روز مزد adds the day wage on top of the piece money).</summary>
        static object PieceFlag(Dictionary<string, object> a)
        {
            var date = Iso(a, "date");
            var emp = N(a, "employee_id").Value;
            var group = S(a, "group");
            var sheet = Money.PersonSheets.FirstOrDefault(g => g[1] == group);
            if (sheet == null) throw new ArgumentException("برگه نامعتبر");
            if (S(a, "flag") == "crew") return PieceCrew(date, emp, group, sheet[0], S(a, "on"));
            bool wage = S(a, "flag") == "day_wage", on = !string.IsNullOrEmpty(S(a, "on"));
            Db.Exec("UPDATE piecework_entry SET " + (wage ? "day_wage" : "solo") + "=?" +
                    ", updated_at=? WHERE work_date=? AND employee_id=? AND work_item_id IN (SELECT id FROM work_item WHERE \"group\"=?)",
                    on ? 1 : 0, Entry.Now, date, emp, group);
            AddAudit("update", "piecework", "PieceworkEntry", null, null, null, null,
                     sheet[0] + " " + Jalali.FromIso(date) + " – " + Db.Scalar("SELECT first_name || ' ' || last_name FROM employee WHERE id=?", emp) +
                     ": " + (wage ? "روز مزد " : "تکی ") + (on ? "روشن" : "خاموش"));
            return on;
        }

        /// <summary>«گروه» on برش (1.9.35): same number = cut together that day and share only their own bundles; empty = the day's main crew.</summary>
        static object PieceCrew(string date, long emp, string group, string title, string text)
        {
            if (group != "rebar_cut") throw new ArgumentException("گروه فقط برای برش است");
            var v = ParseNum(text);
            if (v is double) throw new ArgumentException("شماره گروه باید عدد صحیح باشد");
            long n = Money.L(v);
            Db.Exec("UPDATE piecework_entry SET crew=?, updated_at=? WHERE work_date=? AND employee_id=? AND work_item_id IN (SELECT id FROM work_item WHERE \"group\"=?)",
                    n > 0 ? (object)n : null, Entry.Now, date, emp, group);
            AddAudit("update", "piecework", "PieceworkEntry", null, null, null, null,
                     title + " " + Jalali.FromIso(date) + " – " + Db.Scalar("SELECT first_name || ' ' || last_name FROM employee WHERE id=?", emp) +
                     ": گروه " + (n > 0 ? n.ToString() : "خالی"));
            return n > 0 ? (object)n : null;
        }

        /// <summary>«حذف ردیف» / «حذف روز» on تولید پرسنل: one person's (employee_id) or everyone's rows of one sheet (group) on a date (1.9.30).</summary>
        static object PieceDelete(Dictionary<string, object> a)
        {
            var date = Iso(a, "date");
            var rows = Db.Query("SELECT employee_id, work_item_id FROM piecework_entry WHERE work_date=?1 AND (?2 IS NULL OR employee_id=?2) " +
                                "AND work_item_id IN (SELECT id FROM work_item WHERE \"group\"=?3)", date, N(a, "employee_id"), S(a, "group"));
            var byEmp = rows.GroupBy(r => Money.L(r["employee_id"])).ToList();
            InTx(() => { foreach (var g in byEmp) Entry.SavePiecework(date, g.Key, g.ToDictionary(r => Money.L(r["work_item_id"]), r => (object)0L), null); });  // 0 = delete
            return byEmp.Count;
        }

        static object PieceForm(Dictionary<string, object> a)
        {
            var items = Money.Items().Values.Where(w => w.Active && w.PerPerson).OrderBy(w => w.Sort)
                .Select(w => new Row { { "id", w.Id }, { "title", w.Title }, { "group", w.Group }, { "unit", w.Unit } }).ToList();
            var values = new Row();
            var d = S(a, "date") == null ? null : Iso(a, "date");
            if (d != null && N(a, "employee_id") != null)
                foreach (var p in Db.Query("SELECT work_item_id, quantity FROM piecework_entry WHERE work_date=? AND employee_id=?", d, N(a, "employee_id")))
                    values[p["work_item_id"].ToString()] = p["quantity"];
            return new Row { { "items", items }, { "values", values } };
        }

        static object PieceSave(Dictionary<string, object> a)
        {
            var q = Obj(a["q"]).ToDictionary(kv => long.Parse(kv.Key), kv => (object)Money.D(kv.Value));
            var n = (S(a, "notes") ?? "").Trim();
            Entry.SavePiecework(Iso(a, "date"), N(a, "employee_id") ?? 0, q, n == "" ? null : n);
            return true;
        }

        // ------------------------------------------------ حضور و غیاب / فرم آمار روزانه
        static object AttendanceRoute(Dictionary<string, object> a)
        {
            var ym = Ym(a, "month");
            var r = Entry.AttendanceMonth(ym[0], ym[1], N(a, "contractor_id"));
            r["month"] = Ymd(ym);
            return r;
        }

        static object SetAttendanceRoute(Dictionary<string, object> a)
        {
            Entry.SetAttendance(N(a, "employee_id").Value, S(a, "date"), S(a, "status"));
            return true;
        }

        /// <summary>Clicking a day's header on حضور و غیاب: every «حاضر» of that day (of the chosen contractor) cleared (1.9.30).</summary>
        static object AttClear(Dictionary<string, object> a)
        {
            var date = Iso(a, "date");
            var emps = Db.Query("SELECT a.employee_id FROM attendance a JOIN employee e ON e.id = a.employee_id WHERE a.work_date=?1 AND (?2 IS NULL OR e.contractor_id=?2)",
                                date, N(a, "contractor_id")).Select(r => Money.L(r["employee_id"])).ToList();
            InTx(() => { foreach (var e in emps) Entry.SetAttendance(e, date, null); });
            return emps.Count;
        }

        static object SetLunchRoute(Dictionary<string, object> a)
        {
            Entry.SetLunch(N(a, "employee_id").Value, Iso(a, "date"), S(a, "on") == "True");
            return true;
        }

        /// <summary>utils/excel.export_attendance_grid: the layout the importer reads back.</summary>
        static object AttendanceXlsx(Dictionary<string, object> a)
        {
            var ym = Ym(a, "month");
            var title = S(a, "title");
            var path = MainForm.SaveAs(title + ".xlsx", "Excel (*.xlsx)|*.xlsx");
            if (path == null) return null;
            var r = Entry.AttendanceMonth(ym[0], ym[1], N(a, "contractor_id"));
            var days = ((List<Row>)r["days"]).Select(d => (string)d["iso"]).ToList();
            var rows = new List<List<Xlsx.Cell>>();
            var head = new List<Xlsx.Cell> { new Xlsx.Cell("ردیف", 2), new Xlsx.Cell("نام و نام خانوادگی", 2), new Xlsx.Cell("کد ملی", 2) };
            for (int i = 1; i <= days.Count; i++) head.Add(new Xlsx.Cell((long)i, 2));
            head.Add(new Xlsx.Cell("جمع حضور", 2));
            rows.Add(head);
            int n = 0;
            foreach (Row e in (List<Row>)r["rows"])
            {
                var marks = (Row)e["marks"];
                var today = DateTime.Today.ToString("yyyy-MM-dd");
                var cells = days.Select(d => marks.ContainsKey(d) ? 1L : string.CompareOrdinal(d, today) <= 0 ? (object)0L : null).ToList();  // future days blank
                var line = new List<Xlsx.Cell> { new Xlsx.Cell((long)++n, Xlsx.Body), new Xlsx.Cell(e["name"], Xlsx.Body), new Xlsx.Cell(e["national_id"], Xlsx.Text) };
                line.AddRange(cells.Select(c => new Xlsx.Cell(c, Xlsx.Body)));
                line.Add(new Xlsx.Cell((long)cells.Count(c => c is long && (long)c == 1), Xlsx.Bold));
                rows.Add(line);
            }
            var widths = new double[days.Count + 4];
            widths[0] = 8.43; widths[1] = 26; widths[2] = 14;
            for (int c = 3; c < widths.Length; c++) widths[c] = 4.5;
            widths[days.Count + 3] = 10;
            var parts = title.Split(' ');
            var sheet = parts.Length > 1 ? parts[parts.Length - 2] : title;
            try { Xlsx.Write(path, sheet, rows, widths, "D2"); }
            catch (System.IO.IOException e) { throw new ArgumentException("ذخیره نشد (فایل باز است؟): " + e.Message); }
            return path;
        }

        static object DailyForm(Dictionary<string, object> a)
        {
            var d = Iso(a, "date");
            int y, m, dd;
            Jalali.FromDate(DateTime.Parse(d), out y, out m, out dd);
            var r = Entry.AttendanceMonth(y, m, null);
            var cs = Db.Query("SELECT id, name, workshop_label FROM contractor ORDER BY id");  // label: a new workplace renames them
            return new Row { { "date", d }, { "dateJ", Jalali.FromIso(d) }, { "rows", r["rows"] },
                { "main", cs.Where(c => (string)c["name"] == "محمودیان" || (string)c["workshop_label"] == "محمودیان").Select(c => c["id"]).FirstOrDefault() },
                { "opt_in", cs.Where(c => (string)c["name"] == "خوشرو" || (string)c["workshop_label"] == "سبد باف").Select(c => c["id"]).ToList() } };
        }

        // ------------------------------------------------ کنترل پروژه
        static object ProjectDayRoute(Dictionary<string, object> a)
        {
            var r = Entry.DayReport(Iso(a, "date"));
            r["logo_right"] = Entry.LogoDataUrl("right");
            r["logo_left"] = Entry.LogoDataUrl("left");
            return r;
        }

        static object SaveDayRoute(Dictionary<string, object> a)
        {
            var d = Iso(a, "date");
            if (a.ContainsKey("machine_id"))
            {
                long v = (long)Money.D(ParseNum(S(a, "text")));  // int(_parse_num(text))
                Entry.SaveDay(d, null, N(a, "machine_id"), v);
                var m = Db.Query("SELECT total, kind FROM machine WHERE id=?", N(a, "machine_id"))[0];
                return new Row { { "active", v }, { "ready", (string)m["kind"] == "equipment" ? (object)Math.Max(Money.L(m["total"]) - v, 0) : null } };
            }
            Entry.SaveDay(d, S(a, "problems"), null, null);
            return true;
        }

        /// <summary>ProjectControlPage.export: days of the PDF (a month stops at today).</summary>
        static object ProjectDays(Dictionary<string, object> a)
        {
            var d = Iso(a, "date");
            var p = S(a, "problems") ?? "";
            var cur = Entry.DayReport(d)["problems"] as string ?? "";
            if (p.Trim() != cur) Entry.SaveDay(d, p, null, null);  // what is on screen is what gets printed
            var days = new List<string> { d };
            if (S(a, "month") == "True")
            {
                int y, m, dd;
                Jalali.FromDate(DateTime.Parse(d), out y, out m, out dd);
                var mr = Money.MonthRange(y, m);
                var end = string.CompareOrdinal(mr[1], DateTime.Today.ToString("yyyy-MM-dd")) < 0 ? mr[1] : DateTime.Today.ToString("yyyy-MM-dd");
                days.Clear();
                for (var x = DateTime.Parse(mr[0]); x <= DateTime.Parse(end); x = x.AddDays(1)) days.Add(x.ToString("yyyy-MM-dd"));
                if (days.Count == 0) days.Add(mr[0]);
            }
            return new Row { { "days", days.Select(x => Entry.DayReport(x)).ToList() },
                { "logo_right", Entry.LogoDataUrl("right") }, { "logo_left", Entry.LogoDataUrl("left") } };
        }

        static object DayStep(Dictionary<string, object> a)
        {
            return Jalali.FromIso(DateTime.Parse(Iso(a, "date")).AddDays(I(a, "n")).ToString("yyyy-MM-dd"));
        }

        static object PickLogo(Dictionary<string, object> a)
        {
            var side = S(a, "side");
            if (S(a, "remove") == "True") { Entry.SetLogo(side, null); return "removed"; }
            var f = MainForm.OpenFiles("تصویر (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp", false);
            if (f != null) { Entry.SetLogo(side, System.IO.File.ReadAllBytes(f[0])); return "saved"; }
            return Setting("project_logo_" + side) as string != null || side == "right" ? "ask" : "none";
        }
    }
}
