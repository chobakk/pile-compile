// 1.9.78: entered values that could only be typed once before (user 2026-12-24: every value of every page, on any date):
// a price or base-pay period, the day or person of a report / تولید پرسنل, the program target and a machine's name and total.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        /// <summary>t price|wage, id of the period; value, start, end, notes, or del = "True".</summary>
        static object RateEdit(Row a)
        {
            bool del = S(a, "del") == "True";
            Ops.EditRate(S(a, "t"), N(a, "id").Value, del, del ? 0 : PayAmount(S(a, "value")), del ? null : Jiso("از تاریخ", S(a, "start")), del ? null : Jiso("تا تاریخ", S(a, "end")), T(S(a, "notes")));
            return true;
        }

        /// <summary>A contractor's daily report to another day («date» → «to»), with all its numbers.</summary>
        static object ReportMove(Row a)
        {
            var id = Db.Scalar("SELECT id FROM daily_report WHERE report_date=? AND contractor_id=?", Iso(a, "date"), N(a, "contractor_id"));
            if (id == null) throw new ArgumentException("گزارش این روز پیدا نشد");
            var r = Entry.GetReport(Money.L(id));
            return Entry.SaveReport(Iso(a, "to"), N(a, "contractor_id"), r["headcount"], r["transport"], (string)r["notes"], (string)r["problems"], new Dictionary<long, object>(), Money.L(id));
        }

        /// <summary>تولید پرسنل of one person and day (one sheet when «group» is given) to another day and / or person.</summary>
        static object PieceMove(Row a)
        {
            const string where = "work_date=?1 AND employee_id=?2 AND (?3 IS NULL OR work_item_id IN (SELECT id FROM work_item WHERE \"group\"=?3))";
            string date = Iso(a, "date"), to = Iso(a, "to"), g = S(a, "group"); long emp = N(a, "employee_id").Value, toEmp = N(a, "to_employee") ?? emp;
            if (to == null) throw new ArgumentException("تاریخ را بنویسید");
            if (date == to && emp == toEmp) return true;
            if (Db.Scalar("SELECT 1 FROM piecework_entry WHERE " + where, date, emp, g) == null) throw new ArgumentException("تولید این نفر در این روز پیدا نشد");
            if (Db.Scalar("SELECT 1 FROM piecework_entry WHERE " + where, to, toEmp, g) != null) throw new ArgumentException("برای این نفر در " + Jalali.FromIso(to) + " تولید ثبت شده است؛ همان را ویرایش کنید");
            // a برش group number means something only on its own day
            Db.Exec("UPDATE piecework_entry SET work_date=?4, employee_id=?5, crew=CASE WHEN ?1=?4 THEN crew END, updated_at=?6 WHERE " + where, date, emp, g, to, toEmp, Entry.Now);
            Func<long, object> name = e => Db.Scalar("SELECT first_name || ' ' || last_name FROM employee WHERE id=?", e);
            AddAudit("update", "piecework", "PieceworkEntry", null, null, null, null, "انتقال تولید " + name(emp) + " " + Jalali.FromIso(date) + " به " + (emp == toEmp ? "" : name(toEmp) + " ") + Jalali.FromIso(to));
            return true;
        }

        /// <summary>کنترل پروژه: daily target, starting difference and the day it counts from.</summary>
        static object PlanSave(Row a)
        {
            Func<string, string, long> n = (k, label) => { long v; if (!long.TryParse((Jalali.En(S(a, k)) ?? "").Trim(), out v)) throw new ArgumentException(label + ": عدد بنویسید"); return v; };
            long target = n("plan_daily_target", "برنامه روزانه"), start = n("plan_baseline", "اختلاف اولیه");
            var day = Iso(a, "date");
            if (day == null || target < 0) throw new ArgumentException(day == null ? "تاریخ شروع را بنویسید" : "برنامه روزانه منفی نمی‌شود");
            Ops.SetSetting("plan_daily_target", target); Ops.SetSetting("plan_baseline", start); Ops.SetSetting("plan_baseline_date", day);
            return true;
        }

        /// <summary>One cell of ماشین آلات that is the same every day: name, unit or total.</summary>
        static object MachineSave(Row a)
        {
            string k = S(a, "key"), text = T(S(a, "text")); long id = N(a, "id").Value;
            if (k != "name" && k != "unit" && k != "total") throw new ArgumentException("ستون نامعتبر");
            if (k == "name" && text == null) throw new ArgumentException("نام ماشین را بنویسید");
            object v = k == "total" ? (object)(long)Money.D(ParseNum(text ?? "")) : text ?? "";
            if (k == "total" && (long)v < 0) throw new ArgumentException("تعداد منفی نمی‌شود");
            var old = Db.Scalar("SELECT \"" + k + "\" FROM machine WHERE id=?", id);
            Db.Exec("UPDATE machine SET \"" + k + "\"=?, updated_at=? WHERE id=?", v, Entry.Now, id);
            AddAudit("update", "project", "Machine", id, PyJson(new Row { { k, old } }), PyJson(new Row { { k, v } }), null, "ماشین آلات: " + Db.Scalar("SELECT name FROM machine WHERE id=?", id));
            return new Row { { k, v } };
        }

        // person fields the employee table has no column for: they sit in employee.extra under the personnel sheet's own headers
        static readonly Dictionary<string, string> ExtraKeys = new Dictionary<string, string> { { "cert", "ش ش" }, { "father_place", "محل تولد پدر" }, { "mother_place", "محل تولد مادر" } };
        static object EmployeeMore(Row a)
        {
            var set = ExtraKeys.Where(k => a.ContainsKey(k.Key)).ToDictionary(k => k.Value, k => (object)T(S(a, k.Key)));
            if (set.Count > 0) Ops.SetExtra(N(a, "id").Value, set, "ویرایش پرسنل ");
            return true;
        }
    }
}
