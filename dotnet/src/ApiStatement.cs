// صورت وضعیت (monthly statement to the client): schema 0009. Every statement made here or imported from the old workbooks stays.
// A new one copies the last statement's rows (description, unit, weight, price) and takes the pile counts from production:
// «ساخت شمع» = all concrete pours of that part/length up to the last day of the statement's month (matches statements 4-6 exactly).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        // the four rows and prices of the base statement (6.xlsx, user 2026-12-08); used only when no statement is stored yet
        static readonly object[][] StBase = {
            new object[] { "ساخت شمع 12 متری پارت 1", 99600000L, "pour_p1_12" }, new object[] { "ساخت شمع 15 متری پارت 1", 124500000L, "pour_p1_15" },
            new object[] { "ساخت شمع 12 متری پارت 2", 99600000L, "pour_p2_12" }, new object[] { "ساخت شمع 15 متری پارت 2", 124500000L, "pour_p2_15" } };

        static double Num(object v) { return v == null ? 0 : Convert.ToDouble(v, Inv); }
        static double? NumOrNull(Dictionary<string, object> a, string k)
        {
            var s = T(Jalali.En(S(a, k)));
            if (s == null) return null;
            double d;
            if (!double.TryParse(s.Replace(",", "").Replace("٬", ""), NumberStyles.Float, Inv, out d)) throw new ArgumentException("«" + S(a, k) + "» عدد نیست");
            return d;
        }

        /// <summary>"1405-07" → last day of that Shamsi month (ISO), the cut-off for the production counts.</summary>
        static string StMonthEnd(string month)
        {
            var p = month.Split('-', '/');
            int y = int.Parse(p[0]), m = int.Parse(p[1]);
            return Jalali.ToDate(y, m, Jalali.MonthDays(y, m)).ToString("yyyy-MM-dd");
        }

        /// <summary>Total pours per work item code (pour_p1_12 …) up to the end of the month.</summary>
        static Dictionary<string, double> StCounts(string month)
        {
            return Db.Query(@"SELECT w.code, SUM(l.quantity) q FROM daily_report_line l JOIN daily_report d ON d.id=l.report_id JOIN work_item w ON w.id=l.work_item_id
                              WHERE w.""group""='concrete' AND d.report_date<=? GROUP BY w.code", StMonthEnd(month)).ToDictionary(r => (string)r["code"], r => Num(r["q"]));
        }

        /// <summary>«مهر1405» / «تیر 1405» → "1405-07"; null when no month name is in the text.</summary>
        static string StMonthOf(string period)
        {
            var s = Jalali.En(period ?? "");
            var y = System.Text.RegularExpressions.Regex.Match(s, @"1[34]\d\d");
            for (int i = 0; i < 12; i++)
                if (s.Contains(Jalali.Months[i]) && y.Success) return y.Value + "-" + (i + 1).ToString("00");
            return null;
        }
        static string StCode(string desc)
        {
            var m = System.Text.RegularExpressions.Regex.Match(Jalali.En(desc ?? ""), @"شمع\s*(12|15)\s*متری\s*پارت\s*(1|2)");
            return m.Success ? "pour_p" + m.Groups[2].Value + "_" + m.Groups[1].Value : null;
        }
        /// <summary>The date of a statement is always the last day of its month: "1405-07" → "1405/07/30"; null without a month.</summary>
        static string StSheetDate(string month)
        {
            if (month == null) return null;
            var p = month.Split('-'); int y = int.Parse(p[0]), m = int.Parse(p[1]);
            return string.Format("{0}/{1:00}/{2:00}", y, m, Jalali.MonthDays(y, m));
        }
        static string StPeriodText(string month) { var p = month.Split('-'); return Jalali.Months[int.Parse(p[1]) - 1] + p[0]; }  // as C10: «مهر1405»

        static double StTotal(IEnumerable<Row> lines) { return lines.Sum(l => Num(l["quantity"]) * (l["weight"] == null ? 1 : Num(l["weight"])) * Num(l["unit_price"])); }

        static object StList(Dictionary<string, object> a)
        {
            var lines = Db.Query("SELECT * FROM statement_line ORDER BY statement_id, row_no").GroupBy(r => Convert.ToInt64(r["statement_id"])).ToDictionary(g => g.Key, g => g.ToList());
            return Db.Query("SELECT * FROM statement ORDER BY number DESC, id DESC").Select(s =>
            {
                List<Row> ls; if (!lines.TryGetValue(Convert.ToInt64(s["id"]), out ls)) ls = new List<Row>();
                return new Row { { "id", s["id"] }, { "number", s["number"] }, { "period", s["period"] }, { "sheet_date", s["sheet_date"] }, { "contractor", s["contractor"] },
                    { "items", string.Join("، ", ls.Where(l => T(l["description"]) != null).Select(l => l["description"] + " " + Q(l["quantity"]))) },
                    { "total", StTotal(ls) }, { "notes", s["notes"] } };
            }).ToList();
        }

        static readonly string[] StLineCols = { "id", "description", "unit", "quantity", "weight", "unit_price", "approved", "item_code", "notes" };

        static object StGet(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            if (id != null)
            {
                var s = Db.Query("SELECT * FROM statement WHERE id=?", id)[0];
                s["lines"] = Db.Query("SELECT " + string.Join(", ", StLineCols) + " FROM statement_line WHERE statement_id=? ORDER BY row_no, id", id);
                return s;
            }
            // a new statement: the last one's header and rows, next number, next month, counts from production
            var last = Db.Query("SELECT * FROM statement ORDER BY number DESC, id DESC LIMIT 1").FirstOrDefault();
            int y, m, d;
            Jalali.FromDate(DateTime.Today, out y, out m, out d);
            string month = string.Format("{0}-{1:00}", y, m);
            var lm = last == null ? null : (string)last["month"];
            if (lm != null) { var p = lm.Split('-'); int ly = int.Parse(p[0]), lmo = int.Parse(p[1]) + 1; if (lmo > 12) { lmo = 1; ly++; } month = string.Format("{0}-{1:00}", ly, lmo); }
            var lines = last == null ? new List<Row>() : Db.Query("SELECT " + string.Join(", ", StLineCols) + " FROM statement_line WHERE statement_id=? ORDER BY row_no, id", last["id"]);
            if (!lines.Any(l => l["item_code"] != null))
                lines = StBase.Select(b => new Row { { "description", b[0] }, { "unit", "عدد" }, { "weight", 1.0 }, { "unit_price", b[1] }, { "item_code", b[2] } }).ToList();
            var counts = StCounts(month);
            foreach (var l in lines)
            {
                l["id"] = null; l["approved"] = null;
                var code = (string)l["item_code"];
                if (code != null) { double q; l["quantity"] = counts.TryGetValue(code, out q) ? q : 0; }
            }
            return new Row { { "id", null }, { "number", last == null ? 1L : Convert.ToInt64(last["number"]) + 1 }, { "month", month }, { "period", StPeriodText(month) },
                { "sheet_date", StSheetDate(month) },
                { "contract_no", last == null ? "CON-TPCW-405-CV-02" : last["contract_no"] }, { "subject", last == null ? "عملیات اجرائی ساخت شمع پیش ساخته (( آقای کاروان))" : last["subject"] },
                { "contractor", last == null ? "کاروان" : last["contractor"] }, { "notes", null }, { "lines", lines } };
        }

        /// <summary>Production counts for a month ("1405-08" or "1405/08"): code → quantity; the page refreshes rows that have a code.</summary>
        static object StFill(Dictionary<string, object> a)
        {
            var month = Jalali.En(S(a, "month") ?? "").Replace('/', '-');
            if (!System.Text.RegularExpressions.Regex.IsMatch(month, @"^1[34]\d\d-(0?[1-9]|1[0-2])$")) throw new ArgumentException("ماه کارکرد را مثل ۱۴۰۵/۰۸ بنویسید");
            return StCounts(month);
        }

        /// <summary>Insert or update a statement; rows with an id are updated, new ones added; nothing is deleted (an emptied row is left out of the Excel).</summary>
        static object StDelete(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value;
            var s = Db.Query("SELECT number, period FROM statement WHERE id=?", id).FirstOrDefault();
            if (s == null) return false;
            Db.Exec("DELETE FROM statement_line WHERE statement_id = ?", id);
            Db.Exec("DELETE FROM statement WHERE id = ?", id);
            AddAudit("delete", "statements", "Statement", id, null, null, null, "حذف صورت وضعیت " + s["number"] + " " + s["period"]);
            return true;
        }

        static object StSave(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            var number = N(a, "number");
            if (number == null) throw new ArgumentException("شماره صورت وضعیت را بنویسید");
            var period = T(S(a, "period"));
            if (period == null) throw new ArgumentException("دوره (مثل مهر1405) را بنویسید");
            if (Convert.ToInt64(Db.Scalar("SELECT COUNT(*) FROM statement WHERE number=? AND id IS NOT ?", number, id)) > 0)
                throw new ArgumentException("صورت وضعیت شماره " + number + " قبلاً ثبت شده است");
            var month = T(Jalali.En(S(a, "month")));
            month = month == null ? StMonthOf(period) : month.Replace('/', '-');
            if (month != null && month.Length == 6) month = month.Substring(0, 5) + "0" + month.Substring(5);  // 1405-8 → 1405-08
            var lines = (a.ContainsKey("lines") && a["lines"] != null ? ((ArrayList)a["lines"]).Cast<Dictionary<string, object>>() : Enumerable.Empty<Dictionary<string, object>>())
                .Where(l => T(S(l, "description")) != null || N(l, "id") != null).ToList();
            var now = Entry.Now;
            bool isNew = id == null;
            Db.Exec("BEGIN");
            try
            {
                var head = new object[] { number, period, month, StSheetDate(month) ?? T(Jalali.En(S(a, "sheet_date"))), T(S(a, "contract_no")), T(S(a, "subject")), T(S(a, "contractor")), T(S(a, "notes")) };
                if (isNew)
                    id = Db.Insert("INSERT INTO statement(number, period, month, sheet_date, contract_no, subject, contractor, notes, source, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?)",
                                   head.Concat(new object[] { S(a, "source") ?? "app", now, now }).ToArray());
                else
                    Db.Exec("UPDATE statement SET number=?, period=?, month=?, sheet_date=?, contract_no=?, subject=?, contractor=?, notes=?, updated_at=? WHERE id=?",
                            head.Concat(new object[] { now, id }).ToArray());
                long n = 0;
                foreach (var l in lines)
                {
                    n++;
                    var desc = T(S(l, "description"));
                    var price = NumOrNull(l, "unit_price");
                    var vals = new object[] { n, desc, T(S(l, "unit")), NumOrNull(l, "quantity"), NumOrNull(l, "weight"), price == null ? null : (object)(long)Math.Round(price.Value),
                                              NumOrNull(l, "approved"), T(S(l, "item_code")) ?? StCode(desc), T(S(l, "notes")) };
                    var lid = N(l, "id");
                    if (lid == null)
                        Db.Exec("INSERT INTO statement_line(row_no, description, unit, quantity, weight, unit_price, approved, item_code, notes, statement_id, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?)",
                                vals.Concat(new object[] { id, now, now }).ToArray());
                    else
                        Db.Exec("UPDATE statement_line SET row_no=?, description=?, unit=?, quantity=?, weight=?, unit_price=?, approved=?, item_code=?, notes=?, updated_at=? WHERE id=? AND statement_id=?",
                                vals.Concat(new object[] { now, lid, id }).ToArray());
                }
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            AddAudit(isNew ? "create" : "update", "statements", "Statement", id, null, null, null, "صورت وضعیت شماره " + number + " – " + period);
            return id;
        }

        /// <summary>Old workbooks: sheet WPA (C6 contract, C7 subject, C8 contractor, C9 number, C10 period, rows from 13 until «جمع») and the monthly sheet
        /// (A1 «صورت وضعیت کارگاهی…»: H1 date, G = approved). A number already stored is skipped, so importing twice adds nothing.</summary>
        static object StImport(Dictionary<string, object> a)
        {
            var paths = S(a, "paths") != null ? S(a, "paths").Split('|') : MainForm.OpenFiles("صورت وضعیت (*.xlsx)|*.xlsx", true);
            if (paths == null) return null;
            var added = new List<string>(); var skipped = new List<string>(); var bad = new List<string>();
            foreach (var path in paths)
            {
                var name = Path.GetFileName(path);
                if (name.StartsWith("~$")) continue;  // Excel's lock file of an open workbook
                try
                {
                    var book = Xlsx.Read(path);
                    var wpa = book.FirstOrDefault(s => s.Key.Trim() == "WPA").Value;
                    if (wpa == null) { bad.Add(name + " (برگه WPA ندارد)"); continue; }
                    Func<List<List<object>>, int, int, object> c = (rows, r, col) => r - 1 < rows.Count && col < rows[r - 1].Count ? rows[r - 1][col] : null;
                    int sh = (Convert.ToString(c(wpa, 9, 0)) ?? "").Contains("شماره") ? 0 : 1;  // 1.xlsx and 2.xlsx sit one column to the right
                    Func<int, int, object> w = (r, col) => c(wpa, r, col + sh);
                    var number = T(w(9, 2));
                    long num;
                    if (number == null || !long.TryParse(Jalali.En(number), out num)) { bad.Add(name + " (شماره صورت وضعیت در C9 نیست)"); continue; }
                    if (Convert.ToInt64(Db.Scalar("SELECT COUNT(*) FROM statement WHERE number=?", num)) > 0) { skipped.Add(name); continue; }
                    var monthly = book.Select(s => s.Value).FirstOrDefault(s => (Convert.ToString(c(s, 1, 0)) ?? "").Contains("صورت وضعیت کارگاهی"));
                    var lines = new ArrayList();
                    for (int r = 13; r < 13 + 40; r++)
                    {
                        var first = Convert.ToString(w(r, 0)) ?? "";
                        if (first.Contains("جمع")) break;
                        var desc = T(w(r, 1));
                        if (desc == null) continue;
                        object approved = null;
                        if (monthly != null)
                            for (int mr = 4; mr <= 13; mr++)
                                if (Regex(Convert.ToString(c(monthly, mr, 1))) == Regex(desc)) { approved = c(monthly, mr, 6); break; }
                        var note = w(r, 7);
                        lines.Add(new Dictionary<string, object> { { "description", desc }, { "unit", T(w(r, 2)) }, { "quantity", Q2(w(r, 3)) }, { "weight", Q2(w(r, 4)) },
                            { "unit_price", Q2(w(r, 5)) }, { "approved", Q2(approved) }, { "notes", note is string ? T(note) : null } });
                    }
                    var date = monthly == null ? null : c(monthly, 1, 7);
                    var period = T(w(10, 2));
                    StSave(new Dictionary<string, object> { { "number", num.ToString() }, { "period", period }, { "month", StMonthOf(period) },
                        { "sheet_date", date is DateTime ? Jalali.FromIso(((DateTime)date).ToString("yyyy-MM-dd")) : T(date) },
                        { "contract_no", T(w(6, 2)) }, { "subject", T(w(7, 2)) }, { "contractor", T(w(8, 2)) }, { "notes", "از فایل «" + name + "»" },
                        { "source", "excel" }, { "lines", lines } });
                    added.Add(name);
                }
                catch (Exception ex) { bad.Add(name + " (" + ex.Message + ")"); }
            }
            return new Row { { "added", added }, { "skipped", skipped }, { "bad", bad } };
        }
        static string Q2(object v) { if (v == null) return null; if (v is string) return T(v); return Convert.ToDouble(v, Inv).ToString("R", Inv); }

        /// <summary>The statement as the base workbook: sheet WPA (C9 number, C10 period, rows 13-16) and the monthly sheet (H1 date, H2 period, rows 4-13 with signatures).</summary>
        static object StXlsx(Dictionary<string, object> a)
        {
            var s = (Row)StGet(a);
            var lines = ((List<Row>)s["lines"]).Where(l => T(l["description"]) != null).ToList();
            // shortcut: the template has 4 rows on WPA (10 on the monthly sheet); old statements with more rows keep their own files. Upgrade = insert rows in the template.
            if (lines.Count > 4) throw new ArgumentException("این صورت وضعیت " + lines.Count + " ردیف دارد و قالب ۴ ردیف؛ فایل اصلی آن را باز کنید");
            var path = a.ContainsKey("path") ? S(a, "path") : MainForm.SaveAs("صورت وضعیت " + s["number"] + " " + s["period"] + ".xlsx", "Excel (*.xlsx)|*.xlsx");
            if (path == null) return false;
            var wpa = new Dictionary<string, object> { { "C6", s["contract_no"] }, { "C7", s["subject"] }, { "C8", s["contractor"] }, { "C9", Convert.ToDouble(s["number"]) }, { "C10", s["period"] } };
            var mon = new Dictionary<string, object> { { "H1", s["sheet_date"] }, { "A2", "نام پیمانکاری: آقای  " + s["contractor"] } };
            var month = (string)s["month"];
            mon["H2"] = month != null ? Jalali.Months[int.Parse(month.Substring(5)) - 1] + " ماه " + month.Substring(0, 4) : s["period"];
            for (int i = 0; i < 4; i++)
            {
                var l = i < lines.Count ? lines[i] : null;
                string r = (13 + i).ToString();
                wpa["A" + r] = l == null ? null : (object)(double)(i + 1);
                wpa["B" + r] = l == null ? null : l["description"]; wpa["C" + r] = l == null ? null : l["unit"];
                wpa["D" + r] = l == null ? null : l["quantity"]; wpa["E" + r] = l == null ? null : l["weight"] ?? 1.0;
                wpa["F" + r] = l == null ? null : l["unit_price"]; wpa["H" + r] = l == null ? null : l["notes"];
            }
            for (int i = 0; i < 10; i++)
            {
                var l = i < lines.Count ? lines[i] : null;
                string r = (4 + i).ToString();
                mon["B" + r] = l == null ? null : l["description"]; mon["E" + r] = l == null ? null : l["unit"];
                mon["F" + r] = l == null ? null : l["quantity"]; mon["G" + r] = l == null ? null : l["approved"]; mon["H" + r] = l == null ? null : l["notes"];
            }
            try
            {
                using (var t = Assembly.GetExecutingAssembly().GetManifestResourceStream("web/statement.xlsx"))
                    Xlsx.Fill(t, path, new Dictionary<string, Dictionary<string, object>> { { "xl/worksheets/sheet1.xml", wpa }, { "xl/worksheets/sheet3.xml", mon } });
            }
            catch (IOException e) { throw new ArgumentException("ذخیره نشد (فایل باز است؟): " + e.Message); }
            return true;
        }
    }
}
