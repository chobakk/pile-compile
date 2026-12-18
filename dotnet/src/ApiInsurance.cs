// بیمه پیمانکاران: for one contractor and a date range, everyone of that contractor present in attendance at least one day,
// with his details from «پرسنل» and the days present. Printed (A4 landscape) in the layout of «بیمه پیمانکار\4.xlsx»; nothing stored.
using System;
using System.Collections.Generic;
using System.IO;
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
            // ---- لیست بیمه: the same people, written straight into the Tamin program's database (Tamin.cs) for one month:
        //      new people into Bim_Spec (found by کد ملی), the month row in Kar_Mon (made if missing), one Kar_Work row each, and the month's totals.
        // shortcut: 1405 rates (user's Excel «بانک اطلاعات پرسنلی»); change these three when the new year's rates come
        // مزایا is a monthly amount: the Tamin site wants days × monthly / 30 rounded (single, 30 days = 52,000,000, not 30 × 1,733,333; آبان 1405)
        const long TmWage = 5541850, TmMazMarried = 57000000, TmMazSingle = 52000000;
        public static long[] TmCalc(long days, bool married)  // wage, مزایا, total, worker's 7%
        {
            long w = days * TmWage, z = (days * (married ? TmMazMarried : TmMazSingle) + 15) / 30, t = w + z;
            return new[] { w, z, t, t * 7 / 100 };
        }
        static long L(object v) { return Money.L(v); }
        static string NatKey(object v) { var s = T(v); return s == null ? null : s.PadLeft(10, '0'); }

        // everything both routes need: present people with their Tamin Per_ID (or null = new), last month's order and job, and the month row
        static Row TmPlan(Dictionary<string, object> a)
        {
            var ym = Ym(a, "month"); int y = ym[0], m = ym[1];
            string yy = (y % 100).ToString("00"), mm = m.ToString("00");
            // people: present in حضور و غیاب for a contractor (لیست بیمه), or a list typed / taken from Excel (پرداخت بیمه: [{national_id, name}])
            var bim = Tamin.Query("SELECT Per_ID, Per_NatCod, Per_Job, Per_JobName, Per_FName, Per_LName FROM Bim_Spec");
            var byPer = bim.GroupBy(b => L(b["Per_ID"])).ToDictionary(g => g.Key, g => g.First());
            var badPer = new List<long>();  // pasted کد بیمه (Per_ID) with no person in Bim_Spec
            Func<Dictionary<string, object>, string> nat = x => {
                if (!x.ContainsKey("per_id") || x["per_id"] == null) return NatKey(x["national_id"]);
                Row b; if (byPer.TryGetValue(L(x["per_id"]), out b)) return NatKey(b["Per_NatCod"]);
                badPer.Add(L(x["per_id"])); return null; };
            var people = a.ContainsKey("people") && a["people"] != null
                ? ((System.Collections.IEnumerable)a["people"]).Cast<Dictionary<string, object>>().Select(x => new Row { { "national_id", nat(x) }, { "name", T(x.ContainsKey("name") ? x["name"] : null) }, { "days", null } })
                    .Where(x => x["national_id"] != null).GroupBy(x => (string)x["national_id"]).Select(g => g.First()).ToList()
                : (List<Row>)InsList(new Dictionary<string, object> { { "contractor_id", S(a, "contractor_id") },
                    { "from", y + "/" + mm + "/01" }, { "to", y + "/" + mm + "/" + Jalali.MonthDays(y, m) } });
            var emp = Db.Query("SELECT * FROM employee").Where(e => NatKey(e["national_id"]) != null).GroupBy(e => NatKey(e["national_id"])).ToDictionary(g => g.Key, g => g.First());
            var byNat = bim.Where(b => NatKey(b["Per_NatCod"]) != null).GroupBy(b => NatKey(b["Per_NatCod"])).ToDictionary(g => g.Key, g => g.First());
            var kar = Tamin.Query("SELECT TOP 1 Kar_ID FROM Kar_Spec");
            if (kar.Count == 0) throw new InvalidOperationException("در دیتابیس بیمه کارگاهی (Kar_Spec) نیست");
            long karId = L(kar[0]["Kar_ID"]);
            var mons = Tamin.Query("SELECT ID, Mon_YY, Mon_MM FROM Kar_Mon WHERE Mon_Kar_ID = " + karId);
            var key = yy + mm;
            var cur = mons.FirstOrDefault(r => T(r["Mon_YY"]) + T(r["Mon_MM"]) == key);
            var prev = mons.Where(r => string.CompareOrdinal(T(r["Mon_YY"]) + T(r["Mon_MM"]), key) < 0).OrderByDescending(r => L(r["ID"])).FirstOrDefault();
            long? curId = cur == null ? (long?)null : L(cur["ID"]), prevId = prev == null ? (long?)null : L(prev["ID"]);
            var ids = new[] { curId, prevId }.Where(i => i != null).ToList();
            var work = ids.Count == 0 ? new List<Row>() : Tamin.Query("SELECT ID, Per_ID, Wor_Radif, Wor_Jobcod, wor_JobName FROM Kar_Work WHERE ID IN (" + string.Join(",", ids) + ")");
            var last = work.Where(w => L(w["ID"]) == prevId).GroupBy(w => L(w["Per_ID"])).ToDictionary(g => g.Key, g => g.First());
            int days = Jalali.MonthDays(y, m);
            var rows = people.Select(p => {
                var nid = NatKey(p["national_id"]) ?? "";
                Row b, e; byNat.TryGetValue(nid, out b); emp.TryGetValue(nid, out e);
                e = e ?? new Row { { "marital_status", null }, { "job_code", null }, { "job_code_title", null }, { "job_title", null } };
                long? per = b == null ? (long?)null : L(b["Per_ID"]);
                Row w = null; if (per != null) last.TryGetValue(per.Value, out w);
                var ms = T(e["marital_status"]) ?? "";
                var name = T(p["name"]) ?? (e.ContainsKey("first_name") ? (e["first_name"] + " " + e["last_name"]).Trim() : null) ?? (b != null ? (b["Per_FName"] + " " + b["Per_LName"]).Trim() : "");
                return new Row { { "name", name }, { "national_id", nid }, { "per_id", per }, { "known", b != null || e.ContainsKey("id") },
                    { "job_code", T(w != null ? w["Wor_Jobcod"] : null) ?? T(b != null ? b["Per_Job"] : null) ?? T(e["job_code"]) },
                    { "job_name", T(w != null ? w["wor_JobName"] : null) ?? T(b != null ? b["Per_JobName"] : null) ?? T(e["job_code_title"]) ?? T(e["job_title"]) },
                    { "married", !ms.Contains("مجرد") }, { "days", days }, { "present", p["days"] }, { "pick", a.ContainsKey("people") || w != null },
                    { "order", w != null ? L(w["Wor_Radif"]) : long.MaxValue } };
            }).OrderBy(r => (long)r["order"]).ThenBy(r => (string)r["name"]).ToList();
            return new Row { { "available", true }, { "rows", rows }, { "emp", emp }, { "kar_id", karId }, { "month_id", curId }, { "yy", yy }, { "mm", mm },
                { "existing", work.Count(w => L(w["ID"]) == curId) }, { "max_per", bim.Count == 0 ? 0L : bim.Max(b => L(b["Per_ID"])) },
                { "max_mon", mons.Count == 0 ? 0L : mons.Max(r => L(r["ID"])) }, { "bad_per", badPer } };
        }

        static object TmLoad(Dictionary<string, object> a)
        {
            if (!Tamin.Available) return new Row { { "available", false } };
            var p = TmPlan(a); p.Remove("emp");
            p["rates"] = new[] { TmWage, TmMazMarried, TmMazSingle };
            return p;
        }

        // «ثبت در بیمه» runs as named steps; a failure says which one as "[step] message" so the page can mark it (user, 2026-12-18)
        static object TmWrite(Dictionary<string, object> a)
        {
            var step = "check"; var steps = new List<object[]>();
            try { return TmWriteSteps(a, ref step, steps); }
            catch (Exception e) { throw new InvalidOperationException("[" + step + "] " + e.Message); }
        }

        static object TmWriteSteps(Dictionary<string, object> a, ref string step, List<object[]> steps)
        {
            if (!Tamin.Available) throw new InvalidOperationException("دیتابیس بیمه روی این کامپیوتر نیست");
            var p = TmPlan(a);
            var pick = ((System.Collections.IEnumerable)a["rows"]).Cast<Dictionary<string, object>>().ToDictionary(r => NatKey(r["national_id"]));
            var rows = ((List<Row>)p["rows"]).Where(r => pick.ContainsKey((string)r["national_id"])).ToList();
            var unknown = rows.Where(r => !(bool)r["known"]).Select(r => (string)r["national_id"]).ToList();
            if (unknown.Count > 0) throw new ArgumentException("این کد ملی‌ها نه در پرسنل هستند نه در بیمه: " + string.Join("، ", unknown));
            if (rows.Count == 0) throw new ArgumentException("کسی انتخاب نشده");
            var emp = (Dictionary<string, Row>)p["emp"];
            var sql = new List<string>();
            long nextPer = (long)p["max_per"], added = 0;
            foreach (var r in rows.Where(r => r["per_id"] == null))
            {
                var e = emp[(string)r["national_id"]];
                Dictionary<string, object> x = null; object idNo = null;
                if (e["extra"] != null) try { x = (Dictionary<string, object>)Json.DeserializeObject((string)e["extra"]); } catch { }
                if (x != null) x.TryGetValue("ش ش", out idNo);
                r["per_id"] = ++nextPer; added++;
                var ins = T(e["insurance_no"]);
                sql.Add("INSERT INTO Bim_Spec (Per_ID, Per_Bim, Per_Pers, Per_IdNo, Per_IdPl1, Per_BDate, Per_Sex, Per_Nat, Per_Job, Per_JobName, Per_NatCod, Per_LName, Per_FName, Per_DName, Per_IdPl2, Per_BPl, Per_Stat, Per_St_Dat, Per_NDate, Per_Body, Per_ODate, Per_Knw, Per_Type, Per_FlagKind, Per_OpNo, Per_Update, Per_Update1) VALUES ("
                    + string.Join(", ", new[] { Tamin.Lit(nextPer), Tamin.Lit(ins, 10), Tamin.Lit(ins, 10), Tamin.Lit(T(idNo), 15), Tamin.Lit(T(e["birth_place"]), 30),
                        Tamin.Lit(Jalali.FromIso(e["birth_date"]), 10), Tamin.Lit((T(e["gender"]) ?? "").Contains("زن") ? "2" : "1"), Tamin.Lit("1"),
                        Tamin.Lit((string)r["job_code"], 6), Tamin.Lit((string)r["job_name"], 40), Tamin.Lit(NatKey(e["national_id"]), 10),
                        Tamin.Lit(T(e["last_name"]), 40), Tamin.Lit(T(e["first_name"]), 40), Tamin.Lit(T(e["father_name"]), 40) }.Concat(Enumerable.Repeat("''", 13))) + ")");  // '' as the Tamin program leaves them
            }
            long monId; var made = p["month_id"] == null;
            if (made)
            {
                monId = (long)p["max_mon"] + 1;
                sql.Add("INSERT INTO Kar_Mon (ID, Mon_YY, Mon_MM, Mon_Kar_ID, Mon_Seq, MonPym, Mon_LType, Mon_Disk) VALUES (" + monId + ", " + Tamin.Lit((string)p["yy"]) + ", "
                    + Tamin.Lit((string)p["mm"]) + ", " + p["kar_id"] + ", '01', '001', '2', 0)");
            }
            else
            {
                monId = (long)p["month_id"];
                if ((int)p["existing"] > 0)
                {
                    if (!Equals(a.ContainsKey("replace") ? a["replace"] : null, true)) throw new ArgumentException("این ماه در بیمه ردیف دارد");
                    sql.Add("DELETE FROM Kar_Work WHERE ID = " + monId);
                }
            }
            long n = 0, tDays = 0, tW = 0, tZ = 0, tT = 0, tK = 0, tWage = 0;
            foreach (var r in rows)
            {
                var q = pick[(string)r["national_id"]];
                long d = Math.Max(0, Math.Min(31, L(q["days"]))); bool married = Equals(q["married"], true);
                var c = TmCalc(d, married);
                n++; tDays += d; tW += c[0]; tZ += c[1]; tT += c[2]; tK += c[3]; tWage += TmWage;
                sql.Add("INSERT INTO Kar_Work (ID, Per_ID, Wor_Pym, Wor_Days, Wor_Wage, Wor_BimK, Wor_Radif, Wor_Jobcod, wor_JobName, Wor_TotW, Wor_RMaz, Wor_TotM, Wor_TotH, Wor_TotE, Wor_INC, Wor_SPOUSE, Wor_INC_DD, Wor_SDate, Wor_EDate, Wor_Flag, Wor_OpNo, Wor_UpDate) VALUES ("
                    + string.Join(", ", new[] { Tamin.Lit(monId), Tamin.Lit(r["per_id"]), "'001'", Tamin.Lit(d), Tamin.Lit(TmWage), Tamin.Lit(c[3]), Tamin.Lit(n),
                        Tamin.Lit((string)r["job_code"], 6), Tamin.Lit((string)r["job_name"], 40), Tamin.Lit(c[0]), Tamin.Lit(c[1]), Tamin.Lit(c[2]), Tamin.Lit(c[2]), "0", "0", "0", "0", "''", "''", "''", "''", "''" }) + ")");  // '' not Null: the Tamin program crashes on Null here making the disk (1.9.61)
            }
            long f = tT * 20 / 100, u = tT * 3 / 100;
            sql.Add("UPDATE Kar_Mon SET Mon_Bimeh = " + n + ", Mon_Tdd = " + tDays + ", Mon_TMah = " + tW + ", Mon_TMaz = " + tZ + ", Mon_TMash = " + tT + ", Mon_TTotl = " + tT
                + ", Mon_TRooz = " + tWage + ", Mon_BimK = " + tK + ", Mon_BimF = " + f + ", Mon_BimB = " + u + ", Mon_Bimh = 0, Mon_INC = 0, Mon_SPOUSE = 0, Mon_DSK_INC = 0 WHERE ID = " + monId);
            steps.Add(new object[] { "check", rows.Count + " نفر" });
            step = "backup"; var bak = Tamin.Backup(); steps.Add(new object[] { "backup", System.IO.Path.GetFileName(bak) });
            step = "write"; Tamin.Exec(sql, false);  // one transaction: people, month, rows and totals land together or not at all
            steps.Add(new object[] { "people", added > 0 ? added + " نفر جدید اضافه شد" : "همه از قبل بودند" });
            steps.Add(new object[] { "month", "لیست " + monId + (made ? " ساخته شد" : " از قبل بود") });
            steps.Add(new object[] { "rows", n + " ردیف · " + tDays + " روز" });
            steps.Add(new object[] { "totals", "جمع کل " + tT.ToString("N0") });
            step = "verify";
            var chk = Tamin.Query("SELECT COUNT(*) AS n, SUM(Wor_TotM) AS t FROM Kar_Work WHERE ID = " + monId).FirstOrDefault();
            if (chk == null || Convert.ToInt64(chk["n"]) != n || Convert.ToInt64(chk["t"] ?? 0L) != tT)
                throw new InvalidOperationException("ردیف‌های خوانده‌شده با نوشته‌شده نمی‌خواند؛ پشتیبان: " + bak);
            steps.Add(new object[] { "verify", "خوانده شد و درست است" });
            Log.Write("tm_write: list " + monId + (made ? " (new)" : "") + ", " + n + " people, " + added + " new in Bim_Spec");
            return new Row { { "month_id", monId }, { "month_made", made }, { "added", added }, { "people", n }, { "days", tDays }, { "wage", tW }, { "maz", tZ },
                { "total", tT }, { "bimk", tK }, { "bimf", f }, { "bimb", u }, { "backup", bak }, { "steps", steps } };
        }
            // ---- افراد بیمه and لیست‌های ماهانه: the Tamin program's own screens, so it need not be opened (user, 2026-12-17)
        static readonly Dictionary<string, int> TmPersonCols = new Dictionary<string, int> { { "Per_Bim", 10 }, { "Per_IdNo", 15 }, { "Per_IdPl1", 30 }, { "Per_BDate", 10 },
            { "Per_Sex", 1 }, { "Per_Job", 6 }, { "Per_JobName", 40 }, { "Per_NatCod", 10 }, { "Per_LName", 40 }, { "Per_FName", 40 }, { "Per_DName", 40 } };
        static void TmOnly() { if (!Tamin.Available) throw new InvalidOperationException("دیتابیس بیمه روی این کامپیوتر نیست"); }

        static object TmPeople(Dictionary<string, object> a)
        {
            TmOnly();
            return Tamin.Query("SELECT Per_ID, " + string.Join(", ", TmPersonCols.Keys) + " FROM Bim_Spec ORDER BY Per_ID");
        }

        static object TmPersonSet(Dictionary<string, object> a)
        {
            TmOnly();
            string k = S(a, "key"); int size;
            if (k == null || !TmPersonCols.TryGetValue(k, out size)) throw new ArgumentException("این ستون قابل ویرایش نیست");
            var v = T(S(a, "value"));
            if (k == "Per_NatCod" && v != null) v = NatKey(v);
            if (k == "Per_Sex" && v != null && v != "1" && v != "2") throw new ArgumentException("جنسیت: ۱ مرد، ۲ زن");
            Tamin.Exec(new List<string> { "UPDATE Bim_Spec SET " + k + " = " + Tamin.Lit(v, size) + " WHERE Per_ID = " + N(a, "per_id").Value }, false);
            return new Row { { k, v } };
        }

        static object TmMonths(Dictionary<string, object> a)
        {
            TmOnly();
            return Tamin.Query("SELECT ID, Mon_YY, Mon_MM, Mon_Bimeh, Mon_Tdd, Mon_TMah, Mon_TMaz, Mon_TTotl, Mon_BimK, Mon_BimF, Mon_BimB FROM Kar_Mon ORDER BY ID DESC");
        }

        static object TmMonthRows(Dictionary<string, object> a)
        {
            TmOnly();
            return Tamin.Query("SELECT w.Wor_Radif, w.Per_ID, b.Per_FName, b.Per_LName, b.Per_NatCod, b.Per_Bim, w.Wor_Jobcod, w.wor_JobName, w.Wor_Days, w.Wor_TotW, w.Wor_RMaz, w.Wor_TotH, w.Wor_BimK"
                + " FROM Kar_Work w LEFT JOIN Bim_Spec b ON b.Per_ID = w.Per_ID WHERE w.ID = " + N(a, "id").Value + " ORDER BY w.Wor_Radif");
        }

        // «تهیه دیسکت» (user, 2026-12-18): the two files the Tamin website takes, DSKKAR00.DBF (the list) and DSKWOR00.DBF (one row a person),
        // written from the بیمه DB like the Tamin program does; nothing in the DB is changed
        static readonly string[] DskKar = ("DSK_ID C10,DSK_NAME C30,DSK_FARM C30,DSK_ADRS C40,DSK_KIND N1,DSK_YY N2,DSK_MM N2,DSK_LISTNO C12,DSK_DISC C30,DSK_NUM N5,DSK_TDD N6,"
            + "DSK_TROOZ N12,DSK_TMAH N12,DSK_TMAZ N12,DSK_TMASH N12,DSK_TTOTL N12,DSK_TBIME N12,DSK_TKOSO N12,DSK_BIC N12,DSK_RATE N5,DSK_PRATE N2,DSK_BIMH N12,MON_PYM C3,DSK_INC N12,DSK_SPOUSE N12").Split(',');
        static readonly string[] DskWor = ("DSW_ID C10,DSW_YY N2,DSW_MM N2,DSW_LISTNO C12,DSW_ID1 C8,DSW_FNAME C60,DSW_LNAME C60,DSW_DNAME C60,DSW_IDNO C15,DSW_IDPLC C30,DSW_IDATE C8,"
            + "DSW_BDATE C8,DSW_SEX C3,DSW_NAT C10,DSW_OCP C50,DSW_SDATE C8,DSW_EDATE C8,DSW_DD N2,DSW_ROOZ N12,DSW_MAH N12,DSW_MAZ N12,DSW_MASH N12,DSW_TOTL N12,DSW_BIME N12,"
            + "DSW_PRATE N2,DSW_JOB C6,PER_NATCOD C10,DSW_INC N12,DSW_SPOUSE C10").Split(',');

        public static Dictionary<string, byte[]> TmDiskFiles(long id)
        {
            var mon = Tamin.Query("SELECT * FROM Kar_Mon WHERE ID = " + id).FirstOrDefault();
            if (mon == null) throw new ArgumentException("این لیست در بیمه نیست");
            var kar = Tamin.Query("SELECT * FROM Kar_Spec WHERE Kar_ID = " + L(mon["Mon_Kar_ID"])).First();
            var rows = Tamin.Query("SELECT w.*, b.* FROM Kar_Work w LEFT JOIN Bim_Spec b ON b.Per_ID = w.Per_ID WHERE w.ID = " + id + " ORDER BY w.Wor_Days DESC, b.Per_LName");  // the Tamin program's own row order; equal names keep Jet's order, as in its files
            if (rows.Count == 0) throw new ArgumentException("این لیست ردیفی ندارد");
            Func<object, byte[]> fa = v => Tamin.IranSystem(Convert.ToString(v).Trim(' '));  // spaces only, as the Tamin program: it keeps a tab
            Func<object, string> d8 = v => { var s = T(v) ?? ""; return s.Length == 10 ? s.Substring(2) : s; };  // 1368/10/10 -> 68/10/10
            long yy = L(mon["Mon_YY"]), mm = L(mon["Mon_MM"]);
            var k = new object[] { T(kar["Kar_Code"]), fa(kar["Kar_Name"]), fa(kar["Kar_Mang"]), fa(kar["Kar_Adrs"]), 0, yy, mm, T(mon["Mon_Seq"]), "0", L(mon["Mon_Bimeh"]), L(mon["Mon_Tdd"]),
                L(mon["Mon_TRooz"]), L(mon["Mon_TMah"]), L(mon["Mon_TMaz"]), L(mon["Mon_TMash"]), L(mon["Mon_TTotl"]), L(mon["Mon_BimK"]), L(mon["Mon_BimF"]), L(mon["Mon_BimB"]),
                0, 0, L(mon["Mon_Bimh"]), T(mon["MonPym"]), L(mon["Mon_INC"]), L(mon["Mon_SPOUSE"]) };
            var w = rows.Select(r => new object[] { T(kar["Kar_Code"]), yy, mm, T(mon["Mon_Seq"]), Right8(T(r["Per_Bim"])), fa(r["Per_FName"]), fa(r["Per_LName"]), fa(r["Per_DName"]),
                T(r["Per_IdNo"]), fa(r["Per_IdPl1"]), "0", d8(r["Per_BDate"]), fa(T(r["Per_Sex"]) == "1" ? "مرد" : "زن"), fa("ایرانی"), fa(r["wor_JobName"] ?? r["Per_JobName"]),
                "", "", L(r["Wor_Days"]), L(r["Wor_Wage"]), L(r["Wor_TotW"]), L(r["Wor_RMaz"]), L(r["Wor_TotM"]), L(r["Wor_TotH"]), L(r["Wor_BimK"]),
                0, T(r["Wor_Jobcod"] ?? r["Per_Job"]), T(r["Per_NatCod"]), L(r["Wor_INC"]), T(r["Wor_SPOUSE"]) ?? "0" }).ToList();
            // header dates as the Tamin program's own files carry them
            return new Dictionary<string, byte[]> { { "DSKKAR00.DBF", Tamin.Dbf(new byte[] { 7, 8, 8 }, DskKar, new List<object[]> { k }) },
                { "DSKWOR00.DBF", Tamin.Dbf(new byte[] { 10, 10, 9 }, DskWor, w) } };
        }

        static string Right8(string s) { return s != null && s.Length > 8 ? s.Substring(s.Length - 8) : s; }  // DSW_ID1 keeps the last 8 digits of Per_Bim

        static object TmDisk(Dictionary<string, object> a)
        {
            TmOnly();
            var files = TmDiskFiles(N(a, "id").Value);
            var dir = MainForm.PickFolder("پوشه‌ای برای فایل‌های دیسکت بیمه انتخاب کنید (مثل E:\\KAR\\BIME\\0408)");
            if (dir == null) return null;
            foreach (var f in files) File.WriteAllBytes(Path.Combine(dir, f.Key), f.Value);
            Log.Write("tm_disk: list " + a["id"] + " -> " + dir);
            return new Row { { "dir", dir }, { "files", files.Keys.ToArray() } };
        }

        static object TmMonthDelete(Dictionary<string, object> a)
        {
            TmOnly();
            var id = N(a, "id").Value;
            return Tamin.Exec(new List<string> { "DELETE FROM Kar_Work WHERE ID = " + id, "DELETE FROM Kar_Mon WHERE ID = " + id });
        }
            // پرداخت بیمه: people from an Excel file; each row's کد ملی is the first cell that is a valid national ID, its name the text cells before it
        static object TmPickMdb(Dictionary<string, object> a)
        {
            var f = MainForm.OpenFiles("دیتابیس بیمه (*.mdb)|*.mdb", false);
            if (f != null) Tamin.Pick(f[0]);
            return Tamin.Available;
        }

        static object TmXlsx(Dictionary<string, object> a)
        {
            var f = S(a, "path") != null ? new[] { S(a, "path") } : MainForm.OpenFiles("اکسل (*.xlsx)|*.xlsx", false);
            if (f == null) return null;
            var r = new List<Row>();
            foreach (var row in Xlsx.Read(f[0])[0].Value)
            {
                int i = row.FindIndex(c => Text.NidChecksumOk(Text.NormalizeNid(c)));
                if (i < 0) continue;
                var name = string.Join(" ", row.Take(i).Select(c => T(c)).Where(c => c != null && !Text.IsDigitStr(Jalali.En(c))));
                r.Add(new Row { { "national_id", Text.NormalizeNid(row[i]) }, { "name", name == "" ? null : name } });
            }
            return r;
        }
    }
}
