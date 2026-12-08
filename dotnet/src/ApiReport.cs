// گزارشات: reports built from the DB. One route per report; the page draws a table (Excel/print come from table()).
// «نفر روز و تولید کلی»: monthly concrete pours per part/length and present person-days per contractor.
// اردیبهشت–مهر 1405 are the user's own figures from گزارش.xlsx (kept as typed); آبان 1405 onward come from the DB.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        // rows: title, pour code or contractor name (null = not in the DB → 0), figures اردیبهشت..مهر from گزارش.xlsx
        static readonly object[][] RepManRows = {
            new object[] { "بتن ریزی پارت 1 12متری", "pour_p1_12", new long[] { 0, 110, 375, 417, 609, 441 } },
            new object[] { "بتن ریزی پارت 1 15متری", "pour_p1_15", new long[] { 0, 0, 0, 0, 0, 61 } },
            new object[] { "بتن ریزی پارت 2 12متری", "pour_p2_12", new long[] { 0, 0, 0, 41, 329, 22 } },
            new object[] { "بتن ریزی پارت 2 15متری", "pour_p2_15", new long[] { 0, 100, 379, 398, 262, 472 } },
            new object[] { "تعداد نفر روز خوشرو", "خوشرو", new long[] { 0, 137, 244, 266, 259, 330 } },
            new object[] { "تعداد نفر روز دورقی", "دورقی", new long[] { 0, 114, 295, 356, 389, 318 } },
            new object[] { "تعداد نفر روز محمودیان(تولید شمع)", "محمودیان", new long[] { 0, 214, 311, 417, 428, 339 } },
            // shortcut: the DB has no حوضچه / در اختیار شرکت split, so DB months show 0 here and all محمودیان days go to تولید شمع
            new object[] { "تعداد نفر روز محمودیان(ساخت حوضچه)", null, new long[] { 264, 113, 69, 0, 5, 0 } },
            new object[] { "تعداد نفر روز محمودیان(در اختیار شرکت)", null, new long[] { 3, 20, 3, 21, 0, 0 } } };

        static object RepMandays(Dictionary<string, object> a)
        {
            var cols = new List<string> { "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر" };
            var vals = RepManRows.Select(r => ((long[])r[2]).ToList()).ToList();
            var last = Db.Query("SELECT MAX(d) AS d FROM (SELECT MAX(work_date) AS d FROM attendance UNION ALL SELECT MAX(report_date) FROM daily_report)")[0]["d"] as string;
            int ly = 0, lm = 0, ld;
            if (last != null) Jalali.FromDate(DateTime.Parse(last), out ly, out lm, out ld);
            for (int y = 1405, m = 8; y < ly || (y == ly && m <= lm); m = m == 12 ? 1 : m + 1, y += m == 1 ? 1 : 0)
            {
                string from = Jalali.ToDate(y, m, 1).ToString("yyyy-MM-dd"), to = Jalali.ToDate(y, m, Jalali.MonthDays(y, m)).ToString("yyyy-MM-dd");
                var pours = Db.Query(@"SELECT w.code, SUM(l.quantity) AS q FROM daily_report_line l JOIN daily_report d ON d.id = l.report_id JOIN work_item w ON w.id = l.work_item_id
                                       WHERE w.""group"" = 'concrete' AND d.report_date BETWEEN ? AND ? GROUP BY w.code", from, to).ToDictionary(r => (string)r["code"], r => Num(r["q"]));
                var days = Db.Query(@"SELECT c.name, COUNT(*) AS n FROM attendance t JOIN employee e ON e.id = t.employee_id JOIN contractor c ON c.id = e.contractor_id
                                      WHERE t.status = 'present' AND t.work_date BETWEEN ? AND ? GROUP BY c.name", from, to).ToDictionary(r => (string)r["name"], r => Num(r["n"]));
                cols.Add(y == 1405 ? Jalali.Months[m - 1] : Jalali.Months[m - 1] + " " + y);
                for (int i = 0; i < RepManRows.Length; i++)
                {
                    var k = (string)RepManRows[i][1]; double v;
                    vals[i].Add(k != null && (pours.TryGetValue(k, out v) || days.TryGetValue(k, out v)) ? (long)Math.Round(v) : 0);
                }
            }
            return new Row { { "months", cols }, { "rows", RepManRows.Select((r, i) => {
                var x = new Row { { "n", i + 1 }, { "title", r[0] }, { "total", vals[i].Sum() } };
                for (int j = 0; j < cols.Count; j++) x["m" + j] = vals[i][j];
                return x; }).ToList() } };
        }
    }
}
