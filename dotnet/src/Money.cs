// Money engine: a line-by-line port of app/services/production_service.py (Python 0.3.5).
// Each method names the Python function it copies; keep them in step. Dates are ISO text as stored ('2026-04-21').
using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static class Money
    {
        static Db Db { get { return Api.Db; } }
        public static long L(object v) { return v == null ? 0 : Convert.ToInt64(v); }
        public static double D(object v) { return v == null ? 0 : Convert.ToDouble(v); }
        static bool Truthy(object v) { return v != null && Convert.ToDouble(v) != 0; }
        /// <summary>Python round(): half to even, to an integer.</summary>
        public static long Round(double x) { return (long)Math.Round(x, MidpointRounding.ToEven); }

        // ---------------------------------------------------------------- dates
        public static string[] MonthRange(int y, int m)
        {
            var a = Jalali.ToDate(y, m, 1);
            return new[] { a.ToString("yyyy-MM-dd"), a.AddDays(Jalali.MonthDays(y, m) - 1).ToString("yyyy-MM-dd") };
        }
        public static int[] YM(string iso)
        {
            int y, m, d;
            Jalali.FromDate(DateTime.ParseExact(iso.Substring(0, 10), "yyyy-MM-dd", null), out y, out m, out d);
            return new[] { y, m };
        }
        public static int[] TodayYM() { return YM(DateTime.Today.ToString("yyyy-MM-dd")); }
        static int K(int y, int m) { return y * 100 + m; }
        static int[] Next(int y, int m) { return m == 12 ? new[] { y + 1, 1 } : new[] { y, m + 1 }; }
        static string Today { get { return DateTime.Today.ToString("yyyy-MM-dd"); } }

        // ---------------------------------------------------------------- prices: _price_table / _hit / _length / _value
        public class PriceRow { public string From, To, Basis; public long Unit; }
        public static Dictionary<long, List<PriceRow>> PriceTable()
        {
            var t = new Dictionary<long, List<PriceRow>>();
            foreach (var p in Db.Query("SELECT work_item_id, effective_from, effective_to, unit_price, basis FROM price WHERE effective_to IS NULL OR effective_to >= effective_from ORDER BY id"))
            {
                List<PriceRow> l;
                if (!t.TryGetValue(L(p["work_item_id"]), out l)) t[L(p["work_item_id"])] = l = new List<PriceRow>();
                l.Add(new PriceRow { From = (string)p["effective_from"], To = (string)p["effective_to"], Unit = L(p["unit_price"]), Basis = (string)p["basis"] });
            }
            return t;
        }
        public static PriceRow Hit(Dictionary<long, List<PriceRow>> tab, long itemId, string d)
        {
            List<PriceRow> l;
            if (!tab.TryGetValue(itemId, out l)) return null;
            return l.FirstOrDefault(p => string.CompareOrdinal(p.From, d) <= 0 && (p.To == null || string.CompareOrdinal(p.To, d) >= 0));
        }
        public static int Length(string code, string basis) { return basis == "per_meter" ? int.Parse(code.Substring(code.LastIndexOf('_') + 1)) : 1; }
        public static long? Value(Dictionary<long, List<PriceRow>> tab, Item w, string d, double qty)
        {
            var h = Hit(tab, w.Id, d);
            if (h == null || qty == 0) return null;
            return Round(qty * Length(w.Code, h.Basis) * h.Unit);
        }

        public class Item { public long Id, Sort; public string Code, Title, Group, Unit; public bool PerPerson, Active; }
        public static Dictionary<long, Item> Items()
        {
            return Db.Query("SELECT id, code, title, \"group\" AS g, unit, per_person, sort, active FROM work_item ORDER BY id").ToDictionary(r => L(r["id"]), r => new Item
            { Id = L(r["id"]), Code = (string)r["code"], Title = (string)r["title"], Group = (string)r["g"], Unit = (string)r["unit"], PerPerson = Truthy(r["per_person"]), Sort = L(r["sort"]), Active = Truthy(r["active"]) });
        }

        public static long ServicePrice()  // service_price()
        {
            var v = Api.Setting("service_price");
            return v == null && Db.Scalar("SELECT 1 FROM app_setting WHERE key='service_price'") == null ? 10000000 : (long)D(v);
        }

        static string Kind(object label)  // contractor_kind
        {
            var s = ((label as string) ?? "").Trim();
            return s == "سبد باف" ? "basket" : s == "بتن ریز" ? "concrete" : null;
        }
        static List<long> KindIds(string kind)
        {
            return Db.Query("SELECT id, workshop_label FROM contractor ORDER BY id").Where(c => Kind(c["workshop_label"]) == kind).Select(c => L(c["id"])).ToList();
        }
        static string In(IEnumerable<long> ids) { var s = string.Join(",", ids); return s == "" ? "NULL" : s; }

        // ---------------------------------------------------------------- personnel piecework: _share_cut / personnel_sheets
        public static readonly string[][] PersonSheets = { new[] { "برش", "rebar_cut" }, new[] { "خاموت", "stirrup" }, new[] { "فول جوش", "box_weld" }, new[] { "مونتاژ", "box_assembly" } };

        class Emp { public long Id; public string First, Last, Nid; public string Name { get { return (First + " " + Last).Trim(); } } }
        class Entry { public Item W; public Emp E; public string D; public double? Qty; public string Notes; public double PayQty; public bool Solo, DayWage; public long Crew; }

        /// <summary>برش is paid per day as a crew: each item's bundles of the day are shared equally by everyone who cut that day.
        /// «تکی» (any task) that day: he worked alone, gets his own quantity and, for برش, is not in that day's crew.
        /// «روز مزد» does not change the piece money (user 2026-12-11: he gets both); it only makes that day a day-wage day in کارکرد و حقوق.
        /// «گروه» (برش, 1.9.35): people with the same number that day cut together; each group shares only its own bundles; no number = the day's main crew.
        /// A flag on any of his rows of that task and day covers all of them.</summary>
        static List<Entry> ShareCut(List<Entry> entries)
        {
            var outl = new List<Entry>();
            Func<Entry, string> key = x => x.D + "|" + x.E.Id + "|" + x.W.Group;
            var solo = new HashSet<string>(entries.Where(x => x.Solo).Select(key));
            var wage = new HashSet<string>(entries.Where(x => x.DayWage).Select(key));
            foreach (var x in entries) x.DayWage = wage.Contains(key(x));
            var crewNo = entries.Where(x => x.Crew > 0).GroupBy(key).ToDictionary(g => g.Key, g => g.Max(x => x.Crew));
            Func<Entry, string> crewKey = x => { long n; return x.D + "|" + (crewNo.TryGetValue(key(x), out n) ? n : 0); };
            foreach (var x in entries.Where(x => solo.Contains(key(x)))) { x.Solo = true; x.PayQty = x.Qty ?? 0; outl.Add(x); }
            entries = entries.Where(x => !solo.Contains(key(x))).ToList();
            var totKeys = new List<Tuple<string, Item>>();
            var tot = new Dictionary<Tuple<string, long>, double>();
            var own = new Dictionary<Tuple<string, long, long>, Entry>();
            var crew = new Dictionary<string, List<Emp>>();
            foreach (var x in entries)
            {
                if (x.W.Group != "rebar_cut") { x.PayQty = x.Qty ?? 0; outl.Add(x); continue; }
                var ck = crewKey(x);  // day|group
                var k = Tuple.Create(ck, x.W.Id);
                if (!tot.ContainsKey(k)) { tot[k] = 0; totKeys.Add(Tuple.Create(ck, x.W)); }
                tot[k] += x.Qty ?? 0;
                own[Tuple.Create(x.D, x.W.Id, x.E.Id)] = x;
                List<Emp> c;
                if (!crew.TryGetValue(ck, out c)) crew[ck] = c = new List<Emp>();
                if (!c.Any(e => e.Id == x.E.Id)) c.Add(x.E);
            }
            foreach (var k in totKeys)
            {
                double t = tot[Tuple.Create(k.Item1, k.Item2.Id)];
                var d = k.Item1.Substring(0, k.Item1.IndexOf('|'));
                long g = long.Parse(k.Item1.Substring(d.Length + 1));
                foreach (var e in crew[k.Item1])
                {
                    Entry o;
                    own.TryGetValue(Tuple.Create(d, k.Item2.Id, e.Id), out o);
                    outl.Add(new Entry { W = k.Item2, E = e, D = d, Qty = o != null ? o.Qty : 0, Notes = o != null ? o.Notes : null, PayQty = t / crew[k.Item1].Count,
                        DayWage = wage.Contains(d + "|" + e.Id + "|" + k.Item2.Group), Crew = g });
                }
            }
            return outl.OrderBy(x => x.D, StringComparer.Ordinal).ThenBy(x => x.E.Last ?? "", StringComparer.Ordinal).ToList();
        }

        /// <summary>personnel_sheets(start, end): {title: rows}; "کل" = month totals per person.</summary>
        public static Dictionary<string, List<Row>> PersonnelSheets(string start, string end)
        {
            var tab = PriceTable();
            var items = Items().Values.Where(w => w.PerPerson).ToDictionary(w => w.Id);
            var entries = new List<Entry>();
            foreach (var p in Db.Query(@"SELECT p.work_item_id, p.work_date, p.quantity, p.notes, p.solo, p.day_wage, p.crew, e.id, e.first_name, e.last_name, e.national_id
                    FROM piecework_entry p JOIN employee e ON e.id = p.employee_id WHERE p.work_date BETWEEN ? AND ?
                    ORDER BY p.work_date, e.last_name", start, end))
            {
                Item w;
                if (!items.TryGetValue(L(p["work_item_id"]), out w)) continue;
                entries.Add(new Entry { W = w, D = (string)p["work_date"], Qty = p["quantity"] == null ? (double?)null : D(p["quantity"]), Notes = (string)p["notes"], Solo = Truthy(p["solo"]), DayWage = Truthy(p["day_wage"]), Crew = L(p["crew"]),
                    E = new Emp { Id = L(p["id"]), First = (string)p["first_name"], Last = (string)p["last_name"], Nid = (string)p["national_id"] } });
            }
            var rowKeys = new List<Tuple<string, long, string>>();
            var rows = new Dictionary<Tuple<string, long, string>, Row>();
            var kolKeys = new List<long>();
            var kol = new Dictionary<long, Row>();
            foreach (var x in ShareCut(entries))
            {
                var k = Tuple.Create(x.W.Group, x.E.Id, x.D);
                Row r;
                if (!rows.TryGetValue(k, out r))
                {
                    rows[k] = r = new Row { { "name", x.E.Name }, { "national_id", x.E.Nid }, { "date", x.D }, { "employee_id", x.E.Id }, { "total", 0L }, { "notes", null } };
                    rowKeys.Add(k);
                }
                var money = Value(tab, x.W, x.D, x.PayQty);
                if (x.Qty.HasValue && x.Qty.Value != 0) r["q_" + x.W.Code] = (r.ContainsKey("q_" + x.W.Code) ? D(r["q_" + x.W.Code]) : 0) + x.Qty.Value;
                r["m_" + x.W.Code] = (r.ContainsKey("m_" + x.W.Code) ? L(r["m_" + x.W.Code]) : 0) + (money ?? 0);
                r["total"] = L(r["total"]) + (money ?? 0);
                r["notes"] = r["notes"] ?? x.Notes;
                if (x.Solo) r["solo"] = true;
                if (x.DayWage) r["day_wage"] = true;
                if (x.Crew > 0) r["crew"] = x.Crew;
                Row kr;
                if (!kol.TryGetValue(x.E.Id, out kr))
                {
                    kol[x.E.Id] = kr = new Row { { "name", x.E.Name }, { "national_id", x.E.Nid }, { "total", 0L } };
                    foreach (var g in PersonSheets) kr[g[1]] = 0L;
                    kolKeys.Add(x.E.Id);
                }
                kr[x.W.Group] = L(kr[x.W.Group]) + (money ?? 0);
                kr["q_" + x.W.Group] = (kr.ContainsKey("q_" + x.W.Group) ? D(kr["q_" + x.W.Group]) : 0) + (x.Qty ?? 0);
                kr["total"] = L(kr["total"]) + (money ?? 0);
            }
            var sheets = new Dictionary<string, List<Row>>();
            foreach (var g in PersonSheets) sheets[g[0]] = rowKeys.Where(k => k.Item1 == g[1]).Select(k => rows[k]).ToList();
            sheets["کل"] = kolKeys.Select(k => kol[k]).OrderBy(r => -L(r["total"])).ToList();
            return sheets;
        }

        public static List<Item> SheetItems(string group)
        {
            return Items().Values.Where(w => w.PerPerson && w.Group == group).OrderBy(w => w.Sort).ToList();
        }

        // ---------------------------------------------------------------- contractors: contractor_sheet / contractor_pay / contractor_summary
        public static List<Item> KindItems(string kind) { return Items().Values.Where(w => w.Group == kind && w.Active).OrderBy(w => w.Sort).ToList(); }

        public static List<Row> ContractorSheet(string start, string end, string kind)
        {
            var tab = PriceTable();
            var byId = KindItems(kind).ToDictionary(w => w.Id);
            long price = ServicePrice();
            var outl = new List<Row>();
            var reps = Db.Query("SELECT id, report_date, contractor_id, headcount, transport_count, notes FROM daily_report WHERE report_date BETWEEN ? AND ? AND contractor_id IN (" + In(KindIds(kind)) + ") ORDER BY report_date", start, end);
            var lines = Db.Query("SELECT l.report_id, l.work_item_id, l.quantity FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id WHERE r.report_date BETWEEN ? AND ? ORDER BY l.id", start, end)
                .ToLookup(l => L(l["report_id"]));
            foreach (var rep in reps)
            {
                var d = (string)rep["report_date"];
                var r = new Row { { "id", rep["id"] }, { "date", d }, { "contractor_id", rep["contractor_id"] }, { "headcount", rep["headcount"] },
                                  { "transport", rep["transport_count"] }, { "notes", rep["notes"] }, { "total", 0L } };
                foreach (var ln in lines[L(rep["id"])])
                {
                    Item w;
                    if (!byId.TryGetValue(L(ln["work_item_id"]), out w)) continue;
                    r["q_" + w.Code] = ln["quantity"];
                    var m = Value(tab, w, d, D(ln["quantity"]));
                    r["m_" + w.Code] = m;
                    r["total"] = L(r["total"]) + (m ?? 0);
                }
                if (kind == "basket")
                {
                    long sc = L(rep["transport_count"]) * price;
                    r["service_cost"] = sc == 0 ? (object)null : sc;
                    r["total"] = L(r["total"]) + sc;
                }
                outl.Add(r);
            }
            return outl;
        }

        public static List<Row> ContractorPay(string start, string end, string kind)
        {
            var tab = PriceTable();
            var items = Items();
            var cids = In(KindIds(kind));
            var acc = new Dictionary<string, Row>();
            var keys = new List<Tuple<long, long, long, string>>();
            foreach (var ln in Db.Query(@"SELECT l.quantity, r.report_date, l.work_item_id FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id
                    JOIN work_item w ON w.id = l.work_item_id WHERE r.report_date BETWEEN ? AND ? AND r.contractor_id IN (" + cids + ") AND w.\"group\" = ? ORDER BY l.id", start, end, kind))
            {
                if (!Truthy(ln["quantity"])) continue;
                var w = items[L(ln["work_item_id"])];
                var h = Hit(tab, w.Id, (string)ln["report_date"]);
                long? unit = h == null ? (long?)null : h.Unit;
                string basis = h == null ? null : h.Basis;
                var k = Tuple.Create(w.Sort, w.Id, unit ?? 0, basis);
                var ks = k.ToString();
                Row r;
                if (!acc.TryGetValue(ks, out r))
                {
                    int len = Length(w.Code, basis);
                    acc[ks] = r = new Row { { "item", w.Title }, { "quantity", 0.0 }, { "meters", null }, { "unit_price", unit }, { "_len", len },
                        { "piece_price", unit.HasValue ? (object)(unit.Value * len) : null },
                        { "basis", basis == "per_meter" ? "هر متر" : basis == "per_piece" ? "هر عدد" : "قیمت ثبت نشده" }, { "amount", null } };
                    keys.Add(k);
                }
                r["quantity"] = D(r["quantity"]) + D(ln["quantity"]);
            }
            long services = L(Db.Scalar("SELECT SUM(transport_count) FROM daily_report WHERE report_date BETWEEN ? AND ? AND contractor_id IN (" + cids + ")", start, end));
            var rows = new List<Row>();
            foreach (var k in keys.OrderBy(k => k.Item1).ThenBy(k => k.Item2).ThenBy(k => k.Item3))
            {
                var r = acc[k.ToString()];
                int n = (int)r["_len"];
                r.Remove("_len");
                if ((string)r["basis"] == "هر متر") r["meters"] = D(r["quantity"]) * n;
                if (r["unit_price"] != null) r["amount"] = Round(D(r["quantity"]) * n * L(r["unit_price"]));
                rows.Add(r);
            }
            if (kind == "basket" && services != 0)
            {
                long price = ServicePrice();
                rows.Add(new Row { { "item", "سرویس ایاب‌وذهاب" }, { "quantity", services }, { "meters", null }, { "unit_price", price }, { "piece_price", null },
                                   { "basis", "هر سرویس" }, { "amount", services * price } });
            }
            return rows;
        }

        public static object ContractorSummary(string kind, int year, int upto)
        {
            var months = new List<int>();
            var sheets = new List<List<Row>>();
            for (int m = 1; m <= upto; m++)
            {
                var mr = MonthRange(year, m);
                var rows = ContractorSheet(mr[0], mr[1], kind);
                if (rows.Count > 0) { months.Add(m); sheets.Add(rows); }
            }
            var outl = new List<Row>();
            if (months.Count == 0) return new { months, rows = outl };
            var main = KindItems(kind);
            Func<string, Func<List<Row>, double>, bool, Row> row = (label, f, money) =>
            {
                var r = new Row { { "label", label } };
                double tot = 0;
                for (int i = 0; i < sheets.Count; i++) { var v = f(sheets[i]); r["m" + i] = v; tot += v; }
                r["total"] = tot;
                if (money) r["_accent"] = true;
                return r;
            };
            Func<Row, string, double> q = (r, key) => r.ContainsKey(key) ? D(r[key]) : 0;
            foreach (var w in main)
            {
                var p = w.Code.Split('_');
                var code = w.Code;
                outl.Add(row("پارت " + p[1][1] + " – " + p[2] + " متری", rows => rows.Sum(r => q(r, "q_" + code)), false));
            }
            outl.Add(row("متراژ کل (متر)", rows => rows.Sum(r => main.Sum(w => q(r, "q_" + w.Code) * Length(w.Code, "per_meter"))), false));
            outl.Add(row("نفر روز", rows => rows.Sum(r => D(r["headcount"])), false));
            if (kind == "basket") outl.Add(row("تعداد سرویس", rows => rows.Sum(r => D(r["transport"])), false));
            foreach (var len in main.Select(w => w.Code.Substring(w.Code.LastIndexOf('_') + 1)).Distinct().OrderBy(s => s, StringComparer.Ordinal))
            {
                var codes = main.Where(w => w.Code.EndsWith("_" + len)).Select(w => w.Code).ToList();
                outl.Add(row("مبلغ " + len + " متری", rows => rows.Sum(r => codes.Sum(c => q(r, "m_" + c))), true));
            }
            if (kind == "basket") outl.Add(row("هزینه سرویس", rows => rows.Sum(r => D(r["service_cost"])), true));
            outl.Add(row("جمع کل (ریال)", rows => rows.Sum(r => D(r["total"])), true));
            return new { months, rows = outl };
        }

        // ---------------------------------------------------------------- payroll: _app_months / _calc / compute_payroll / ensure_payroll
        static readonly string[] PayInputs = { "contract_days", "disciplinary_h", "hourly_deduction_h", "incentive_ot_h", "hourly_ot_h", "bonus" };
        // a month from a «کارکرد» file is never recomputed, so there these counts are typed values too (1.9.78)
        static readonly string[] ImportInputs = { "daily_wage", "attendance_days", "piecework_amount" };
        const string ManualCdays = "روز کنتراتی دستی";
        // paid outside this app (managers: احمدرضا کاروان، عنایت اله محمودیان مهر): attendance only, never on money pages (user 2026-12-08)
        public const string NoMoney = "e.national_id NOT IN ('1284721191','4240090954')";
        static readonly Dictionary<string, long> FixedPay = new Dictionary<string, long> { { "1741869137", 750000000 } };  // مصطفی داودی

        static List<int[]> AppMonths(int[] until)
        {
            var t = TodayYM();
            if (K(t[0], t[1]) < K(until[0], until[1])) until = t;
            var last = Db.Query("SELECT year, month FROM payroll_record WHERE source = 'import' ORDER BY year DESC, month DESC LIMIT 1");
            int[] lm;
            if (last.Count > 0) lm = new[] { (int)L(last[0]["year"]), (int)L(last[0]["month"]) };
            else
            {
                var first = Db.Scalar("SELECT MIN(work_date) FROM attendance") as string;
                if (first == null) return new List<int[]>();
                var j = YM(first);
                lm = j[1] > 1 ? new[] { j[0], j[1] - 1 } : new[] { j[0] - 1, 12 };
            }
            var outl = new List<int[]>();
            for (var ym = Next(lm[0], lm[1]); K(ym[0], ym[1]) <= K(until[0], until[1]); ym = Next(ym[0], ym[1])) outl.Add(ym);
            return outl;
        }

        static void Calc(Row r, string nid)
        {
            Func<string, double> g = k => D(r[k]);
            // کسر انضباطی removed from کارکرد و حقوق (user 2026-12-08): no longer deducted, column hidden
            double hours = Math.Max(0, g("attendance_days") - g("contract_days")) * 10 -  // more contract days than حضور must not eat his piece money
                   g("hourly_deduction_h") + g("incentive_ot_h") + g("hourly_ot_h");
            r["final_hours"] = hours;
            if (FixedPay.ContainsKey(nid)) r["final_pay"] = FixedPay[nid] + L(r["bonus"]);
            else r["final_pay"] = Truthy(r["daily_wage"]) ? (object)(Round(hours * L(r["daily_wage"]) / 10) + L(r["piecework_amount"]) + L(r["bonus"])) : null;
        }

        static readonly string[] PayCols = { "daily_wage", "attendance_days", "contract_days", "disciplinary_h", "hourly_deduction_h", "incentive_ot_h", "hourly_ot_h", "final_hours", "piecework_amount", "bonus", "final_pay" };

        /// <param name="only">recompute just this person, even in a month imported from «کارکرد» (the others stay as imported)</param>
        public static void ComputePayroll(int year, int month, long only = 0)
        {
            var ab = MonthRange(year, month);
            string a = ab[0], b = ab[1];
            if (only == 0 && L(Db.Scalar("SELECT COUNT(*) FROM payroll_record WHERE year=? AND month=? AND source='import'", year, month)) > 0) return;
            var kol = new Dictionary<string, long>();
            foreach (var r in PersonnelSheets(a, b)["کل"]) kol[(string)r["national_id"]] = L(r["total"]);
            var mah = Db.Scalar("SELECT id FROM contractor WHERE workshop_label = 'محمودیان'");
            // a «روز مزد» day pays the day wage even when حضور wasn't marked that day (user 2026-12-17)
            var present = Db.Query(@"SELECT employee_id, COUNT(*) AS n FROM (SELECT employee_id, work_date FROM attendance WHERE work_date BETWEEN ? AND ? AND status='present'
                    UNION SELECT employee_id, work_date FROM piecework_entry WHERE work_date BETWEEN ? AND ? AND day_wage = 1) GROUP BY employee_id", a, b, a, b)
                .ToDictionary(r => L(r["employee_id"]), r => L(r["n"]));
            // روز کنتراتی = his تولید پرسنل days in the month, not matched to حضور day by day (user 2026-12-17); a «روز مزد» day doesn't count
            var pdays = Db.Query(@"SELECT p.employee_id, COUNT(DISTINCT p.work_date) AS n FROM piecework_entry p WHERE p.work_date BETWEEN ? AND ?
                    AND NOT EXISTS (SELECT 1 FROM piecework_entry q WHERE q.employee_id = p.employee_id AND q.work_date = p.work_date AND q.day_wage = 1)
                    GROUP BY p.employee_id", a, b).ToDictionary(r => L(r["employee_id"]), r => L(r["n"]));
            var have = Db.Query("SELECT * FROM payroll_record WHERE year=? AND month=?", year, month).ToDictionary(r => L(r["employee_id"]));
            var ids = new HashSet<long>(present.Keys.Concat(pdays.Keys).Concat(have.Keys));
            string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ".000000";
            foreach (var e in Db.Query("SELECT id, national_id FROM employee WHERE contractor_id IS ? ORDER BY id", mah))
            {
                long eid = L(e["id"]);
                if (!ids.Contains(eid) || (only != 0 && eid != only)) continue;
                Row r;
                bool isNew = !have.TryGetValue(eid, out r);
                if (isNew) r = new Row { { "notes", null }, { "bonus", null }, { "contract_days", null }, { "disciplinary_h", null }, { "hourly_deduction_h", null }, { "incentive_ot_h", null }, { "hourly_ot_h", null } };
                var before = PayCols.ToDictionary(c => c, c => r.ContainsKey(c) ? r[c] : null);
                var wage = Db.Query(@"SELECT daily_wage FROM wage_rate WHERE employee_id = ? AND effective_from <= ? AND (effective_to IS NULL OR effective_to >= ?)
                        ORDER BY effective_from DESC", eid, b, a);
                r["daily_wage"] = wage.Count > 0 ? wage[0]["daily_wage"] : null;
                r["attendance_days"] = present.ContainsKey(eid) ? present[eid] : 0L;
                if ((r["notes"] as string) != ManualCdays) r["contract_days"] = pdays.ContainsKey(eid) ? pdays[eid] : 0L;
                r["piecework_amount"] = kol.ContainsKey((string)e["national_id"]) ? kol[(string)e["national_id"]] : 0L;
                Calc(r, (string)e["national_id"]);
                if (isNew)
                    Db.Exec(@"INSERT INTO payroll_record(employee_id, year, month, daily_wage, contract_days, attendance_days, disciplinary_h, hourly_deduction_h,
                            incentive_ot_h, hourly_ot_h, final_hours, piecework_amount, advance, final_pay, source, notes, created_at, updated_at)
                            VALUES(?,?,?,?,?,?,?,?,?,?,?,?,NULL,?,'app',NULL,?,?)", eid, year, month, r["daily_wage"], Dbl(r["contract_days"]), Dbl(r["attendance_days"]),
                            Dbl(r["disciplinary_h"]), Dbl(r["hourly_deduction_h"]), Dbl(r["incentive_ot_h"]), Dbl(r["hourly_ot_h"]), Dbl(r["final_hours"]),
                            r["piecework_amount"], r["final_pay"], now, now);
                else if (PayCols.Any(c => !Same(before[c], r[c])))
                    Db.Exec(@"UPDATE payroll_record SET daily_wage=?, contract_days=?, attendance_days=?, final_hours=?, piecework_amount=?, final_pay=?, updated_at=? WHERE id=?",
                            r["daily_wage"], Dbl(r["contract_days"]), Dbl(r["attendance_days"]), Dbl(r["final_hours"]), r["piecework_amount"], r["final_pay"], now, r["id"]);
            }
        }
        static object Dbl(object v) { return v == null ? null : (object)Convert.ToDouble(v); }  // Float columns are REAL, as SQLAlchemy writes them
        static bool Same(object a, object b) { return a == null || b == null ? a == b : Convert.ToDouble(a) == Convert.ToDouble(b); }

        /// <summary>1.9.64, once: one person's مهر 1405 piece money in «کارکرد مهر.xlsx» did not match تولید پرسنل; the user asked to
        /// recalculate only him with the app (2026-12-18). Backup first; old values kept in notes and the audit log.</summary>
        public static void RecalcOnce()
        {
            if (Db.Scalar("SELECT 1 FROM app_setting WHERE key='recalc_1405_7'") != null) return;
            var r = Db.Query("SELECT * FROM payroll_record WHERE employee_id=14 AND year=1405 AND month=7 AND source='import' AND notes='ورود از کارکرد مهر.xlsx'").FirstOrDefault();
            if (r != null)
            {
                Backup.Create("pre_recalc");
                ComputePayroll(1405, 7, 14);
                var n = Db.Query("SELECT * FROM payroll_record WHERE id=?", r["id"])[0];
                Db.Exec("UPDATE payroll_record SET notes=? WHERE id=?", string.Format("{0} — با برنامه دوباره حساب شد؛ قبلی: پیس‌کاری {1:N0}، حقوق نهایی {2:N0}",
                        r["notes"], L(r["piecework_amount"]), L(r["final_pay"])), r["id"]);
                Func<Row, string> j = x => Api.PyJson(new Row { { "contract_days", x["contract_days"] }, { "piecework_amount", x["piecework_amount"] }, { "final_pay", x["final_pay"] } });
                Api.AddAudit("update", "payroll", "PayrollRecord", L(r["id"]), j(r), j(n), "recalculated from تولید پرسنل (user request)", "مهر ۱۴۰۵ یک نفر با برنامه دوباره حساب شد");
                Log.Write("recalc 1405/7 row " + r["id"] + ": " + r["final_pay"] + " -> " + n["final_pay"]);
            }
            Db.Exec("INSERT INTO app_setting(key, value) VALUES('recalc_1405_7', '1')");
        }

        /// <summary>1.9.68, once: the user asked (2026-12-18) to recalculate all of آبان 1405 for everyone from today's تولید پرسنل. Backup first.</summary>
        public static void RecalcAbanOnce()
        {
            if (Db.Scalar("SELECT 1 FROM app_setting WHERE key='recalc_1405_8'") != null) return;
            if (Db.Scalar("SELECT 1 FROM payroll_record WHERE year=1405 AND month=8") != null)  // a new workplace has no آبان: nothing to back up or redo
            {
                Backup.Create("pre_recalc");
                ComputePayroll(1405, 8);
                Api.AddAudit("update", "payroll", "PayrollRecord", null, null, null, "recalculated all of 1405/8 (user request)", "آبان ۱۴۰۵ برای همه دوباره حساب شد");
                Log.Write("recalc 1405/8 done");
            }
            Db.Exec("INSERT INTO app_setting(key, value) VALUES('recalc_1405_8', '1')");
        }

        public static void EnsurePayroll(int[] until) { foreach (var ym in AppMonths(until)) ComputePayroll(ym[0], ym[1]); }

        public static void SetPayrollInput(long employeeId, int year, int month, string key, double? value)
        {
            if (value < 0) throw new ArgumentException("مقدار منفی مجاز نیست");
            var rs = Db.Query("SELECT * FROM payroll_record WHERE employee_id=? AND year=? AND month=?", employeeId, year, month);
            if (rs.Count == 0) throw new ArgumentException("برای این نفر در این ماه حقوقی ساخته نشده؛ اول حضور یا تولیدش را ثبت کنید");
            bool import = (string)rs[0]["source"] == "import";
            if (!PayInputs.Contains(key) && !(import && ImportInputs.Contains(key))) throw new ArgumentException("این ستون قابل ویرایش نیست");
            var r = rs[0];
            if (import) { SetImported(r, key, value ?? 0); return; }
            object old = r[key];
            string notes = key == "contract_days" ? (value.HasValue ? ManualCdays : null) : (string)r["notes"];
            Db.Exec("UPDATE payroll_record SET " + key + "=?, notes=?, updated_at=? WHERE id=?", value ?? 0, notes, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ".000000", r["id"]);
            Api.AddAudit("update", "payroll", "PayrollRecord", L(r["id"]), Api.PyJson(new Row { { key, old } }), Api.PyJson(new Row { { key, value } }),
                         null, "کارکرد " + year + "/" + month.ToString("00"));
            ComputePayroll(year, month);
        }

        /// <summary>One typed value of one person in an imported month: ساعت نهایی and حقوق نهایی move only by the difference it makes; nothing is counted again from حضور or تولید.</summary>
        static void SetImported(Row r, string key, double value)
        {
            var nid = (string)Db.Scalar("SELECT national_id FROM employee WHERE id=?", r["employee_id"]);
            object v = key == "daily_wage" || key == "piecework_amount" || key == "bonus" ? (object)Round(value) : value;
            Row was = new Row(r), now = new Row(r); now[key] = v;
            Calc(was, nid); Calc(now, nid);
            double hours = D(r["final_hours"]) + D(now["final_hours"]) - D(was["final_hours"]);
            long pay = L(r["final_pay"]) + L(now["final_pay"]) - L(was["final_pay"]);
            Db.Exec("UPDATE payroll_record SET " + key + "=?, final_hours=?, final_pay=?, updated_at=? WHERE id=?", v, hours, pay, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ".000000", r["id"]);
            Api.AddAudit("update", "payroll", "PayrollRecord", L(r["id"]), Api.PyJson(new Row { { key, r[key] }, { "final_pay", r["final_pay"] } }), Api.PyJson(new Row { { key, v }, { "final_pay", pay } }),
                         null, "کارکرد " + r["year"] + "/" + Convert.ToInt32(r["month"]).ToString("00") + " (ماه واردشده از فایل)");
        }

        // ---------------------------------------------------------------- payroll_month / carried_debt
        public static List<Row> PayrollMonth(int year, int month)
        {
            EnsurePayroll(new[] { year, month });
            var mr = MonthRange(year, month);
            var adv = AdvanceTotals(mr[0], mr[1]);
            var debt = CarriedDebt(year, month);
            // «روز مزد» days with no حاضر mark in حضور و غیاب (they still pay, see ComputePayroll; the user fixes حضور by hand)
            var dwNoAtt = Db.Query(@"SELECT p.employee_id, COUNT(DISTINCT p.work_date) AS n FROM piecework_entry p WHERE p.work_date BETWEEN ? AND ? AND p.day_wage = 1
                    AND NOT EXISTS (SELECT 1 FROM attendance t WHERE t.employee_id = p.employee_id AND t.work_date = p.work_date AND t.status = 'present')
                    GROUP BY p.employee_id", mr[0], mr[1]).ToDictionary(r => L(r["employee_id"]), r => L(r["n"]));
            var outl = new List<Row>();
            foreach (var p in Db.Query(@"SELECT p.*, e.id AS eid, e.first_name, e.last_name, e.national_id, e.job_title FROM payroll_record p
                    JOIN employee e ON e.id = p.employee_id WHERE p.year=? AND p.month=? AND " + NoMoney + " ORDER BY e.last_name", year, month))
            {
                long eid = L(p["eid"]);
                long a = adv.ContainsKey(eid) && adv[eid] != 0 ? adv[eid] : L(p["advance"]);
                long d = debt.ContainsKey(eid) ? debt[eid] : 0;
                long net = L(p["final_pay"]) - a - d;
                var row = new Row { { "employee_id", eid }, { "name", (p["first_name"] + " " + p["last_name"]).Trim() }, { "national_id", p["national_id"] }, { "job", p["job_title"] } };
                foreach (var c in PayCols) row[c] = p[c];
                row["source"] = p["source"];
                row["wage_days"] = p["attendance_days"] == null ? null : (object)(Convert.ToDouble(p["attendance_days"]) - (p["contract_days"] == null ? 0 : Convert.ToDouble(p["contract_days"])));
                row["advance"] = a; row["debt"] = d; row["net_pay"] = net;
                row["_color"] = net < 0 ? "bad" : null;
                if ((string)p["source"] == "app" && p["final_pay"] == null) { row["_color"] = "warn"; row["_tip"] = "مزد روزانه این نفر ثبت نشده؛ حقوق حساب نشد (از صفحه مزد وارد کنید)"; }
                else if ((p["notes"] as string) == ManualCdays) row["_tip"] = "روز کنتراتی دستی وارد شده؛ برای شمارش خودکار خانه را خالی کنید";
                if (p["contract_days"] != null && p["attendance_days"] != null && Convert.ToDouble(p["contract_days"]) > Convert.ToDouble(p["attendance_days"]))
                { row["_color"] = "warn"; row["_tip"] = "روز کنتراتی از روز حضور بیشتر است؛ حضور این نفر کامل ثبت نشده (از حضور و غیاب درست کنید)"; row["att_short"] = true; }
                if (dwNoAtt.ContainsKey(eid))
                { row["_color"] = "warn"; row["_tip"] = dwNoAtt[eid] + " روز «روز مزد» در تولید پرسنل بدون حضور در حضور و غیاب"; row["dw_no_att"] = dwNoAtt[eid]; }
                outl.Add(row);
            }
            return outl;
        }

        public static Dictionary<long, long> CarriedDebt(int year, int month)
        {
            EnsurePayroll(month > 1 ? new[] { year, month - 1 } : new[] { year - 1, 12 });
            string start = MonthRange(year, month)[0];
            var per = new Dictionary<Tuple<long, int>, long[]>();
            foreach (var r in Db.Query("SELECT employee_id, year, month, final_pay, advance FROM payroll_record WHERE year*100+month < ?", K(year, month)))
                per[Tuple.Create(L(r["employee_id"]), K((int)L(r["year"]), (int)L(r["month"])))] = new[] { L(r["final_pay"]), L(r["advance"]) };
            var adv = new Dictionary<Tuple<long, int>, long>();
            foreach (var r in Db.Query("SELECT employee_id, paid_on, amount, deducted_on FROM advance WHERE paid_on < ?", start))
            {
                if (r["deducted_on"] != null) continue;  // ticked «کسر شد»: settled outside this app
                var j = YM((string)r["paid_on"]);
                var k = Tuple.Create(L(r["employee_id"]), K(j[0], j[1]));
                adv[k] = (adv.ContainsKey(k) ? adv[k] : 0) + L(r["amount"]);
            }
            var debt = new Dictionary<long, long>();
            // months in order; within a month the people are independent of each other
            foreach (var k in per.Keys.Union(adv.Keys).OrderBy(k => k.Item2))
            {
                long[] po = per.ContainsKey(k) ? per[k] : new long[] { 0, 0 };
                long a = adv.ContainsKey(k) && adv[k] != 0 ? adv[k] : po[1];
                long net = po[0] - a - (debt.ContainsKey(k.Item1) ? debt[k.Item1] : 0);
                debt[k.Item1] = net < 0 ? -net : 0;
            }
            return debt.Where(kv => kv.Value != 0).ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        // ---------------------------------------------------------------- advances (مساعده)
        public static Dictionary<long, long> AdvanceTotals(string start, string end)
        {
            return Db.Query("SELECT employee_id, SUM(amount) AS s FROM advance WHERE paid_on BETWEEN ? AND ? AND deducted_on IS NULL GROUP BY employee_id", start, end)
                .ToDictionary(r => L(r["employee_id"]), r => L(r["s"]));
        }

        static HashSet<string> PayrollKeys()
        {
            return new HashSet<string>(Db.Query("SELECT employee_id, year, month FROM payroll_record").Select(r => r["employee_id"] + "/" + r["year"] + "/" + r["month"]));
        }

        static Row AdvanceStatus(Row a, HashSet<string> paid)
        {
            var j = YM((string)a["paid_on"]);
            if (a["deducted_on"] != null) return new Row { { "deducted", true }, { "status", "کسر شد (تیک)" } };
            if (paid.Contains(a["employee_id"] + "/" + j[0] + "/" + j[1])) return new Row { { "deducted", true }, { "status", "کسر از حقوق " + j[0] + "/" + j[1].ToString("00") } };
            return new Row { { "deducted", false }, { "status", "باز – کسر نشده" }, { "_color", "warn" } };
        }

        public static List<Row> ListAdvances(string start, string end)
        {
            var paid = PayrollKeys();
            var outl = new List<Row>();
            foreach (var a in Db.Query(@"SELECT a.*, e.first_name, e.last_name, e.national_id, e.job_title FROM advance a JOIN employee e ON e.id = a.employee_id
                    WHERE a.paid_on BETWEEN ? AND ? AND " + NoMoney + " ORDER BY a.paid_on DESC", start, end))
            {
                var r = new Row { { "id", a["id"] }, { "date", a["paid_on"] }, { "name", (a["first_name"] + " " + a["last_name"]).Trim() }, { "national_id", a["national_id"] },
                    { "job", a["job_title"] }, { "amount", a["amount"] }, { "account", a["account"] }, { "receipt", a["receipt"] }, { "notes", a["notes"] } };
                foreach (var kv in AdvanceStatus(a, paid)) r[kv.Key] = kv.Value;
                outl.Add(r);
            }
            return outl;
        }

        public static int SetDeducted(IEnumerable<long> ids, bool deducted)
        {
            int n = 0;
            foreach (var a in Db.Query("SELECT id, deducted_on FROM advance WHERE id IN (" + In(ids) + ")"))
            {
                var old = a["deducted_on"] as string;
                var nw = deducted ? (old ?? Today) : null;
                if (nw == old) continue;
                Db.Exec("UPDATE advance SET deducted_on=?, updated_at=? WHERE id=?", nw, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ".000000", a["id"]);
                Api.AddAudit("update", "advances", "Advance", L(a["id"]), Api.PyJson(new Row { { "deducted_on", old ?? "None" } }),
                             Api.PyJson(new Row { { "deducted_on", nw ?? "None" } }), null, deducted ? "مساعده کسر شد" : "مساعده کسر نشده");
                n++;
            }
            return n;
        }

        public static List<Row> AdvanceBalances()
        {
            var t = TodayYM();
            var owed = CarriedDebt(t[1] == 12 ? t[0] + 1 : t[0], t[1] % 12 + 1);
            var paid = PayrollKeys();
            var per = new Dictionary<long, Row>();
            var order = new List<long>();
            foreach (var a in Db.Query(@"SELECT a.*, e.first_name, e.last_name, e.national_id, e.job_title FROM advance a JOIN employee e ON e.id = a.employee_id WHERE " + NoMoney + " ORDER BY a.paid_on"))
            {
                long eid = L(a["employee_id"]);
                Row r;
                if (!per.TryGetValue(eid, out r))
                {
                    per[eid] = r = new Row { { "employee_id", eid }, { "name", (a["first_name"] + " " + a["last_name"]).Trim() }, { "national_id", a["national_id"] },
                        { "job", a["job_title"] }, { "open_count", 0L }, { "open_amount", 0L }, { "total", 0L }, { "last", null }, { "open_ids", new List<long>() } };
                    order.Add(eid);
                }
                r["total"] = L(r["total"]) + L(a["amount"]);
                r["last"] = a["paid_on"];
                if (!(bool)AdvanceStatus(a, paid)["deducted"])
                {
                    r["open_count"] = L(r["open_count"]) + 1;
                    r["open_amount"] = L(r["open_amount"]) + L(a["amount"]);
                    ((List<long>)r["open_ids"]).Add(L(a["id"]));
                }
            }
            foreach (var r in per.Values)
            {
                r["owed"] = owed.ContainsKey(L(r["employee_id"])) ? owed[L(r["employee_id"])] : 0L;
                if (L(r["owed"]) != 0) r["_color"] = "bad";
            }
            return order.Select(k => per[k]).OrderBy(r => -L(r["owed"])).ThenBy(r => -L(r["open_amount"])).ThenBy(r => (string)r["name"], StringComparer.Ordinal).ToList();
        }

        public static void SaveAdvance(string paidOn, long employeeId, long amount, string account, string notes)
        {
            if (paidOn == null || employeeId == 0) throw new ArgumentException("تاریخ و پرسنل الزامی است");
            if (amount <= 0) throw new ArgumentException("مبلغ باید بیشتر از صفر باشد");
            string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ".000000";
            Db.Exec("INSERT INTO advance(employee_id, paid_on, amount, account, receipt, notes, source, deducted_on, created_at, updated_at) VALUES(?,?,?,?,NULL,?,'manual',NULL,?,?)",
                    employeeId, paidOn, amount, account, notes, now, now);
            Api.AddAudit("create", "advances", "Advance", L(Db.Scalar("SELECT last_insert_rowid()")), null, null, null, "مساعده " + amount.ToString("#,0") + " ریال");
        }

        public static List<int[]> PayrollMonths()
        {
            EnsurePayroll(new[] { 9999, 12 });
            return Db.Query("SELECT DISTINCT year, month FROM payroll_record ORDER BY year DESC, month DESC").Select(r => new[] { (int)L(r["year"]), (int)L(r["month"]) }).ToList();
        }

        public static int[] LatestMonth()
        {
            string best = null;
            foreach (var sql in new[] { "SELECT MAX(report_date) FROM daily_report WHERE report_date <= ?", "SELECT MAX(work_date) FROM attendance WHERE work_date <= ?",
                                        "SELECT MAX(work_date) FROM piecework_entry WHERE work_date <= ?" })
            {
                var d = Db.Scalar(sql, Today) as string;
                if (d != null && (best == null || string.CompareOrdinal(d, best) > 0)) best = d;
            }
            return best == null ? null : YM(best);
        }

        public static int[] LatestAdvanceMonth()
        {
            var d = Db.Scalar("SELECT MAX(paid_on) FROM advance WHERE paid_on <= ?", Today) as string;
            return d == null ? null : YM(d);
        }

        // ---------------------------------------------------------------- pay_day
        public static object PayDay(int[] start, int[] end)
        {
            var months = new List<int[]>();
            for (var ym = start; K(ym[0], ym[1]) <= K(end[0], end[1]); ym = Next(ym[0], ym[1])) months.Add(ym);
            if (months.Count == 0) return new { months, rows = new List<Row>() };
            EnsurePayroll(months[months.Count - 1]);
            var debt = CarriedDebt(months[0][0], months[0][1]);
            var adv = AdvanceTotals(MonthRange(months[0][0], months[0][1])[0], MonthRange(months[months.Count - 1][0], months[months.Count - 1][1])[1]);
            var rows = new Dictionary<long, Row>();
            var order = new List<long>();
            foreach (var p in Db.Query(@"SELECT p.year, p.month, p.final_pay, p.daily_wage, e.id, e.first_name, e.last_name, e.national_id, e.card_no, e.iban
                    FROM payroll_record p JOIN employee e ON e.id = p.employee_id WHERE p.year*100+p.month BETWEEN ? AND ? AND " + NoMoney + " ORDER BY p.id",
                    K(months[0][0], months[0][1]), K(end[0], end[1])))
            {
                long eid = L(p["id"]);
                Row r;
                if (!rows.TryGetValue(eid, out r))
                {
                    rows[eid] = r = new Row { { "employee_id", eid }, { "name", (p["first_name"] + " " + p["last_name"]).Trim() }, { "national_id", p["national_id"] },
                                              { "card_no", p["card_no"] }, { "iban", p["iban"] } };
                    for (int i = 0; i < months.Count; i++) r["m" + i] = null;
                    order.Add(eid);
                }
                r["m" + months.FindIndex(x => x[0] == L(p["year"]) && x[1] == L(p["month"]))] = p["final_pay"];
                r["daily_wage"] = p["daily_wage"];
            }
            foreach (var kv in rows)
            {
                var r = kv.Value;
                long earned = 0;
                for (int i = 0; i < months.Count; i++) earned += L(r["m" + i]);
                r["earned"] = earned;
                r["advance"] = adv.ContainsKey(kv.Key) ? adv[kv.Key] : 0L;
                r["debt"] = debt.ContainsKey(kv.Key) ? debt[kv.Key] : 0L;
                long net = earned - L(r["advance"]) - L(r["debt"]);
                r["pay"] = Math.Max(net, 0); r["owed"] = Math.Max(-net, 0);
                if (net < 0) r["_color"] = "bad";
            }
            var sorted = order.Select(k => rows[k]).OrderBy(r => -L(r["pay"])).ThenBy(r => L(r["owed"])).ThenBy(r => (string)r["name"], StringComparer.Ordinal).ToList();
            return new { months, rows = sorted };
        }
    }
}
