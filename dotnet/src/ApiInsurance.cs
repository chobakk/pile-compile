// بیمه پیمانکاران: for one contractor and a date range, everyone of that contractor present in attendance at least one day,
// with his details from «پرسنل» and the days present. Printed (A4 landscape) in the layout of «بیمه پیمانکار\4.xlsx»; nothing stored.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        static object InsList(Dictionary<string, object> a)
        {
            string from = Jalali.ToIso(S(a, "from")), to = Jalali.ToIso(S(a, "to"));
            var cid = N(a, "contractor_id");
            if (cid == null || from == null || to == null) throw new ArgumentException("پیمانکار و بازه تاریخ را انتخاب کنید");
            var rows = Db.Query(@"SELECT e.*, COUNT(*) AS days FROM attendance a JOIN employee e ON e.id = a.employee_id
                                  WHERE e.contractor_id = ? AND a.status = 'present' AND a.work_date BETWEEN ? AND ?
                                  GROUP BY e.id ORDER BY e.last_name, e.first_name", cid, from, to);
            return rows.Select(e => {
                Dictionary<string, object> x = null;
                if (e["extra"] != null) try { x = (Dictionary<string, object>)Json.DeserializeObject((string)e["extra"]); } catch { }
                object idNo = null, bime = null; if (x != null) { x.TryGetValue("ش ش", out idNo); x.TryGetValue("per_bime", out bime); }
                return new Row { { "employee_id", e["id"] }, { "name", (e["first_name"] + " " + e["last_name"]).Trim() }, { "id_no", T(idNo) ?? e["national_id"] },
                    { "national_id", e["national_id"] }, { "father", e["father_name"] }, { "insurance_no", T(e["insurance_no"]) ?? T(bime) }, { "job", e["job_title"] },
                    { "start", Jalali.FromIso(e["hire_date"]) }, { "end", Jalali.FromIso(e["termination_date"]) }, { "days", e["days"] } };
            }).ToList();
        }
    }
}
