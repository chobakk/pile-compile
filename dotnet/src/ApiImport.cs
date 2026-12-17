// Step 4 routes: ورود اطلاعات از اکسل (ImporterPage). The plans live here between calls, like the Qt page's self.plans.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        static List<SheetPlan> Plans = new List<SheetPlan>();
        static readonly Dictionary<string, string> ActionTitles = new Dictionary<string, string> {
            { "create", "جدید" }, { "update", "اصلاح" }, { "unchanged", "بدون تغییر" }, { "error", "خطا" } };

        static object PlanList()
        {
            return Plans.Select((p, i) =>
            {
                var c = p.Counts();
                var y = p.Params["year"]; var m = p.Params["month"];
                return new Row { { "i", i }, { "file", Path.GetFileName(p.File) }, { "sheet", p.Sheet }, { "title", p.Title }, { "kind", p.Kind },
                    { "when", PileCompile.Py.Truthy(m) && PileCompile.Py.Truthy(y) ? Jalali.Months[(int)Money.L(m) - 1] + " " + Money.L(y) : "—" },
                    { "create", c["create"] }, { "update", c["update"] }, { "unchanged", c["unchanged"] }, { "error", c["error"] },
                    { "problems", p.Problems }, { "selected", p.Selected && p.Problems.Count == 0 }, { "seen", p.AlreadyImported },
                    { "year", y }, { "month", m }, { "contractor_id", p.Params["contractor_id"] }, { "active", p.Params["active"] },
                    { "effective_from", p.Params["effective_from"] == null ? null : Jalali.FromIso(p.Params["effective_from"]) } };
            }).ToList();
        }

        /// <summary>ImporterPage.plan: bank files first, then the rest by path; unreadable files listed.</summary>
        static object PlanPaths(IEnumerable<string> paths)
        {
            var list = paths.Where(p => !Path.GetFileName(p).StartsWith("~$"))
                .OrderBy(p => Path.GetFileNameWithoutExtension(p).Contains("بانک") ? 0 : 1).ThenBy(p => p, StringComparer.Ordinal).ToList();
            var plans = new List<SheetPlan>(); var failed = new List<string>(); var other = new Dictionary<string, List<string>>();
            foreach (var p in list)
            {
                try
                {
                    var got = Import.IsExcel(p) ? Import.PlanFile(p) : new List<SheetPlan>();
                    if (got.Count > 0) { plans.AddRange(got); continue; }
                    var k = SniffPage(p);  // not one of this page's kinds: maybe a file another page imports
                    if (k == null) { failed.Add("«" + Path.GetFileName(p) + "»: نوعش شناخته نشد"); continue; }
                    if (!other.ContainsKey(k)) other[k] = new List<string>();
                    other[k].Add(p);
                }
                catch (ArgumentException e) { failed.Add(e.Message); }
            }
            var routed = new List<string>();
            foreach (var kv in other)
                try { routed.Add(PageTitles[kv.Key] + " (" + kv.Value.Count + " فایل): " + RunPageImport(kv.Key, kv.Value)); }
                catch (Exception e) { failed.Add(PageTitles[kv.Key] + ": " + e.Message); }
            if (plans.Count == 0 && failed.Count == 0 && routed.Count == 0) throw new ArgumentException("در فایل‌های انتخابی، شیت قابل‌شناسایی پیدا نشد");
            Plans.AddRange(plans);
            return new Row { { "failed", failed.Take(15).ToList() }, { "routed", routed }, { "found", plans.Count }, { "plans", PlanList() } };
        }

        // ---- files the other pages import: recognised by the same marks those importers check, then handed to them as-is
        static readonly Dictionary<string, string> PageTitles = new Dictionary<string, string> {
            { "letter", "نامه‌ها" }, { "statement", "صورت وضعیت" }, { "gatepass", "گیت پاس" }, { "exit", "خروج موقت کالا" }, { "inbound", "ورود کالا" }, { "fin", "مالی (هزینه/درآمد)" } };

        static string SniffPage(string path)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".docx" || ext == ".pdf") return "letter";
            if (!Import.IsExcel(path)) return null;
            var book = Xlsx.Read(path);
            var names = new HashSet<string>(book.Select(s => s.Key.Trim()));
            if (names.Contains("WPA")) return "statement";
            if (new[] { "لیست اصلی", "مهمان", "طب کار", "کلاس ایمنی" }.Any(names.Contains)) return "gatepass";
            var first = book.Count > 0 ? book[0].Value : new List<List<object>>();
            Func<int, int, string> c = (r, col) => r - 1 < first.Count && col < first[r - 1].Count ? Convert.ToString(first[r - 1][col]) ?? "" : "";
            if (c(1, 4).Contains("خروج موقت")) return "exit";
            if (c(4, 1).Contains("فرم ورود")) return "inbound";
            foreach (var s in book)  // Fin.ImportXlsx: a تاریخ header with مبلغ دریافتی ریال or نوع هزینه
                foreach (var row in s.Value.Take(15))
                {
                    var h = new HashSet<string>(row.Select(x => Import.Norm(x)));
                    if (h.Contains(Import.Norm("تاریخ")) && (h.Contains(Import.Norm("مبلغ دریافتی ریال")) || h.Contains(Import.Norm("نوع هزینه")))) return "fin";
                }
            return null;
        }

        static readonly Dictionary<string, string> Said = new Dictionary<string, string> { { "added", "جدید" }, { "skipped", "تکراری" }, { "bad", "خطا" }, { "scans", "اسکن" },
            { "staff", "لیست اصلی" }, { "guests", "مهمان" }, { "medical", "طب کار" }, { "klass", "کلاس ایمنی" } };

        static string RunPageImport(string kind, List<string> paths)
        {
            Func<Dictionary<string, object>> all = () => new Dictionary<string, object> { { "paths", string.Join("|", paths) } };
            Func<string, Dictionary<string, object>> one = p => new Dictionary<string, object> { { "paths", p }, { "path", p } };
            Func<object, string> say = o => string.Join("، ", ((Row)o).Where(x => !(x.Value is System.Collections.IList) || ((System.Collections.IList)x.Value).Count > 0)
                .Select(x => (Said.ContainsKey(x.Key) ? Said[x.Key] : x.Key) + " " + (x.Value is System.Collections.IList ? ((System.Collections.IList)x.Value).Count.ToString() : Convert.ToString(x.Value))));
            switch (kind)
            {
                case "letter": return say(LetterImport(all()));
                case "statement": return say(StImport(all()));
                case "exit": return say(ExitImport(all()));
                case "inbound": return say(InbImport(all()));
                case "gatepass": return string.Join(" · ", paths.Select(p => say(GpImport(one(p)))));  // reads one file per call
                default: return string.Join(" · ", paths.Select(p => Json.Serialize(FinImport(one(p)))));
            }
        }

        static object ImpFiles(Dictionary<string, object> a)
        {
            if (a.ContainsKey("paths")) return PlanPaths(Arr(a["paths"]).Cast<string>());  // tests
            var f = MainForm.OpenFiles("Excel، Word یا PDF|*.xlsx;*.xlsm;*.docx;*.pdf", true);
            return f == null ? null : PlanPaths(f);
        }

        static object ImpFolder(Dictionary<string, object> a)
        {
            var d = MainForm.PickFolder("انتخاب پوشه (همه زیرپوشه‌ها خوانده می‌شوند)");
            if (d == null) return null;
            return PlanPaths(Directory.EnumerateFiles(d, "*.xls*", SearchOption.AllDirectories)
                .Where(p => new[] { ".xlsx", ".xlsm" }.Contains(Path.GetExtension(p).ToLowerInvariant())).OrderBy(p => p, StringComparer.Ordinal));
        }

        static object ImpList(Dictionary<string, object> a) { if (S(a, "clear") == "True") Plans.Clear(); return PlanList(); }

        static object ImpRows(Dictionary<string, object> a)
        {
            int i = I(a, "i");
            if (i < 0 || i >= Plans.Count) return new List<Row>();
            var want = S(a, "filter");
            return Plans[i].Rows.Where(x => want == null || x.Action == want).Select(x => new Row {
                { "excel_row", x.ExcelRow }, { "action", ActionTitles[x.Action] }, { "label", x.Label }, { "detail", x.FileSide ?? x.Detail },
                { "db", x.DbSide ?? "" }, { "_editable", x.Action == "update" },  // only an «اصلاح» row overlaps the database: tick the side to keep
                { "use_db", x.Action == "update" ? (object)x.KeepDb : null }, { "use_file", x.Action == "update" ? (object)!x.KeepDb : null },
                { "msgs", string.Join(" | ", x.Errors.Concat(x.Warnings.Select(w => "⚠ " + w))) },
                { "_color", x.Action == "error" ? "bad" : x.Action == "unchanged" ? "muted" : x.Warnings.Count > 0 ? "warn" : null } }).ToList();
        }

        /// <summary>Which side an «اصلاح» row keeps: db=True leaves the database as it is. No excel_row: every «اصلاح» row of the sheet.</summary>
        static object ImpKeep(Dictionary<string, object> a)
        {
            var row = N(a, "excel_row");
            foreach (var r in Plans[I(a, "i")].Rows.Where(x => x.Action == "update" && (row == null || x.ExcelRow == row.Value))) r.KeepDb = S(a, "db") == "True";
            return PlanList();
        }

        static object ImpSelect(Dictionary<string, object> a) { Plans[I(a, "i")].Selected = S(a, "on") == "True"; return true; }

        /// <summary>ImporterPage.replan: the user's year / month / contractor / wage date / active.</summary>
        static object ImpReplan(Dictionary<string, object> a)
        {
            var p = Plans[I(a, "i")];
            var eff = S(a, "effective_from");
            p.Params["year"] = N(a, "year");
            p.Params["month"] = N(a, "month");
            p.Params["contractor_id"] = N(a, "contractor_id");
            p.Params["effective_from"] = string.IsNullOrWhiteSpace(eff) ? null : Jalali.ToIso(eff);
            p.Params["active"] = S(a, "active") == "True";
            Import.Replan(p);
            return PlanList();
        }

        /// <summary>ImporterPage.commit: backup, the personnel bank first, re-match the rest, then show the new state.</summary>
        static object ImpCommit(Dictionary<string, object> a)
        {
            var todo = Plans.Where(p => p.Selected && p.Problems.Count == 0).ToList();
            if (todo.Count == 0) throw new ArgumentException("هیچ شیتی برای ثبت انتخاب نشده");
            if (S(a, "backup") != "False") Backup.Create("pre_import");
            var emp = todo.Where(p => p.Kind == "employees").ToList();
            var rest = todo.Where(p => p.Kind != "employees").ToList();
            Dictionary<string, int> res;
            try
            {
                res = emp.Count > 0 ? Import.Commit(emp) : new Dictionary<string, int> { { "create", 0 }, { "update", 0 } };
                if (emp.Count > 0 && rest.Count > 0)
                {
                    rest = rest.Select(Import.Replan).ToList();
                    var more = Import.Commit(rest.Where(p => p.Problems.Count == 0).ToList());
                    res = new Dictionary<string, int> { { "create", res["create"] + more["create"] }, { "update", res["update"] + more["update"] } };
                }
                else if (rest.Count > 0) res = Import.Commit(rest);
            }
            catch (Exception e)
            {
                Log.Write("import commit: " + e);
                throw new ArgumentException("ثبت انجام نشد و هیچ تغییری ذخیره نشد:\n" + e.Message);
            }
            foreach (var p in Plans) { Import.Replan(p); p.AlreadyImported = true; }
            return new Row { { "create", res["create"] }, { "update", res["update"] }, { "plans", PlanList() } };
        }

        /// <summary>Test-only: every plan in full, for parity with Python's SheetPlan objects.</summary>
        static object ImpDump(Dictionary<string, object> a)
        {
            return Plans.Select(p => new Row { { "file", Path.GetFileName(p.File) }, { "sheet", p.Sheet }, { "kind", p.Kind }, { "params", p.Params },
                { "problems", p.Problems }, { "already", p.AlreadyImported },
                { "rows", p.Rows.Select(r => new Row { { "excel_row", r.ExcelRow }, { "label", r.Label }, { "detail", r.Detail }, { "action", r.Action },
                    { "errors", r.Errors }, { "warnings", r.Warnings } }).ToList() } }).ToList();
        }
    }
}
