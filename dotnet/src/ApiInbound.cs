// ورود کالا به سایت (فرم ورود ماشین آلات، اموال و کالای مصرفی پیمانکاران): schema 0011. Every form stays in the DB.
// Excel output = form 20.xlsx (embedded as web/inbound.xlsx): J1 number «PM/1405/n», J2 date, items in rows 11-34; the rest is fixed.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        const int InbRows = 24;  // template rows 11-34

        static string InbCode(object number, object iso) { return number == null ? null : "PM/" + JYear((string)iso) + "/" + Convert.ToInt64(number).ToString("00"); }

        static object InbList(Dictionary<string, object> a)
        {
            var items = Db.Query("SELECT * FROM entry_item ORDER BY form_id, row_no, id").GroupBy(r => Convert.ToInt64(r["form_id"])).ToDictionary(g => g.Key, g => g.ToList());
            return Db.Query("SELECT * FROM entry_form ORDER BY form_date DESC, number DESC, id DESC").Select(f => {
                List<Row> its; if (!items.TryGetValue(Convert.ToInt64(f["id"]), out its)) its = new List<Row>();
                return new Row { { "id", f["id"] }, { "number", f["number"] }, { "code", f["code"] }, { "date", Jalali.FromIso(f["form_date"]) },
                    { "items", string.Join("، ", its.Select(i => i["description"] + (i["quantity"] != null ? " (" + Q(i["quantity"]) + " " + i["unit"] + ")" : ""))) },
                    { "serials", string.Join(" · ", its.SelectMany(i => new[] { T(i["registry"]), T(i["serial"]) }).Where(x => x != null)) },
                    { "count", (long)its.Count }, { "notes", f["notes"] }, { "source", f["source"] } };
            }).ToList();
        }

        static object InbGet(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            if (id == null)
            {
                var today = DateTime.Today.ToString("yyyy-MM-dd");
                var n = Db.Scalar("SELECT MAX(number) FROM entry_form WHERE substr(code, 4, 4) = ?", JYear(today).ToString());
                long next = n == null || n is DBNull ? 1 : Convert.ToInt64(n) + 1;
                return new Row { { "id", null }, { "number", next }, { "code", InbCode(next, today) }, { "date", Jalali.FromIso(today) }, { "notes", null }, { "items", new List<Row>() } };
            }
            var f = Db.Query("SELECT * FROM entry_form WHERE id=?", id)[0];
            return new Row { { "id", f["id"] }, { "number", f["number"] }, { "code", f["code"] }, { "date", Jalali.FromIso(f["form_date"]) }, { "notes", f["notes"] },
                { "items", Db.Query("SELECT id, description, quantity, unit, registry, serial, notes FROM entry_item WHERE form_id=? ORDER BY row_no, id", id) } };
        }

        /// <summary>Insert or update a form; items with an id are updated, new ones added, nothing deleted (an emptied row stays, blank).</summary>
        static object InbSave(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            var date = Jalali.ToIso(S(a, "date"));
            if (date == null) throw new ArgumentException("تاریخ فرم را بنویسید");
            var ns = T(Jalali.En(S(a, "number")));
            long number;
            if (ns == null || !long.TryParse(ns, out number)) throw new ArgumentException("شماره فرم را بنویسید");
            var code = T(S(a, "code")) ?? InbCode(number, date);
            var items = (a.ContainsKey("items") && a["items"] != null ? ((ArrayList)a["items"]).Cast<Dictionary<string, object>>() : Enumerable.Empty<Dictionary<string, object>>())
                .Where(i => T(S(i, "description")) != null || N(i, "id") != null).ToList();
            if (items.Count == 0) throw new ArgumentException("حداقل یک ردیف کالا بنویسید");
            if (items.Count > InbRows) throw new ArgumentException("فرم " + InbRows + " ردیف دارد؛ بقیه را در فرم بعدی بنویسید");
            var now = Entry.Now;
            bool isNew = id == null;
            Db.Exec("BEGIN");
            try
            {
                if (isNew)
                    id = Db.Insert("INSERT INTO entry_form(number, code, form_date, notes, source, created_at, updated_at) VALUES(?,?,?,?,?,?,?)", number, code, date, T(S(a, "notes")), T(S(a, "source")) ?? "app", now, now);
                else
                    Db.Exec("UPDATE entry_form SET number=?, code=?, form_date=?, notes=?, updated_at=? WHERE id=?", number, code, date, T(S(a, "notes")), now, id);
                long n = 0;
                foreach (var i in items)
                {
                    n++;
                    var qs = T(Jalali.En(S(i, "quantity")));
                    double q = 0;
                    if (qs != null && !double.TryParse(qs, NumberStyles.Float, Inv, out q)) throw new ArgumentException("تعداد «" + S(i, "quantity") + "» عدد نیست");
                    var vals = new object[] { n, T(S(i, "description")), qs == null ? null : (object)q, T(S(i, "unit")), T(Jalali.En(S(i, "registry"))), T(Jalali.En(S(i, "serial"))), T(S(i, "notes")) };
                    var iid = N(i, "id");
                    if (iid == null)
                        Db.Exec("INSERT INTO entry_item(row_no, description, quantity, unit, registry, serial, notes, form_id, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?)", vals.Concat(new object[] { id, now, now }).ToArray());
                    else
                        Db.Exec("UPDATE entry_item SET row_no=?, description=?, quantity=?, unit=?, registry=?, serial=?, notes=?, updated_at=? WHERE id=? AND form_id=?", vals.Concat(new object[] { now, iid, id }).ToArray());
                }
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            AddAudit(isNew ? "create" : "update", "inbound", "EntryForm", id, null, null, null,
                     "ورود کالا " + code + " " + Jalali.FromIso(date) + " – " + string.Join("، ", items.Select(i => T(S(i, "description"))).Where(x => x != null)));
            return id;
        }

        /// <summary>The form as .xlsx (work folder, opened in Excel; or «path» for tests).</summary>
        static object InbXlsx(Dictionary<string, object> a)
        {
            var f = (Row)InbGet(a);
            var its = ((List<Row>)f["items"]).Where(i => T(i["description"]) != null).ToList();
            var c = new Dictionary<string, object> { { "J1", f["code"] }, { "J2", f["date"] } };
            for (int k = 0; k < InbRows; k++)
            {
                var i = k < its.Count ? its[k] : null; var r = (11 + k).ToString();
                c["C" + r] = i == null ? null : i["description"]; c["E" + r] = i == null ? null : i["quantity"]; c["G" + r] = i == null ? null : i["unit"];
                c["H" + r] = i == null ? null : i["registry"]; c["I" + r] = i == null ? null : i["serial"]; c["J" + r] = i == null ? null : i["notes"];
            }
            var path = S(a, "path");
            if (path == null)
            {
                var dir = Path.Combine(App.Work, "inbound"); Directory.CreateDirectory(dir);
                path = Path.Combine(dir, "ورود کالا " + Convert.ToInt64(f["number"]).ToString("00") + " - " + ((string)f["date"]).Replace('/', '-') + ".xlsx");
            }
            try
            {
                using (var t = Assembly.GetExecutingAssembly().GetManifestResourceStream("web/inbound.xlsx"))
                    Xlsx.Fill(t, path, new Dictionary<string, Dictionary<string, object>> { { "xl/worksheets/sheet1.xml", c } });
            }
            catch (IOException e) { throw new ArgumentException("ذخیره نشد (فایل در اکسل باز است؟): " + e.Message); }
            if (S(a, "path") == null) System.Diagnostics.Process.Start(path);
            return path;
        }

        /// <summary>Old forms: J1 «PM/1405/20» (or with \), J2 date, items rows 11-34 (C desc, E qty, G unit, H registry, I serial, J notes).
        /// A form with the same code, date and items as one stored is skipped.</summary>
        static object InbImport(Dictionary<string, object> a)
        {
            var paths = S(a, "paths") != null ? S(a, "paths").Split('|') : MainForm.OpenFiles("فرم ورود کالا (*.xlsx)|*.xlsx", true);
            if (paths == null) return null;
            Func<object, object, string, string> sig = (code, date, items) => code + "|" + date + "|" + Regex((string)items);
            var have = new HashSet<string>(((List<Row>)InbList(null)).Select(r => sig(r["code"], r["date"], (string)r["items"])));
            var added = new List<string>(); var skipped = new List<string>(); var bad = new List<string>();
            foreach (var path in paths.Where(p => !Path.GetFileName(p).StartsWith("~$")))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                try
                {
                    var rows = Xlsx.Read(path)[0].Value;
                    Func<int, int, object> c = (r, col) => r - 1 < rows.Count && col < rows[r - 1].Count ? rows[r - 1][col] : null;
                    if (!(Convert.ToString(c(4, 1)) ?? "").Contains("فرم ورود")) { bad.Add(name + " (فرم ورود کالا نیست)"); continue; }
                    var code = (T(c(1, 9)) ?? "").Replace('\\', '/');
                    var mnum = System.Text.RegularExpressions.Regex.Match(code, @"(\d+)\s*$");
                    var date = CellDate(c(2, 9)) ?? File.GetLastWriteTime(path).ToString("yyyy-MM-dd");
                    var items = new List<Dictionary<string, object>>();
                    for (int r = 11; r <= 34; r++)
                    {
                        var desc = T(c(r, 2));
                        if (desc == null) continue;
                        items.Add(new Dictionary<string, object> { { "description", desc }, { "quantity", c(r, 4) == null ? null : Q(c(r, 4)) }, { "unit", T(c(r, 6)) },
                            { "registry", T(c(r, 7) is double ? Q(c(r, 7)) : c(r, 7)) }, { "serial", T(c(r, 8) is double ? Q(c(r, 8)) : c(r, 8)) }, { "notes", T(c(r, 9)) } });
                    }
                    if (items.Count == 0) { bad.Add(name + " (ردیف کالا ندارد)"); continue; }
                    var key = sig(code, Jalali.FromIso(date), string.Join("، ", items.Select(i => i["description"] + (i["quantity"] != null ? " (" + i["quantity"] + " " + i["unit"] + ")" : ""))));
                    if (!have.Add(key)) { skipped.Add(name); continue; }
                    InbSave(new Dictionary<string, object> { { "date", Jalali.FromIso(date) }, { "number", mnum.Success ? mnum.Groups[1].Value : null }, { "code", code == "" ? null : code },
                        { "notes", "از فایل «" + name + "»" }, { "source", "excel" }, { "items", new ArrayList(items) } });
                    added.Add(name);
                }
                catch (Exception ex) { bad.Add(name + " (" + ex.Message + ")"); }
            }
            return new Row { { "added", added }, { "skipped", skipped }, { "bad", bad } };
        }
    }
}
