// لیست هفتگی (1.9.69): every active person, plus or minus people by hand, in the columns of the company's weekly sheet.
// The hand choice is employee.extra "weekly" (true = added, false = taken off): it travels with the person through sync and
// the phone, and an Excel re-import keeps it (extra is merged). Columns the employee table lacks come from the person's
// extra (columns of the imported personnel sheet) or their row in لیست اصلی گیت پاس. «نام شرکت» is always the same (user, 2026-12-18).
using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        // key, header, group header (a group spans its columns over a second header row, like the Excel sheet)
        static readonly string[][] WeeklyCols = {
            new[] { "row", "ردیف", "" }, new[] { "first_name", "نام", "" }, new[] { "last_name", "نام خانوادگی", "" }, new[] { "national_id", "شماره ملی", "" },
            new[] { "job", "عنوان شغلی", "" }, new[] { "birth", "تاریخ تولد", "" }, new[] { "cert", "شماره شناسنامه", "" }, new[] { "father", "نام پدر", "" },
            new[] { "tracking", "کد رهگیری", "" }, new[] { "birth_place", "استخدام شده", "محل تولد" }, new[] { "father_place", "پدر", "محل تولد" },
            new[] { "mother_place", "مادر", "محل تولد" }, new[] { "school1", "ابتدایی", "شهر محل تحصیل" }, new[] { "school2", "راهنمایی", "شهر محل تحصیل" },
            new[] { "school3", "متوسطه", "شهر محل تحصیل" }, new[] { "education", "تحصیلات", "" }, new[] { "field", "رشته تحصیلی", "" },
            new[] { "marital", "تاهل", "" }, new[] { "referrer", "معرف", "" }, new[] { "company", "نام شرکت", "" }, new[] { "hire", "تاریخ استخدام", "" },
            new[] { "mobile", "شماره موبایل", "" }, new[] { "address", "آدرس سکونت", "" }, new[] { "face", "محل زدن فیس", "" } };

        static Row Extra(object v) { var s = v as string; return (s == null ? null : Json.DeserializeObject(s) as Row) ?? new Row(); }

        /// <summary>Everyone, in the employee table's order (the personnel sheet's order), with "in" = on the weekly list.</summary>
        static List<Row> WeeklyAll()
        {
            var gp = new Dictionary<string, Row>();
            foreach (var g in Db.Query("SELECT * FROM gp_pass WHERE kind='staff' ORDER BY id")) gp[(string)g["national_id"]] = g;
            var list = new List<Row>();
            foreach (var e in Db.Query("SELECT e.*, c.name AS contractor FROM employee e LEFT JOIN contractor c ON c.id = e.contractor_id ORDER BY e.id"))
            {
                var x = Extra(e["extra"]);
                Row g; gp.TryGetValue((string)e["national_id"], out g); g = g ?? new Row();
                Func<object[], object> first = vs => vs.FirstOrDefault(v => v != null && Convert.ToString(v).Trim() != "");
                Func<string, object> ex = k => x.ContainsKey(k) ? x[k] : null;
                Func<string, object> gv = k => g.ContainsKey(k) ? g[k] : null;
                var place = first(new[] { e["birth_place"], gv("birth_place") });
                list.Add(new Row {
                    { "id", e["id"] }, { "in", x.ContainsKey("weekly") && x["weekly"] is bool ? (bool)x["weekly"] : True(e["active"]) },
                    { "first_name", e["first_name"] }, { "last_name", e["last_name"] }, { "national_id", e["national_id"] }, { "job", e["job_title"] },
                    { "birth", Jalali.FromIso(e["birth_date"]) }, { "cert", first(new[] { ex("ش ش"), ex("شماره شناسنامه"), gv("id_no") }) }, { "father", e["father_name"] },
                    { "tracking", gv("tracking") }, { "birth_place", place }, { "father_place", first(new[] { ex("محل تولد پدر"), gv("father_place") }) },
                    { "mother_place", first(new[] { ex("محل تولد مادر"), gv("mother_place") }) },
                    { "school1", place }, { "school2", place }, { "school3", place },  // the sheet fills all three with the birthplace
                    { "education", e["education"] }, { "field", e["field_of_study"] }, { "marital", e["marital_status"] }, { "referrer", e["referrer"] },
                    { "company", "احداث - پ محمودیان" }, { "hire", Jalali.FromIso(e["hire_date"]) }, { "mobile", e["mobile"] },
                    { "address", e["address"] }, { "face", gv("face_place") } });
            }
            return list;
        }

        static List<Row> WeeklyIn()
        {
            var rows = WeeklyAll().Where(r => (bool)r["in"]).ToList();
            for (int i = 0; i < rows.Count; i++) rows[i]["row"] = i + 1;
            return rows;
        }

        static string WeeklyTitle() { var w = Workplace.Name(Db); return (w != null ? w + " – " : "") + "گزارش هفتگی"; }

        static object WeeklyRoute(Row a)
        {
            return new Row { { "title", WeeklyTitle() }, { "date", Jalali.FromIso(DateTime.Today.ToString("yyyy-MM-dd")) },
                { "cols", WeeklyCols.Select(c => new Row { { "key", c[0] }, { "title", c[1] }, { "group", c[2] } }).ToList() },
                { "rows", WeeklyIn() },
                { "others", WeeklyAll().Where(r => !(bool)r["in"]).Select(r => new Row { { "id", r["id"] }, { "name", (r["first_name"] + " " + r["last_name"]).Trim() }, { "national_id", r["national_id"] } }).ToList() } };
        }

        static object WeeklySet(Row a)
        {
            Ops.SetWeekly(N(a, "id").Value, S(a, "on") == "True");
            return true;
        }

        /// <summary>The weekly sheet: title, date, two header rows (grouped columns merged), one row per person, landscape A4.</summary>
        static object WeeklyXlsx(Row a)
        {
            var date = Jalali.FromIso(DateTime.Today.ToString("yyyy-MM-dd"));
            var path = MainForm.SaveAs("لیست هفتگی-" + date.Replace('/', '-') + ".xlsx", "Excel (*.xlsx)|*.xlsx");
            if (path == null) return false;
            var data = WeeklyIn();
            var rows = new List<List<Xlsx.Cell>> { new List<Xlsx.Cell> { new Xlsx.Cell(WeeklyTitle(), Xlsx.Title) },
                new List<Xlsx.Cell> { new Xlsx.Cell("تاریخ: " + date + "   •   " + data.Count + " نفر", Xlsx.Sub) },
                WeeklyCols.Select(c => new Xlsx.Cell(c[2] != "" ? c[2] : c[1], Xlsx.Header)).ToList(),
                WeeklyCols.Select(c => new Xlsx.Cell(c[2] != "" ? c[1] : null, Xlsx.Header)).ToList() };
            foreach (var r in data)
                rows.Add(WeeklyCols.Select(c => { var v = r[c[0]]; return v == null ? new Xlsx.Cell(null, Xlsx.Body) : c[0] == "row" ? new Xlsx.Cell(Convert.ToDouble(v), Xlsx.Int) : new Xlsx.Cell(Convert.ToString(v), Xlsx.Text); }).ToList());
            var merges = new List<string>();
            for (int i = 0; i < WeeklyCols.Length; i++)
            {
                if (WeeklyCols[i][2] == "") { merges.Add(Xlsx.Col(i) + "3:" + Xlsx.Col(i) + "4"); continue; }
                int j = i; while (j + 1 < WeeklyCols.Length && WeeklyCols[j + 1][2] == WeeklyCols[i][2]) j++;
                merges.Add(Xlsx.Col(i) + "3:" + Xlsx.Col(j) + "3"); i = j;
            }
            var widths = WeeklyCols.Select(c => c[0] == "row" ? 6.0 : c[0] == "address" ? 40.0 : Math.Min(30, Math.Max(c[1].Length + 4, data.Select(r => Convert.ToString(r[c[0]] ?? "").Length + 3).DefaultIfEmpty(0).Max()))).ToArray();
            try { Xlsx.Write(path, "لیست هفتگی", rows, widths, "E5", 3, false, merges); }
            catch (System.IO.IOException e) { throw new ArgumentException("ذخیره نشد (فایل باز است؟): " + e.Message); }
            return true;
        }
    }
}
