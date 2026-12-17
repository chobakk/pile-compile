// Excel importer: port of import_service.py (Python 0.3.5). plan_file → preview rows → commit in one transaction.
// Cells arrive as openpyxl gives them (values_only, read_only, 120 columns, ≤3000 rows): string, long, double, bool, DateTime or null.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    /// <summary>Python behaviours the importer's messages and keys depend on.</summary>
    public static class Py
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static bool Truthy(object v)
        {
            if (v == null) return false;
            if (v is bool) return (bool)v;
            if (v is string) return ((string)v).Length > 0;
            if (v is long || v is int) return Convert.ToInt64(v) != 0;
            if (v is double) return (double)v != 0;
            return true;
        }
        /// <summary>str(v).</summary>
        public static string Str(object v)
        {
            if (v == null) return "None";
            if (v is bool) return (bool)v ? "True" : "False";
            if (v is long || v is int) return Convert.ToInt64(v).ToString(Inv);
            if (v is double) return Repr((double)v);
            if (v is DateTime) { var d = (DateTime)v; return d.ToString("yyyy-MM-dd HH:mm:ss", Inv) + (d.Millisecond != 0 ? "." + (d.Ticks % 10000000 / 10).ToString("000000") : ""); }
            return v.ToString();
        }
        /// <summary>str(v or "").</summary>
        public static string StrOr(object v) { return Truthy(v) ? Str(v) : ""; }

        static void Digits(double x, out string digits, out int exp)  // x > 0: x = 0.digits × 10^exp
        {
            var s = x.ToString("R", Inv);
            int e = 0, k = s.IndexOfAny(new[] { 'E', 'e' });
            if (k >= 0) { e = int.Parse(s.Substring(k + 1), Inv); s = s.Substring(0, k); }
            int dot = s.IndexOf('.');
            string intPart = dot < 0 ? s : s.Substring(0, dot), frac = dot < 0 ? "" : s.Substring(dot + 1);
            var all = (intPart + frac).TrimStart('0');
            int lead = (intPart + frac).Length - all.Length;
            exp = intPart.Length - lead + e;
            digits = all.TrimEnd('0');
            if (digits == "") { digits = "0"; exp = 1; }
        }
        /// <summary>repr(float).</summary>
        public static string Repr(double x)
        {
            if (double.IsNaN(x)) return "nan";
            if (double.IsInfinity(x)) return x > 0 ? "inf" : "-inf";
            if (x == 0) return 1 / x < 0 ? "-0.0" : "0.0";
            string sign = x < 0 ? "-" : "", d; int e;
            Digits(Math.Abs(x), out d, out e);
            int dec = e - 1;  // scientific exponent
            if (dec < -4 || dec >= 16)
                return sign + d[0] + (d.Length > 1 ? "." + d.Substring(1) : "") + "e" + (dec < 0 ? "-" : "+") + Math.Abs(dec).ToString("00");
            if (e <= 0) return sign + "0." + new string('0', -e) + d;
            if (e >= d.Length) return sign + d + new string('0', e - d.Length) + ".0";
            return sign + d.Substring(0, e) + "." + d.Substring(e);
        }
        /// <summary>format(x, "g").</summary>
        public static string G(object v)
        {
            double x = Convert.ToDouble(v);
            if (x == 0) return 1 / x < 0 ? "-0" : "0";
            var s = Math.Abs(x).ToString("E5", Inv);  // d.dddddE+xxx, rounded to 6 significant digits
            int e = int.Parse(s.Substring(s.IndexOf('E') + 1), Inv);
            string m = s.Substring(0, s.IndexOf('E')).Replace(".", "");
            string sign = x < 0 ? "-" : "";
            if (e < -4 || e >= 6)
            {
                var mm = (m[0] + "." + m.Substring(1)).TrimEnd('0').TrimEnd('.');
                return sign + mm + "e" + (e < 0 ? "-" : "+") + Math.Abs(e).ToString("00");
            }
            string body = e >= 0 ? m.Substring(0, e + 1) + "." + m.Substring(e + 1) : "0." + new string('0', -e - 1) + m;
            return sign + (body.Contains(".") ? body.TrimEnd('0').TrimEnd('.') : body);
        }
        public static string Comma(long v) { return v.ToString("#,0", Inv); }

        /// <summary>difflib.SequenceMatcher(None, a, b).ratio().</summary>
        public static double Ratio(string a, string b)
        {
            var b2j = new Dictionary<char, List<int>>();
            for (int i = 0; i < b.Length; i++) { List<int> l; if (!b2j.TryGetValue(b[i], out l)) b2j[b[i]] = l = new List<int>(); l.Add(i); }
            if (b.Length >= 200)  // autojunk: popular elements
            {
                int ntest = b.Length / 100 + 1;
                foreach (var k in b2j.Where(kv => kv.Value.Count > ntest).Select(kv => kv.Key).ToList()) b2j.Remove(k);
            }
            int matches = 0;
            var queue = new List<int[]> { new[] { 0, a.Length, 0, b.Length } };
            while (queue.Count > 0)
            {
                var q = queue[queue.Count - 1]; queue.RemoveAt(queue.Count - 1);
                int alo = q[0], ahi = q[1], blo = q[2], bhi = q[3], besti = alo, bestj = blo, bestsize = 0;
                var j2len = new Dictionary<int, int>();
                for (int i = alo; i < ahi; i++)
                {
                    var nj = new Dictionary<int, int>();
                    List<int> js;
                    if (b2j.TryGetValue(a[i], out js))
                        foreach (int j in js)
                        {
                            if (j < blo) continue;
                            if (j >= bhi) break;
                            int prev; j2len.TryGetValue(j - 1, out prev);
                            int k = nj[j] = prev + 1;
                            if (k > bestsize) { besti = i - k + 1; bestj = j - k + 1; bestsize = k; }
                        }
                    j2len = nj;
                }
                while (besti > alo && bestj > blo && b2j.ContainsKey(b[bestj - 1]) && a[besti - 1] == b[bestj - 1]) { besti--; bestj--; bestsize++; }
                while (besti + bestsize < ahi && bestj + bestsize < bhi && b2j.ContainsKey(b[bestj + bestsize]) && a[besti + bestsize] == b[bestj + bestsize]) bestsize++;
                while (besti > alo && bestj > blo && !b2j.ContainsKey(b[bestj - 1]) && a[besti - 1] == b[bestj - 1]) { besti--; bestj--; bestsize++; }
                while (besti + bestsize < ahi && bestj + bestsize < bhi && !b2j.ContainsKey(b[bestj + bestsize]) && a[besti + bestsize] == b[bestj + bestsize]) bestsize++;
                if (bestsize > 0)
                {
                    matches += bestsize;
                    if (alo < besti && blo < bestj) queue.Add(new[] { alo, besti, blo, bestj });
                    if (besti + bestsize < ahi && bestj + bestsize < bhi) queue.Add(new[] { besti + bestsize, ahi, bestj + bestsize, bhi });
                }
            }
            int t = a.Length + b.Length;
            return t > 0 ? 2.0 * matches / t : 1.0;
        }
    }

    public static class Text
    {
        static readonly Dictionary<char, string> ArToFa = new Dictionary<char, string> {
            { 'ي', "ی" }, { 'ى', "ی" }, { 'ك', "ک" }, { 'ة', "ه" }, { 'ۀ', "ه" }, { 'أ', "ا" }, { 'إ', "ا" }, { 'آ', "ا" },
            { '\u200c', "" }, { '\u200f', "" }, { '\u200e', "" }, { ' ', "" } };
        /// <summary>validators.name_key.</summary>
        public static string NameKey(object name)
        {
            var s = Py.StrOr(name);
            var sb = new StringBuilder();
            foreach (char c in s) { string r; if (ArToFa.TryGetValue(c, out r)) sb.Append(r); else sb.Append(c); }
            return sb.ToString().Trim();
        }
        public static string CleanText(object v)
        {
            if (v == null) return null;
            var s = string.Join(" ", Py.Str(v).Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return s == "" ? null : s;
        }
        public static string CleanDigits(object v)
        {
            if (v == null) return null;
            var s = Jalali.En(Py.Str(v)).Trim();
            if (s.EndsWith(".0")) s = s.Substring(0, s.Length - 2);
            s = s.Replace(" ", "").Replace("-", "");
            return s == "" ? null : s;
        }
        public static string NormalizeNid(object v)
        {
            if (v == null) return "";
            var s = Jalali.En(Py.Str(v)).Trim();
            if (s.EndsWith(".0")) s = s.Substring(0, s.Length - 2);
            s = new string(s.Where(char.IsDigit).ToArray());
            return s.Length >= 7 && s.Length <= 10 ? s.PadLeft(10, '0') : s;
        }
        public static bool NidChecksumOk(string nid)
        {
            if (nid.Length != 10 || !nid.All(c => c >= '0' && c <= '9') || nid.Distinct().Count() == 1) return false;
            int s = 0;
            for (int i = 0; i < 9; i++) s += (nid[i] - '0') * (10 - i);
            s %= 11;
            int check = nid[9] - '0';
            return s < 2 ? check == s : check == 11 - s;
        }
        public static bool IsDigitStr(string s) { return s.Length > 0 && s.All(char.IsDigit); }
    }

    public class ImpRow
    {
        public int ExcelRow; public string Label, Detail = "", Action = "create";
        public string DbSide, FileSide;  // an «اصلاح» row: what the database holds now and what the file would write (FileSide null = Detail)
        public bool KeepDb;              // the user ticked the database side: commit leaves this row as it is
        public List<string> Errors = new List<string>(), Warnings = new List<string>();
        public Row Data = new Row();
        public ImpRow(int rn, string label, string detail = "") { ExcelRow = rn; Label = label; Detail = detail; }
    }

    public class SheetPlan
    {
        public string File, Sheet, Kind;
        public Row Params = new Row();
        public List<ImpRow> Rows = new List<ImpRow>();
        public List<string> Problems = new List<string>();
        public bool Selected = true, AlreadyImported;
        public List<object[]> Grid;
        public int Hdr;
        public string Title { get { return Import.KindTitles[Kind]; } }
        public Dictionary<string, int> Counts()
        {
            var c = new Dictionary<string, int> { { "create", 0 }, { "update", 0 }, { "unchanged", 0 }, { "error", 0 } };
            foreach (var r in Rows) { var k = r.KeepDb && r.Action == "update" ? "unchanged" : r.Action; c[k] = (c.ContainsKey(k) ? c[k] : 0) + 1; }
            return c;
        }
    }

    public static class Import
    {
        static Db Db { get { return Api.Db; } }
        public static readonly Dictionary<string, string> KindTitles = new Dictionary<string, string> {
            { "employees", "بانک اطلاعات پرسنل" }, { "wages", "مزد روزانه پرسنل" }, { "attendance", "حضور و غیاب ماهانه (جدول روزها)" },
            { "basket_daily", "آمار روزانه سبدبافی (پیمانکار)" }, { "concrete_daily", "آمار روزانه بتن‌ریزی (پیمانکار)" },
            { "piecework", "آمار کنتراتی پرسنل (برش/خاموت/جوش/مونتاژ)" }, { "payroll", "کارکرد و حقوق ماهانه" }, { "advances", "مساعده (پیش‌پرداخت حقوق)" } };
        static readonly string[] CommitOrder = { "employees", "wages", "attendance", "piecework", "payroll", "advances", "basket_daily", "concrete_daily" };
        const int MaxRows = 3000, MaxCols = 120;
        static readonly double[] PresentTypos = { 3, 10, 11 };
        static readonly Dictionary<string, string> FieldTitles = new Dictionary<string, string> {  // filled by Aliases too: declared before the column maps
            { "contractor_id", "پیمانکار" }, { "active", "فعال" }, { "contract_days", "کارکرد کنتراتی" }, { "piecework_amount", "مبلغ کنتراتی" } };

        /// <summary>The fields that differ, as «عنوان: مقدار» on each side, for the compare columns of an «اصلاح» row.</summary>
        static void Sides(ImpRow r, Row db, Row file, IEnumerable<string> changed)
        {
            Func<string, object, string> show = (f, v) => v == null || v as string == "" ? "—"
                : f == "active" ? (v is bool ? (bool)v : Money.L(v) != 0) ? "بله" : "خیر"
                : f == "contractor_id" ? Py.Str(Db.Scalar("SELECT name FROM contractor WHERE id=?", v) ?? v)
                : f.EndsWith("_date") && v is string ? Jalali.FromIso((string)v)
                : v is long || v is int ? Py.Comma(Convert.ToInt64(v)) : v is double ? Py.G(v) : Py.Str(v);
            Func<string, string> title = f => FieldTitles.ContainsKey(f) ? FieldTitles[f] : f;
            var ch = changed.Take(8).ToList();
            r.DbSide = string.Join("، ", ch.Select(f => title(f) + ": " + show(f, db.ContainsKey(f) ? db[f] : null)));
            r.FileSide = string.Join("، ", ch.Select(f => title(f) + ": " + show(f, file[f])));
        }

        public static string Norm(object s)
        {
            var t = Text.NameKey(Regex.Replace(Py.StrOr(s), @"\(.*?\)", ""));
            return t.Replace("\r", "").Replace("\n", "").Replace("-", "").Replace("_", "").Replace("متری", "").Replace(":", "");
        }
        static Dictionary<string, string> Aliases(params string[] kv)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < kv.Length; i += 2)
            {
                d[Norm(kv[i])] = kv[i + 1];
                if (!FieldTitles.ContainsKey(kv[i + 1]) || FieldTitles[kv[i + 1]].All(ch => ch < 128)) FieldTitles[kv[i + 1]] = kv[i];  // the first Persian header names the field
            }
            return d;
        }
        static readonly string[][] PartCols = { new[] { "پارت1 12", "p1_12" }, new[] { "پارت1 15", "p1_15" }, new[] { "پارت2 12", "p2_12" }, new[] { "پارت2 15", "p2_15" },
            new[] { "پارت1", "p1_12" }, new[] { "پارت2", "p2_15" }, new[] { "پارت2 12متری", "p2_12" } };
        static readonly Dictionary<string, string> BasketCols = Aliases(PartCols.SelectMany(p => new[] { p[0], "basket_" + p[1] }).ToArray());
        static readonly Dictionary<string, string> ConcreteCols = Aliases(PartCols.SelectMany(p => new[] { "بتن ریزی " + p[0], "pour_" + p[1] }).ToArray());
        static readonly Dictionary<string, string> PieceCols = Aliases(
            "میلگرد8", "rebar_cut_8", "میلگرد10", "rebar_cut_10", "میلگرد20کم", "rebar_cut_20_low", "میلگرد20زیاد", "rebar_cut_20_high",
            "خاموت8", "stirrup_8", "خاموت10", "stirrup_10", "فول جوش باکس نوک با شاخک", "weld_tip", "فول جوش باکس میانی با شاخک", "weld_mid",
            "فول جوش باکس چکش خور با شاخک", "weld_hammer", "مونتاژ باکس نوک با شاخک", "assembly_tip", "مونتاژ باکس میانی با شاخک", "assembly_mid",
            "مونتاژ باکس چکش خور با شاخک", "assembly_hammer", "مونتاژ", "assembly_tip");
        static readonly Dictionary<string, string> EmpCols = Aliases(
            "شماره پرسنلی", "personnel_no", "per_job", "job_code", "کدشغلی", "job_code", "per_job name", "job_code_title",
            "کد ملی", "national_id", "نام", "first_name", "نام خانوادگی", "last_name", "نام و نام خانوادگی", "full_name",
            "جنسیت", "gender", "سمت", "job_title", "کارگاه", "workshop", "نام پدر", "father_name", "محل تولد", "birth_place",
            "تاریخ تولد", "birth_date", "تحصیلات", "education", "رشته تحصیلی", "field_of_study", "شماره همراه", "mobile",
            "آدرس کامل", "address", "وضعیت تاهل", "marital_status", "تعداد فرزند", "children",
            "تاریخ استخدام", "hire_date", "معرف", "referrer", "شماره کارت", "card_no", "شماره شبا", "iban",
            "شماره بیمه", "insurance_no", "کد پستی", "postal_code", "توضیحات", "notes", "تاریخ تسویه", "termination_date");
        static readonly string[] EmpFields = { "personnel_no", "job_code", "job_code_title", "first_name", "last_name", "gender", "job_title",
            "father_name", "birth_place", "birth_date", "education", "field_of_study", "mobile", "address",
            "marital_status", "children", "hire_date", "referrer", "card_no", "iban", "insurance_no",
            "postal_code", "notes", "termination_date", "contractor_id", "active" };
        static readonly Dictionary<string, string> AdvCols = Aliases("تاریخ", "date", "مبلغ پرداختی ریال", "amount", "مبلغ پرداختی", "amount",
            "رسید مرحله اول", "receipt", "توضیحات", "notes");
        static readonly Dictionary<string, string> PayCols = Aliases(
            "مزد روز کاری", "daily_wage", "کارکرد روزانه", "attendance_days", "کسر کار انضباطی", "disciplinary_h",
            "کسر کار ساعتی", "hourly_deduction_h", "اضافه کار تشویقی", "incentive_ot_h", "اضافه کار ساعتی", "hourly_ot_h",
            "کارکرد ساعتی نهایی", "final_hours", "مساعده", "advance", "حقوق نهایی", "final_pay");

        // ------------------------------------------------------------------ helpers
        public static string FileHash(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return string.Concat(sha.ComputeHash(System.IO.File.ReadAllBytes(path)).Select(b => b.ToString("x2")));
        }

        /// <summary>number(v): float or null; ArgumentException for text that is not a number.</summary>
        public static double? Number(object v)
        {
            if (v == null) return null;
            if (v is bool) return (bool)v ? 1 : 0;
            if (v is long || v is double) return Convert.ToDouble(v);
            var s = Jalali.En(Py.Str(v)).Trim().Replace(",", "").Replace("٬", "");
            if (s == "" || s == "-" || s == "—") return null;
            double d;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            throw new ArgumentException("«" + Py.Str(v) + "» عدد نیست");
        }

        static Dictionary<string, int> HdrMap(object[] header, Dictionary<string, string> aliases, bool stopAtPrice = true)
        {
            var o = new Dictionary<string, int>();
            for (int i = 0; i < header.Length; i++)
            {
                var k = Norm(header[i]);
                if (k == "") continue;
                if (stopAtPrice && k.StartsWith("قیمت")) break;
                string t;
                if (aliases.TryGetValue(k, out t) && !o.ContainsKey(t)) o[t] = i;
            }
            return o;
        }
        static bool Empty(object v) { return v == null || (v is string && (string)v == ""); }

        static int? FindHeader(List<object[]> grid, Func<HashSet<string>, object[], bool> test)
        {
            for (int i = 0; i < Math.Min(8, grid.Count); i++)
            {
                var keys = new HashSet<string>(grid[i].Where(v => !Empty(v)).Select(v => Norm(v)));
                if (test(keys, grid[i])) return i;
            }
            return null;
        }

        static readonly Dictionary<string, int> MonthKeys = Enumerable.Range(0, 12).ToDictionary(i => Text.NameKey(Jalali.Months[i]), i => i + 1);
        static int? MonthFromText(object text)
        {
            var t = Py.StrOr(text).Replace('ي', 'ی').Replace('ك', 'ک').Replace('آ', 'ا');
            foreach (var w in Regex.Split(t, @"[\s\d_\-/.()]+"))
            {
                int m;
                if (MonthKeys.TryGetValue(Text.NameKey(w), out m)) return m;
            }
            return null;
        }

        static void GuessMonthYear(string path, string sheet, int monthSheets, List<object> cells, out int? month, out int year)
        {
            int y, mm, dd;
            Jalali.FromDate(DateTime.Today, out y, out mm, out dd);
            year = y;
            var parts = new List<string> { Path.GetFileNameWithoutExtension(path) };
            parts.AddRange(PathParts(path));
            foreach (var part in parts)
            {
                var m = Regex.Match(Jalali.En(part), @"\b(13|14)\d{2}\b");
                if (m.Success) { year = int.Parse(m.Value); break; }
            }
            var sheetM = MonthFromText(sheet);
            month = null;
            if (sheetM != null && monthSheets >= 2) { month = sheetM; return; }
            var fileM = MonthFromText(Path.GetFileNameWithoutExtension(path));
            if (fileM != null) { month = fileM; return; }
            var folder = Jalali.En(Path.GetFileName(Path.GetDirectoryName(path)) ?? "");
            int fm;
            if (Text.IsDigitStr(folder) && int.TryParse(folder, out fm) && fm >= 1 && fm <= 12) { month = fm; return; }
            if (sheetM != null) { month = sheetM; return; }
            foreach (var c in cells) { var cm = MonthFromText(c); if (cm != null) { month = cm; return; } }
        }
        /// <summary>pathlib parts: 'D:\\', 'a', 'b', 'file.xlsx'.</summary>
        static List<string> PathParts(string path)
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetPathRoot(full);
            var rest = full.Substring(root.Length).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var l = new List<string> { root.EndsWith("\\") ? root : root + "\\" };
            l.AddRange(rest);
            return l;
        }

        // ------------------------------------------------------------------ resolver
        public class Emp { public Row R; public long Id { get { return Money.L(R["id"]); } } public bool Active { get { return Money.L(R["active"]) != 0; } }
            public string Nid { get { return R["national_id"] as string; } } public string FullName { get { return ((R["first_name"] ?? "") + " " + (R["last_name"] ?? "")).Trim(); } } }

        public class Resolver
        {
            public Dictionary<string, Emp> ByNid = new Dictionary<string, Emp>();
            public Dictionary<string, List<Emp>> ByKey = new Dictionary<string, List<Emp>>();
            public Resolver()
            {
                var all = Db.Query("SELECT * FROM employee ORDER BY id").Select(r => new Emp { R = r }).ToList();
                foreach (var e in all) if (!string.IsNullOrEmpty(e.Nid)) ByNid[e.Nid] = e;
                foreach (var e in all)
                {
                    var k = (e.R["name_key"] as string);
                    if (string.IsNullOrEmpty(k)) k = Text.NameKey(e.FullName);
                    List<Emp> l;
                    if (!ByKey.TryGetValue(k, out l)) ByKey[k] = l = new List<Emp>();
                    l.Add(e);
                }
            }

            public Emp Find(string nid, string name, out string warning)
            {
                warning = null;
                if (!string.IsNullOrEmpty(nid) && ByNid.ContainsKey(nid)) return ByNid[nid];
                var key = Text.NameKey(name);
                if (key == "") return null;
                List<Emp> cands;
                if (!ByKey.TryGetValue(key, out cands)) cands = new List<Emp>();
                if (cands.Count > 1 && cands.Count(e => e.Active) == 1) cands = cands.Where(e => e.Active).ToList();
                if (cands.Count == 1)
                {
                    var e = cands[0];
                    if (!string.IsNullOrEmpty(nid) && !string.IsNullOrEmpty(e.Nid) && e.Nid != nid)
                        warning = "کد ملی فایل (" + nid + ") با بانک اطلاعات (" + e.Nid + ") فرق دارد؛ کد بانک استفاده شد";
                    return e;
                }
                if (ByKey.ContainsKey(key)) throw new ArgumentException("چند نفر با نام «" + name + "» وجود دارد؛ کد ملی لازم است");
                var active = ByKey.SelectMany(kv => kv.Value.Where(e => e.Active).Select(e => new KeyValuePair<string, Emp>(kv.Key, e))).ToList();
                var c2 = active.Where(p => key.Length >= 6 && (p.Key.Contains(key) || key.Contains(p.Key))).Select(p => p.Value).ToList();
                if (c2.Count == 0)
                {
                    var score = new Dictionary<Emp, double>();  // dict: a person seen twice keeps the last score, first position
                    foreach (var p in active) score[p.Value] = Py.Ratio(key, p.Key);
                    c2 = score.Where(kv => kv.Value >= 0.85).Select(kv => kv.Key).ToList();
                }
                if (c2.Count == 1) { warning = "«" + name + "» با «" + c2[0].FullName + "» بانک اطلاعات تطبیق داده شد"; return c2[0]; }
                if (c2.Count > 1 && string.IsNullOrEmpty(nid)) throw new ArgumentException("نام «" + name + "» با چند نفر مشابه است؛ کد ملی لازم است");
                return null;
            }

            public Emp Get(string nid, string name)
            {
                string w;
                var e = Find(nid, name, out w);
                if (e == null) throw new ArgumentException("«" + name + "» (" + nid + ") در بانک اطلاعات پرسنلی نیست");
                return e;
            }
        }

        static void Person(object[] row, Dictionary<string, int> cols, ImpRow r, out string nid, out string name)
        {
            object raw = cols.ContainsKey("national_id") && cols["national_id"] < row.Length ? row[cols["national_id"]] : null;
            nid = Text.NormalizeNid(raw);
            if (nid.Length < 7 || !Text.IsDigitStr(nid) || nid.All(c => c == '0')) nid = "";
            name = cols.ContainsKey("name") && cols["name"] < row.Length ? Text.CleanText(row[cols["name"]]) : null;
            if (name != null && (name.StartsWith("#") || Text.IsDigitStr(name.Replace(".", "")))) name = null;
            if (nid != "" && nid.Length != 10) r.Errors.Add("کد ملی «" + nid + "» ده رقمی نیست");
            else if (nid != "" && !Text.NidChecksumOk(nid)) r.Warnings.Add("رقم کنترل کد ملی " + nid + " درست نیست");
        }

        // ------------------------------------------------------------------ detection
        static int? DayNo(object v)
        {
            double? n;
            try { n = Number(v); } catch (ArgumentException) { return null; }
            return n != null && n == Math.Floor(n.Value) && n >= 1 && n <= 31 ? (int?)(int)n.Value : null;
        }

        static bool Has(HashSet<string> k, params string[] names) { return names.All(n => k.Contains(Norm(n))); }

        static Tuple<string, int> Detect(List<object[]> grid)
        {
            var tests = new List<Tuple<string, Func<HashSet<string>, object[], bool>>> {
                Tuple.Create<string, Func<HashSet<string>, object[], bool>>("advances", (k, r) => Has(k, "تاریخ", "کد ملی") && Has(k, "مبلغ پرداختی ریال") && !Has(k, "تعداد روز کار")),
                Tuple.Create<string, Func<HashSet<string>, object[], bool>>("employees", (k, r) => Has(k, "کد ملی", "نام", "نام خانوادگی") && Has(k, "کارگاه")),
                Tuple.Create<string, Func<HashSet<string>, object[], bool>>("payroll", (k, r) => Has(k, "مزد روز کاری", "کارکرد روزانه")),
                Tuple.Create<string, Func<HashSet<string>, object[], bool>>("wages", (k, r) => Has(k, "مزد روز کاری") && Has(k, "کد ملی")),
                Tuple.Create<string, Func<HashSet<string>, object[], bool>>("attendance", (k, r) => Has(k, "کد ملی") && r.Count(v => DayNo(v) != null) >= 28),
                Tuple.Create<string, Func<HashSet<string>, object[], bool>>("concrete_daily", (k, r) => Has(k, "تاریخ") && k.Any(x => ConcreteCols.ContainsKey(x))),
                Tuple.Create<string, Func<HashSet<string>, object[], bool>>("basket_daily", (k, r) => Has(k, "تاریخ") && Has(k, "تعداد نفر") && k.Any(x => BasketCols.ContainsKey(x))),
                Tuple.Create<string, Func<HashSet<string>, object[], bool>>("piecework", (k, r) => Has(k, "تاریخ") && Has(k, "نام و نام خانوادگی") && k.Any(x => PieceCols.ContainsKey(x))) };
            foreach (var t in tests)
            {
                var h = FindHeader(grid, t.Item2);
                if (h != null) return Tuple.Create(t.Item1, h.Value);
            }
            return null;
        }

        static List<object[]> GridOf(List<List<object>> rows)
        {
            return rows.Take(MaxRows).Select(r =>
            {
                var a = new object[MaxCols];
                for (int i = 0; i < Math.Min(MaxCols, r.Count); i++) a[i] = r[i];
                return a;
            }).ToList();
        }

        public static bool IsExcel(string path) { var e = Path.GetExtension(path).ToLowerInvariant(); return e == ".xlsx" || e == ".xlsm"; }

        public static List<SheetPlan> PlanFile(string path)
        {
            List<KeyValuePair<string, List<List<object>>>> book;
            try { book = Xlsx.Read(path); }
            catch (Exception e) { throw new ArgumentException("فایل «" + Path.GetFileName(path) + "» باز نشد: " + e.Message); }
            var h = FileHash(path);
            bool seen = Db.Scalar("SELECT id FROM import_batch WHERE file_hash=?", h) != null;
            int monthSheets = book.Count(ws => MonthFromText(ws.Key) != null);
            var plans = new List<SheetPlan>();
            foreach (var ws in book)
            {
                var grid = GridOf(ws.Value);
                var found = Detect(grid);
                if (found == null) continue;
                var p = new SheetPlan { File = path, Sheet = ws.Key, Kind = found.Item1, AlreadyImported = seen, Grid = grid, Hdr = found.Item2 };
                var cells = grid.Take(found.Item2 + 1).SelectMany(r => r).Where(v => v is string).ToList();
                int? month; int year;
                GuessMonthYear(path, ws.Key, monthSheets, cells, out month, out year);
                p.Params = new Row { { "year", (long)year }, { "month", month == null ? null : (object)(long)month.Value }, { "contractor_id", GuessContractor(p.Kind, path, ws.Key) },
                                     { "active", Norm(ws.Key) != Norm("تسویه") }, { "effective_from", null } };
                plans.Add(p);
            }
            foreach (var p in plans) Replan(p);
            return plans;
        }

        static object GuessContractor(string kind, string path, string sheet)
        {
            var cs = Db.Query("SELECT id, name, workshop_label FROM contractor ORDER BY id");
            string label = kind == "basket_daily" ? "سبد باف" : kind == "concrete_daily" ? "بتن ریز" : null;
            if (label != null) return cs.Where(c => Norm(c["workshop_label"]) == Norm(label)).Select(c => c["id"]).FirstOrDefault();
            foreach (var c in cs) if (Norm(c["name"]) != "" && Norm(sheet).Contains(Norm(c["name"]))) return c["id"];
            if ((new[] { "attendance", "piecework", "payroll", "wages" }.Contains(kind) && Text.NameKey(Path.GetFileNameWithoutExtension(path)).Contains("پرسنل")) || kind == "piecework" || kind == "payroll")
                return cs.Where(c => Norm(c["workshop_label"]) == Norm("محمودیان")).Select(c => c["id"]).FirstOrDefault();
            return null;
        }

        // ------------------------------------------------------------------ planning
        public static SheetPlan Replan(SheetPlan p)
        {
            var keep = new HashSet<int>(p.Rows.Where(r => r.KeepDb).Select(r => r.ExcelRow));  // the user's «دیتابیس» ticks survive a replan
            p.Rows = new List<ImpRow>(); p.Problems = new List<string>();
            var items = Db.Query("SELECT id, code, title FROM work_item ORDER BY id").ToDictionary(w => (string)w["code"]);
            new Planner(new Resolver(), items, p).Run();
            foreach (var r in p.Rows) r.KeepDb = r.Action == "update" && keep.Contains(r.ExcelRow);
            return p;
        }

        class Planner
        {
            readonly Resolver res; readonly Dictionary<string, Row> items; readonly SheetPlan p;
            readonly object[] header; readonly List<KeyValuePair<int, object[]>> body;
            public Planner(Resolver res, Dictionary<string, Row> items, SheetPlan p)
            {
                this.res = res; this.items = items; this.p = p;
                header = p.Grid[p.Hdr];
                body = p.Grid.Skip(p.Hdr + 1).Select((r, i) => new KeyValuePair<int, object[]>(p.Hdr + 2 + i, r)).ToList();
            }
            public void Run()
            {
                switch (p.Kind)
                {
                    case "employees": Employees(); break;
                    case "wages": Wages(); break;
                    case "advances": Advances(); break;
                    case "attendance": Attendance(); break;
                    case "piecework": Piecework(); break;
                    case "payroll": Payroll(); break;
                    case "basket_daily": Daily(BasketCols); break;
                    case "concrete_daily": Daily(ConcreteCols); break;
                }
            }
            static object At(object[] row, Dictionary<string, int> cols, string f) { return cols.ContainsKey(f) && cols[f] < row.Length ? row[cols[f]] : null; }
            string Title(string code) { return (string)items[code]["title"]; }

            string[] MonthOk()
            {
                var y = p.Params["year"]; var m = p.Params["month"];
                if (!Py.Truthy(m) || !Py.Truthy(y)) { p.Problems.Add("ماه/سال این برگه مشخص نیست؛ آن را انتخاب کنید"); return null; }
                return Money.MonthRange((int)Money.L(y), (int)Money.L(m));
            }

            /// <summary>_date: Jalali date; repairs «145/06/31» when it fits the sheet's year.</summary>
            string Date(object raw, ImpRow r)
            {
                if (Empty(raw)) { r.Errors.Add("تاریخ خالی است"); return null; }
                string d;
                try { d = ParseJalali(raw); }
                catch (ArgumentException ex)
                {
                    var y = Py.Truthy(p.Params["year"]) ? Py.Str(p.Params["year"]) : "";
                    var m = Regex.Match(Jalali.En(Py.Str(raw)).Trim(), @"^(\d{3})([/\-.]\d{1,2}[/\-.]\d{1,2})$");
                    if (m.Success && y.Length == 4 && m.Groups[1].Value == y.Substring(0, 2) + y[3])
                    {
                        var fixedS = y + m.Groups[2].Value;
                        r.Warnings.Add("تاریخ «" + Py.Str(raw) + "» به «" + fixedS + "» اصلاح شد");
                        return ParseJalali(fixedS);
                    }
                    r.Errors.Add(ex.Message);
                    return null;
                }
                if (d != null && string.CompareOrdinal(d, DateTime.Today.ToString("yyyy-MM-dd")) > 0)
                {
                    r.Errors.Add("تاریخ «" + Py.Str(raw) + "» در آینده است (اشتباه تایپی؟)");
                    return null;
                }
                var yy = p.Params["year"];
                if (d != null && Py.Truthy(yy) && Money.YM(d)[0] != Money.L(yy))
                    r.Warnings.Add("سال تاریخ «" + Py.Str(raw) + "» با سال شیت (" + Py.Str(yy) + ") یکی نیست");
                return d;
            }

            Dictionary<string, int> PersonCols() { return HdrMap(header, Aliases("کد ملی", "national_id", "نام و نام خانوادگی", "name", "سمت", "job_title"), false); }

            Emp Resolve(ImpRow r, string nid, string name)
            {
                Emp e; string warn;
                try { e = res.Find(nid, name, out warn); }
                catch (ArgumentException ex) { r.Errors.Add(ex.Message); return null; }
                if (warn != null) r.Warnings.Add(warn);
                if (e == null && nid == "")
                    r.Errors.Add("«" + (Py.Truthy(name) ? name : "?") + "» کد ملی ندارد و با هیچ پرسنل ثبت‌شده‌ای تطبیق نشد (اول بانک اطلاعات پرسنل را وارد کنید)");
                else if (e == null)
                    r.Errors.Add("«" + (Py.Truthy(name) ? name : "?") + "» با کد ملی " + nid + " در بانک اطلاعات پرسنلی نیست؛ اول به بانک اضافه کنید");
                return e;
            }

            // --- employees
            void Employees()
            {
                var cols = HdrMap(header, EmpCols, false);
                if (!cols.ContainsKey("national_id")) { p.Problems.Add("ستون «کد ملی» پیدا نشد"); return; }
                if (cols.ContainsKey("job_title") && cols.ContainsKey("gender"))
                {
                    int j = cols["job_title"];
                    var looks = body.Where(b => b.Value.Length > j + 1 && b.Value[j] != null)
                        .Select(b => (b.Value[j] is long || b.Value[j] is double || b.Value[j] is bool) && (Convert.ToDouble(b.Value[j]) == 1 || Convert.ToDouble(b.Value[j]) == 2) && b.Value[j + 1] is string).ToList();
                    if (looks.Count > 0 && looks.Count(x => x) > looks.Count / 2.0)
                        cols = cols.ToDictionary(kv => kv.Key, kv => kv.Value >= j ? kv.Value + 1 : kv.Value);
                }
                var labels = new Dictionary<string, long>();
                foreach (var c in Db.Query("SELECT id, workshop_label FROM contractor ORDER BY id")) if (Py.Truthy(c["workshop_label"])) labels[Norm(c["workshop_label"])] = Money.L(c["id"]);
                var named = new HashSet<int>(cols.Values);
                var seen = new HashSet<string>();
                foreach (var b in body)
                {
                    var row = b.Value;
                    Func<string, object> get = f => At(row, cols, f);
                    object rawNid = get("national_id");
                    string first = Text.CleanText(get("first_name")), last = Text.CleanText(get("last_name")), full = Text.CleanText(get("full_name"));
                    if (!Py.Truthy(rawNid) && !Py.Truthy(first) && !Py.Truthy(last)) continue;
                    if (!(Py.Truthy(first) && Py.Truthy(last)) && Py.Truthy(full))
                    {
                        int sp = full.IndexOf(' ');
                        first = sp < 0 ? full : full.Substring(0, sp); last = sp < 0 ? "" : full.Substring(sp + 1);
                    }
                    var r = new ImpRow(b.Key, ((first ?? "") + " " + (last ?? "")).Trim(), Py.StrOr(rawNid));
                    var nid = Text.NormalizeNid(rawNid);
                    if (nid.Length != 10) r.Errors.Add("کد ملی «" + Py.Str(rawNid) + "» نامعتبر است");
                    else if (!Text.NidChecksumOk(nid)) r.Warnings.Add("رقم کنترل کد ملی درست نیست");
                    if (seen.Contains(nid)) r.Errors.Add("کد ملی تکراری در همین برگه");
                    seen.Add(nid);
                    if (!Py.Truthy(first) || !Py.Truthy(last)) r.Errors.Add("نام یا نام خانوادگی خالی است");
                    var d = new Row { { "first_name", first }, { "last_name", last }, { "active", p.Params["active"] } };
                    foreach (var f in new[] { "personnel_no", "job_code", "job_code_title", "gender", "job_title", "father_name", "birth_place",
                                              "education", "field_of_study", "address", "marital_status", "referrer", "notes" }) d[f] = Text.CleanText(get(f));
                    foreach (var f in new[] { "mobile", "card_no", "iban", "insurance_no", "postal_code" }) d[f] = Text.CleanDigits(get(f));
                    var mob = d["mobile"] as string;
                    if (mob != null && mob.Length == 10 && mob.StartsWith("9")) d["mobile"] = "0" + mob;
                    var iban = d["iban"] as string;
                    if (iban != null && Text.IsDigitStr(iban)) d["iban"] = "IR" + iban;
                    try { var ch = get("children"); d["children"] = ch != null ? (object)(long)Math.Truncate(Number(ch).Value) : null; }
                    catch (ArgumentException ex) { r.Warnings.Add("تعداد فرزند: " + ex.Message); d["children"] = null; }
                    catch (InvalidOperationException) { d["children"] = null; }
                    foreach (var f in new[] { "birth_date", "hire_date", "termination_date" })
                    {
                        try { d[f] = ParseJalali(get(f)); }
                        catch (ArgumentException ex) { r.Warnings.Add(ex.Message); d[f] = null; }
                    }
                    var ws = Norm(get("workshop"));
                    long cid;
                    object cidv = labels.TryGetValue(ws, out cid) && cid != 0 ? (object)cid
                        : labels.Where(kv => ws != "" && (ws.Contains(kv.Key) || kv.Key.Contains(ws))).Select(kv => (object)kv.Value).FirstOrDefault();
                    d["contractor_id"] = cidv;
                    if (ws != "" && cidv == null) r.Warnings.Add("کارگاه «" + Py.Str(get("workshop")) + "» با هیچ پیمانکاری تطبیق ندارد");
                    var extra = new Row();
                    for (int i = 0; i < row.Length; i++)
                        if (!named.Contains(i) && i < header.Length && !Empty(header[i]) && !Empty(row[i]))
                            extra[Py.Str(header[i]).Trim()] = row[i] is DateTime ? ((DateTime)row[i]).ToString("yyyy-MM-dd'T'HH:mm:ss") : row[i];
                    d["extra"] = extra;
                    Emp existing;
                    res.ByNid.TryGetValue(nid, out existing);
                    if (r.Errors.Count == 0)
                    {
                        if (existing != null)
                        {
                            var changed = EmpFields.Where(f => d[f] != null && !SameDb(existing.R[f], d[f])).ToList();
                            r.Action = changed.Count > 0 ? "update" : "unchanged";
                            r.Detail = string.Join("، ", changed.Take(6));
                            if (changed.Count > 0) Sides(r, existing.R, d, changed);
                        }
                        r.Data = new Row { { "nid", nid } };
                        foreach (var kv in d) r.Data[kv.Key] = kv.Value;
                    }
                    else r.Action = "error";
                    p.Rows.Add(r);
                }
            }

            // --- wages
            void Wages()
            {
                var cols = PersonCols();
                foreach (var kv in HdrMap(header, PayCols, false)) cols[kv.Key] = kv.Value;
                if (!Py.Truthy(p.Params["effective_from"]))
                {
                    var first = Db.Scalar("SELECT MIN(work_date) FROM attendance") as string;
                    if (first != null) { var ym = Money.YM(first); p.Params["effective_from"] = Money.MonthRange(ym[0], ym[1])[0]; }
                    else p.Problems.Add("تاریخ شروع اعتبار مزد را وارد کنید");
                }
                foreach (var b in body)
                {
                    var row = b.Value;
                    var r = new ImpRow(b.Key, "");
                    string nid, name;
                    Person(row, cols, r, out nid, out name);
                    if (nid == "" && name == null) continue;
                    r.Label = Py.Truthy(name) ? name : nid;
                    double? wage = null;
                    try { wage = cols.ContainsKey("daily_wage") ? Number(row[cols["daily_wage"]]) : null; }
                    catch (ArgumentException ex) { r.Errors.Add(ex.Message); }
                    if (!(wage.HasValue && wage.Value != 0)) r.Errors.Add("مزد روزانه خالی است");
                    var e = Resolve(r, nid, name);
                    bool w = wage.HasValue && wage.Value != 0;
                    if (e != null && w && r.Errors.Count == 0)
                    {
                        var cur = Db.Query("SELECT daily_wage FROM wage_rate WHERE employee_id=? AND effective_to IS NULL", e.Id).FirstOrDefault();
                        r.Action = cur != null && Money.L(cur["daily_wage"]) == (long)Math.Truncate(wage.Value) ? "unchanged" : (cur != null ? "update" : "create");
                        if (cur != null) r.DbSide = Py.Comma(Money.L(cur["daily_wage"]));
                    }
                    r.Detail = w ? Py.Comma((long)Math.Truncate(wage.Value)) : "";
                    r.Data = new Row { { "nid", nid }, { "name", name }, { "wage", w ? (object)(long)Math.Truncate(wage.Value) : null } };
                    if (r.Errors.Count > 0) r.Action = "error";
                    p.Rows.Add(r);
                }
            }

            // --- advances
            void Advances()
            {
                var cols = PersonCols();
                foreach (var kv in HdrMap(header, AdvCols, false)) cols[kv.Key] = kv.Value;
                var acc = Enumerable.Range(0, header.Length).Where(i => Norm(header[i]).StartsWith(Norm("شماره حساب"))).ToList();
                foreach (var b in body)
                {
                    var row = b.Value;
                    var r = new ImpRow(b.Key, "");
                    string nid, name;
                    Person(row, cols, r, out nid, out name);
                    var rawAmt = At(row, cols, "amount");
                    if ((nid == "" && name == null) || Empty(rawAmt) || ((rawAmt is long || rawAmt is double || rawAmt is bool) && Convert.ToDouble(rawAmt) == 0)) continue;
                    r.Label = Py.Truthy(name) ? name : nid;
                    var d = Date(At(row, cols, "date"), r);
                    double? amt = null;
                    try { amt = Number(rawAmt); } catch (ArgumentException ex) { r.Errors.Add(ex.Message); }
                    if (amt != null && amt <= 0) r.Errors.Add("مبلغ باید مثبت باشد");
                    var e = Resolve(r, nid, name);
                    var account = string.Join(" ", acc.Where(i => i < row.Length && !Empty(row[i])).Select(i => Py.Str(row[i])));
                    var receipt = Text.CleanText(At(row, cols, "receipt"));
                    bool a = amt.HasValue && amt.Value != 0;
                    r.Detail = a ? (d != null ? Jalali.FromIso(d) : "") + "  " + Py.Comma((long)Math.Truncate(amt.Value)) + " ریال" : "";
                    r.Data = new Row { { "nid", nid }, { "name", name }, { "date", d }, { "amount", a ? (object)(long)Math.Truncate(amt.Value) : null },
                        { "account", account == "" ? null : account }, { "receipt", receipt }, { "notes", Text.CleanText(At(row, cols, "notes")) } };
                    if (r.Errors.Count > 0) r.Action = "error";
                    else if (e != null)
                    {
                        bool same = Db.Scalar("SELECT id FROM advance WHERE employee_id=? AND paid_on=? AND amount=? AND " + (receipt == null ? "receipt IS NULL" : "receipt=?"),
                            receipt == null ? new object[] { e.Id, d, (long)Math.Truncate(amt.Value) } : new object[] { e.Id, d, (long)Math.Truncate(amt.Value), receipt }) != null;
                        r.Action = same ? "unchanged" : "create";
                    }
                    p.Rows.Add(r);
                }
            }

            // --- attendance grid
            void Attendance()
            {
                var rng = MonthOk();
                var cols = PersonCols();
                var days = new List<KeyValuePair<int, int>>();
                for (int i = 0; i < header.Length; i++) { var dn = DayNo(header[i]); if (dn != null) days.Add(new KeyValuePair<int, int>(i, dn.Value)); }
                if (!cols.ContainsKey("national_id") && !cols.ContainsKey("name")) { p.Problems.Add("ستون کد ملی/نام پیدا نشد"); return; }
                int lastDay = rng != null ? (int)(DateTime.Parse(rng[1]) - DateTime.Parse(rng[0])).TotalDays + 1 : 31;
                foreach (var b in body)
                {
                    var row = b.Value;
                    var r = new ImpRow(b.Key, "");
                    string nid, name;
                    Person(row, cols, r, out nid, out name);
                    if (nid == "" && name == null) continue;
                    r.Label = Py.Truthy(name) ? name : nid;
                    var present = new List<int>(); var bad = new List<string>();
                    foreach (var kv in days)
                    {
                        int ci = kv.Key, dn = kv.Value;
                        var v = ci < row.Length ? row[ci] : null;
                        double? n;
                        try { n = Number(v); } catch (ArgumentException) { bad.Add("روز " + dn + ": «" + Py.Str(v) + "»"); continue; }
                        if (n == null || n == 0) continue;
                        if (PresentTypos.Contains(n.Value)) { r.Warnings.Add("روز " + dn + ": «" + Py.G(n.Value) + "» اشتباه تایپی است و «حاضر» ثبت شد"); n = 1; }
                        if (n != 1) bad.Add(v is long || v is double || v is bool ? "روز " + dn + ": " + Py.G(v is bool ? ((bool)v ? 1 : 0) : v) : "روز " + dn + ": " + Py.Str(v));
                        else if (dn > lastDay) bad.Add("روز " + dn + " در این ماه وجود ندارد");
                        else present.Add(dn);
                    }
                    if (bad.Count > 0) r.Errors.Add("مقدار نامعتبر (فقط ۰ یا ۱): " + string.Join("، ", bad.Take(6)));
                    var e = Resolve(r, nid, name);
                    r.Detail = present.Count + " روز حضور";
                    r.Data = new Row { { "nid", nid }, { "name", name }, { "days", present },
                        { "job_title", cols.ContainsKey("job_title") && cols["job_title"] < row.Length ? Text.CleanText(row[cols["job_title"]]) : null } };
                    if (r.Errors.Count > 0) r.Action = "error";
                    else if (e != null && rng != null)
                    {
                        var start = DateTime.Parse(rng[0]);
                        var dates = new HashSet<string>(present.Select(x => start.AddDays(x - 1).ToString("yyyy-MM-dd")));
                        var have = Db.Query("SELECT work_date, status FROM attendance WHERE employee_id=? AND work_date BETWEEN ? AND ?", e.Id, rng[0], rng[1])
                            .ToDictionary(a => (string)a["work_date"], a => (string)a["status"]);
                        int nw = dates.Count(x => !have.ContainsKey(x));
                        int upd = dates.Count(x => have.ContainsKey(x) && have[x] != "present") + have.Count(kv => kv.Value == "present" && !dates.Contains(kv.Key));
                        r.Action = nw > 0 && have.Count == 0 ? "create" : (nw > 0 || upd > 0 ? "update" : "unchanged");
                        r.DbSide = have.Count(kv => kv.Value == "present") + " روز حضور";
                    }
                    p.Rows.Add(r);
                }
            }

            // --- per-person piecework
            void Piecework()
            {
                var cols = PersonCols();
                foreach (var kv in HdrMap(header, Aliases("تاریخ", "date"), false)) cols[kv.Key] = kv.Value;
                var icols = HdrMap(header, PieceCols);
                if (icols.Count == 0) p.Problems.Add("هیچ ستون کارکرد (میلگرد، خاموت، جوش، مونتاژ) پیدا نشد");
                var seen = new Dictionary<string, Dictionary<string, double>>();
                var seenRow = new Dictionary<string, int>();
                foreach (var b in body)
                {
                    var row = b.Value;
                    var r = new ImpRow(b.Key, "");
                    string nid, name;
                    Person(row, cols, r, out nid, out name);
                    object rawDate = (cols.ContainsKey("date") ? cols["date"] : 999) < row.Length ? row[cols["date"]] : null;
                    var qty = new Dictionary<string, double>();
                    foreach (var kv in icols)
                    {
                        double? n;
                        try { n = kv.Value < row.Length ? Number(row[kv.Value]) : null; }
                        catch (ArgumentException ex) { r.Errors.Add(Title(kv.Key) + ": " + ex.Message); continue; }
                        if (n.HasValue && n.Value != 0)
                        {
                            if (n < 0) r.Errors.Add(Title(kv.Key) + ": مقدار منفی");
                            qty[kv.Key] = n.Value;
                        }
                    }
                    if (qty.Count == 0 && r.Errors.Count == 0) continue;
                    if (nid == "" && name == null && Empty(rawDate)) continue;
                    if (nid == "" && name == null) r.Errors.Add("ردیف کارکرد بدون نام و کد ملی");
                    var d = Date(rawDate, r);
                    r.Label = (Py.Truthy(name) ? name : nid) + " – " + Py.Str(rawDate);
                    r.Detail = string.Join("، ", qty.Select(kv => Title(kv.Key) + ": " + Py.G(kv.Value)));
                    var e = nid != "" || Py.Truthy(name) ? Resolve(r, nid, name) : null;
                    var key = (d ?? "None") + "|" + (nid != "" ? nid : Text.NameKey(name));
                    if (d != null && seen.ContainsKey(key) && r.Errors.Count == 0)
                        if (!(seen[key].Count == qty.Count && qty.All(kv => seen[key].ContainsKey(kv.Key) && seen[key][kv.Key] == kv.Value)))
                            r.Errors.Add("همین شخص و تاریخ در ردیف " + seenRow[key] + " هم آمده با مقادیر دیگر");
                    seen[key] = qty; seenRow[key] = b.Key;
                    r.Data = new Row { { "nid", nid }, { "name", name }, { "date", d }, { "qty", qty } };
                    if (r.Errors.Count > 0) r.Action = "error";
                    else if (e != null)
                    {
                        var have = Db.Query("SELECT work_item_id, quantity FROM piecework_entry WHERE employee_id=? AND work_date=?", e.Id, d)
                            .GroupBy(x => Money.L(x["work_item_id"])).ToDictionary(g => g.Key, g => Money.D(g.Last()["quantity"]));
                        var want = qty.ToDictionary(kv => Money.L(items[kv.Key]["id"]), kv => kv.Value);
                        r.Action = want.All(kv => have.ContainsKey(kv.Key) && have[kv.Key] == kv.Value) ? "unchanged" : (have.Count > 0 ? "update" : "create");
                        r.DbSide = string.Join("، ", have.Select(kv => (items.Values.Where(w => Money.L(w["id"]) == kv.Key).Select(w => (string)w["title"]).FirstOrDefault() ?? "؟") + ": " + Py.G(kv.Value)));
                    }
                    p.Rows.Add(r);
                }
            }

            // --- monthly payroll
            void Payroll()
            {
                var rng = MonthOk();
                var cols = PersonCols();
                foreach (var kv in HdrMap(header, PayCols, false)) cols[kv.Key] = kv.Value;
                var contract = Enumerable.Range(0, header.Length).Where(i => Norm(header[i]) == Norm("کارکرد کنتراتی")).ToList();
                int att = cols.ContainsKey("attendance_days") ? cols["attendance_days"] : 0;
                if (contract.Count >= 2) { cols["contract_days"] = contract[0]; cols["piecework_amount"] = contract[1]; }
                else if (contract.Count == 1) cols[contract[0] < att ? "contract_days" : "piecework_amount"] = contract[0];
                var fields = new[] { "daily_wage", "contract_days", "attendance_days", "disciplinary_h", "hourly_deduction_h",
                                     "incentive_ot_h", "hourly_ot_h", "final_hours", "piecework_amount", "advance", "final_pay" };
                foreach (var b in body)
                {
                    var row = b.Value;
                    var r = new ImpRow(b.Key, "");
                    string nid, name;
                    Person(row, cols, r, out nid, out name);
                    if (nid == "" && name == null) continue;
                    r.Label = Py.Truthy(name) ? name : nid;
                    var vals = new Row();
                    foreach (var f in fields)
                        if (cols.ContainsKey(f) && cols[f] < row.Length)
                        {
                            try { var n = Number(row[cols[f]]); vals[f] = n.HasValue ? (object)n.Value : null; }
                            catch (ArgumentException ex) { r.Errors.Add(f + ": " + ex.Message); }
                        }
                    foreach (var f in new[] { "daily_wage", "piecework_amount", "advance", "final_pay" })
                        if (vals.ContainsKey(f) && vals[f] != null) vals[f] = (long)Math.Round((double)vals[f], MidpointRounding.ToEven);
                    var e = Resolve(r, nid, name);
                    object fp = vals.ContainsKey("final_pay") ? vals["final_pay"] : null;
                    r.Detail = "حقوق نهایی: " + Py.Comma(Py.Truthy(fp) ? (long)fp : 0);
                    r.Data = new Row { { "nid", nid }, { "name", name }, { "vals", vals } };
                    if (r.Errors.Count > 0) r.Action = "error";
                    else if (e != null && rng != null)
                    {
                        var cur = Db.Query("SELECT * FROM payroll_record WHERE employee_id=? AND year=? AND month=?", e.Id, p.Params["year"], p.Params["month"]).FirstOrDefault();
                        r.Action = cur == null ? "create" : (vals.All(kv => SameDb(cur[kv.Key], kv.Value)) ? "unchanged" : "update");
                        if (r.Action == "update") Sides(r, cur, vals, vals.Keys.Where(k => !SameDb(cur[k], vals[k])));
                    }
                    p.Rows.Add(r);
                }
            }

            // --- contractor daily sheets
            void Daily(Dictionary<string, string> aliases)
            {
                var cid = p.Params["contractor_id"];
                if (!Py.Truthy(cid)) p.Problems.Add("پیمانکار این برگه مشخص نیست");
                var icols = HdrMap(header, aliases);
                var bse = HdrMap(header, Aliases("تاریخ", "date", "تعداد نفر", "headcount", "تعداد سرویس", "transport", "توضیحات", "notes"), false);
                var seen = new Dictionary<string, int>();
                foreach (var b in body)
                {
                    var row = b.Value;
                    var raw = bse["date"] < row.Length ? row[bse["date"]] : null;
                    if (Empty(raw)) continue;
                    if (!Regex.IsMatch(Py.Str(raw), @"\d")) continue;
                    var r = new ImpRow(b.Key, Py.Str(raw));
                    var d = Date(raw, r);
                    var vals = new Dictionary<string, double>();
                    var order = new List<KeyValuePair<string, int?>> { new KeyValuePair<string, int?>("headcount", bse.ContainsKey("headcount") ? bse["headcount"] : (int?)null),
                        new KeyValuePair<string, int?>("transport", bse.ContainsKey("transport") ? bse["transport"] : (int?)null) };
                    order.AddRange(icols.Select(kv => new KeyValuePair<string, int?>(kv.Key, kv.Value)));
                    foreach (var kv in order)
                    {
                        if (kv.Value == null || kv.Value >= row.Length) continue;
                        double? n;
                        try { n = Number(row[kv.Value.Value]); } catch (ArgumentException ex) { r.Errors.Add(kv.Key + ": " + ex.Message); continue; }
                        if (n != null && n < 0) r.Errors.Add(kv.Key + ": مقدار منفی");
                        else if (n.HasValue && n.Value != 0) vals[kv.Key] = n.Value;
                    }
                    if (vals.Count == 0 && r.Errors.Count == 0) continue;
                    var dk = d ?? "None";
                    if (seen.ContainsKey(dk) && r.Errors.Count == 0) r.Errors.Add("تاریخ تکراری (ردیف " + seen[dk] + ")");
                    seen[dk] = b.Key;
                    var notes = bse.ContainsKey("notes") && bse["notes"] < row.Length ? Text.CleanText(row[bse["notes"]]) : null;
                    r.Detail = string.Join("، ", vals.Select(kv => (items.ContainsKey(kv.Key) ? Title(kv.Key) : kv.Key == "headcount" ? "نفر" : "سرویس") + ": " + Py.G(kv.Value)));
                    r.Data = new Row { { "date", d }, { "vals", vals }, { "notes", notes } };
                    if (r.Errors.Count > 0) r.Action = "error";
                    else if (Py.Truthy(cid))
                    {
                        var rep = Db.Query("SELECT id, headcount, transport_count FROM daily_report WHERE report_date=? AND contractor_id=?", d, cid).FirstOrDefault();
                        if (rep != null)
                        {
                            var lines = Db.Query("SELECT w.code, l.quantity FROM daily_report_line l JOIN work_item w ON w.id = l.work_item_id WHERE l.report_id=? ORDER BY l.id", rep["id"])
                                .GroupBy(x => (string)x["code"]).ToDictionary(g => g.Key, g => Money.D(g.Last()["quantity"]));
                            bool same = Money.L(rep["headcount"]) == (vals.ContainsKey("headcount") ? vals["headcount"] : 0)
                                && Money.L(rep["transport_count"]) == (vals.ContainsKey("transport") ? vals["transport"] : 0)
                                && vals.Where(kv => items.ContainsKey(kv.Key)).All(kv => lines.ContainsKey(kv.Key) && lines[kv.Key] == kv.Value);
                            r.Action = same ? "unchanged" : "update";
                            var was = new[] { "نفر: " + Py.G(rep["headcount"]), "سرویس: " + Py.G(rep["transport_count"]) }.Concat(lines.Select(kv => (items.ContainsKey(kv.Key) ? Title(kv.Key) : kv.Key) + ": " + Py.G(kv.Value)));
                            r.DbSide = string.Join("، ", was);
                        }
                    }
                    p.Rows.Add(r);
                }
            }
        }

        /// <summary>A DB value against a planned value, as SQLAlchemy objects compare (dates as ISO text, bools as 0/1).</summary>
        static bool SameDb(object db, object v)
        {
            if (db == null || v == null) return db == null && v == null;
            if (v is bool) return (Money.L(db) != 0) == (bool)v;
            if ((db is long || db is double) && (v is long || v is double || v is int)) return Convert.ToDouble(db) == Convert.ToDouble(v);
            return Py.Str(db) == Py.Str(v);
        }

        /// <summary>parse_jalali: DateTime cells are real Gregorian dates; text 1405/8/1, ۱۴۰۵-۰۸-۰۱, 14050801.</summary>
        public static string ParseJalali(object text)
        {
            if (text == null) return null;
            if (text is DateTime) return ((DateTime)text).ToString("yyyy-MM-dd");
            var s = Jalali.En(Py.Str(text)).Trim();
            if (s == "") return null;
            var m = Regex.Match(s, @"^(\d{4})[/\-.](\d{1,2})[/\-.](\d{1,2})$");
            if (!m.Success) m = Regex.Match(s, @"^(\d{4})(\d{2})(\d{2})$");
            if (!m.Success) throw new ArgumentException("تاریخ «" + Py.Str(text) + "» نامعتبر است (نمونه درست: ۱۴۰۵/۰۸/۰۱)");
            int y = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value), d = int.Parse(m.Groups[3].Value);
            if (y < 1 || mo < 1 || mo > 12 || d < 1 || d > Jalali.MonthDays(y, mo)) throw new ArgumentException("تاریخ «" + Py.Str(text) + "» در تقویم شمسی وجود ندارد");
            return Jalali.ToDate(y, mo, d).ToString("yyyy-MM-dd");
        }

        // ------------------------------------------------------------------ commit
        public static Dictionary<string, int> Commit(List<SheetPlan> plans)
        {
            var todo = plans.Where(p => p.Selected && p.Problems.Count == 0).OrderBy(p => Array.IndexOf(CommitOrder, p.Kind)).ToList();
            var totals = new Dictionary<string, int> { { "create", 0 }, { "update", 0 }, { "unchanged", 0 }, { "error", 0 }, { "sheets", 0 } };
            Db.Exec("BEGIN");
            try
            {
                var res = new Resolver();
                var items = Db.Query("SELECT id, code FROM work_item ORDER BY id").ToDictionary(w => (string)w["code"], w => Money.L(w["id"]));
                var batches = new Dictionary<string, long>();
                foreach (var p in todo)
                {
                    var w = new Writer(res, items, p);
                    string[] am = p.Kind == "attendance" ? Money.MonthRange((int)Money.L(p.Params["year"]), (int)Money.L(p.Params["month"])) : null;
                    var present = am == null ? null : Entry.PresentCounts(am[0], am[1]);
                    foreach (var r in p.Rows)
                    {
                        if (r.Action == "error" || r.Action == "unchanged") { totals[r.Action]++; continue; }
                        if (r.Action == "update" && r.KeepDb) { totals["unchanged"]++; continue; }  // the user kept the database side
                        w.Write(r);
                        totals[r.Action]++;
                    }
                    if (am != null) Entry.SyncHeadcounts(present, Entry.PresentCounts(am[0], am[1]));  // تولید پیمانکار «تعداد نفر» follows attendance (1.9.10)
                    totals["sheets"]++;
                    var c = p.Counts();
                    long bid;
                    if (!batches.TryGetValue(p.File, out bid))
                    {
                        Db.Exec("INSERT INTO import_batch(at, module, file_name, file_hash, created, updated, errors) VALUES(?, 'excel', ?, ?, 0, 0, 0)", Entry.Now, Path.GetFileName(p.File), FileHash(p.File));
                        batches[p.File] = bid = Money.L(Db.Scalar("SELECT last_insert_rowid()"));
                    }
                    Db.Exec("UPDATE import_batch SET created = created + ?, updated = updated + ?, errors = errors + ? WHERE id=?", c["create"], c["update"], c["error"], bid);
                    Api.AddAudit("import", "import", null, null, null, null, null, "ورود «" + p.Title + "» از " + Path.GetFileName(p.File) + " / " + p.Sheet + ": "
                                 + c["create"] + " جدید، " + c["update"] + " اصلاح، " + c["error"] + " خطا");
                }
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            return totals;
        }

        class Writer
        {
            readonly Resolver res; readonly Dictionary<string, long> items; readonly SheetPlan p; readonly object cid;
            public Writer(Resolver res, Dictionary<string, long> items, SheetPlan p) { this.res = res; this.items = items; this.p = p; cid = p.Params["contractor_id"]; }
            Emp E(ImpRow r) { return res.Get((string)r.Data["nid"], r.Data["name"] as string); }

            public void Write(ImpRow r)
            {
                switch (p.Kind)
                {
                    case "employees": Employees(r); break;
                    case "wages": Wages(r); break;
                    case "advances": Advances(r); break;
                    case "attendance": Attendance(r); break;
                    case "piecework": Piecework(r); break;
                    case "payroll": Payroll(r); break;
                    default: Daily(r); break;
                }
            }

            void Employees(ImpRow r)
            {
                var nid = (string)r.Data["nid"];
                Emp e;
                if (!res.ByNid.TryGetValue(nid, out e))
                {
                    Db.Exec("INSERT INTO employee(national_id, name_key, first_name, last_name, active, created_at, updated_at) VALUES(?, '', '', '', 1, ?, ?)", nid, Entry.Now, Entry.Now);
                    e = new Emp { R = Db.Query("SELECT * FROM employee WHERE id = last_insert_rowid()")[0] };
                    res.ByNid[nid] = e;
                }
                var set = new Row();
                foreach (var kv in r.Data)
                {
                    if (kv.Key == "nid") continue;
                    if (kv.Key == "extra")
                    {
                        var merged = new Row();
                        var old = e.R["extra"] as string;
                        if (old != null && old != "null") foreach (var x in (Dictionary<string, object>)Api.Json.DeserializeObject(old)) merged[x.Key] = x.Value;
                        foreach (var x in (Row)kv.Value) merged[x.Key] = x.Value;
                        set["extra"] = Api.PyJson(merged);
                    }
                    else if (kv.Value != null || kv.Key == "active") set[kv.Key] = kv.Value;
                }
                foreach (var kv in set) e.R[kv.Key] = kv.Value;
                set["name_key"] = e.R["name_key"] = Text.NameKey(e.FullName);
                var changed = set.Keys.ToList();
                Db.Exec("UPDATE employee SET " + string.Join(", ", changed.Select(k => k + "=?")) + ", updated_at=? WHERE id=?",
                        changed.Select(k => set[k]).Concat(new object[] { Entry.Now, e.Id }).ToArray());
                var key = (string)e.R["name_key"];
                List<Emp> l;
                if (!res.ByKey.TryGetValue(key, out l)) res.ByKey[key] = l = new List<Emp>();
                if (!l.Contains(e)) l.Add(e);
            }

            void Wages(ImpRow r)
            {
                var e = E(r);
                var start = Api.IsoOf(p.Params["effective_from"]);
                var cur = Db.Query("SELECT id, effective_from FROM wage_rate WHERE employee_id=? AND effective_to IS NULL", e.Id).FirstOrDefault();
                if (cur != null)
                {
                    var from = (string)cur["effective_from"];
                    Db.Exec("UPDATE wage_rate SET effective_to=? WHERE id=?",
                            string.CompareOrdinal(start, from) > 0 ? DateTime.Parse(start).AddDays(-1).ToString("yyyy-MM-dd") : from, cur["id"]);
                }
                Db.Exec("INSERT INTO wage_rate(employee_id, daily_wage, effective_from, effective_to, notes, created_at) VALUES(?,?,?,NULL,?,?)",
                        e.Id, r.Data["wage"], start, "ورود از " + Path.GetFileName(p.File), Entry.Now);
            }

            void Advances(ImpRow r)
            {
                var e = E(r);
                Db.Exec("INSERT INTO advance(employee_id, paid_on, amount, account, receipt, notes, source, deducted_on, created_at, updated_at) VALUES(?,?,?,?,?,?,'import',NULL,?,?)",
                        e.Id, r.Data["date"], r.Data["amount"], r.Data["account"], r.Data["receipt"], r.Data["notes"], Entry.Now, Entry.Now);
            }

            void Attendance(ImpRow r)
            {
                var e = E(r);
                var mr = Money.MonthRange((int)Money.L(p.Params["year"]), (int)Money.L(p.Params["month"]));
                var have = Db.Query("SELECT id, work_date, status FROM attendance WHERE employee_id=? AND work_date BETWEEN ? AND ?", e.Id, mr[0], mr[1])
                    .ToDictionary(a => (string)a["work_date"]);
                var start = DateTime.Parse(mr[0]);
                var want = new SortedSet<string>(((List<int>)r.Data["days"]).Select(x => start.AddDays(x - 1).ToString("yyyy-MM-dd")), StringComparer.Ordinal);
                foreach (var d in want)
                {
                    if (have.ContainsKey(d)) { if ((string)have[d]["status"] != "present") Db.Exec("UPDATE attendance SET status='present', updated_at=? WHERE id=?", Entry.Now, have[d]["id"]); }
                    else Db.Exec("INSERT INTO attendance(work_date, employee_id, status, notes, lunch, created_at, updated_at) VALUES(?,?, 'present', NULL, 0, ?, ?)", d, e.Id, Entry.Now, Entry.Now);
                }
                foreach (var kv in have)
                    if (!want.Contains(kv.Key) && (string)kv.Value["status"] == "present")
                        Db.Exec("DELETE FROM attendance WHERE id=?", kv.Value["id"]);  // the sheet now says 0 for that day = absent
            }

            void Piecework(ImpRow r)
            {
                var e = E(r);
                var d = (string)r.Data["date"];
                var have = Db.Query("SELECT id, work_item_id, quantity FROM piecework_entry WHERE employee_id=? AND work_date=?", e.Id, d)
                    .GroupBy(x => Money.L(x["work_item_id"])).ToDictionary(g => g.Key, g => g.Last());
                foreach (var kv in (Dictionary<string, double>)r.Data["qty"])
                {
                    var wid = items[kv.Key];
                    if (have.ContainsKey(wid)) { if (Money.D(have[wid]["quantity"]) != kv.Value) Db.Exec("UPDATE piecework_entry SET quantity=?, updated_at=? WHERE id=?", kv.Value, Entry.Now, have[wid]["id"]); }
                    else Db.Exec("INSERT INTO piecework_entry(work_date, employee_id, work_item_id, quantity, notes, created_at, updated_at) VALUES(?,?,?,?,NULL,?,?)", d, e.Id, wid, kv.Value, Entry.Now, Entry.Now);
                }
            }

            void Payroll(ImpRow r)
            {
                var e = E(r);
                var y = p.Params["year"]; var m = p.Params["month"];
                var rec = Db.Query("SELECT id FROM payroll_record WHERE employee_id=? AND year=? AND month=?", e.Id, y, m).FirstOrDefault();
                long id;
                if (rec == null)
                {
                    Db.Exec("INSERT INTO payroll_record(employee_id, year, month, source, created_at, updated_at) VALUES(?,?,?,'import',?,?)", e.Id, y, m, Entry.Now, Entry.Now);
                    id = Money.L(Db.Scalar("SELECT last_insert_rowid()"));
                }
                else id = Money.L(rec["id"]);
                var vals = (Row)r.Data["vals"];
                var keys = vals.Keys.ToList();
                Db.Exec("UPDATE payroll_record SET " + string.Concat(keys.Select(k => k + "=?, ")) + "notes=?, updated_at=? WHERE id=?",
                        keys.Select(k => vals[k]).Concat(new object[] { "ورود از " + Path.GetFileName(p.File), Entry.Now, id }).ToArray());
            }

            void Daily(ImpRow r)
            {
                var d = (string)r.Data["date"];
                var vals = (Dictionary<string, double>)r.Data["vals"];
                var rep = Db.Query("SELECT * FROM daily_report WHERE report_date=? AND contractor_id=?", d, cid).FirstOrDefault();
                long id;
                if (rep == null)
                {
                    Db.Exec("INSERT INTO daily_report(report_date, contractor_id, headcount, transport_count, problems, notes, created_at, updated_at) VALUES(?,?,NULL,NULL,NULL,NULL,?,?)", d, cid, Entry.Now, Entry.Now);
                    id = Money.L(Db.Scalar("SELECT last_insert_rowid()"));
                }
                else id = Money.L(rep["id"]);
                if (vals.ContainsKey("headcount")) Db.Exec("UPDATE daily_report SET headcount=? WHERE id=?", (long)Math.Truncate(vals["headcount"]), id);
                if (vals.ContainsKey("transport")) Db.Exec("UPDATE daily_report SET transport_count=? WHERE id=?", (long)Math.Truncate(vals["transport"]), id);
                if (Py.Truthy(r.Data["notes"])) Db.Exec("UPDATE daily_report SET notes=? WHERE id=?", r.Data["notes"], id);
                var lines = Db.Query("SELECT id, work_item_id FROM daily_report_line WHERE report_id=?", id).GroupBy(l => Money.L(l["work_item_id"])).ToDictionary(g => g.Key, g => g.Last()["id"]);
                foreach (var kv in vals)
                {
                    long wid;
                    if (!items.TryGetValue(kv.Key, out wid)) continue;
                    if (lines.ContainsKey(wid)) Db.Exec("UPDATE daily_report_line SET quantity=? WHERE id=?", kv.Value, lines[wid]);
                    else Db.Exec("INSERT INTO daily_report_line(report_id, work_item_id, quantity) VALUES(?,?,?)", id, wid, kv.Value);
                }
            }
        }
    }
}
