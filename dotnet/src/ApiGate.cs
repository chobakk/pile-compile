// گیت پاس (schema 0010): the workbook «گیت پاس.xlsx» as data.
// لیست اصلی = gp_pass (kind staff): person columns come from پرسنل by national ID (the sheet's XLOOKUPs into بانک اطلاعاتی شرکت),
// a value typed in gp_pass overrides it; expiry = تاریخ + مدت (روز), days left = expiry - today (columns Z, AC).
// توضیحات (V) = «طب کار : <latest expiry>» + «کلاس ایمنی : <latest class>» by national ID (columns AF..AL); not found = «رسید», as printed.
// مهمان = gp_pass kind guest: every column stored. A printed order (sheet گیت پاس / مهمان) is kept in gp_request with its rows.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        static readonly string[] GpPersonCols = { "first_name", "last_name", "id_no", "father", "b_day", "b_month", "b_year", "birth_place", "issue_place", "father_place", "mother_place", "unit", "role" };
        static readonly string[] GpPassCols = { "start_date", "days", "face_place", "coding", "tracking", "remark", "notes", "yellow", "white" };
        public const string GpMissing = "رسید";  // printed when no طب کار / کلاس ایمنی is on file (the old sheets show «رسید»)

        /// <summary>A Shamsi date written loosely (1405/7/19, ۱۴۰۵/۰۷/۱۹) → comparable key 14050719; 0 when unreadable.</summary>
        static int GpKey(object v)
        {
            var p = (Jalali.En(Convert.ToString(v) ?? "")).Split('/', '-');
            int y, m, d;
            return p.Length == 3 && int.TryParse(p[0], out y) && int.TryParse(p[1], out m) && int.TryParse(p[2], out d) && y > 1300 && m >= 1 && m <= 12 && d >= 1 && d <= 31 ? y * 10000 + m * 100 + d : 0;
        }
        static string GpCell(object v)  // a cell from the workbook: dates as Shamsi text, numbers without .0
        {
            if (v == null) return null;
            if (v is DateTime) return Jalali.FromIso(((DateTime)v).ToString("yyyy-MM-dd"));
            if (v is double || v is long) return Convert.ToDouble(v).ToString("0.##", Inv);
            return T(v);
        }

        /// <summary>latest date per national ID from gp_medical / gp_class.</summary>
        static Dictionary<string, string> GpLatest(string table, string col)
        {
            var d = new Dictionary<string, string>();
            foreach (var r in Db.Query("SELECT national_id, " + col + " AS v FROM " + table + " WHERE national_id IS NOT NULL AND " + col + " IS NOT NULL"))
            {
                var nid = Jalali.En((string)r["national_id"]).Trim(); string have;
                if (!d.TryGetValue(nid, out have) || GpKey(r["v"]) > GpKey(have)) d[nid] = (string)r["v"];
            }
            return d;
        }

        static List<Row> GpRows(string where, params object[] args)
        {
            var emps = Db.Query("SELECT * FROM employee").ToDictionary(e => (string)e["national_id"]);
            var med = GpLatest("gp_medical", "expiry"); var cls = GpLatest("gp_class", "class_date");
            var today = DateTime.Today;
            var outl = new List<Row>();
            foreach (var g in Db.Query("SELECT * FROM gp_pass " + where, args))
            {
                var nid = (string)g["national_id"];
                Row e; emps.TryGetValue(nid, out e);
                Dictionary<string, object> x = null;
                if (e != null && e["extra"] != null) try { x = (Dictionary<string, object>)Json.DeserializeObject((string)e["extra"]); } catch { }
                Func<string, object> ex = k => { object o; return x != null && x.TryGetValue(k, out o) ? (object)GpCell(o) : null; };
                string bd = null, bm = null, by = null;
                if (e != null && e["birth_date"] != null) { int y, m, d; Jalali.FromDate(DateTime.Parse((string)e["birth_date"]), out y, out m, out d); by = y.ToString(); bm = m.ToString("00"); bd = d.ToString("00"); }
                var live = e == null ? new Row() : new Row {
                    { "first_name", e["first_name"] }, { "last_name", e["last_name"] }, { "id_no", ex("ش ش") ?? nid }, { "father", e["father_name"] },
                    { "b_day", ex("روز") ?? bd }, { "b_month", ex("ماه") ?? bm }, { "b_year", ex("سال") ?? by }, { "birth_place", e["birth_place"] },
                    { "issue_place", ex("محل صدور") }, { "father_place", ex("محل تولد پدر") }, { "mother_place", ex("محل تولد مادر") },
                    { "unit", ex("واحد فعالیت") }, { "role", e["job_title"] } };
                var r = new Row { { "id", g["id"] }, { "kind", g["kind"] }, { "national_id", nid }, { "in_staff", e != null } };
                foreach (var c in GpPersonCols) { object lv; r[c] = g[c] ?? (live.TryGetValue(c, out lv) ? lv : null); }
                foreach (var c in GpPassCols) r[c] = g[c];
                r["yellow"] = Truthy(g["yellow"]); r["white"] = Truthy(g["white"]);
                r["name"] = (r["first_name"] + " " + r["last_name"]).Trim();
                string m2, c2;
                r["medical"] = med.TryGetValue(nid, out m2) ? m2 : null; r["klass"] = cls.TryGetValue(nid, out c2) ? c2 : null;
                r["v_text"] = (string)g["remark"] ?? "طب کار : " + (m2 ?? GpMissing) + "\nکلاس ایمنی : " + (c2 ?? GpMissing);
                var start = GpKey(g["start_date"]);
                if (start > 0 && g["days"] != null)
                {
                    var exp = Jalali.ToDate(start / 10000, start / 100 % 100, start % 100).AddDays(Convert.ToDouble(g["days"]));
                    int y, m, d; Jalali.FromDate(exp, out y, out m, out d);
                    r["expiry"] = string.Format("{0}/{1:00}/{2:00}", y, m, d);
                    r["left"] = (long)(exp - today).TotalDays;
                    Jalali.FromDate(exp.AddDays(-7), out y, out m, out d);  // print the new pass when the orange 7-day warning starts
                    r["print_on"] = string.Format("{0}/{1:00}/{2:00}", y, m, d);
                }
                outl.Add(r);
            }
            return outl;
        }

        static object GpList(Dictionary<string, object> a)
        {
            var rows = GpRows("WHERE kind=? ORDER BY id", S(a, "kind") ?? "staff");
            return rows;
        }

        /// <summary>«name – national ID» (from پرسنل) or a bare national ID.</summary>
        static string GpNid(string text)
        {
            var t = Jalali.En(T(text) ?? "");
            var digits = new string(t.Reverse().TakeWhile(ch => char.IsDigit(ch) || ch == ' ').Reverse().ToArray()).Trim();
            return digits.Length >= 8 ? digits : null;
        }

        /// <summary>New row (no id) or one cell (id + key + text). New staff row: person = «name – national ID»; new guest: national ID + names.</summary>
        static object GpSave(Dictionary<string, object> a)
        {
            var id = N(a, "id"); var now = Entry.Now;
            if (id == null)
            {
                var kind = S(a, "kind") == "guest" ? "guest" : "staff";
                var nid = GpNid(S(a, "person")) ?? GpNid(S(a, "national_id"));
                if (nid == null) throw new ArgumentException(kind == "staff" ? "نفر را از فهرست پرسنل انتخاب کنید (نام – کد ملی)" : "کد ملی مهمان را بنویسید");
                if (Db.Scalar("SELECT id FROM gp_pass WHERE kind=? AND national_id=?", kind, nid) != null) throw new ArgumentException("این نفر در فهرست هست؛ همان ردیف را ویرایش کنید");
                var emp = Db.Scalar("SELECT id FROM employee WHERE national_id=?", nid);
                if (kind == "staff" && emp == null) throw new ArgumentException("کد ملی " + nid + " در پرسنل نیست؛ اول در «پرسنل» ثبتش کنید یا در «مهمان» بنویسید");
                var cols = new List<string> { "kind", "national_id", "employee_id", "created_at", "updated_at" };
                var vals = new List<object> { kind, nid, emp, now, now };
                foreach (var c in GpPersonCols.Concat(GpPassCols))
                {
                    var v = T(S(a, c));
                    if (v == null) continue;
                    cols.Add(c); vals.Add(c == "yellow" || c == "white" ? (object)(Truthy(v) ? 1 : 0) : c == "days" ? (object)long.Parse(Jalali.En(v)) : c == "start_date" ? Jalali.En(v) : v);
                }
                var nid2 = Db.Insert("INSERT INTO gp_pass(" + string.Join(",", cols) + ") VALUES(" + string.Join(",", cols.Select(c => "?")) + ")", vals.ToArray());
                AddAudit("create", "gatepass", "GatePass", nid2, null, null, null, (kind == "guest" ? "مهمان " : "گیت پاس ") + nid);
                return nid2;
            }
            var k = S(a, "key");
            if (k == "national_id")  // 1.9.78: a wrong code can be corrected in place
            {
                var to = GpNid(S(a, "text")); var kind = (string)Db.Scalar("SELECT kind FROM gp_pass WHERE id=?", id);
                if (to == null) throw new ArgumentException("کد ملی را درست بنویسید");
                if (Db.Scalar("SELECT 1 FROM gp_pass WHERE kind=? AND national_id=? AND id<>?", kind, to, id) != null) throw new ArgumentException("کد ملی " + to + " در همین فهرست هست");
                var emp = Db.Scalar("SELECT id FROM employee WHERE national_id=?", to);
                if (kind == "staff" && emp == null) throw new ArgumentException("کد ملی " + to + " در پرسنل نیست؛ اول در «پرسنل» ثبتش کنید");
                var was = Db.Scalar("SELECT national_id FROM gp_pass WHERE id=?", id);
                Db.Exec("UPDATE gp_pass SET national_id=?, employee_id=?, updated_at=? WHERE id=?", to, emp, now, id);
                AddAudit("update", "gatepass", "GatePass", id, null, null, null, "گیت پاس: کد ملی " + was + " به " + to);
                return GpRows("WHERE id=?", id)[0];
            }
            if (!GpPersonCols.Contains(k) && !GpPassCols.Contains(k)) throw new ArgumentException("ستون نامعتبر");
            var text = T(S(a, "text"));
            object val = text;
            if (k == "yellow" || k == "white") val = text != null ? 1 : 0;
            else if (k == "days") { long dd; if (text != null && !long.TryParse(Jalali.En(text), out dd)) throw new ArgumentException("مدت را به روز بنویسید"); val = text == null ? null : (object)long.Parse(Jalali.En(text)); }
            else if (k == "start_date") { if (text != null && GpKey(text) == 0) throw new ArgumentException("تاریخ را مثل ۱۴۰۵/۰۹/۱۷ بنویسید"); val = text == null ? null : Jalali.En(text); }
            else if (k == "id_no" || k.StartsWith("b_")) val = text == null ? null : Jalali.En(text);
            Db.Exec("UPDATE gp_pass SET \"" + k + "\"=?, updated_at=? WHERE id=?", val, now, id);
            AddAudit("update", "gatepass", "GatePass", id, null, null, null, "گیت پاس " + Db.Scalar("SELECT national_id FROM gp_pass WHERE id=?", id) + ": " + k + " = " + (text ?? "خالی"));
            return GpRows("WHERE id=?", id)[0];
        }

        static object GpDelete(Dictionary<string, object> a)
        {
            var t = S(a, "table");
            if (t != "gp_pass" && t != "gp_medical" && t != "gp_class") throw new ArgumentException("نوع نامعتبر");
            var id = N(a, "id").Value;
            Db.Exec("DELETE FROM " + t + " WHERE id=?", id);
            AddAudit("delete", "gatepass", t, id, null, null, null, "حذف ردیف " + id + " از " + t);
            return true;
        }

        /// <summary>Move one row between لیست اصلی (staff) and مهمان (guest). A person already on the other list is refused.</summary>
        static object GpMove(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value; var to = S(a, "to") == "guest" ? "guest" : "staff";
            var nid = (string)Db.Scalar("SELECT national_id FROM gp_pass WHERE id=?", id);
            if (nid == null) throw new ArgumentException("ردیف پیدا نشد");
            if (Db.Scalar("SELECT 1 FROM gp_pass WHERE kind=? AND national_id=?", to, nid) != null)
                throw new ArgumentException("کد ملی " + nid + " در " + (to == "guest" ? "مهمان" : "لیست اصلی") + " هست");
            var emp = Db.Scalar("SELECT id FROM employee WHERE national_id=?", nid);
            if (to == "staff" && emp == null) throw new ArgumentException("کد ملی " + nid + " در پرسنل نیست؛ اول در «پرسنل» ثبتش کنید");
            Db.Exec("UPDATE gp_pass SET kind=?, employee_id=?, updated_at=? WHERE id=?", to, emp, Entry.Now, id);
            AddAudit("update", "gatepass", "GatePass", id, null, null, null, "انتقال " + nid + " به " + (to == "guest" ? "مهمان" : "لیست اصلی"));
            return true;
        }

        // ------------------------------------------------------------------ طب کار / کلاس ایمنی
        static string GpDocTable(Dictionary<string, object> a) { return S(a, "table") == "class" ? "gp_class" : "gp_medical"; }
        static string GpDocDate(string t) { return t == "gp_class" ? "class_date" : "expiry"; }

        static object GpDocList(Dictionary<string, object> a)
        {
            var t = GpDocTable(a);
            return Db.Query("SELECT id, name, national_id, " + GpDocDate(t) + " AS date" + (t == "gp_medical" ? ", company" : "") + ", notes FROM " + t + " ORDER BY id DESC");
        }

        static object GpDocSave(Dictionary<string, object> a)
        {
            var t = GpDocTable(a); var dc = GpDocDate(t); var now = Entry.Now;
            var id = N(a, "id");
            Func<string, object> norm = f => f == "national_id" || f == "date" ? (object)T(Jalali.En(S(a, f))) : T(S(a, f));
            if (id == null)
            {
                if (T(S(a, "name")) == null && T(S(a, "national_id")) == null) throw new ArgumentException("نام یا کد ملی را بنویسید");
                if (S(a, "date") != null && GpKey(Jalali.En(S(a, "date"))) == 0) throw new ArgumentException("تاریخ را مثل ۱۴۰۵/۰۹/۱۷ بنویسید");
                var nid = Db.Insert("INSERT INTO " + t + "(name, national_id, " + dc + (t == "gp_medical" ? ", company" : "") + ", notes, created_at, updated_at) VALUES(?,?,?," + (t == "gp_medical" ? "?," : "") + "?,?,?)",
                    (t == "gp_medical" ? new[] { norm("name"), norm("national_id"), norm("date"), norm("company"), norm("notes") } : new[] { norm("name"), norm("national_id"), norm("date"), norm("notes") })
                    .Concat(new object[] { now, now }).ToArray());
                AddAudit("create", "gatepass", t, nid, null, null, null, (t == "gp_class" ? "کلاس ایمنی " : "طب کار ") + S(a, "name") + " " + S(a, "date"));
                return nid;
            }
            var k = S(a, "key");
            var col = k == "date" ? dc : k;
            if (!new[] { "name", "national_id", dc, "company", "notes" }.Contains(col) || (col == "company" && t != "gp_medical")) throw new ArgumentException("ستون نامعتبر");
            var v = k == "date" || k == "national_id" ? T(Jalali.En(S(a, "text"))) : T(S(a, "text"));
            if (k == "date" && v != null && GpKey(v) == 0) throw new ArgumentException("تاریخ را مثل ۱۴۰۵/۰۹/۱۷ بنویسید");
            Db.Exec("UPDATE " + t + " SET \"" + col + "\"=?, updated_at=? WHERE id=?", v, now, id);
            return Db.Query("SELECT id, name, national_id, " + dc + " AS date" + (t == "gp_medical" ? ", company" : "") + ", notes FROM " + t + " WHERE id=?", id)[0];
        }

        // ------------------------------------------------------------------ order + print history
        /// <summary>Saves an order: each row's pass gets the new تاریخ / مدت / فیس / رنگ (pass rows created for people not yet listed),
        /// then the printed rows are kept in gp_request. Returns {id, rows}.</summary>
        static object GpOrder(Dictionary<string, object> a)
        {
            var kind = S(a, "kind") ?? "new";  // new | renew | guest
            var items = ((ArrayList)a["rows"]).Cast<Dictionary<string, object>>().ToList();
            if (items.Count == 0) throw new ArgumentException("حداقل یک نفر اضافه کنید");
            var ids = new List<long>();
            foreach (var i in items)
            {
                var pid = N(i, "id");
                if (pid == null) throw new ArgumentException("ردیف بدون شناسه");
                foreach (var c in new[] { "start_date", "days", "face_place", "tracking", "yellow", "white" })
                    if (i.ContainsKey(c)) GpSave(new Dictionary<string, object> { { "id", pid.ToString() }, { "key", c }, { "text", i[c] is bool ? ((bool)i[c] ? "1" : null) : Convert.ToString(i[c]) } });
                ids.Add(pid.Value);
            }
            var rows = GpRows("WHERE id IN (" + string.Join(",", ids) + ")");
            rows = ids.Select(x => rows.First(r => Convert.ToInt64(r["id"]) == x)).ToList();
            var day = Jalali.ToIso(S(a, "date")) ?? DateTime.Today.ToString("yyyy-MM-dd");
            var rid = Db.Insert("INSERT INTO gp_request(req_date, kind, people, rows, notes, created_at) VALUES(?,?,?,?,?,?)",
                                day, kind, string.Join("، ", rows.Select(r => r["name"])), Json.Serialize(rows), T(S(a, "notes")), Entry.Now);
            AddAudit("create", "gatepass", "GatePassRequest", rid, null, null, null, "درخواست گیت پاس " + Jalali.FromIso(day) + ": " + rows.Count + " نفر");
            return new Row { { "id", rid }, { "date", Jalali.FromIso(day) }, { "kind", kind }, { "rows", rows } };
        }

        static object GpRequests(Dictionary<string, object> a)
        {
            return Db.Query("SELECT id, req_date, kind, people, notes FROM gp_request ORDER BY id DESC").Select(r => new Row {
                { "id", r["id"] }, { "date", Jalali.FromIso(r["req_date"]) }, { "kind", r["kind"] }, { "people", r["people"] }, { "notes", r["notes"] } }).ToList();
        }

        static object GpRequest(Dictionary<string, object> a)
        {
            var r = Db.Query("SELECT * FROM gp_request WHERE id=?", N(a, "id"))[0];
            return new Row { { "id", r["id"] }, { "date", Jalali.FromIso(r["req_date"]) }, { "kind", r["kind"] }, { "rows", Json.DeserializeObject((string)r["rows"]) } };
        }

        public const int GpXlsxRows = 30;  // data rows 5..34 of web/gatepass.xlsx (the sheet «گیت پاس» of the old workbook); unused rows are hidden
        /// <summary>A printed order as the original Excel form: fills web/gatepass.xlsx, hides the empty rows, opens it (or writes to "path").</summary>
        static object GpXlsx(Dictionary<string, object> a)
        {
            var req = (Row)GpRequest(a);
            var rows = ((IEnumerable)req["rows"]).Cast<Dictionary<string, object>>().ToList();
            if (rows.Count > GpXlsxRows) throw new ArgumentException("حداکثر " + GpXlsxRows + " نفر در یک فرم");
            var iso = Jalali.ToIso((string)req["date"]);
            var c = new Dictionary<string, object> { { "T2", iso == null ? null : (object)DateTime.Parse(iso).ToOADate() } };  // the cell shows it as a Shamsi date
            if ((string)req["kind"] == "guest") c["I35"] = "مدیر ناظر کنسرسیوم \n امضاء";  // as on the sheet «مهمان»
            var cols = new[] { "first_name", "last_name", "national_id", "id_no", "father", "b_day", "b_month", "b_year", "birth_place", "issue_place",
                               "father_place", "mother_place", "yellow", "white", "unit", "start_date", "days", "role", "face_place", "tracking", "v_text" };
            for (int k = 0; k < rows.Count; k++)
                for (int j = 0; j < cols.Length; j++)
                {
                    object v; rows[k].TryGetValue(cols[j], out v);
                    if (cols[j] == "yellow" || cols[j] == "white") v = Truthy(v) ? "*" : null;
                    c[(char)('B' + j) + (5 + k).ToString()] = v == null ? null : Convert.ToString(v);
                }
            var path = S(a, "path");
            if (path == null)
            {
                var dir = Path.Combine(App.Work, "gatepass"); Directory.CreateDirectory(dir);
                path = Path.Combine(dir, "گیت پاس " + req["id"] + " - " + ((string)req["date"]).Replace('/', '-') + ".xlsx");
            }
            Func<string, string> hide = xml => System.Text.RegularExpressions.Regex.Replace(xml, "<row r=\"(\\d+)\"", m =>
            {
                var n = int.Parse(m.Groups[1].Value);
                return n >= 5 + rows.Count && n < 5 + GpXlsxRows ? m.Value + " hidden=\"1\"" : m.Value;
            });
            try
            {
                using (var t = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("web/gatepass.xlsx"))
                    Xlsx.Fill(t, path, new Dictionary<string, Dictionary<string, object>> { { "xl/worksheets/sheet1.xml", c } }, hide);
            }
            catch (IOException e) { throw new ArgumentException("ذخیره نشد (فایل در اکسل باز است؟): " + e.Message); }
            if (S(a, "path") == null) System.Diagnostics.Process.Start(path);
            return path;
        }

        // ------------------------------------------------------------------ import of the old workbook
        /// <summary>«گیت پاس.xlsx»: لیست اصلی (staff passes), مهمان (guests, rows from 5 until the signature row), طب کار + طب کار اصلی, کلاس ایمنی.
        /// Passes are matched by national ID (updated); طب کار / کلاس rows equal to one already stored are skipped.</summary>
        static object GpImport(Dictionary<string, object> a)
        {
            var paths = S(a, "paths") != null ? S(a, "paths").Split('|') : MainForm.OpenFiles("گیت پاس (*.xlsx)|*.xlsx", false);
            if (paths == null) return null;
            var book = Xlsx.Read(paths[0]).ToDictionary(s => s.Key.Trim(), s => s.Value);
            Func<List<object>, int, string> c = (row, i) => i < row.Count ? GpCell(row[i]) : null;
            long staff = 0, guests = 0, med = 0, cls = 0, skipped = 0;
            var now = Entry.Now;
            Db.Exec("BEGIN");
            try
            {
                List<List<object>> sh;
                if (book.TryGetValue("لیست اصلی", out sh))
                    foreach (var row in sh.Skip(1))
                    {
                        var nid = c(row, 3); if (nid == null || GpNid(nid) == null) continue;
                        nid = GpNid(nid);
                        var emp = Db.Scalar("SELECT id FROM employee WHERE national_id=?", nid);
                        var pass = new object[] { c(row, 13) != null ? 1 : 0, c(row, 14) != null ? 1 : 0, c(row, 16), Days(c(row, 17)), c(row, 19), c(row, 20) };
                        // people not in پرسنل keep the names and places the sheet shows
                        var person = emp != null ? new object[13] : new object[] { c(row, 1), c(row, 2), c(row, 4), c(row, 5), c(row, 6), c(row, 7), c(row, 8), c(row, 9), c(row, 10), c(row, 11), c(row, 12), c(row, 15), c(row, 18) };
                        GpUpsert("staff", nid, emp, person, pass, now); staff++;
                    }
                if (book.TryGetValue("مهمان", out sh))
                    for (int r = 4; r < sh.Count; r++)
                    {
                        var row = sh[r]; var nid = GpNid(c(row, 3));
                        if (nid == null) { if ((c(row, 0) ?? "").Contains("سرپرست")) break; continue; }
                        GpUpsert("guest", nid, null, new object[] { c(row, 1), c(row, 2), c(row, 4), c(row, 5), c(row, 6), c(row, 7), c(row, 8), c(row, 9), c(row, 10), c(row, 11), c(row, 12), c(row, 15), c(row, 18) },
                                 new object[] { c(row, 13) != null ? 1 : 0, c(row, 14) != null ? 1 : 0, c(row, 16), Days(c(row, 17)), c(row, 19), null }, now);
                        guests++;
                    }
                var haveMed = new HashSet<string>(Db.Query("SELECT national_id, name, expiry FROM gp_medical").Select(r => r["national_id"] + "|" + r["name"] + "|" + r["expiry"]));
                foreach (var name in new[] { "طب کار", "طب کار اصلی" })
                    if (book.TryGetValue(name, out sh))
                        foreach (var row in sh.Skip(1))
                        {
                            string n = c(row, 0), nid = c(row, 1), d = c(row, 2);
                            if (n == null && nid == null) continue;
                            if (!haveMed.Add(nid + "|" + n + "|" + d)) { skipped++; continue; }
                            Db.Exec("INSERT INTO gp_medical(name, national_id, expiry, company, created_at, updated_at) VALUES(?,?,?,?,?,?)", n, nid, d, c(row, 3), now, now); med++;
                        }
                var haveCls = new HashSet<string>(Db.Query("SELECT national_id, name, class_date FROM gp_class").Select(r => r["national_id"] + "|" + r["name"] + "|" + r["class_date"]));
                if (book.TryGetValue("کلاس ایمنی", out sh))
                    foreach (var row in sh.Skip(1))
                    {
                        string n = c(row, 0), nid = c(row, 1), d = c(row, 2);
                        if (n == null && nid == null) continue;
                        if (!haveCls.Add(nid + "|" + n + "|" + d)) { skipped++; continue; }
                        Db.Exec("INSERT INTO gp_class(name, national_id, class_date, created_at, updated_at) VALUES(?,?,?,?,?)", n, nid, d, now, now); cls++;
                    }
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            AddAudit("create", "gatepass", null, null, null, null, null, "ورود گیت پاس از «" + Path.GetFileName(paths[0]) + "»: " + staff + " پرسنل، " + guests + " مهمان، " + med + " طب کار، " + cls + " کلاس");
            return new Row { { "staff", staff }, { "guests", guests }, { "medical", med }, { "klass", cls }, { "skipped", skipped } };
        }
        static object Days(string s) { long d; return s != null && long.TryParse(Jalali.En(s), out d) ? (object)d : null; }

        static void GpUpsert(string kind, string nid, object emp, object[] person, object[] pass, string now)
        {
            var id = Db.Scalar("SELECT id FROM gp_pass WHERE kind=? AND national_id=?", kind, nid);
            var pc = GpPersonCols; var sc = new[] { "yellow", "white", "start_date", "days", "face_place", "coding" };
            if (id == null)
                Db.Exec("INSERT INTO gp_pass(kind, national_id, employee_id, " + string.Join(",", pc) + "," + string.Join(",", sc) + ", created_at, updated_at) VALUES(?,?,?," +
                        string.Join(",", pc.Concat(sc).Select(x => "?")) + ",?,?)", new object[] { kind, nid, emp }.Concat(person).Concat(pass).Concat(new object[] { now, now }).ToArray());
            else
                Db.Exec("UPDATE gp_pass SET employee_id=?, " + string.Join(",", pc.Concat(sc).Select(x => x + "=?")) + ", updated_at=? WHERE id=?",
                        new object[] { emp }.Concat(person).Concat(pass).Concat(new object[] { now, id }).ToArray());
        }
    }
}
