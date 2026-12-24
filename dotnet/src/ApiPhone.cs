// Pages the phone cannot work out from the database copy alone (the PC's C# sums): the main PC puts their answers into the copy it uploads,
// table phone_view(k, v JSON). The phone shows them read-only; edits still go through phone ops (Phone.cs).
using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    public static partial class Api
    {
        static readonly Dictionary<string, object> NoArgs = new Dictionary<string, object>();

        /// <summary>key → JSON. A page that fails is left out (the phone says «not sent yet»), the copy still goes.</summary>
        public static Dictionary<string, string> PhoneViews()
        {
            var v = new Dictionary<string, string>();
            Action<string, Func<object>> put = (k, f) => { try { v[k] = Json.Serialize(f()); } catch (Exception e) { Log.Write("phone view " + k + ": " + e.Message); } };
            var months = Money.PayrollMonths().Take(12).Select(Ymd).ToList();  // newest first
            put("payroll_months", () => months);
            foreach (var m in months) put("payroll|" + m, () => Payroll(new Dictionary<string, object> { { "month", m } }));
            // shortcut: روز پرداخت for every span inside the 6 newest months (21 sums); an older span is on the PC only
            var six = months.Take(6).ToList();
            for (int i = 0; i < six.Count; i++)
                for (int j = i; j < six.Count; j++)
                {
                    string from = six[j], to = six[i];
                    put("pay_day|" + from + "|" + to, () => PayDayRoute(new Dictionary<string, object> { { "from", from }, { "to", to } }));
                }
            put("rep_mandays", () => RepMandays(NoArgs));
            put("checks", () => ChecksRoute(NoArgs));
            put("logo_right", () => Entry.LogoDataUrl("right"));
            // only phones older than 1.2.17 read these: newer ones work the day report out themselves
            for (int i = 0; i <= 45; i++)
            {
                var d = DateTime.Today.AddDays(-i).ToString("yyyy-MM-dd");
                put("project_day|" + d, () => Entry.DayReport(d));
            }
            return v;
        }
    }
}
