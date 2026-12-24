// Phone edits (1.9.21). The phone app ساخت شمع (separate project pile-compile-android) saves an edit on its own copy at once and queues it as a small op; it uploads the queue
// as ops-<utc>-<rand>.json, an asset of release «phone-edits» in the private usage repo. The main PC (Viewer.IsMain), while
// the app is open, pulls those files every minute (Viewer.Tick) and for each op:
//   * skips it when phone_op already has its id (a file is never applied twice, even if its delete failed);
//   * compares every field the phone changed with the PC's value now. The PC wins: if one of them differs from what the
//     phone saw, the op is refused and the phone shows why. Fields the phone did not touch are never compared or written;
//   * applies it through the same routes the desktop pages call (same checks, audit log, undo step, headcount rules).
// A backup is made before the first phone op of each day. Results go to phone_op, which the next viewer upload carries back
// to the phone. A new person made on the phone has a negative id there; phone_op maps it to the real id for later ops.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PileCompile
{
    public static class Phone
    {
        public const string Tag = "phone-edits";
        static Db Db { get { return Api.Db; } }

        /// <summary>Background thread (Viewer.Tick). Returns how many ops were applied.</summary>
        public static int Pull()
        {
            var api = "https://api.github.com/repos/" + Usage.Repo;
            int code;
            var rel = Usage.Http("GET", api + "/releases/tags/" + Tag, null, out code);
            if (code == 404) return 0;
            if (code >= 300) throw new Exception("phone edits: HTTP " + code);
            var assets = ((System.Collections.IEnumerable)((Row)Api.Json.DeserializeObject(rel))["assets"]).Cast<Row>()
                .Where(a => ((string)a["name"]).StartsWith("ops-") && ((string)a["name"]).EndsWith(".json")).OrderBy(a => (string)a["name"], StringComparer.Ordinal).ToList();
            int n = 0;
            foreach (var a in assets)
            {
                var body = Usage.Http("GET", (string)a["url"], null, out code, "application/octet-stream");
                if (code >= 300) throw new Exception("phone edits download: HTTP " + code);
                var file = (Row)Api.Json.DeserializeObject(body);
                n += Sync.Ui(() => ApplyFile(file));
                Usage.Http("DELETE", api + "/releases/assets/" + a["id"], null, out code);
                Log.Write("phone edits: " + a["name"] + " done");
            }
            if (n > 0) Sync.Ui(() => { MainForm.Instance.Js("window.onPhone && onPhone(" + n + ")"); return 0; });
            return n;
        }

        public static void Ensure(Db db)
        {
            db.Exec(@"CREATE TABLE IF NOT EXISTS phone_op (id TEXT PRIMARY KEY, device TEXT, who TEXT, at TEXT, kind TEXT, title TEXT,
                      status TEXT NOT NULL, msg TEXT, tmp INTEGER, new_id INTEGER, applied_at TEXT NOT NULL)");
            db.Exec("CREATE TABLE IF NOT EXISTS phone_seen (t TEXT NOT NULL, id INTEGER NOT NULL, stamp TEXT, PRIMARY KEY (t, id))");  // a form's updated_at after a phone edit
        }

        /// <summary>UI thread. Applies the ops of one file in order; returns how many were applied.</summary>
        public static int ApplyFile(Row file, bool backup = true)
        {
            Ensure(Db);
            var ops = ((System.Collections.IEnumerable)file["ops"]).Cast<Row>().ToList();
            string device = S(file, "device"), who = S(file, "who");
            var fresh = ops.Where(o => Db.Scalar("SELECT 1 FROM phone_op WHERE id=?", S(o, "id")) == null).ToList();
            if (fresh.Count == 0) return 0;
            if (backup) Backup.IfDue("phone");
            int n = 0;
            foreach (var o in fresh)
            {
                string status = "ok", msg = null; long? tmp = null, newId = null;
                try
                {
                    var r = Apply(o, out tmp);
                    if (r is long) newId = (long)r;
                    else if (r is string) { status = "refused"; msg = (string)r; }
                }
                catch (Exception e) { status = "error"; msg = e.Message; Log.Write("phone op " + S(o, "id") + ": " + e); }
                Db.Exec("INSERT OR REPLACE INTO phone_op(id, device, who, at, kind, title, status, msg, tmp, new_id, applied_at) VALUES(?,?,?,?,?,?,?,?,?,?,?)",
                        S(o, "id"), device, S(o, "who") ?? who, S(o, "at"), S(o, "kind"), S(o, "title"), status, msg, tmp, newId, Entry.Now);
                if (status == "ok") n++;
            }
            return n;
        }

        // ---------------------------------------------------------------- one op
        /// <summary>null = applied; string = refused (why, in Persian); long = applied, id of the new row.</summary>
        static object Apply(Row o, out long? tmp)
        {
            tmp = null;
            var kind = S(o, "kind");
            var key = o["key"] as Row ?? new Row();
            var set = o["set"] as Row ?? new Row();
            var seen = o["seen"] as Row ?? new Row();
            if (kind == "rec") return Rec(key, set, seen, o.ContainsKey("del") && Equals(o["del"], true), ref tmp);
            if (kind == "call") return CallOp(S(o, "route"), o["args"] as Row ?? new Row());
            if (kind == "form") return Form(key, o["args"] as Row ?? new Row(), seen, ref tmp);
            if (kind == "receipt") return Receipt(o["args"] as Row ?? new Row());
            if (key.ContainsKey("employee_id"))
            {
                key["employee_id"] = Emp(key["employee_id"]);
                if (key["employee_id"] == null) return "این پرسنل جدید روی رایانه اصلی ثبت نشده بود";
            }
            if (kind == "emp" && Money.L(key["id"]) < 0) { tmp = Money.L(key["id"]); key["id"] = Emp(key["id"]); }
            var cur = Current(kind, key);
            if (cur != null)
                foreach (var f in set.Keys)
                {
                    object was; seen.TryGetValue(f, out was);
                    object now; cur.TryGetValue(f, out now);
                    if (!Same(was, now) && !Same(set[f], now)) return "روی رایانه اصلی تغییر کرده بود (" + Label(f) + ": " + Show(now) + ")";
                }
            switch (kind)
            {
                case "att":
                {
                    if (set.ContainsKey("status"))
                        Call("set_attendance", new Row { { "employee_id", key["employee_id"] }, { "date", key["date"] }, { "status", (string)set["status"] == "present" ? "present" : "absent" } });
                    if (set.ContainsKey("lunch"))
                        Call("set_lunch", new Row { { "employee_id", key["employee_id"] }, { "date", key["date"] }, { "on", Money.L(set["lunch"]) != 0 ? "True" : "False" } });
                    return null;
                }
                case "piece":
                {
                    var notes = Db.Scalar("SELECT notes FROM piecework_entry WHERE work_date=? AND employee_id=? AND notes IS NOT NULL LIMIT 1", key["date"], key["employee_id"]);
                    Call("piece_save", new Row { { "date", key["date"] }, { "employee_id", key["employee_id"] }, { "q", set.ToDictionary(kv => kv.Key.Substring(1), kv => kv.Value) }, { "notes", notes } });
                    return null;
                }
                case "piecenote":  // «توضیحات» of تولید پرسنل from the phone (1.9.77)
                {
                    var qty = Current("piece", key).ToDictionary(kv => kv.Key.Substring(1), kv => kv.Value);
                    if (qty.Count == 0) return "تولید این نفر روی رایانه اصلی ثبت نشده است";
                    Call("piece_save", new Row { { "date", key["date"] }, { "employee_id", key["employee_id"] }, { "q", qty }, { "notes", set["notes"] } });
                    return null;
                }
                case "report":
                {
                    if (o.ContainsKey("del") && Equals(o["del"], true))  // «حذف گزارش» on the phone (1.2.2); set = every field it showed
                    {
                        if (cur["id"] != null) Call("report_delete", new Row { { "id", cur["id"] } });
                        return null;
                    }
                    var m = new Row(cur);
                    foreach (var kv in set) m[kv.Key] = kv.Value;
                    var kindOf = Api.KindOf(Db.Scalar("SELECT workshop_label FROM contractor WHERE id=?", key["contractor_id"]));
                    if (kindOf == "basket" && set.ContainsKey("headcount") && !set.ContainsKey("transport")
                        && (Money.L(cur["transport"]) == 0 || Money.L(cur["transport"]) == Entry.ServicesFor(Money.L(cur["headcount"]))))
                        m["transport"] = Entry.ServicesFor(Money.L(m["headcount"])) == 0 ? null : (object)Entry.ServicesFor(Money.L(m["headcount"]));  // like a typed cell
                    Call("report_save", new Row { { "id", cur["id"] }, { "date", key["date"] }, { "contractor_id", key["contractor_id"] },
                        { "headcount", Int(m["headcount"]) }, { "transport", Int(m["transport"]) }, { "notes", m["notes"] }, { "problems", m["problems"] },
                        { "lines", m.Where(kv => kv.Key.StartsWith("l")).ToDictionary(kv => kv.Key.Substring(1), kv => (object)Money.D(kv.Value)) } });
                    return null;
                }
                case "emp":
                {
                    long? id = key["id"] == null ? (long?)null : Money.L(key["id"]);
                    var edits = set.Where(kv => kv.Key != "active").ToList();
                    if (edits.Count > 0 || id == null)
                    {
                        var args = new Row();
                        foreach (var f in Ops.Editable)
                        {
                            object v = null;
                            if (!set.TryGetValue(f, out v) && cur != null) cur.TryGetValue(f, out v);
                            args[f] = v == null ? null : f.EndsWith("_date") ? Jalali.FromIso(v) : Convert.ToString(v, CultureInfo.InvariantCulture);
                        }
                        args["id"] = id;
                        id = Money.L(Call("employee_save", args));
                    }
                    if (set.ContainsKey("active"))
                        Call("employee_active", new Row { { "id", id }, { "active", Money.L(set["active"]) != 0 ? "True" : "False" }, { "reason", "از گوشی" } });
                    return tmp != null ? (object)id.Value : null;
                }
            }
            return "این نوع تغییر را این نسخه برنامه نمی‌شناسد؛ برنامه رایانه را به‌روز کنید";
        }

        // ---------------------------------------------------------------- "rec": one row of a register (1.9.22)
        // key {t, id}; set/seen use the table's column names; del = delete. A negative id is a row made on the phone.
        static readonly Dictionary<string, string[]> RecCols = new Dictionary<string, string[]> {
            { "expense", new[] { "spent_on", "ledger", "person", "account", "category", "title", "qty", "unit", "unit_price", "amount", "notes" } },
            { "income", new[] { "received_on", "kind", "payer", "amount", "notes" } },
            { "payment", new[] { "paid_on", "payee", "national_id", "amount", "method", "account", "ref_no", "purpose", "notes" } },
            { "advance", new[] { "employee_id", "paid_on", "amount", "account", "notes" } },
            { "contractor", new[] { "name", "workshop_label", "role", "notes", "active" } },
            { "gp_pass", new[] { "kind", "national_id", "first_name", "last_name", "id_no", "father", "unit", "role", "start_date", "days", "face_place", "tracking", "yellow", "white", "notes" } } };

        static object Rec(Row key, Row set, Row seen, bool del, ref long? tmp)
        {
            var t = S(key, "t");
            if (t == null || !RecCols.ContainsKey(t)) return "این نوع تغییر را این نسخه برنامه نمی‌شناسد؛ برنامه رایانه را به‌روز کنید";
            if (key["id"] != null && Money.L(key["id"]) < 0) { tmp = Money.L(key["id"]); key["id"] = Emp(key["id"]); }
            if (set.ContainsKey("employee_id") && set["employee_id"] != null && Money.L(set["employee_id"]) < 0)
            {
                set["employee_id"] = Emp(set["employee_id"]);
                if (set["employee_id"] == null) return "این پرسنل جدید روی رایانه اصلی ثبت نشده بود";
            }
            long? id = key["id"] == null ? (long?)null : Money.L(key["id"]);
            Row cur = null;
            if (id != null)
            {
                cur = Db.Query("SELECT * FROM \"" + t + "\" WHERE id=?", id).FirstOrDefault();
                if (cur == null) return del ? null : "این مورد روی رایانه اصلی حذف شده بود";
                foreach (var f in set.Keys.Concat(seen.Keys).Distinct())
                {
                    object was; seen.TryGetValue(f, out was);
                    object now; cur.TryGetValue(f, out now);
                    if (seen.ContainsKey(f) && !Same(was, now)) return "روی رایانه اصلی تغییر کرده بود (" + Label(f) + ": " + Show(now) + ")";
                }
            }
            else if (del) return null;  // made and deleted on the phone before the PC saw it
            if (del)
            {
                if (t == "expense" || t == "income") Call("fin_delete", new Row { { "owner", t }, { "id", id } });
                else if (t == "payment") Call("pay_delete", new Row { { "id", id } });
                else if (t == "advance") Call("adv_delete", new Row { { "id", id } });
                else if (t == "gp_pass") Call("gp_delete", new Row { { "table", "gp_pass" }, { "id", id } });
                else return "حذف این مورد فقط روی رایانه اصلی";
                return null;
            }
            Func<string, object> val = f => { object v; return set.TryGetValue(f, out v) ? v : cur != null && cur.TryGetValue(f, out v) ? v : null; };
            Func<string, string> txt = f => { var v = val(f); return v == null ? null : f.EndsWith("_on") ? Jalali.FromIso(v) : Convert.ToString(v, CultureInfo.InvariantCulture); };
            object r;
            switch (t)
            {
                case "expense":
                case "income":
                {
                    var args = new Row { { "owner", t }, { "id", id }, { "date", txt(t == "expense" ? "spent_on" : "received_on") } };
                    foreach (var f in RecCols[t]) if (!f.EndsWith("_on")) args[f] = txt(f);
                    r = Call("fin_save", args);
                    break;
                }
                case "payment":
                    if (id == null)
                    {
                        var args = new Row();
                        foreach (var f in RecCols[t]) args[f] = txt(f);
                        r = Call("pay_save", args);
                    }
                    else
                    {
                        foreach (var f in set.Keys.Where(RecCols[t].Contains)) Call("pay_save", new Row { { "id", id }, { "key", f }, { "text", txt(f) } });
                        r = id;
                    }
                    break;
                case "advance":
                    if (id != null)
                    {
                        if (set.ContainsKey("employee_id") && !Same(set["employee_id"], cur["employee_id"])) return "پرسنل مساعده را نمی‌شود عوض کرد؛ آن را حذف و دوباره ثبت کنید";
                        foreach (var f in set.Keys.Where(f => f == "paid_on" || f == "amount" || f == "account" || f == "notes")) Call("adv_save", new Row { { "id", id }, { "key", f }, { "text", txt(f) } });
                        r = id;
                        break;
                    }
                    Call("save_advance", new Row { { "date", txt("paid_on") }, { "employee_id", val("employee_id") }, { "amount", txt("amount") }, { "account", txt("account") }, { "notes", txt("notes") } });
                    r = Db.Scalar("SELECT max(id) FROM advance");
                    break;
                case "gp_pass":
                    if (id == null)
                    {
                        var args = new Row();
                        foreach (var f in RecCols[t]) args[f] = f == "yellow" || f == "white" ? (Money.L(val(f)) != 0 ? "1" : null) : txt(f);
                        r = Call("gp_save", args);
                    }
                    else
                    {
                        foreach (var f in set.Keys.Where(f => RecCols[t].Contains(f) && f != "kind" && f != "national_id"))
                            Call("gp_save", new Row { { "id", id }, { "key", f }, { "text", f == "yellow" || f == "white" ? (Money.L(val(f)) != 0 ? "1" : null) : txt(f) } });
                        r = id;
                    }
                    break;
                default:  // contractor
                    r = Call("contractor_save", new Row { { "id", id }, { "name", txt("name") }, { "workshop_label", txt("workshop_label") }, { "role", txt("role") },
                        { "notes", txt("notes") }, { "active", val("active") == null || Money.L(val("active")) != 0 ? "True" : "False" } });
                    break;
            }
            return tmp != null && r != null ? (object)Convert.ToInt64(r) : null;
        }

        // ---------------------------------------------------------------- "call": a dated change with no "before" (prices, base pay)
        static readonly HashSet<string> Calls = new HashSet<string> { "price_set", "wage_set", "exit_back",
            "set_payroll_input", "gp_doc_save", "gp_delete", "workplace_save", "piece_flag", "weekly_set", "st_save", "st_delete", "asset_save", "save_day", "gp_order",
            "adv_save", "set_deducted", "gp_save", "gp_move", "report_move", "piece_move", "employee_more", "rate_edit", "machine_save", "plan_save", "settings_save", "receipt_delete" };  // 1.9.78: every entered value  // 1.9.75: کنترل پروژه and درخواست گیت پاس  // 1.9.74: صورت وضعیت and اموال from the phone  // 1.9.69: لیست هفتگی  // 1.9.35: برش «گروه» from the phone  // 1.9.27: payroll inputs, medical/class docs, «اطلاعات کارگاه»
        static object CallOp(string route, Row args)
        {
            if (route == null || !Calls.Contains(route)) return "این نوع تغییر را این نسخه برنامه نمی‌شناسد؛ برنامه رایانه را به‌روز کنید";
            if (route == "settings_save") args = args.Where(kv => kv.Key == "service_price").ToDictionary(kv => kv.Key, kv => kv.Value);  // never the update address
            foreach (var k in new[] { "employee_id", "to_employee" }.Where(k => args.ContainsKey(k) && args[k] != null && Money.L(args[k]) < 0))
            {
                args[k] = Emp(args[k]);
                if (args[k] == null) return "این پرسنل جدید روی رایانه اصلی ثبت نشده بود";
            }
            if (args.ContainsKey("id") && args["id"] != null && Money.L(args["id"]) < 0)
            {
                args["id"] = Emp(args["id"]);
                if (args["id"] == null) return "این مورد جدید روی رایانه اصلی ثبت نشده بود";
            }
            foreach (var k in new[] { "start", "end", "date" })
                if (args.ContainsKey(k) && args[k] is string && ((string)args[k]).Contains("-")) args[k] = Jalali.FromIso(args[k]);
            Call(route, args);
            return null;
        }

        // ---------------------------------------------------------------- "receipt": a photo for an expense/income/advance/payment/letter (1.9.27)
        // args {owner, id (negative = made on the phone), name, data (base64)}
        static object Receipt(Row a)
        {
            var id = Emp(a.ContainsKey("id") ? a["id"] : null);
            if (id == null) return "ردیف این رسید روی رایانه اصلی ثبت نشده بود";
            var data = S(a, "data");
            if (data == null) return "فایل رسید خالی بود";
            Fin.AddReceipt(S(a, "owner"), Money.L(id), S(a, "name") ?? "رسید گوشی.jpg", Convert.FromBase64String(data));
            return null;
        }

        // ---------------------------------------------------------------- "form": a letter or a goods form with its rows (1.9.23)
        // key {t, id}; args = what the desktop page sends to its save route (ISO dates); seen.updated_at = the form as the phone saw it.
        // A form changed on the PC since then is refused as a whole. Rows the phone added have no id; rows are never deleted (as on the PC).
        static readonly Dictionary<string, string> FormRoutes = new Dictionary<string, string> { { "letter", "letter_save" }, { "entry_form", "inb_save" }, { "exit_form", "exit_save" } };
        static object Form(Row key, Row args, Row seen, ref long? tmp)
        {
            var t = S(key, "t");
            if (t == null || !FormRoutes.ContainsKey(t)) return "این نوع تغییر را این نسخه برنامه نمی‌شناسد؛ برنامه رایانه را به‌روز کنید";
            if (key["id"] != null && Money.L(key["id"]) < 0) { tmp = Money.L(key["id"]); key["id"] = Emp(key["id"]); }
            long? id = key["id"] == null ? (long?)null : Money.L(key["id"]);
            if (id != null)
            {
                var now = Db.Scalar("SELECT updated_at FROM \"" + t + "\" WHERE id=?", id);
                if (now == null) return "این فرم روی رایانه اصلی حذف شده بود";
                object was; seen.TryGetValue("updated_at", out was);
                // the phone's own earlier edit of this form (not in its copy yet) moved updated_at: that is not a clash
                if (!Same(was, now) && !Same(Db.Scalar("SELECT stamp FROM phone_seen WHERE t=? AND id=?", t, id), now))
                    return "این فرم روی رایانه اصلی تغییر کرده بود؛ دوباره باز کنید و ثبت کنید";
            }
            args["id"] = id;
            if (args["date"] is string && ((string)args["date"]).Contains("-")) args["date"] = Jalali.FromIso(args["date"]);
            var items = args.ContainsKey("items") ? args["items"] as System.Collections.IEnumerable : null;  // object[] from the serializer
            if (items != null)
                foreach (Row i in items.Cast<Row>())
                {
                    if (i.ContainsKey("id") && i["id"] != null && Money.L(i["id"]) < 0) i["id"] = null;
                    foreach (var k in new[] { "out_date", "back_date" })
                        if (i.ContainsKey(k) && i[k] is string && ((string)i[k]).Contains("-")) i[k] = Jalali.FromIso(i[k]);
                }
            var r = Call(FormRoutes[t], args);
            var fid = id ?? Convert.ToInt64(r);
            Db.Exec("INSERT OR REPLACE INTO phone_seen(t, id, stamp) VALUES(?,?,?)", t, fid, Db.Scalar("SELECT updated_at FROM \"" + t + "\" WHERE id=?", fid));
            return tmp != null && r != null ? (object)Convert.ToInt64(r) : null;
        }

        /// <summary>The PC's value now of every field an op of this kind can change. Null for a new person.</summary>
        static Row Current(string kind, Row key)
        {
            switch (kind)
            {
                case "att":
                {
                    var a = Db.Query("SELECT status, lunch FROM attendance WHERE employee_id=? AND work_date=?", key["employee_id"], key["date"]).FirstOrDefault();
                    return new Row { { "status", a == null ? null : a["status"] }, { "lunch", a == null ? 0L : Money.L(a["lunch"]) } };
                }
                case "piece":
                    return Db.Query("SELECT work_item_id, quantity FROM piecework_entry WHERE work_date=? AND employee_id=?", key["date"], key["employee_id"])
                             .ToDictionary(p => "q" + p["work_item_id"], p => p["quantity"]);
                case "piecenote":
                    return new Row { { "notes", Db.Scalar("SELECT MAX(notes) FROM piecework_entry WHERE work_date=? AND employee_id=?", key["date"], key["employee_id"]) } };
                case "report":
                {
                    var r = Db.Query("SELECT id, headcount, transport_count, notes, problems FROM daily_report WHERE report_date=? AND contractor_id=?", key["date"], key["contractor_id"]).FirstOrDefault();
                    var c = new Row { { "id", null }, { "headcount", null }, { "transport", null }, { "notes", null }, { "problems", null } };
                    if (r == null) return c;
                    c["id"] = r["id"]; c["headcount"] = r["headcount"]; c["transport"] = r["transport_count"]; c["notes"] = r["notes"]; c["problems"] = r["problems"];
                    foreach (var l in Db.Query("SELECT work_item_id, quantity FROM daily_report_line WHERE report_id=?", r["id"])) c["l" + l["work_item_id"]] = l["quantity"];
                    return c;
                }
                case "emp":
                    if (key["id"] == null) return null;
                    var e = Db.Query("SELECT * FROM employee WHERE id=?", key["id"]).FirstOrDefault();
                    if (e == null) throw new ArgumentException("این پرسنل روی رایانه اصلی نیست");
                    return e;
            }
            return new Row();
        }

        /// <summary>A negative id is a person made on the phone: the real id once that op was applied.</summary>
        static object Emp(object v)
        {
            if (v == null || Money.L(v) >= 0) return v;
            return Db.Scalar("SELECT new_id FROM phone_op WHERE tmp=? AND new_id IS NOT NULL", Money.L(v));  // null: not made (yet)
        }

        static object Call(string route, Row args)
        {
            var r = (Row)Api.Json.DeserializeObject(Api.Call(route, Api.Json.Serialize(args)));
            if (r.ContainsKey("error")) throw new ArgumentException((string)r["error"]);
            return r["data"];
        }

        static readonly Dictionary<string, string> Labels = new Dictionary<string, string> {
            { "status", "حضور" }, { "lunch", "ناهار" }, { "headcount", "تعداد نفر" }, { "transport", "سرویس" }, { "notes", "توضیحات" }, { "problems", "مشکلات" },
            { "first_name", "نام" }, { "last_name", "نام خانوادگی" }, { "national_id", "کد ملی" }, { "personnel_no", "شماره پرسنلی" }, { "job_title", "سمت" },
            { "contractor_id", "پیمانکار" }, { "mobile", "موبایل" }, { "active", "فعال" }, { "amount", "مبلغ" }, { "spent_on", "تاریخ" }, { "received_on", "تاریخ" },
            { "paid_on", "تاریخ" }, { "payee", "گیرنده" }, { "title", "شرح" }, { "category", "گروه" }, { "person", "شخص" }, { "account", "حساب" }, { "payer", "پرداخت‌کننده" },
            { "kind", "نوع" }, { "method", "روش" }, { "ref_no", "شماره پیگیری" }, { "purpose", "بابت" }, { "name", "نام" }, { "workshop_label", "کارگاه" }, { "role", "نقش" },
            { "id_no", "شماره شناسنامه" }, { "father", "نام پدر" }, { "unit", "واحد" }, { "start_date", "تاریخ" }, { "days", "مدت" }, { "face_place", "محل فیس" }, { "tracking", "کد رهگیری" },
            { "yellow", "پاس زرد" }, { "white", "پاس سفید" } };
        static string Label(string f) { string l; return Labels.TryGetValue(f, out l) ? l : f.StartsWith("q") || f.StartsWith("l") ? "مقدار کار" : f; }
        static string Show(object v) { return v == null || (v is string && (string)v == "") ? "خالی" : Convert.ToString(v, CultureInfo.InvariantCulture); }

        static object Int(object v) { return v == null || v is string && (string)v == "" ? null : (object)(long)Math.Round(Money.D(v)); }
        static string S(Row r, string k) { object v; return r.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null; }

        /// <summary>null, "" and 0 are the same (empty); numbers by value (25 == 25.0); text trimmed; booleans as 0/1.</summary>
        public static bool Same(object a, object b)
        {
            a = Norm(a); b = Norm(b);
            if (a == null || b == null) return a == null && b == null;
            double x, y;
            if (double.TryParse(Convert.ToString(a, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out x)
             && double.TryParse(Convert.ToString(b, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return x == y;
            return string.Equals(Convert.ToString(a, CultureInfo.InvariantCulture), Convert.ToString(b, CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }
        static object Norm(object v)
        {
            if (v is bool) v = (bool)v ? 1L : 0L;
            if ((v is long || v is int || v is double || v is decimal) && Convert.ToDouble(v) == 0) return null;  // 0 = empty, like the desktop (a 0 line is deleted)
            var s = v as string;
            if (s != null) { s = s.Trim(); return s == "" ? null : s; }
            return v;
        }
    }
}
