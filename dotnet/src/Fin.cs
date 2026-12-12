// هزینه و درآمد (1.1.0): spending (card / tax ledgers of مالی.xlsx), income, and receipt files for expense, income and advance rows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PileCompile
{
    public static class Fin
    {
        static Db Db { get { return Api.Db; } }
        public static readonly Dictionary<string, string> Ledgers = new Dictionary<string, string> { { "card", "هزینه کارت" }, { "tax", "هزینه مالیاتی" } };
        public static readonly string[] Owners = { "expense", "income", "advance", "payment", "letter" };

        static string Txt(object v) { var s = v == null ? null : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture).Trim(); return string.IsNullOrEmpty(s) ? null : s; }

        // ---------------------------------------------------------------- lists
        static Dictionary<long, long> ReceiptCounts(string owner)
        {
            return Db.Query("SELECT owner_id, count(*) AS n FROM receipt WHERE owner = ? GROUP BY owner_id", owner).ToDictionary(r => (long)r["owner_id"], r => (long)r["n"]);
        }

        public static List<Row> Expenses(string from, string to)
        {
            var rows = Db.Query(@"SELECT id, spent_on AS date, ledger, person, account, category, title, qty, unit, unit_price, amount, receipt_ref, notes
                FROM expense WHERE spent_on BETWEEN ? AND ? ORDER BY spent_on DESC, id DESC", from, to);
            var rc = ReceiptCounts("expense");
            foreach (var r in rows) { long n; r["receipts"] = rc.TryGetValue((long)r["id"], out n) ? n : 0; r["ledger_title"] = Ledgers.ContainsKey((string)r["ledger"]) ? Ledgers[(string)r["ledger"]] : r["ledger"]; }
            return rows;
        }

        public static List<Row> Incomes(string from, string to)
        {
            var rows = Db.Query("SELECT id, received_on AS date, kind, payer, amount, notes FROM income WHERE received_on BETWEEN ? AND ? ORDER BY received_on DESC, id DESC", from, to);
            var rc = ReceiptCounts("income");
            foreach (var r in rows) { long n; r["receipts"] = rc.TryGetValue((long)r["id"], out n) ? n : 0; }
            return rows;
        }

        public static void AddAdvanceReceiptCounts(List<Row> advances)
        {
            var rc = ReceiptCounts("advance");
            foreach (var r in advances) { long n; r["receipts"] = rc.TryGetValue(Convert.ToInt64(r["id"]), out n) ? n : 0; }
        }

        /// <summary>Totals by category (all time and the month) and the running balance (all income - all spending).</summary>
        public static Row Summary(string from, string to)
        {
            return new Row {
                { "by_category", Db.Query(@"SELECT coalesce(category, '—') AS category, sum(CASE WHEN spent_on BETWEEN ?1 AND ?2 THEN amount ELSE 0 END) AS month,
                        sum(amount) AS total, count(*) AS n FROM expense GROUP BY coalesce(category, '—') ORDER BY total DESC", from, to) },
                { "expense_all", Money.L(Db.Scalar("SELECT coalesce(sum(amount), 0) FROM expense")) },
                { "income_all", Money.L(Db.Scalar("SELECT coalesce(sum(amount), 0) FROM income")) } };
        }

        /// <summary>Dashboard: [year, month, spending, income] for the last 6 Jalali months (oldest first) and the all-time balance.</summary>
        public static Row Dash()
        {
            var t = Money.TodayYM(); int y = t[0], m = t[1];
            var months = new List<object[]>();
            for (int i = 0; i < 6; i++)
            {
                var r = Money.MonthRange(y, m);
                months.Insert(0, new object[] { y, m, Money.L(Db.Scalar("SELECT coalesce(sum(amount), 0) FROM expense WHERE spent_on BETWEEN ? AND ?", r[0], r[1])),
                                                Money.L(Db.Scalar("SELECT coalesce(sum(amount), 0) FROM income WHERE received_on BETWEEN ? AND ?", r[0], r[1])) });
                if (--m == 0) { m = 12; y--; }
            }
            return new Row { { "months", months }, { "balance", Money.L(Db.Scalar("SELECT coalesce(sum(amount), 0) FROM income")) - Money.L(Db.Scalar("SELECT coalesce(sum(amount), 0) FROM expense")) } };
        }

        public static List<string> Categories() { return Db.Query("SELECT DISTINCT category FROM expense WHERE category IS NOT NULL ORDER BY category").Select(r => (string)r["category"]).ToList(); }

        // ---------------------------------------------------------------- save / delete
        public static long SaveExpense(long? id, Row v)
        {
            var amount = Amount(v["amount"]);
            var date = Jalali.ToIso(Txt(v["date"]));
            if (date == null) throw new ArgumentException("تاریخ را بنویسید");
            var ledger = Txt(v.ContainsKey("ledger") ? v["ledger"] : null) ?? "card";
            if (!Ledgers.ContainsKey(ledger)) throw new ArgumentException("دفتر نامعتبر است");
            object[] vals = { date, ledger, Txt(Get(v, "person")), Txt(Get(v, "account")), Txt(Get(v, "category")), Txt(Get(v, "title")),
                              Import.Number(Get(v, "qty")), Txt(Get(v, "unit")), NumOrNull(Get(v, "unit_price")), amount, Txt(Get(v, "notes")) };
            if (id == null)
            {
                id = Db.Insert(@"INSERT INTO expense(spent_on, ledger, person, account, category, title, qty, unit, unit_price, amount, notes, source, created_at, updated_at)
                    VALUES(?,?,?,?,?,?,?,?,?,?,?,'manual',?,?)", vals.Concat(new object[] { Entry.Now, Entry.Now }).ToArray());
                Api.AddAudit("create", "finance", "Expense", id, null, null, null, "هزینه " + amount.ToString("#,0") + " ریال");
            }
            else
            {
                Db.Exec(@"UPDATE expense SET spent_on=?, ledger=?, person=?, account=?, category=?, title=?, qty=?, unit=?, unit_price=?, amount=?, notes=?, updated_at=? WHERE id=?",
                        vals.Concat(new object[] { Entry.Now, id }).ToArray());
                Api.AddAudit("update", "finance", "Expense", id, null, null, null, "ویرایش هزینه " + amount.ToString("#,0") + " ریال");
            }
            return id.Value;
        }

        public static long SaveIncome(long? id, Row v)
        {
            var amount = Amount(v["amount"]);
            var date = Jalali.ToIso(Txt(v["date"]));
            if (date == null) throw new ArgumentException("تاریخ را بنویسید");
            object[] vals = { date, Txt(Get(v, "kind")), Txt(Get(v, "payer")), amount, Txt(Get(v, "notes")) };
            if (id == null)
            {
                id = Db.Insert("INSERT INTO income(received_on, kind, payer, amount, notes, source, created_at, updated_at) VALUES(?,?,?,?,?,'manual',?,?)",
                               vals.Concat(new object[] { Entry.Now, Entry.Now }).ToArray());
                Api.AddAudit("create", "finance", "Income", id, null, null, null, "درآمد " + amount.ToString("#,0") + " ریال");
            }
            else
            {
                Db.Exec("UPDATE income SET received_on=?, kind=?, payer=?, amount=?, notes=?, updated_at=? WHERE id=?", vals.Concat(new object[] { Entry.Now, id }).ToArray());
                Api.AddAudit("update", "finance", "Income", id, null, null, null, "ویرایش درآمد " + amount.ToString("#,0") + " ریال");
            }
            return id.Value;
        }

        public static void Delete(string owner, long id)
        {
            if (owner != "expense" && owner != "income") throw new ArgumentException("نوع نامعتبر");
            var amt = Money.L(Db.Scalar("SELECT amount FROM " + owner + " WHERE id = ?", id));
            Db.Exec("DELETE FROM receipt WHERE owner = ? AND owner_id = ?", owner, id);
            Db.Exec("DELETE FROM " + owner + " WHERE id = ?", id);
            Api.AddAudit("delete", "finance", owner == "expense" ? "Expense" : "Income", id, null, null, null, (owner == "expense" ? "حذف هزینه " : "حذف درآمد ") + amt.ToString("#,0") + " ریال");
        }

        static object Get(Row v, string k) { object o; return v.TryGetValue(k, out o) ? o : null; }
        static long Amount(object v)
        {
            var n = NumOrNull(v);
            if (n == null || n <= 0) throw new ArgumentException("مبلغ نامعتبر است");
            return n.Value;
        }
        static long? NumOrNull(object v) { var d = Import.Number(v); return d == null ? (long?)null : Money.Round(d.Value); }

        // ---------------------------------------------------------------- receipts (file bytes kept in the DB as base64, so they sync with it)
        public const long MaxReceipt = 300L * 1024 * 1024;  // shortcut: whole file in one base64 row (sync push of a ~100 MB+ row may hit GitHub limits), stream it if sync is used with huge files
        static readonly Dictionary<string, string> OwnerTable = new Dictionary<string, string> { { "expense", "expense" }, { "income", "income" }, { "advance", "advance" }, { "payment", "payment" }, { "letter", "letter" } };

        public static List<Row> Receipts(string owner, long ownerId)
        {
            return Db.Query("SELECT id, file_name AS name, size_bytes AS size, created_at AS at FROM receipt WHERE owner = ? AND owner_id = ? ORDER BY id", owner, ownerId);
        }

        public static long AddReceipt(string owner, long ownerId, string path)
        {
            if (!OwnerTable.ContainsKey(owner)) throw new ArgumentException("نوع نامعتبر");
            if (Db.Scalar("SELECT 1 FROM " + OwnerTable[owner] + " WHERE id = ?", ownerId) == null) throw new ArgumentException("ردیف پیدا نشد");
            var fi = new FileInfo(path);
            if (fi.Length > MaxReceipt) throw new ArgumentException("فایل «" + fi.Name + "» بزرگ‌تر از ۳۰۰ مگابایت است");
            return AddReceipt(owner, ownerId, fi.Name, File.ReadAllBytes(path));
        }

        /// <summary>Also the phone's receipt photo (Phone.cs "receipt" op, 1.9.27).</summary>
        public static long AddReceipt(string owner, long ownerId, string name, byte[] bytes)
        {
            if (!OwnerTable.ContainsKey(owner)) throw new ArgumentException("نوع نامعتبر");
            if (Db.Scalar("SELECT 1 FROM " + OwnerTable[owner] + " WHERE id = ?", ownerId) == null) throw new ArgumentException("ردیف پیدا نشد");
            var id = Db.Insert("INSERT INTO receipt(owner, owner_id, file_name, data, size_bytes, created_at) VALUES(?,?,?,?,?,?)",
                               owner, ownerId, name, Convert.ToBase64String(bytes), (long)bytes.Length, Entry.Now);
            Api.AddAudit("create", "finance", "Receipt", id, null, null, null, "رسید " + name);
            return id;
        }

        /// <summary>Writes the file to the work folder and opens it with its Windows program.</summary>
        public static string OpenReceipt(long id)
        {
            var r = Db.Query("SELECT file_name, data FROM receipt WHERE id = ?", id).FirstOrDefault();
            if (r == null) throw new ArgumentException("رسید پیدا نشد");
            var dir = Path.Combine(App.Work, "receipts");
            Directory.CreateDirectory(dir);
            var name = string.Concat(((string)r["file_name"]).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var path = Path.Combine(dir, id + "_" + name);
            File.WriteAllBytes(path, Convert.FromBase64String((string)r["data"]));
            System.Diagnostics.Process.Start(path);
            return path;
        }

        public static void DeleteReceipt(long id)
        {
            var n = Db.Scalar("SELECT file_name FROM receipt WHERE id = ?", id);
            Db.Exec("DELETE FROM receipt WHERE id = ?", id);
            Api.AddAudit("delete", "finance", "Receipt", id, null, null, null, "حذف رسید " + n);
        }

        // ---------------------------------------------------------------- مالی.xlsx: «هزینه کارت ...», «هزینه مالیاتی ...», «ورودی»
        // Sheets are found by their headers. A row is imported once: import_key = ledger|date|title|amount|#n (n = repeat of the same
        // tuple inside the file), so importing an updated file again adds only the new rows. Receipt paths like «رسید\6.jpg» are kept
        // as text, and the files themselves are attached when that folder sits next to the xlsx.
        public static Row ImportXlsx(string path)
        {
            int exp = 0, inc = 0, skipped = 0, files = 0;
            var errors = new List<string>();
            var dir = Path.GetDirectoryName(path);
            var rowRefs = new Dictionary<string, List<string>>();
            Db.Exec("BEGIN");
            try
            {
                foreach (var sheet in Xlsx.Read(path))
                {
                    var grid = sheet.Value;
                    int hi = grid.FindIndex(r => r.Any(c => Import.Norm(c) == Import.Norm("تاریخ")));
                    if (hi < 0) continue;
                    var h = grid[hi].Select(c => Import.Norm(c)).ToList();
                    Func<string, int> col = name => h.IndexOf(Import.Norm(name));
                    int cDate = col("تاریخ");
                    var rcCols = h.Select((x, c) => new { x, c }).Where(p => p.x.StartsWith(Import.Norm("رسید"))).Select(p => p.c).ToList();
                    if (rcCols.Count > 0)  // advances keep only the first-stage text: remember every stage of the row under it
                        foreach (var r in grid.Skip(hi + 1))
                        {
                            var refs = rcCols.Select(c => c < r.Count ? Txt(r[c]) : null).Where(s => s != null).ToList();
                            if (refs.Count > 0 && !rowRefs.ContainsKey(refs[0])) rowRefs[refs[0]] = refs;
                        }
                    string kind = col("مبلغ دریافتی ریال") >= 0 ? "income" : col("مبلغ واحد") >= 0 && col("نوع هزینه") >= 0 ? "tax"
                                : col("نوع هزینه") >= 0 && col("بابت") >= 0 ? "card" : null;
                    if (kind == null) continue;
                    var seen = new Dictionary<string, int>();
                    for (int i = hi + 1; i < grid.Count; i++)
                    {
                        var r = grid[i];
                        Func<int, object> at = c => c >= 0 && c < r.Count ? r[c] : null;
                        Func<string, object> f = name => at(col(name));
                        try
                        {
                            var amountCell = kind == "income" ? f("مبلغ دریافتی ریال") : f("مبلغ پرداختی ریال");
                            var amt = Import.Number(amountCell);
                            var dcell = at(cDate);
                            if (amt == null || amt <= 0 || dcell == null) continue;
                            var date = dcell is DateTime ? ((DateTime)dcell).ToString("yyyy-MM-dd") : Jalali.ToIso(Txt(dcell));
                            long amount = Money.Round(amt.Value);
                            var title = kind == "income" ? Txt(f("نوع")) : Txt(f("بابت"));
                            var baseKey = kind + "|" + date + "|" + title + "|" + amount;
                            int n; seen.TryGetValue(baseKey, out n); seen[baseKey] = ++n;
                            var ikey = baseKey + "|#" + n;
                            if (Db.Scalar("SELECT 1 FROM " + (kind == "income" ? "income" : "expense") + " WHERE import_key = ?", ikey) != null) { skipped++; continue; }
                            if (kind == "income")
                            {
                                var id = Db.Insert("INSERT INTO income(received_on, kind, payer, amount, notes, import_key, source, created_at, updated_at) VALUES(?,?,NULL,?,NULL,?,'import',?,?)",
                                                   date, title, amount, ikey, Entry.Now, Entry.Now);
                                inc++;
                            }
                            else
                            {
                                var refs = h.Select((x, c) => new { x, c }).Where(p => p.x.StartsWith(Import.Norm("رسید"))).Select(p => Txt(at(p.c))).Where(s => s != null).ToList();
                                var cat = Txt(f("نوع هزینه"));
                                var id = Db.Insert(@"INSERT INTO expense(spent_on, ledger, person, account, category, title, qty, unit, unit_price, amount, receipt_ref, notes, import_key, source, created_at, updated_at)
                                    VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,'import',?,?)",
                                    date, kind, Txt(f("نام و نام خانوادگی")), Txt(kind == "card" ? f("کارت") : f("شماره حساب / کارت / شبا")), cat, title,
                                    kind == "tax" ? Import.Number(f("تعداد")) : null, kind == "tax" ? Txt(f("واحد")) : null,
                                    kind == "tax" ? NumOrNull(f("مبلغ واحد")) : null, amount, refs.Count > 0 ? string.Join(" ؛ ", refs) : null, Txt(f("توضیحات")), ikey, Entry.Now, Entry.Now);
                                exp++;
                            }
                        }
                        catch (ArgumentException e) { errors.Add(sheet.Key + " ردیف " + (i + 1) + ": " + e.Message); }
                    }
                }
                // Rows (new or from an earlier import) that name receipts but have no file yet get them now; rows with files are left alone.
                foreach (var e in Db.Query("SELECT id, receipt_ref AS ref FROM expense WHERE receipt_ref IS NOT NULL AND NOT EXISTS (SELECT 1 FROM receipt WHERE owner = 'expense' AND owner_id = expense.id)"))
                    files += Attach("expense", (long)e["id"], dir, ((string)e["ref"]).Split('؛'));
                foreach (var a in Db.Query("SELECT id, receipt AS ref FROM advance WHERE receipt IS NOT NULL AND NOT EXISTS (SELECT 1 FROM receipt WHERE owner = 'advance' AND owner_id = advance.id)"))
                {
                    var t = ((string)a["ref"]).Trim(); List<string> all;
                    files += Attach("advance", (long)a["id"], dir, rowRefs.TryGetValue(t, out all) ? all : new List<string> { t });
                }
                Api.AddAudit("import", "finance", null, null, null, null, null, "ورود هزینه و درآمد از " + Path.GetFileName(path) + ": " + exp + " هزینه، " + inc + " درآمد");
                Db.Exec("COMMIT");
            }
            catch { Db.Exec("ROLLBACK"); throw; }
            return new Row { { "expenses", exp }, { "incomes", inc }, { "skipped", skipped }, { "files", files }, { "errors", errors.Take(20).ToList() }, { "error_count", errors.Count } };
        }

        static int Attach(string owner, long id, string dir, IEnumerable<string> refs)
        {
            int n = 0;
            foreach (var p in refs.Select(rf => ReceiptFile(dir, rf)).Where(p => p != null).Distinct())
            {
                var len = new FileInfo(p).Length;
                if (len > MaxReceipt) continue;
                Db.Exec("INSERT INTO receipt(owner, owner_id, file_name, data, size_bytes, created_at) VALUES(?,?,?,?,?,?)",
                        owner, id, Path.GetFileName(p), Convert.ToBase64String(File.ReadAllBytes(p)), len, Entry.Now);
                n++;
            }
            return n;
        }

        /// <summary>The file an Excel receipt cell names, next to the xlsx: «رسید\6.jpg», «رسید\232.jpg.» (stray dot),
        /// an old absolute link, or a bare «249» (the link hidden behind a number) = the one رسید\249.* file. Null when none.</summary>
        public static string ReceiptFile(string dir, string rf)
        {
            rf = (rf ?? "").Trim().TrimEnd('.').Replace('/', '\\');
            if (rf == "" || rf.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            var p = Path.Combine(dir, rf);
            if (File.Exists(p)) return p;
            var folder = Path.Combine(dir, "رسید");
            var name = Path.GetFileName(rf);
            if (!Directory.Exists(folder) || name == "") return null;
            if (File.Exists(p = Path.Combine(folder, name))) return p;
            if (!name.All(c => c >= '0' && c <= '9')) return null;
            var m = Directory.GetFiles(folder, name + ".*");
            return m.Length == 1 ? m[0] : null;
        }
    }
}
