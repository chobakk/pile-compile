// خروج موقت (goods taken out through the gate for repair or test, then returned) and اموال (asset register): schema 0008.
// Forms are never deleted: every form made here or imported from the old Excel files stays for later search.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        public const string ExitPerson = "مصطفی داودی";  // default name on a new form (user, 2026-12-08)
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        static string Q(object v) { return v == null ? "" : Convert.ToDouble(v, Inv).ToString("0.##", Inv); }
        static string T(object v) { var s = v == null ? null : Convert.ToString(v, Inv).Trim(); return string.IsNullOrEmpty(s) ? null : s; }

        // ------------------------------------------------------------------ forms
        static object ExitList(Dictionary<string, object> a)
        {
            string from = Jalali.ToIso(S(a, "from")), to = Jalali.ToIso(S(a, "to"));
            bool open = S(a, "open") == "1";
            var items = Db.Query("SELECT * FROM exit_item ORDER BY form_id, row_no, id").GroupBy(r => Convert.ToInt64(r["form_id"])).ToDictionary(g => g.Key, g => g.ToList());
            var rows = new List<Row>();
            foreach (var f in Db.Query("SELECT * FROM exit_form WHERE (?1 IS NULL OR form_date >= ?1) AND (?2 IS NULL OR form_date <= ?2) ORDER BY form_date DESC, id DESC", from, to))
            {
                List<Row> its; if (!items.TryGetValue(Convert.ToInt64(f["id"]), out its)) its = new List<Row>();
                long outN = its.Count(i => i["back_date"] == null);
                if (open && outN == 0) continue;
                rows.Add(new Row {
                    { "id", f["id"] }, { "date", Jalali.FromIso(f["form_date"]) }, { "person", f["person"] }, { "company", f["company"] },
                    { "items", string.Join("، ", its.Select(i => i["description"] + (i["quantity"] != null ? " (" + Q(i["quantity"]) + " " + i["unit"] + ")" : ""))) },
                    { "serials", string.Join(" · ", its.Select(i => T(i["serial"])).Where(x => x != null)) },
                    { "count", (long)its.Count }, { "out", outN },
                    { "back", string.Join("، ", its.Where(i => i["back_date"] != null).Select(i => Jalali.FromIso(i["back_date"])).Distinct()) },
                    { "status", its.Count == 0 ? "" : outN == 0 ? "عودت شد" : outN == its.Count ? "بیرون" : "بخشی عودت شد" },
                    { "notes", f["notes"] } });
            }
            return rows;
        }

        static object ExitGet(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            if (id == null)  // a new form: today, the default person and the usual header
                return new Row { { "id", null }, { "date", Jalali.FromIso(DateTime.Today.ToString("yyyy-MM-dd")) }, { "person", ExitPerson }, { "company", "احداث" },
                                 { "gate", "مشترک/19" }, { "purpose", "جهت تعمیر و عودت" }, { "notes", null }, { "items", new List<Row>() } };
            var f = Db.Query("SELECT * FROM exit_form WHERE id=?", id)[0];
            var its = Db.Query("SELECT id, description, serial, quantity, unit, reason, out_date, back_date, notes FROM exit_item WHERE form_id=? ORDER BY row_no, id", id);
            foreach (var i in its) { i["out_date"] = i["out_date"] == null ? null : Jalali.FromIso(i["out_date"]); i["back_date"] = i["back_date"] == null ? null : Jalali.FromIso(i["back_date"]); }
            return new Row { { "id", f["id"] }, { "date", Jalali.FromIso(f["form_date"]) }, { "person", f["person"] }, { "company", f["company"] }, { "gate", f["gate"] },
                             { "purpose", f["purpose"] }, { "notes", f["notes"] }, { "items", its } };
        }

        /// <summary>Insert or update a form; items with an id are updated, new ones added. Nothing is deleted.</summary>
        static object ExitSave(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            var date = Jalali.ToIso(S(a, "date"));
            if (date == null) throw new ArgumentException("تاریخ فرم را بنویسید");
            var person = T(S(a, "person"));
            if (person == null) throw new ArgumentException("نام نماینده را بنویسید");
            var items = (a.ContainsKey("items") && a["items"] != null ? ((ArrayList)a["items"]).Cast<Dictionary<string, object>>() : Enumerable.Empty<Dictionary<string, object>>())
                .Where(i => T(S(i, "description")) != null || T(S(i, "serial")) != null || N(i, "id") != null).ToList();
            if (items.Count == 0) throw new ArgumentException("حداقل یک ردیف کالا بنویسید");
            var now = Entry.Now;
            bool isNew = id == null;
            Db.Exec("BEGIN");
            try
            {
                if (isNew)
                    id = Db.Insert("INSERT INTO exit_form(form_date, person, company, gate, purpose, notes, source, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?)",
                                   date, person, T(S(a, "company")), T(S(a, "gate")), T(S(a, "purpose")), T(S(a, "notes")), "app", now, now);
                else
                    Db.Exec("UPDATE exit_form SET form_date=?, person=?, company=?, gate=?, purpose=?, notes=?, updated_at=? WHERE id=?",
                            date, person, T(S(a, "company")), T(S(a, "gate")), T(S(a, "purpose")), T(S(a, "notes")), now, id);
                long n = 0;
                foreach (var i in items)
                {
                    n++;
                    var qs = T(Jalali.En(S(i, "quantity")));
                    double q = 0;
                    if (qs != null && !double.TryParse(qs, NumberStyles.Float, Inv, out q)) throw new ArgumentException("تعداد «" + S(i, "quantity") + "» عدد نیست");
                    var vals = new object[] { n, T(S(i, "description")), T(Jalali.En(S(i, "serial"))), qs == null ? null : (object)q, T(S(i, "unit")), T(S(i, "reason")),
                                              Jalali.ToIso(S(i, "out_date")) ?? date, Jalali.ToIso(S(i, "back_date")), T(S(i, "notes")) };
                    var iid = N(i, "id");
                    if (iid == null)
                        Db.Exec("INSERT INTO exit_item(row_no, description, serial, quantity, unit, reason, out_date, back_date, notes, form_id, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?)",
                                vals.Concat(new object[] { id, now, now }).ToArray());
                    else
                        Db.Exec("UPDATE exit_item SET row_no=?, description=?, serial=?, quantity=?, unit=?, reason=?, out_date=?, back_date=?, notes=?, updated_at=? WHERE id=? AND form_id=?",
                                vals.Concat(new object[] { now, iid, id }).ToArray());
                }
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            AddAudit(isNew ? "create" : "update", "exits", "ExitForm", id, null, null, null,
                     "خروج موقت " + Jalali.FromIso(date) + " – " + person + " – " + string.Join("، ", items.Select(i => T(S(i, "description"))).Where(x => x != null)));
            return id;
        }

        /// <summary>«عودت شد»: every item of the form still out gets this return date (default today).</summary>
        static object ExitBack(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value;
            var day = Jalali.ToIso(S(a, "date")) ?? DateTime.Today.ToString("yyyy-MM-dd");
            Db.Exec("UPDATE exit_item SET back_date=?, updated_at=? WHERE form_id=? AND back_date IS NULL", day, Entry.Now, id);
            AddAudit("update", "exits", "ExitForm", id, null, null, null, "عودت کالاهای خروج موقت شماره " + id + " در " + Jalali.FromIso(day));
            return null;
        }

        /// <summary>Old «خروج موقت کالا» workbooks (header L1 date, D6 person, H6 company, K6 gate, L6 purpose; items in rows 10-19).
        /// A form equal to one already stored (date, person and items) is skipped, so importing twice adds nothing.</summary>
        static object ExitImport(Dictionary<string, object> a)
        {
            var paths = S(a, "paths") != null ? S(a, "paths").Split('|') : MainForm.OpenFiles("فرم خروج موقت (*.xlsx)|*.xlsx", true);
            if (paths == null) return null;
            var have = new HashSet<string>(((List<Row>)ExitList(new Dictionary<string, object>())).Select(r => ExitSig(Jalali.ToIso((string)r["date"]), (string)r["person"], (string)r["items"])));
            var added = new List<string>(); var skipped = new List<string>(); var bad = new List<string>();
            foreach (var path in paths)
            {
                var name = Path.GetFileNameWithoutExtension(path);
                try
                {
                    var rows = Xlsx.Read(path)[0].Value;
                    Func<int, int, object> c = (r, col) => r - 1 < rows.Count && col < rows[r - 1].Count ? rows[r - 1][col] : null;
                    if (!(Convert.ToString(c(1, 4)) ?? "").Contains("خروج موقت")) { bad.Add(name + " (فرم خروج موقت نیست)"); continue; }
                    var date = CellDate(c(1, 11)) ?? File.GetLastWriteTime(path).ToString("yyyy-MM-dd");
                    var person = T(c(6, 3)) ?? ExitPerson;
                    var items = new List<Dictionary<string, object>>();
                    for (int r = 10; r <= 19; r++)
                    {
                        var desc = T(c(r, 1)); var serial = T(c(r, 5));
                        if (desc == null && serial == null) continue;
                        items.Add(new Dictionary<string, object> { { "description", desc }, { "serial", serial }, { "quantity", c(r, 7) == null ? null : Q(c(r, 7)) },
                            { "unit", T(c(r, 8)) }, { "reason", T(c(r, 9)) }, { "out_date", Jalali.FromIso(CellDate(c(r, 11)) ?? date) },
                            { "back_date", CellDate(c(r, 12)) == null ? null : Jalali.FromIso(CellDate(c(r, 12))) } });
                    }
                    if (items.Count == 0) { bad.Add(name + " (ردیف کالا ندارد)"); continue; }
                    var key = ExitSig(date, person, string.Join("، ", items.Select(i => i["description"] + (i["quantity"] != null ? " (" + i["quantity"] + " " + i["unit"] + ")" : ""))));
                    if (!have.Add(key)) { skipped.Add(name); continue; }
                    var id = (long)ExitSave(new Dictionary<string, object> { { "date", Jalali.FromIso(date) }, { "person", person }, { "company", T(c(6, 7)) }, { "gate", T(c(6, 10)) },
                        { "purpose", T(c(6, 11)) }, { "notes", "از فایل «" + name + "»" }, { "items", new ArrayList(items) } });
                    Db.Exec("UPDATE exit_form SET source='excel' WHERE id=?", id);
                    added.Add(name);
                }
                catch (Exception ex) { bad.Add(name + " (" + ex.Message + ")"); }
            }
            return new Row { { "added", added }, { "skipped", skipped }, { "bad", bad } };
        }

        static string ExitSig(string isoDate, string person, string items) { return isoDate + "|" + (person ?? "").Trim() + "|" + Regex(items); }
        static string Regex(string s) { return System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\s+", " ").Trim(); }

        /// <summary>A date cell: DateTime, Excel serial number, or Shamsi text such as 1405/03/18 → ISO; anything else → null.</summary>
        static string CellDate(object v)
        {
            if (v is DateTime) return ((DateTime)v).ToString("yyyy-MM-dd");
            if (v is double && (double)v > 20000 && (double)v < 80000) return DateTime.FromOADate((double)v).ToString("yyyy-MM-dd");
            var s = T(v);
            if (s == null) return null;
            try { return Jalali.ToIso(s); } catch { return null; }
        }

        // ------------------------------------------------------------------ assets
        static readonly string[] AssetCols = { "code", "name", "serial", "model", "brand", "notes" };

        static object AssetList(Dictionary<string, object> a)
        {
            return Db.Query("SELECT id, code, name, serial, model, brand, notes FROM asset ORDER BY CAST(code AS INTEGER), code, name, id");
        }

        /// <summary>New asset (no id: all fields) or one cell of an existing one (id + key + text).</summary>
        static object AssetSave(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            if (id == null)
            {
                var name = T(S(a, "name"));
                if (name == null) throw new ArgumentException("نام کالا را بنویسید");
                var nid = Db.Insert("INSERT INTO asset(code, name, serial, model, brand, notes, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?)",
                                    T(Jalali.En(S(a, "code"))), name, T(Jalali.En(S(a, "serial"))), T(S(a, "model")), T(S(a, "brand")), T(S(a, "notes")), Entry.Now, Entry.Now);
                AddAudit("create", "assets", "Asset", nid, null, null, null, "اموال جدید: " + name + (T(S(a, "code")) != null ? " کد " + S(a, "code") : ""));
                return nid;
            }
            var k = S(a, "key");
            if (!AssetCols.Contains(k)) throw new ArgumentException("ستون نامعتبر");
            var v = k == "code" || k == "serial" ? T(Jalali.En(S(a, "text"))) : T(S(a, "text"));
            if (k == "name" && v == null) throw new ArgumentException("نام کالا نمی‌تواند خالی باشد");
            Db.Exec("UPDATE asset SET \"" + k + "\"=?, updated_at=? WHERE id=?", v, Entry.Now, id);
            AddAudit("update", "assets", "Asset", id, null, null, null, "اموال " + Db.Scalar("SELECT name FROM asset WHERE id=?", id) + ": " + k + " = " + (v ?? "خالی"));
            return Db.Query("SELECT id, code, name, serial, model, brand, notes FROM asset WHERE id=?", id)[0];
        }

        /// <summary>The «اموال» workbook: ردیف, نام کالا, کد اموال, شماره سریال, مدل, نام شرکت, توضیحات. Rows already in the DB before this import (same code, name, serial) are skipped.</summary>
        static object AssetImport(Dictionary<string, object> a)
        {
            var paths = S(a, "paths") != null ? S(a, "paths").Split('|') : MainForm.OpenFiles("فهرست اموال (*.xlsx)|*.xlsx", false);
            if (paths == null) return null;
            var have = new HashSet<string>(Db.Query("SELECT code, name, serial FROM asset").Select(r => r["code"] + "|" + Regex((string)r["name"]) + "|" + r["serial"]));
            long added = 0, skipped = 0;
            var now = Entry.Now;
            Db.Exec("BEGIN");
            try
            {
                foreach (var row in Xlsx.Read(paths[0])[0].Value.Skip(1))
                {
                    Func<int, string> c = i => i < row.Count ? T(row[i] is double ? Q(row[i]) : row[i]) : null;
                    var name = c(1);
                    if (name == null) continue;
                    var key = c(2) + "|" + Regex(name) + "|" + c(3);
                    if (have.Contains(key)) { skipped++; continue; }  // only against rows stored before: the file itself lists e.g. 40 identical moulds
                    Db.Exec("INSERT INTO asset(code, name, serial, model, brand, notes, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?)", c(2), name, c(3), c(4), c(5), c(6), now, now);
                    added++;
                }
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            AddAudit("create", "assets", "Asset", null, null, null, null, "ورود فهرست اموال از «" + Path.GetFileName(paths[0]) + "»: " + added + " ردیف");
            return new Row { { "added", added }, { "skipped", skipped } };
        }
    }
}
