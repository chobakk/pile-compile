// Page data. Each route = one SQL query, rows go to the page as JSON. Rules follow the Python app 0.3.5 (named per route).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace PileCompile
{
    public static partial class Api
    {
        public static Db Db;
        public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
        delegate object Route(Dictionary<string, object> a);

        static readonly Dictionary<string, Route> Routes = new Dictionary<string, Route>
        {
            { "boot", Boot }, { "dev_login", a => { if (!Usage.Login(S(a, "user"), S(a, "pass"))) throw new ArgumentException("نام کاربری یا رمز اشتباه است"); return true; } }, { "dev_usage", a => { if (!Usage.Login(S(a, "user"), S(a, "pass"))) throw new ArgumentException("نام کاربری یا رمز اشتباه است"); return Usage.List(); } }, { "set_theme", SetTheme }, { "undo", Undo.UndoRoute }, { "redo", Undo.RedoRoute },
            { "employees", Employees }, { "contractors", Contractors },
            { "prices", Prices }, { "price_history", PriceHistory }, { "rate_edit", RateEdit }, { "report_move", ReportMove }, { "piece_move", PieceMove }, { "plan_save", PlanSave }, { "machine_save", MachineSave }, { "employee_more", EmployeeMore }, { "wages", Wages }, { "wage_set", WageSet }, { "audit", Audit },
            { "payroll", Payroll }, { "set_payroll_input", SetPayrollInput }, { "contractor_pay", ContractorPayRoute },
            { "pay_day", PayDayRoute }, { "advances", Advances }, { "set_deducted", SetDeducted }, { "save_advance", SaveAdvance },
            { "money_dump", MoneyDump }, { "export_xlsx", ExportXlsx },
            { "production_month", ProductionMonthRoute }, { "report_cell", ReportCell }, { "production_fill_headcount", ProductionFillHeadcount }, { "present_count", PresentCountRoute }, { "report_form", ReportForm }, { "report_save", ReportSave }, { "report_delete", ReportDelete },
            { "piece_month", PieceMonth }, { "piece_cell", PieceCell }, { "piece_form", PieceForm }, { "piece_save", PieceSave }, { "piece_flag", PieceFlag }, { "piece_delete", PieceDelete },
            { "attendance", AttendanceRoute }, { "set_attendance", SetAttendanceRoute }, { "att_clear", AttClear }, { "set_lunch", SetLunchRoute }, { "attendance_xlsx", AttendanceXlsx },
            { "daily_form", DailyForm }, { "project_day", ProjectDayRoute }, { "save_day", SaveDayRoute }, { "project_days", ProjectDays }, { "pick_logo", PickLogo }, { "day_step", DayStep },
            { "imp_files", ImpFiles }, { "imp_folder", ImpFolder }, { "imp_list", ImpList }, { "imp_rows", ImpRows }, { "imp_select", ImpSelect }, { "imp_keep", ImpKeep },
            { "imp_replan", ImpReplan }, { "imp_commit", ImpCommit }, { "imp_dump", ImpDump },
            { "dashboard", DashboardRoute }, { "employee_get", EmployeeGet }, { "employee_save", EmployeeSave }, { "employee_active", EmployeeActive },
            { "contractor_save", ContractorSave }, { "person", PersonRoute }, { "person_jobs", PersonJobs }, { "exit_list", ExitList }, { "exit_get", ExitGet }, { "exit_save", ExitSave }, { "exit_import", ExitImport }, { "exit_back", ExitBack },
            { "asset_list", AssetList }, { "asset_save", AssetSave }, { "asset_import", AssetImport },
            { "gp_list", GpList }, { "gp_save", GpSave }, { "gp_delete", GpDelete }, { "gp_move", GpMove }, { "gp_doc_list", GpDocList }, { "gp_doc_save", GpDocSave },
            { "gp_order", GpOrder }, { "gp_requests", GpRequests }, { "gp_request", GpRequest }, { "gp_xlsx", GpXlsx }, { "gp_import", GpImport },
            { "letter_list", LetterList }, { "letter_get", LetterGet }, { "letter_save", LetterSave }, { "letter_docx", LetterDocx }, { "letter_import", LetterImport },
            { "inb_list", InbList }, { "inb_get", InbGet }, { "inb_save", InbSave }, { "inb_xlsx", InbXlsx }, { "inb_import", InbImport }, { "ins_list", InsList }, { "tm_load", TmLoad }, { "tm_write", TmWrite }, { "tm_xlsx", TmXlsx }, { "tm_pick_mdb", TmPickMdb }, { "tm_people", TmPeople }, { "tm_person_set", TmPersonSet }, { "tm_months", TmMonths }, { "tm_month_rows", TmMonthRows }, { "tm_month_delete", TmMonthDelete }, { "tm_disk", TmDisk }, { "rep_mandays", RepMandays },
            { "pay_list", PayList }, { "pay_people", PayPeople }, { "pay_save", PaySave }, { "pay_delete", PayDelete }, { "adv_delete", AdvDelete }, { "adv_save", AdvSave }, { "st_delete", StDelete },
            { "st_list", StList }, { "st_get", StGet }, { "st_save", StSave }, { "st_fill", StFill }, { "st_import", StImport }, { "st_xlsx", StXlsx }, { "price_set", PriceSet }, { "checks", ChecksRoute }, { "audit_clear", AuditClear }, { "merge", MergeRoute }, { "period_delete", PeriodDelete }, { "clip", Clip },
            { "backups", BackupsRoute }, { "backup_make", BackupMake }, { "backup_info", BackupInfo }, { "backup_restore", BackupRestore }, { "month_import", MonthImport }, { "open_folder", OpenFolder },
            { "settings", SettingsRoute }, { "workplace", a => Workplace.Get() }, { "workplace_save", Workplace.Save },
            { "contract_list", ContractList }, { "contract_add", ContractAdd }, { "contract_delete", ContractDelete }, { "contract_text", ContractText }, { "contract_text_save", ContractTextSave }, { "settings_save", SettingsSave }, { "update_check", UpdateCheck }, { "update_state", UpdateState }, { "update_install", UpdateInstall },
            { "fin_month", FinMonth }, { "fin_save", FinSave }, { "fin_delete", FinDelete }, { "fin_import", FinImport },
            { "receipts", ReceiptsRoute }, { "receipt_add", ReceiptAdd }, { "receipt_scan", ReceiptScan }, { "receipt_open", ReceiptOpen }, { "receipt_delete", ReceiptDelete },
            { "sync_status", SyncStatus }, { "sync_setup", SyncSetup }, { "sync_now", SyncNow }, { "sync_off", SyncOff },
            { "form_list", FormList }, { "form_open", FormOpen }, { "weekly", WeeklyRoute }, { "weekly_set", WeeklySet }, { "weekly_xlsx", WeeklyXlsx },
        };

        static int I(Dictionary<string, object> a, string k) { return (int)N(a, k).Value; }
        static int[] Ym(Dictionary<string, object> a, string k) { var s = S(a, k).Split('/'); return new[] { int.Parse(s[0]), int.Parse(s[1]) }; }
        static string Ymd(int[] ym) { return ym == null ? null : ym[0] + "/" + ym[1]; }

        /// <summary>ISO dates in result rows -> Jalali for the page.</summary>
        static List<Dictionary<string, object>> J(List<Dictionary<string, object>> rows, params string[] keys)
        {
            foreach (var r in rows) foreach (var k in keys) if (r.ContainsKey(k)) r[k] = Jalali.FromIso(r[k]);
            return rows;
        }

        // PayrollPage: month list, staff payroll, both contractors, personnel piecework totals
        static object Payroll(Dictionary<string, object> a)
        {
            var months = Money.PayrollMonths().Select(Ymd).ToList();
            var ym = S(a, "month") != null ? Ym(a, "month") : months.Count > 0 ? Ym(new Dictionary<string, object> { { "m", months[0] } }, "m") : Money.TodayYM();
            var mr = Money.MonthRange(ym[0], ym[1]);
            var names = Db.Query("SELECT name, workshop_label FROM contractor ORDER BY id");
            Func<string, string, string> cname = (lbl, dflt) => names.Where(c => ((c["workshop_label"] as string) ?? "").Trim() == lbl).Select(c => (string)c["name"]).FirstOrDefault() ?? dflt;
            return new
            {
                month = Ymd(ym), months,
                staff = Money.PayrollMonth(ym[0], ym[1]),
                piece = Money.PersonnelSheets(mr[0], mr[1])["کل"],
                basket = new { name = cname("سبد باف", "خوشرو"), summary = Money.ContractorSummary("basket", ym[0], ym[1]), detail = Money.ContractorPay(mr[0], mr[1], "basket") },
                concrete = new { name = cname("بتن ریز", "دورقی"), summary = Money.ContractorSummary("concrete", ym[0], ym[1]), detail = Money.ContractorPay(mr[0], mr[1], "concrete") },
            };
        }

        static object SetPayrollInput(Dictionary<string, object> a)
        {
            var ym = Ym(a, "month");
            var v = Jalali.En(S(a, "value"));
            double? val = string.IsNullOrWhiteSpace(v) ? (double?)null : double.Parse(v.Replace("٬", "").Replace(",", "").Replace("/", "."), CultureInfo.InvariantCulture);
            Money.SetPayrollInput(N(a, "employee_id").Value, ym[0], ym[1], S(a, "key"), val);
            return Money.PayrollMonth(ym[0], ym[1]).First(r => (long)r["employee_id"] == N(a, "employee_id").Value);
        }

        static object ContractorPayRoute(Dictionary<string, object> a)
        {
            var ym = Ym(a, "month"); var mr = Money.MonthRange(ym[0], ym[1]);
            return new { summary = Money.ContractorSummary(S(a, "kind"), ym[0], ym[1]), detail = Money.ContractorPay(mr[0], mr[1], S(a, "kind")) };
        }

        static object PayDayRoute(Dictionary<string, object> a)
        {
            var months = Money.PayrollMonths().Select(Ymd).ToList();
            if (S(a, "from") == null) return new { months, from = months.FirstOrDefault(), to = months.FirstOrDefault(), result = (object)null };
            int[] f = Ym(a, "from"), t = Ym(a, "to");
            if (f[0] * 100 + f[1] > t[0] * 100 + t[1]) { var x = f; f = t; t = x; }
            return new { months, from = Ymd(f), to = Ymd(t), result = Money.PayDay(f, t) };
        }

        static object Advances(Dictionary<string, object> a)
        {
            var ym = S(a, "month") != null ? Ym(a, "month") : Money.LatestAdvanceMonth() ?? Money.TodayYM();
            var mr = Money.MonthRange(ym[0], ym[1]);
            var rows = J(Money.ListAdvances(mr[0], mr[1]), "date"); Fin.AddAdvanceReceiptCounts(rows);
            return new { month = Ymd(ym), rows, balances = J(Money.AdvanceBalances(), "last"),
                         people = Db.Query("SELECT id, first_name || ' ' || last_name AS name, national_id FROM employee e WHERE active = 1 AND " + Money.NoMoney + " ORDER BY last_name, first_name") };
        }

        static object SetDeducted(Dictionary<string, object> a)
        {
            var ids = ((System.Collections.ArrayList)a["ids"]).Cast<object>().Select(Convert.ToInt64);
            return Money.SetDeducted(ids, S(a, "deducted") == "True");
        }

        static object SaveAdvance(Dictionary<string, object> a)
        {
            var amt = Jalali.En(S(a, "amount") ?? "").Replace("٬", "").Replace(",", "").Trim();
            long amount;
            if (!long.TryParse(amt, out amount)) throw new ArgumentException("مبلغ نامعتبر است");
            Money.SaveAdvance(Jalali.ToIso(S(a, "date")), N(a, "employee_id") ?? 0, amount, string.IsNullOrWhiteSpace(S(a, "account")) ? null : S(a, "account").Trim(),
                              string.IsNullOrWhiteSpace(S(a, "notes")) ? null : S(a, "notes").Trim());
            return true;
        }

        static List<object> Arr(object v) { return ((System.Collections.IEnumerable)v).Cast<object>().ToList(); }
        /// <summary>Jalali or ISO text (or null) → ISO date.</summary>
        public static string IsoOf(object v) { var s = v as string; return string.IsNullOrWhiteSpace(s) ? null : s.Contains("-") ? s.Substring(0, 10) : Jalali.ToIso(s); }

        // DataTable.export: what the page shows -> .xlsx (title row, date row, header, rows, totals)
        static object ExportXlsx(Dictionary<string, object> a)
        {
            int y, m, d;
            Jalali.FromDate(DateTime.Today, out y, out m, out d);
            var title = S(a, "title");
            var path = MainForm.SaveAs(title + "-" + string.Format("{0:0000}-{1:00}-{2:00}", y, m, d) + ".xlsx", "Excel (*.xlsx)|*.xlsx");
            if (path == null) return false;
            var kinds = Arr(a["kinds"]).Select(k => (string)k).ToList();
            var rows = Arr(a["rows"]).Select(r => Arr(r).Select((v, i) => v is decimal ? (object)Convert.ToDouble(v) : v is string && kinds[i] == "date" ? v : v).ToList()).ToList();
            try { Xlsx.ExportTable(path, title, Arr(a["headers"]).Select(h => (string)h).ToList(), kinds, Arr(a["totals"]).Select(t => (bool)t).ToList(), rows, S(a, "filters"), Workplace.Name(Db)); }
            catch (IOException e) { throw new ArgumentException("ذخیره نشد (فایل باز است؟): " + e.Message); }
            return true;
        }

        /// <summary>Test only: every money figure, month by month (same order as tests/parity_money.py runs the Python side).</summary>
        static object MoneyDump(Dictionary<string, object> a)
        {
            var outd = new Dictionary<string, object>();
            int[] ym = Ym(a, "from"), end = Ym(a, "to");
            for (; ym[0] * 100 + ym[1] <= end[0] * 100 + end[1]; ym = ym[1] == 12 ? new[] { ym[0] + 1, 1 } : new[] { ym[0], ym[1] + 1 })
            {
                var mr = Money.MonthRange(ym[0], ym[1]);
                var k = Ymd(ym);
                outd["payroll " + k] = Money.PayrollMonth(ym[0], ym[1]);
                outd["debt " + k] = Money.CarriedDebt(ym[0], ym[1]).ToDictionary(x => x.Key.ToString(), x => (object)x.Value);
                outd["sheets " + k] = Money.PersonnelSheets(mr[0], mr[1]);
                foreach (var kind in new[] { "basket", "concrete" })
                {
                    outd[kind + " pay " + k] = Money.ContractorPay(mr[0], mr[1], kind);
                    outd[kind + " sheet " + k] = Money.ContractorSheet(mr[0], mr[1], kind);
                    outd[kind + " summary " + k] = Money.ContractorSummary(kind, ym[0], ym[1]);
                }
                outd["payday " + k] = Money.PayDay(ym, ym);
                outd["advances " + k] = Money.ListAdvances(mr[0], mr[1]);
            }
            outd["payday all"] = Money.PayDay(Ym(a, "from"), end);
            outd["balances"] = Money.AdvanceBalances();
            outd["months"] = Money.PayrollMonths();
            outd["latest"] = new object[] { Money.LatestMonth(), Money.LatestAdvanceMonth() };
            return outd;
        }

        public static string Call(string name, string body)
        {
            Route r;
            if (!Routes.TryGetValue(name, out r)) return Json.Serialize(new { error = "مسیر ناشناخته: " + name });
            bool step = name != "undo" && name != "redo";
            long before = step ? Undo.Mark() : 0;
            try
            {
                var a = string.IsNullOrWhiteSpace(body) ? new Dictionary<string, object>() : Json.Deserialize<Dictionary<string, object>>(body);
                return Json.Serialize(new { data = r(a) });
            }
            catch (ArgumentException e) { return Json.Serialize(new { error = e.Message }); }
            catch (Exception e) { Log.Write(name + ": " + e); return Json.Serialize(new { error = "خطا: " + e.Message }); }
            finally { if (step) Undo.Close(before); }
        }

        static string S(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v != null ? v.ToString() : null; }
        static long? N(Dictionary<string, object> a, string k) { var s = S(a, k); return string.IsNullOrEmpty(s) ? (long?)null : long.Parse(s); }
        static bool True(object v) { return v != null && Convert.ToInt64(v) != 0; }

        // app_setting values are JSON (SQLAlchemy JSON column)
        public static object Setting(string key)
        {
            var v = Db.Scalar("SELECT value FROM app_setting WHERE key=?", key);  // numbers come back as INTEGER/REAL (column affinity)
            return v is string ? Json.DeserializeObject((string)v) : v;
        }

        static object Boot(Dictionary<string, object> a)
        {
            return new
            {
                version = App.Version,
                updater = Update.CheckerVersion,
                today = Jalali.TodayLong(),
                todayJ = Jalali.FromIso(DateTime.Today.ToString("yyyy-MM-dd")),
                month = Ymd(Money.LatestMonth() ?? Money.TodayYM()),
                dark = Setting("ui_dark") is bool && (bool)Setting("ui_dark"),
                db = Db.Path,
                contractors = Db.Query("SELECT id, name FROM contractor ORDER BY id"),
            };
        }

        static object SetTheme(Dictionary<string, object> a)
        {
            // settings_service.set_value: JSON true/false, audited, nothing written when unchanged
            object old = Setting("ui_dark");
            bool dark = S(a, "dark") == "True";
            if (old is bool && (bool)old == dark) return true;
            Db.Exec("INSERT INTO app_setting(key, value) VALUES('ui_dark', ?) ON CONFLICT(key) DO UPDATE SET value=excluded.value", dark ? "true" : "false");
            AddAudit("update", "settings", null, null, PyJson(new Dictionary<string, object> { { "ui_dark", old } }),
                     PyJson(new Dictionary<string, object> { { "ui_dark", dark } }), null, "تنظیم ui_dark");
            return true;
        }

        /// <summary>Python json.dumps (ensure_ascii, ", " / ": ", floats keep ".0") — how SQLAlchemy JSON columns store audit values.</summary>
        public static string PyJson(object v)
        {
            if (v == null) return "null";
            if (v is bool) return (bool)v ? "true" : "false";
            if (v is long || v is int) return Convert.ToInt64(v).ToString();
            if (v is double || v is decimal || v is float)
            {
                double d = Convert.ToDouble(v);
                var s = d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                return s.Contains(".") || s.Contains("E") ? s.Replace("E+", "e+").Replace("E-", "e-") : s + ".0";
            }
            var dict = v as System.Collections.IDictionary;
            if (dict != null)
            {
                var parts = new List<string>();
                foreach (System.Collections.DictionaryEntry kv in dict) parts.Add(PyJson(kv.Key.ToString()) + ": " + PyJson(kv.Value));
                return "{" + string.Join(", ", parts) + "}";
            }
            if (v is System.Collections.IEnumerable && !(v is string))
                return "[" + string.Join(", ", ((System.Collections.IEnumerable)v).Cast<object>().Select(PyJson)) + "]";
            var sb = new StringBuilder("\"");
            foreach (char c in v.ToString())
            {
                if (c == '"') sb.Append("\\\""); else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n"); else if (c == '\r') sb.Append("\\r"); else if (c == '\t') sb.Append("\\t");
                else if (c < 0x20 || c > 0x7e) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        /// <summary>audit_service.audit; at = local time like models.base.now().</summary>
        public static void AddAudit(string action, string module, string recordType, long? recordId, string oldJson, string newJson, string reason, string summary)
        {
            Db.Exec("INSERT INTO audit_log(at, action, module, record_type, record_id, old_value, new_value, reason, summary) VALUES(?,?,?,?,?,?,?,?,?)",
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ".000000", action, module, recordType, recordId, oldJson ?? "null", newJson ?? "null", reason, summary);
        }

        // employee_service.list_employees(contractor_id, active) + EmployeesPage.refresh
        static object Employees(Dictionary<string, object> a)
        {
            var act = S(a, "active");  // "1" | "0" | null = all
            var ws = S(a, "workshop");  // e.g. محمودیان: matched by workshop label or name, as the setup may rename it
            var cid = ws == null ? (object)N(a, "contractor")
                : Db.Scalar("SELECT id FROM contractor WHERE workshop_label = ?1 OR name = ?1 ORDER BY workshop_label = ?1 DESC LIMIT 1", ws);
            var rows = Db.Query(@"SELECT e.id, e.national_id, e.first_name || ' ' || e.last_name AS name, e.father_name AS father,
                    e.personnel_no, e.job_title AS job, c.name AS contractor, e.contractor_id, e.mobile, e.hire_date AS hire, e.active, e.name_key
                FROM employee e LEFT JOIN contractor c ON c.id = e.contractor_id
                WHERE (?1 IS NULL OR e.active = ?1) AND (?2 IS NULL OR e.contractor_id = ?2)
                ORDER BY e.last_name, e.first_name", act == null ? null : (object)long.Parse(act), cid);
            foreach (var r in rows) { r["name"] = ((string)r["name"]).Trim(); r["hire"] = Jalali.FromIso(r["hire"]); r["active"] = True(r["active"]); }
            return rows;
        }

        // ContractorsPage.refresh: people = active employees per contractor
        static object Contractors(Dictionary<string, object> a)
        {
            var rows = Db.Query(@"SELECT c.id, c.name, c.workshop_label AS label, c.role, c.active, c.notes,
                    (SELECT COUNT(*) FROM employee e WHERE e.contractor_id = c.id AND e.active = 1) AS people
                FROM contractor c ORDER BY c.id");
            foreach (var r in rows) r["active"] = True(r["active"]);
            return rows;
        }

        static readonly string[][] PriceGroups = {
            new[] { "basket", "سبد بافی (خوشرو)" }, new[] { "concrete", "بتن ریزی (دورقی)" }, new[] { "rebar_cut", "برش میلگرد" },
            new[] { "stirrup", "خاموت" }, new[] { "box_weld", "فول جوش باکس" }, new[] { "box_assembly", "مونتاژ باکس" } };

        // production_service.price_list(on): with several matching price rows the last one (highest id) wins, as the Python dict does
        static object Prices(Dictionary<string, object> a)
        {
            var on = Jalali.ToIso(S(a, "on")) ?? DateTime.Today.ToString("yyyy-MM-dd");
            var groups = PriceGroups.ToDictionary(g => g[0], g => g[1]);
            var rows = Db.Query(@"SELECT w.id, w.""group"" AS grp, w.title AS item, w.unit, p.unit_price AS price, p.basis, p.effective_from AS since
                FROM work_item w LEFT JOIN price p ON p.id = (SELECT MAX(id) FROM price q WHERE q.work_item_id = w.id
                    AND q.effective_from <= ?1 AND (q.effective_to IS NULL OR q.effective_to >= ?1))
                WHERE w.active = 1 AND w.""group"" IN ('basket','concrete','rebar_cut','stirrup','box_weld','box_assembly')
                ORDER BY w.sort, w.id", on);
            foreach (var r in rows)
            {
                r["group"] = groups[(string)r["grp"]]; r.Remove("grp");
                var b = r["basis"] as string;
                r["basis"] = b == "per_meter" ? "هر متر شمع" : b == "per_piece" ? "هر " + r["unit"] : "";
                r["since"] = Jalali.FromIso(r["since"]);
            }
            return new { on = Jalali.FromIso(on), rows };
        }

        // production_service.price_history: voided same-day rows (to < from) hidden
        static object PriceHistory(Dictionary<string, object> a)
        {
            bool wage = S(a, "t") == "wage";  // the same list for a person's base pay (id = the person)
            var rows = Db.Query(@"SELECT id, effective_from AS ""from"", effective_to AS ""to"", " + (wage ? "daily_wage" : "unit_price") + " AS price, notes FROM " + (wage ? "wage_rate" : "price") +
                " WHERE " + (wage ? "employee_id" : "work_item_id") + @" = ? AND (effective_to IS NULL OR effective_to >= effective_from)
                ORDER BY effective_from DESC, id DESC", N(a, "id"));
            foreach (var r in rows) { r["from"] = Jalali.FromIso(r["from"]); r["to"] = Jalali.FromIso(r["to"]); }
            return rows;
        }

        static readonly Dictionary<string, string> Actions = new Dictionary<string, string> {
            { "create", "افزودن" }, { "update", "ویرایش" }, { "deactivate", "غیرفعال‌سازی" }, { "activate", "فعال‌سازی" },
            { "import", "ورود اکسل" }, { "backup", "پشتیبان" }, { "restore", "بازیابی" } };

        // AuditPage.refresh: last 3000, "key: old ← new" for every key of new_value when both sides are non-empty
        static object Audit(Dictionary<string, object> a)
        {
            var rows = Db.Query("SELECT at, action, module, summary, reason, old_value, new_value FROM audit_log ORDER BY id DESC LIMIT 3000");
            var outRows = new List<object>(rows.Count);
            foreach (var r in rows)
            {
                var old = Parse(r["old_value"]) as IDictionary<string, object>;
                var nw = Parse(r["new_value"]) as IDictionary<string, object>;
                string ch = "";
                if (old != null && nw != null && old.Count > 0 && nw.Count > 0)
                    ch = string.Join("، ", nw.Keys.Select(k => k + ": " + Py(old.ContainsKey(k) ? old[k] : null) + " ← " + Py(nw[k])));
                string act = (string)r["action"], tr;
                outRows.Add(new
                {
                    at = Jalali.FromIso(r["at"], true),
                    action = Actions.TryGetValue(act, out tr) ? tr : act,
                    module = r["module"],
                    summary = Jalali.ShamsiText((r["summary"] ?? "") + (r["reason"] != null ? " (دلیل: " + r["reason"] + ")" : "")),
                    changes = Jalali.ShamsiText(ch.Length > 400 ? ch.Substring(0, 400) : ch),
                });
            }
            return outRows;
        }

        static object Parse(object json) { var s = json as string; return s == null ? null : Json.DeserializeObject(s); }

        /// <summary>Python str() of a JSON value, so audit text reads like the Python app's.</summary>
        static string Py(object v)
        {
            if (v == null) return "None";
            if (v is bool) return (bool)v ? "True" : "False";
            if (v is string) return (string)v;
            if (v is decimal) { var d = (decimal)v; var s = d.ToString(CultureInfo.InvariantCulture); return s; }
            if (v is IDictionary<string, object>)
                return "{" + string.Join(", ", ((IDictionary<string, object>)v).Select(kv => "'" + kv.Key + "': " + PyIn(kv.Value))) + "}";
            if (v is IEnumerable) return "[" + string.Join(", ", ((IEnumerable)v).Cast<object>().Select(PyIn)) + "]";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }
        static string PyIn(object v) { return v is string ? "'" + v + "'" : Py(v); }
    }
}
