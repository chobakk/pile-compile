using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    /// <summary>Port of migrations/versions 0002–0006 and seed_service.seed_defaults: an older Python DB is upgraded
    /// (after a pre_migration backup) instead of refused. SQL copied from a real 0006 DB so the result matches Alembic's.</summary>
    static class Migrate
    {
        static string Now { get { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.ffffff"); } }

        static readonly string[][] Machines = {
            new[] { "دیگ بخار ظرفیت 2 تن", "دستگاه", "equipment", "2", "1" }, new[] { "برش آرماتور", "دستگاه", "equipment", "2", "2" },
            new[] { "خم کن آرماتور", "دستگاه", "equipment", "1", "1" }, new[] { "خاموت زن", "دستگاه", "equipment", "9", "5" },
            new[] { "رکتیفایر 3 فاز", "دستگاه", "equipment", "4", "4" }, new[] { "موتور جوش تک فاز", "دستگاه", "equipment", "3", "3" },
            new[] { "قالب 15 متری", "عدد", "count", "0", "72" }, new[] { "چادر برزنتی", "عدد", "count", "0", "18" },
            new[] { "کانکس", "عدد", "equipment", "2", "2" }, new[] { "کانتینر انبار  و متریال", "عدد", "equipment", "1", "1" } };

        static void Step(Db db, string to)
        {
            switch (to)
            {
                case "0002":
                    db.Exec(@"CREATE TABLE advance (
	id INTEGER NOT NULL,
	employee_id INTEGER NOT NULL,
	paid_on DATE NOT NULL,
	amount INTEGER NOT NULL,
	account VARCHAR(100),
	receipt VARCHAR(200),
	notes TEXT,
	source VARCHAR(20) NOT NULL,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_advance PRIMARY KEY (id),
	CONSTRAINT ck_advance_amount_positive CHECK (amount > 0),
	CONSTRAINT fk_advance_employee_id_employee FOREIGN KEY(employee_id) REFERENCES employee (id)
)");
                    db.Exec("CREATE INDEX ix_advance_employee_id ON advance (employee_id)");
                    db.Exec("CREATE INDEX ix_advance_paid_on ON advance (paid_on)");
                    break;
                case "0003": db.Exec("UPDATE work_item SET unit = 'بندل' WHERE \"group\" = 'rebar_cut'"); break;
                case "0004": db.Exec("ALTER TABLE advance ADD COLUMN deducted_on DATE"); break;
                case "0005":
                    db.Exec(@"CREATE TABLE machine (
	id INTEGER NOT NULL,
	name VARCHAR(100) NOT NULL,
	unit VARCHAR(20) NOT NULL,
	kind VARCHAR(10) NOT NULL,
	total INTEGER NOT NULL,
	default_active INTEGER NOT NULL,
	sort INTEGER NOT NULL,
	active BOOLEAN NOT NULL,
	created_at DATETIME,
	updated_at DATETIME,
	CONSTRAINT pk_machine PRIMARY KEY (id)
)");
                    db.Exec(@"CREATE TABLE project_day (
	day DATE NOT NULL,
	problems TEXT,
	machines TEXT,
	created_at DATETIME,
	updated_at DATETIME,
	CONSTRAINT pk_project_day PRIMARY KEY (day)
)");
                    var now = Now;
                    for (int i = 0; i < Machines.Length; i++)
                    {
                        var m = Machines[i];
                        db.Exec("INSERT INTO machine(name, unit, kind, total, default_active, sort, active, created_at, updated_at) VALUES(?,?,?,?,?,?,1,?,?)",
                                m[0], m[1], m[2], long.Parse(m[3]), long.Parse(m[4]), (long)i, now, now);
                    }
                    break;
                case "0006": db.Exec("ALTER TABLE attendance ADD COLUMN lunch BOOLEAN DEFAULT 0 NOT NULL"); break;
                case "0007":  // 1.1.0 (C# only): spending/income ledger, receipt files, sync bookkeeping (sync_* tables never leave this PC)
                    db.Exec(@"CREATE TABLE expense (
	id INTEGER NOT NULL,
	spent_on DATE NOT NULL,
	ledger VARCHAR(20) NOT NULL,
	person VARCHAR(100),
	account VARCHAR(100),
	category VARCHAR(100),
	title VARCHAR(200),
	qty FLOAT,
	unit VARCHAR(30),
	unit_price INTEGER,
	amount INTEGER NOT NULL,
	receipt_ref TEXT,
	notes TEXT,
	import_key VARCHAR(300),
	source VARCHAR(20) NOT NULL,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_expense PRIMARY KEY (id)
)");
                    db.Exec("CREATE INDEX ix_expense_spent_on ON expense (spent_on)");
                    db.Exec(@"CREATE TABLE income (
	id INTEGER NOT NULL,
	received_on DATE NOT NULL,
	kind VARCHAR(100),
	payer VARCHAR(100),
	amount INTEGER NOT NULL,
	notes TEXT,
	import_key VARCHAR(300),
	source VARCHAR(20) NOT NULL,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_income PRIMARY KEY (id)
)");
                    db.Exec("CREATE INDEX ix_income_received_on ON income (received_on)");
                    db.Exec(@"CREATE TABLE receipt (
	id INTEGER NOT NULL,
	owner VARCHAR(20) NOT NULL,
	owner_id INTEGER NOT NULL,
	file_name VARCHAR(200) NOT NULL,
	data TEXT NOT NULL,
	size_bytes INTEGER NOT NULL,
	created_at DATETIME NOT NULL,
	CONSTRAINT pk_receipt PRIMARY KEY (id)
)");
                    db.Exec("CREATE INDEX ix_receipt_owner ON receipt (owner, owner_id)");
                    db.Exec("CREATE TABLE sync_log (seq INTEGER PRIMARY KEY, tbl TEXT NOT NULL, rid NOT NULL, op TEXT NOT NULL)");
                    db.Exec("CREATE TABLE sync_state (k TEXT PRIMARY KEY, v TEXT)");
                    db.Exec("CREATE TABLE sync_seen (file TEXT PRIMARY KEY)");
                    db.Exec("CREATE TABLE sync_ver (tbl TEXT NOT NULL, rid NOT NULL, stamp TEXT NOT NULL, PRIMARY KEY (tbl, rid))");
                    db.Exec("CREATE TABLE sync_alias (tbl TEXT NOT NULL, from_id NOT NULL, to_id NOT NULL, PRIMARY KEY (tbl, from_id))");
                    break;
                case "0008":  // 1.2.0 (C# only): خروج موقت forms + their items, اموال register
                    db.Exec(@"CREATE TABLE exit_form (
	id INTEGER NOT NULL,
	form_date DATE NOT NULL,
	person VARCHAR(100) NOT NULL,
	company VARCHAR(100),
	gate VARCHAR(50),
	purpose VARCHAR(200),
	notes TEXT,
	source VARCHAR(20) NOT NULL,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_exit_form PRIMARY KEY (id)
)");
                    db.Exec("CREATE INDEX ix_exit_form_date ON exit_form (form_date)");
                    db.Exec(@"CREATE TABLE exit_item (
	id INTEGER NOT NULL,
	form_id INTEGER NOT NULL,
	row_no INTEGER NOT NULL,
	description VARCHAR(200),
	serial VARCHAR(200),
	quantity FLOAT,
	unit VARCHAR(30),
	reason VARCHAR(100),
	out_date DATE,
	back_date DATE,
	notes TEXT,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_exit_item PRIMARY KEY (id),
	CONSTRAINT fk_exit_item_form FOREIGN KEY(form_id) REFERENCES exit_form (id)
)");
                    db.Exec("CREATE INDEX ix_exit_item_form ON exit_item (form_id)");
                    db.Exec(@"CREATE TABLE asset (
	id INTEGER NOT NULL,
	code VARCHAR(50),
	name VARCHAR(200) NOT NULL,
	serial VARCHAR(100),
	model VARCHAR(100),
	brand VARCHAR(100),
	notes TEXT,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_asset PRIMARY KEY (id)
)");
                    break;
                case "0009":  // 1.3.0 (C# only): صورت وضعیت (monthly contractor statement) + its rows
                    db.Exec(@"CREATE TABLE statement (
	id INTEGER NOT NULL,
	number INTEGER NOT NULL,
	period VARCHAR(50) NOT NULL,
	month VARCHAR(7),
	sheet_date VARCHAR(20),
	contract_no VARCHAR(100),
	subject VARCHAR(300),
	contractor VARCHAR(100),
	notes TEXT,
	source VARCHAR(20) NOT NULL,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_statement PRIMARY KEY (id)
)");
                    db.Exec(@"CREATE TABLE statement_line (
	id INTEGER NOT NULL,
	statement_id INTEGER NOT NULL,
	row_no INTEGER NOT NULL,
	description VARCHAR(200),
	unit VARCHAR(30),
	quantity FLOAT,
	weight FLOAT,
	unit_price INTEGER,
	approved FLOAT,
	item_code VARCHAR(50),
	notes TEXT,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_statement_line PRIMARY KEY (id),
	CONSTRAINT fk_statement_line_statement FOREIGN KEY(statement_id) REFERENCES statement (id)
)");
                    db.Exec("CREATE INDEX ix_statement_line_statement ON statement_line (statement_id)");
                    // برش «تکی»: the person cut alone that day, so his bundles are not shared with that day's crew
                    db.Exec("ALTER TABLE piecework_entry ADD COLUMN solo BOOLEAN DEFAULT 0 NOT NULL");
                    // پرداخت‌ها: every payment to personnel or contractors (receipt files ride in receipt with owner 'payment')
                    db.Exec(@"CREATE TABLE payment (
	id INTEGER NOT NULL,
	paid_on DATE NOT NULL,
	payee_kind VARCHAR(20) NOT NULL,
	employee_id INTEGER,
	contractor_id INTEGER,
	payee VARCHAR(150) NOT NULL,
	national_id VARCHAR(20),
	amount INTEGER NOT NULL,
	method VARCHAR(30),
	account VARCHAR(100),
	ref_no VARCHAR(100),
	purpose VARCHAR(200),
	notes TEXT,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_payment PRIMARY KEY (id),
	CONSTRAINT ck_payment_amount_positive CHECK (amount > 0)
)");
                    db.Exec("CREATE INDEX ix_payment_paid_on ON payment (paid_on)");
                    break;
                case "0010":  // 1.4.0 (C# only): گیت پاس – passes (staff + guests), طب کار, کلاس ایمنی, printed requests
                    db.Exec(@"CREATE TABLE gp_pass (
	id INTEGER NOT NULL,
	kind VARCHAR(10) NOT NULL,
	national_id VARCHAR(20) NOT NULL,
	employee_id INTEGER,
	first_name VARCHAR(100), last_name VARCHAR(100), id_no VARCHAR(30), father VARCHAR(100),
	b_day VARCHAR(4), b_month VARCHAR(4), b_year VARCHAR(6),
	birth_place VARCHAR(100), issue_place VARCHAR(100), father_place VARCHAR(100), mother_place VARCHAR(100),
	unit VARCHAR(150), role VARCHAR(100),
	yellow BOOLEAN DEFAULT 0 NOT NULL, white BOOLEAN DEFAULT 0 NOT NULL,
	start_date VARCHAR(12), days INTEGER,
	face_place VARCHAR(100), coding VARCHAR(100), tracking VARCHAR(100), remark TEXT, notes TEXT,
	created_at DATETIME NOT NULL, updated_at DATETIME NOT NULL,
	CONSTRAINT pk_gp_pass PRIMARY KEY (id),
	CONSTRAINT uq_gp_pass_kind_national_id UNIQUE (kind, national_id)
)");
                    db.Exec(@"CREATE TABLE gp_medical (
	id INTEGER NOT NULL, national_id VARCHAR(20), name VARCHAR(150), expiry VARCHAR(12), company VARCHAR(100), notes TEXT,
	created_at DATETIME NOT NULL, updated_at DATETIME NOT NULL,
	CONSTRAINT pk_gp_medical PRIMARY KEY (id)
)");
                    db.Exec("CREATE INDEX ix_gp_medical_nid ON gp_medical (national_id)");
                    db.Exec(@"CREATE TABLE gp_class (
	id INTEGER NOT NULL, national_id VARCHAR(20), name VARCHAR(150), class_date VARCHAR(12), notes TEXT,
	created_at DATETIME NOT NULL, updated_at DATETIME NOT NULL,
	CONSTRAINT pk_gp_class PRIMARY KEY (id)
)");
                    db.Exec("CREATE INDEX ix_gp_class_nid ON gp_class (national_id)");
                    db.Exec(@"CREATE TABLE gp_request (
	id INTEGER NOT NULL, req_date DATE NOT NULL, kind VARCHAR(10) NOT NULL, people TEXT, rows TEXT NOT NULL, notes TEXT,
	created_at DATETIME NOT NULL,
	CONSTRAINT pk_gp_request PRIMARY KEY (id)
)");
                    break;
                case "0011":  // 1.5.0 (C# only): نامه‌ها (letters; files ride in receipt, owner 'letter') + فرم ورود کالا
                    db.Exec(@"CREATE TABLE letter (
	id INTEGER NOT NULL, number INTEGER, year INTEGER, letter_date DATE, attachment BOOLEAN DEFAULT 0 NOT NULL,
	recipient_title VARCHAR(300), recipient_name VARCHAR(200), subject VARCHAR(400), greeting VARCHAR(100), body TEXT,
	closing VARCHAR(50), signer VARCHAR(20), signature TEXT, source VARCHAR(200) NOT NULL, notes TEXT,
	created_at DATETIME NOT NULL, updated_at DATETIME NOT NULL,
	CONSTRAINT pk_letter PRIMARY KEY (id)
)");
                    db.Exec("CREATE INDEX ix_letter_number ON letter (year, number)");
                    db.Exec(@"CREATE TABLE entry_form (
	id INTEGER NOT NULL, number INTEGER, code VARCHAR(50), form_date DATE NOT NULL, notes TEXT, source VARCHAR(200) NOT NULL,
	created_at DATETIME NOT NULL, updated_at DATETIME NOT NULL,
	CONSTRAINT pk_entry_form PRIMARY KEY (id)
)");
                    db.Exec(@"CREATE TABLE entry_item (
	id INTEGER NOT NULL, form_id INTEGER NOT NULL, row_no INTEGER NOT NULL, description VARCHAR(300), quantity FLOAT, unit VARCHAR(30),
	registry VARCHAR(100), serial VARCHAR(100), notes TEXT,
	created_at DATETIME NOT NULL, updated_at DATETIME NOT NULL,
	CONSTRAINT pk_entry_item PRIMARY KEY (id),
	CONSTRAINT fk_entry_item_form FOREIGN KEY(form_id) REFERENCES entry_form (id)
)");
                    db.Exec("CREATE INDEX ix_entry_item_form ON entry_item (form_id)");
                    break;
                case "0012":  // 1.9.16: «روز مزد» on a personnel-production row (day wage that day: quantity kept, no piece money)
                    db.Exec("ALTER TABLE piecework_entry ADD COLUMN day_wage BOOLEAN DEFAULT 0 NOT NULL"); break;
                case "0013":  // 1.9.19: «پاداش» (bonus, Rial) typed per person in کارکرد و حقوق, added to حقوق نهایی
                    db.Exec("ALTER TABLE payroll_record ADD COLUMN bonus INTEGER"); break;
                case "0014":  // 1.9.35: برش «گروه»: people with the same number that day cut together and share only their own bundles
                    db.Exec("ALTER TABLE piecework_entry ADD COLUMN crew INTEGER"); break;
            }
        }

        static readonly string[] Order = { "0001", "0002", "0003", "0004", "0005", "0006", "0007", "0008", "0009", "0010", "0011", "0012", "0013", "0014" };

        /// <summary>True when rev is one this build can upgrade (or already is the current schema).</summary>
        public static bool Known(string rev) { return Order.Contains(rev); }

        /// <summary>A later Alembic revision than this build knows (written by a newer exe): "0007" > "0006".</summary>
        public static bool Newer(string rev) { int r; return rev != null && rev.Length == 4 && int.TryParse(rev, out r) && r > int.Parse(App.Schema); }

        /// <summary>Everything a just-opened DB needs: upgrade an older schema, fix 1.0.0–1.0.1 dates, add missing master data.
        /// Used after a restore (startup does the same steps itself, with its own backups).</summary>
        public static void Bring(Db db)
        {
            var rev = db.Scalar("SELECT version_num FROM alembic_version") as string;
            if (rev != App.Schema) Upgrade(db, rev);
            if (NeedsDateRepair(db)) RepairDates(db);
            Seed(db);
        }

        /// <summary>Upgrade from rev to App.Schema in one transaction; the caller has already made the backup.</summary>
        public static void Upgrade(Db db, string rev)
        {
            db.Exec("BEGIN");
            try
            {
                foreach (var to in Order.SkipWhile(r => r != rev).Skip(1)) Step(db, to);
                db.Exec("UPDATE alembic_version SET version_num = ?", App.Schema);
                db.Exec("COMMIT");
            }
            catch { db.Exec("ROLLBACK"); throw; }
        }

        // ---------------------------------------------------------------- 1.0.0–1.0.1 on Persian Windows stored Shamsi dates as ISO
        static readonly System.Text.RegularExpressions.Regex Bad = new System.Text.RegularExpressions.Regex(@"\b(1[34]\d\d)-(\d\d)-(\d\d)\b");
        static string Fix(string s)
        {  // 1405-09-17[ 10:20:30.000000] → 2026-12-08[ …]; the Persian calendar is the one .NET used to write them
            var pc = new System.Globalization.PersianCalendar();
            return Bad.Replace(s, m => pc.ToDateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), 0, 0, 0, 0)
                                       .ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }

        static List<string[]> BadCells(Db db)
        {  // [table, column] of every DATE/DATETIME column (and audit text) holding a 13xx/14xx year
            var outl = new List<string[]>();
            foreach (var t in db.Query("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'").Select(r => (string)r["name"]))
                foreach (var c in db.Query("PRAGMA table_info(\"" + t + "\")"))
                {
                    var type = ((string)c["type"] ?? "").ToUpperInvariant();
                    var col = (string)c["name"];
                    bool text = t == "audit_log" && (col == "summary" || col == "old_value" || col == "new_value");
                    if (!(type == "DATE" || type == "DATETIME" || text)) continue;
                    var where = text ? "\"" + col + "\" GLOB '*1[34][0-9][0-9]-[0-9][0-9]-[0-9][0-9]*'" : "\"" + col + "\" GLOB '1[34][0-9][0-9]-[0-9][0-9]-[0-9][0-9]*'";
                    if (Money.L(db.Scalar("SELECT count(*) FROM \"" + t + "\" WHERE " + where)) > 0) outl.Add(new[] { t, col, where });
                }
            return outl;
        }

        // rows a past repair could not fix (date clash) stay bad: only more than those needs a repair (and its 50 s backup) again
        public static bool NeedsDateRepair(Db db)
        {
            long bad = BadCells(db).Sum(bc => Money.L(db.Scalar("SELECT count(*) FROM \"" + bc[0] + "\" WHERE " + bc[2])));
            return bad > Money.L(db.Scalar("SELECT value FROM app_setting WHERE key='date_repair_left'"));
        }

        /// <summary>Turn Shamsi-written-as-ISO values back into Gregorian ISO. The caller backs up first. A row whose fixed
        /// date collides with an existing one (same day entered again later) is left as it is and logged.</summary>
        public static int RepairDates(Db db)
        {
            int n = 0, clash = 0;
            foreach (var bc in BadCells(db))
                foreach (var r in db.Query("SELECT rowid AS rid, \"" + bc[1] + "\" AS v FROM \"" + bc[0] + "\" WHERE " + bc[2]))
                {
                    try { db.Exec("UPDATE \"" + bc[0] + "\" SET \"" + bc[1] + "\" = ? WHERE rowid = ?", Fix((string)r["v"]), r["rid"]); n++; }
                    catch (Exception e) { clash++; Log.Write("date repair skipped " + bc[0] + "." + bc[1] + " rowid " + r["rid"] + ": " + e.Message); }
                }
            Log.Write("date repair: " + n + " values fixed, " + clash + " skipped");
            db.Exec("INSERT INTO app_setting(key, value) VALUES('date_repair_left', ?) ON CONFLICT(key) DO UPDATE SET value=excluded.value", clash.ToString());
            return n;
        }

        // ---------------------------------------------------------------- seed_service.seed_defaults (only inserts what is missing)
        static readonly int[][] Combos = { new[] { 1, 12 }, new[] { 1, 15 }, new[] { 2, 12 }, new[] { 2, 15 } };

        public static void Seed(Db db)
        {
            string now = Now;
            db.Exec("DELETE FROM attendance WHERE status <> 'present'");  // 1.9.5: only حاضر is stored, any other day is غایب
            // by name or role label: a new workplace (Workplace.cs) renames these three, and the label is UNIQUE
            var have = new HashSet<string>(db.Query("SELECT name, workshop_label FROM contractor").SelectMany(r => new[] { (string)r["name"], (string)r["workshop_label"] }).Where(x => x != null));
            foreach (var c in new[] { new[] { "محمودیان", "محمودیان", "پیمانکار اصلی تولید شمع بتنی و نظارت تولید" }, new[] { "خوشرو", "سبد باف", "ساخت سبد آرماتور (سبدبافی)" },
                                      new[] { "دورقی", "بتن ریز", "بتن‌ریزی، قالب‌بندی و درآوردن شمع" } })
                if (!have.Contains(c[0]) && !have.Contains(c[1])) db.Exec("INSERT INTO contractor(name, workshop_label, role, active, created_at, updated_at) VALUES(?,?,?,1,?,?)", c[0], c[1], c[2], now, now);

            foreach (var t in new[] { new[] { "pile_type", "پارت {0} - {1} متری" }, new[] { "basket_type", "سبد پارت {0} - {1} متری" } })
            {
                var got = new HashSet<string>(db.Query("SELECT part, length_m FROM " + t[0]).Select(r => Money.L(r["part"]) + "/" + Money.D(r["length_m"])));
                foreach (var pl in Combos)
                    if (!got.Contains(pl[0] + "/" + pl[1])) db.Exec("INSERT INTO " + t[0] + "(part, length_m, title, active) VALUES(?,?,?,1)", (long)pl[0], (double)pl[1], string.Format(t[1], pl[0], pl[1]));
            }

            var sizes = new HashSet<string>(db.Query("SELECT kind, size_mm FROM material_size").Select(r => r["kind"] + "/" + Money.L(r["size_mm"])));
            foreach (var ks in new[] { "stirrup/8", "stirrup/10", "rebar/8", "rebar/10", "rebar/20" })
                if (!sizes.Contains(ks)) db.Exec("INSERT INTO material_size(kind, size_mm, active) VALUES(?,?,1)", ks.Split('/')[0], long.Parse(ks.Split('/')[1]));

            Func<string, Dictionary<string, long>> typeIds = tb => db.Query("SELECT id, part, length_m FROM " + tb).ToDictionary(r => Money.L(r["part"]) + "/" + Money.D(r["length_m"]), r => Money.L(r["id"]));
            var pt = typeIds("pile_type"); var bt = typeIds("basket_type");
            var codes = new HashSet<string>(db.Query("SELECT code FROM work_item").Select(r => (string)r["code"]));
            foreach (var it in WorkItems(pt, bt))
                if (!codes.Contains((string)it[0]))
                    db.Exec("INSERT INTO work_item(code, title, \"group\", unit, per_person, pile_type_id, basket_type_id, sort, active) VALUES(?,?,?,?,?,?,?,?,1)", it);

            if (Money.L(db.Scalar("SELECT count(*) FROM price")) == 0)
            {
                var ids = db.Query("SELECT code, id FROM work_item").ToDictionary(r => (string)r["code"], r => Money.L(r["id"]));
                foreach (var kv in Rates())
                {
                    bool assembly = kv.Key.StartsWith("assembly_");
                    db.Exec("INSERT INTO price(work_item_id, unit_price, basis, effective_from, effective_to, notes, created_at) VALUES(?,?,?,?,?,?,?)",
                            ids[kv.Key], kv.Value.Item1, kv.Value.Item2, "2026-04-21", assembly ? "2026-10-22" : null, "از فایل‌های اکسل", now);
                    if (assembly)
                        db.Exec("INSERT INTO price(work_item_id, unit_price, basis, effective_from, effective_to, notes, created_at) VALUES(?,?,?,?,NULL,?,?)",
                                ids[kv.Key], 500000L, kv.Value.Item2, "2026-10-23", "تغییر قیمت مونتاژ از آبان ۱۴۰۵", now);
                }
            }

            var keys = new HashSet<string>(db.Query("SELECT key FROM app_setting").Select(r => (string)r["key"]));
            foreach (var s in new[] { new[] { "curing_steam_hours", "13" }, new[] { "curing_total_hours", "18" }, new[] { "employee_contractor_exclusions", "[]" }, new[] { "auto_backup_daily", "true" } })
                if (!keys.Contains(s[0])) db.Exec("INSERT INTO app_setting(key, value) VALUES(?,?)", s[0], s[1]);
        }

        static List<object[]> WorkItems(Dictionary<string, long> pt, Dictionary<string, long> bt)
        {
            var items = new List<object[]>();
            for (int i = 0; i < Combos.Length; i++)
            {
                int p = Combos[i][0], l = Combos[i][1];
                items.Add(new object[] { "basket_p" + p + "_" + l, "سبد پارت " + p + " - " + l + " متری", "basket", "عدد", 0L, null, bt[p + "/" + (double)l], (long)(10 + i) });
                items.Add(new object[] { "pour_p" + p + "_" + l, "بتن‌ریزی پارت " + p + " - " + l + " متری", "concrete", "عدد", 0L, pt[p + "/" + (double)l], null, (long)(20 + i) });
            }
            var ops = new[] { new[] { "cover_make", "ساخت کاور" }, new[] { "mold_oil", "روغن‌کاری قالب" }, new[] { "pile_demold", "درآوردن شمع" },
                              new[] { "basket_place_12", "جاگذاری سبد ۱۲ متری" }, new[] { "basket_place_15", "جاگذاری سبد ۱۵ متری" }, new[] { "box_place", "جاگذاری باکس" } };
            for (int i = 0; i < ops.Length; i++) items.Add(new object[] { ops[i][0], ops[i][1], "concrete_op", "عدد", 0L, null, null, (long)(30 + i) });
            var cons = new[] { new[] { "rebar_used", "میلگرد مصرف‌شده" }, new[] { "stirrup_used", "خاموت مصرف‌شده" }, new[] { "box_used", "باکس مصرف‌شده" } };
            for (int i = 0; i < cons.Length; i++) items.Add(new object[] { cons[i][0], cons[i][1], "consumption", "عدد", 0L, null, null, (long)(40 + i) });
            var per = new[] { new[] { "rebar_cut", "rebar_cut_8", "برش میلگرد ۸" }, new[] { "rebar_cut", "rebar_cut_10", "برش میلگرد ۱۰" },
                new[] { "rebar_cut", "rebar_cut_20_low", "برش میلگرد ۲۰ کم" }, new[] { "rebar_cut", "rebar_cut_20_high", "برش میلگرد ۲۰ زیاد" },
                new[] { "stirrup", "stirrup_8", "خاموت ۸" }, new[] { "stirrup", "stirrup_10", "خاموت ۱۰" },
                new[] { "box_weld", "weld_tip", "فول جوش باکس نوک با شاخک" }, new[] { "box_weld", "weld_mid", "فول جوش باکس میانی با شاخک" },
                new[] { "box_weld", "weld_hammer", "فول جوش باکس چکش‌خور با شاخک" },
                new[] { "box_assembly", "assembly_tip", "مونتاژ باکس نوک با شاخک" }, new[] { "box_assembly", "assembly_mid", "مونتاژ باکس میانی با شاخک" },
                new[] { "box_assembly", "assembly_hammer", "مونتاژ باکس چکش‌خور با شاخک" } };
            for (int i = 0; i < per.Length; i++) items.Add(new object[] { per[i][1], per[i][2], per[i][0], per[i][0] == "rebar_cut" ? "بندل" : "عدد", 1L, null, null, (long)(50 + i) });
            return items;
        }

        static Dictionary<string, Tuple<long, string>> Rates()
        {
            var r = new Dictionary<string, Tuple<long, string>>();
            foreach (var pl in Combos) r["basket_p" + pl[0] + "_" + pl[1]] = Tuple.Create(1500000L, "per_meter");
            foreach (var pl in Combos) r["pour_p" + pl[0] + "_" + pl[1]] = Tuple.Create(1100000L, "per_meter");
            r["rebar_cut_8"] = Tuple.Create(17000000L, "per_piece"); r["rebar_cut_10"] = Tuple.Create(17000000L, "per_piece");
            r["rebar_cut_20_low"] = Tuple.Create(10000000L, "per_piece"); r["rebar_cut_20_high"] = Tuple.Create(15000000L, "per_piece");
            r["stirrup_8"] = Tuple.Create(15000L, "per_piece"); r["stirrup_10"] = Tuple.Create(15000L, "per_piece");
            foreach (var w in new[] { "weld_tip", "weld_mid", "weld_hammer" }) r[w] = Tuple.Create(1000000L, "per_piece");
            foreach (var w in new[] { "assembly_tip", "assembly_mid", "assembly_hammer" }) r[w] = Tuple.Create(400000L, "per_piece");
            return r;
        }
    }
}
