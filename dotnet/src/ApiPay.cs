// پرداخت‌ها: one register of every payment to personnel and contractors (date, who, national ID, amount, method, card, tracking no, for what, receipts).
// Schema 0009. The payee is typed or picked as «name – national ID» (personnel) or a contractor name; anything else is kept as typed (outside party).
using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        static readonly string[] PayCols = { "paid_on", "payee", "national_id", "amount", "method", "account", "ref_no", "purpose", "notes" };
        static readonly Dictionary<string, string> PayKinds = new Dictionary<string, string> { { "personnel", "پرسنل" }, { "contractor", "پیمانکار" }, { "other", "سایر" } };

        static object PayList(Dictionary<string, object> a)
        {
            string from = Jalali.ToIso(S(a, "from")), to = Jalali.ToIso(S(a, "to")), kind = S(a, "kind");
            var rc = Db.Query("SELECT owner_id, count(*) AS n FROM receipt WHERE owner = 'payment' GROUP BY owner_id").ToDictionary(r => Convert.ToInt64(r["owner_id"]), r => Convert.ToInt64(r["n"]));
            var rows = Db.Query("SELECT * FROM payment WHERE (?1 IS NULL OR paid_on >= ?1) AND (?2 IS NULL OR paid_on <= ?2) AND (?3 IS NULL OR payee_kind = ?3) ORDER BY paid_on DESC, id DESC",
                                from, to, string.IsNullOrEmpty(kind) ? null : kind);
            foreach (var r in rows)
            {
                long n;
                r["date"] = Jalali.FromIso(r["paid_on"]);
                r["kind"] = PayKinds.ContainsKey((string)r["payee_kind"]) ? PayKinds[(string)r["payee_kind"]] : r["payee_kind"];
                r["receipts"] = rc.TryGetValue(Convert.ToInt64(r["id"]), out n) ? n : 0;
            }
            return rows;
        }

        /// <summary>Names to pick from: personnel «name – national ID» (with card number) and contractors.</summary>
        static object PayPeople(Dictionary<string, object> a)
        {
            var outl = Db.Query("SELECT id, first_name || ' ' || last_name AS name, national_id, card_no FROM employee ORDER BY active DESC, last_name")
                .Select(e => new Row { { "label", e["name"] + " – " + e["national_id"] }, { "national_id", e["national_id"] }, { "account", e["card_no"] }, { "kind", "personnel" } }).ToList();
            outl.AddRange(Db.Query("SELECT name FROM contractor ORDER BY name").Select(c => new Row { { "label", c["name"] }, { "national_id", null }, { "account", null }, { "kind", "contractor" } }));
            foreach (var p in Db.Query("SELECT DISTINCT payee, national_id FROM payment WHERE payee_kind <> 'personnel'"))  // outside payees used before
                if (!outl.Any(o => (string)o["label"] == (string)p["payee"])) outl.Add(new Row { { "label", p["payee"] }, { "national_id", p["national_id"] }, { "account", null }, { "kind", "other" } });
            return outl;
        }

        /// <summary>«name – national ID» → personnel; a contractor name → contractor; else kept as typed. Returns kind, employee_id, contractor_id, payee, national_id, card.</summary>
        static object[] PayWho(string text)
        {
            var t = T(text);
            if (t == null) throw new ArgumentException("گیرنده (نام پرسنل یا پیمانکار) را بنویسید");
            var parts = t.Split('–', '-');
            var nid = Jalali.En(parts.Last()).Trim();
            if (parts.Length > 1 && nid.All(char.IsDigit))
            {
                var e = Db.Query("SELECT id, first_name || ' ' || last_name AS name, national_id, card_no FROM employee WHERE national_id = ?", nid).FirstOrDefault();
                if (e != null) return new object[] { "personnel", e["id"], null, e["name"], e["national_id"], e["card_no"] };
            }
            var c = Db.Query("SELECT id, name FROM contractor WHERE name = ?", t).FirstOrDefault();
            if (c != null) return new object[] { "contractor", null, c["id"], c["name"], null, null };
            var byName = Db.Query("SELECT id, first_name || ' ' || last_name AS name, national_id, card_no FROM employee WHERE first_name || ' ' || last_name = ?", t);
            if (byName.Count == 1) { var e = byName[0]; return new object[] { "personnel", e["id"], null, e["name"], e["national_id"], e["card_no"] }; }
            return new object[] { "other", null, null, t, null, null };
        }

        static long PayAmount(string text)
        {
            double d;
            var s = (T(Jalali.En(text)) ?? "").Replace(",", "").Replace("٬", "");
            if (!double.TryParse(s, System.Globalization.NumberStyles.Float, Inv, out d) || d <= 0) throw new ArgumentException("مبلغ را درست بنویسید");
            return (long)Math.Round(d);
        }

        /// <summary>New payment (no id: all fields) or one cell of an existing one (id + key + text).</summary>
        static object PaySave(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            var now = Entry.Now;
            if (id == null)
            {
                var date = Jalali.ToIso(S(a, "paid_on"));
                if (date == null) throw new ArgumentException("تاریخ پرداخت را بنویسید");
                var w = PayWho(S(a, "payee"));
                var amount = PayAmount(S(a, "amount"));
                var nid = T(Jalali.En(S(a, "national_id"))) ?? w[4];
                var account = T(Jalali.En(S(a, "account"))) ?? w[5];
                var nid2 = Db.Insert("INSERT INTO payment(paid_on, payee_kind, employee_id, contractor_id, payee, national_id, amount, method, account, ref_no, purpose, notes, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                                     date, w[0], w[1], w[2], w[3], nid, amount, T(S(a, "method")), account, T(Jalali.En(S(a, "ref_no"))), T(S(a, "purpose")), T(S(a, "notes")), now, now);
                AddAudit("create", "payments", "Payment", nid2, null, null, null, "پرداخت " + amount.ToString("#,0") + " ریال به " + w[3] + " (" + Jalali.FromIso(date) + ")");
                return nid2;
            }
            var k = S(a, "key");
            if (!PayCols.Contains(k)) throw new ArgumentException("ستون نامعتبر");
            var text = S(a, "text");
            if (k == "payee")
            {
                var w = PayWho(text);
                Db.Exec("UPDATE payment SET payee_kind=?, employee_id=?, contractor_id=?, payee=?, national_id=COALESCE(?, national_id), updated_at=? WHERE id=?", w[0], w[1], w[2], w[3], w[4], now, id);
            }
            else
            {
                object v = k == "paid_on" ? Jalali.ToIso(text) : k == "amount" ? (object)PayAmount(text)
                         : k == "national_id" || k == "account" || k == "ref_no" ? T(Jalali.En(text)) : T(text);
                if (k == "paid_on" && v == null) throw new ArgumentException("تاریخ نمی‌تواند خالی باشد");
                Db.Exec("UPDATE payment SET \"" + k + "\"=?, updated_at=? WHERE id=?", v, now, id);
            }
            AddAudit("update", "payments", "Payment", id, null, null, null, "پرداخت شماره " + id + ": " + k + " = " + (T(text) ?? "خالی"));
            var r = ((List<Row>)PayList(new Dictionary<string, object>())).First(x => Convert.ToInt64(x["id"]) == id);
            return r;
        }

        /// <summary>One cell of a مساعده row: date, amount, account, receipt or notes.</summary>
        static object AdvSave(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value;
            var k = S(a, "key");
            var text = S(a, "text");
            var col = k == "date" ? "paid_on" : k;
            if (!new[] { "paid_on", "amount", "account", "receipt", "notes", "employee_id" }.Contains(col)) throw new ArgumentException("ستون نامعتبر");
            object v = col == "paid_on" ? Jalali.ToIso(text) : col == "amount" ? (object)PayAmount(text) : col == "account" || col == "receipt" ? T(Jalali.En(text)) : col == "employee_id" ? N(a, "text") : (object)T(text);
            if (col == "paid_on" && v == null) throw new ArgumentException("تاریخ را درست بنویسید");
            if (col == "employee_id" && Db.Scalar("SELECT 1 FROM employee WHERE id=?", v) == null) throw new ArgumentException("پرسنل را انتخاب کنید");
            var old = Db.Scalar("SELECT \"" + col + "\" FROM advance WHERE id=?", id);
            Db.Exec("UPDATE advance SET \"" + col + "\"=?, updated_at=? WHERE id=?", v, Entry.Now, id);
            AddAudit("update", "advances", "Advance", id, PyJson(new Row { { col, old ?? "None" } }), PyJson(new Row { { col, v ?? "None" } }), null, "مساعده شماره " + id + ": " + k + " = " + (T(text) ?? "خالی"));
            return new Row { { k, col == "paid_on" ? Jalali.FromIso(v) : v } };
        }

        static object AdvDelete(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value;
            var p = Db.Query("SELECT e.first_name, e.last_name, a.amount, a.paid_on FROM advance a JOIN employee e ON e.id = a.employee_id WHERE a.id=?", id).FirstOrDefault();
            if (p == null) return false;
            Db.Exec("DELETE FROM receipt WHERE owner = 'advance' AND owner_id = ?", id);
            Db.Exec("DELETE FROM advance WHERE id = ?", id);
            AddAudit("delete", "advances", "Advance", id, null, null, null, "حذف مساعده " + Convert.ToInt64(p["amount"]).ToString("#,0") + " ریال " + (p["first_name"] + " " + p["last_name"]).Trim() + " (" + Jalali.FromIso(p["paid_on"]) + ")");
            return true;
        }

        static object PayDelete(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value;
            var p = Db.Query("SELECT payee, amount, paid_on FROM payment WHERE id=?", id).FirstOrDefault();
            if (p == null) return false;
            Db.Exec("DELETE FROM receipt WHERE owner = 'payment' AND owner_id = ?", id);
            Db.Exec("DELETE FROM payment WHERE id = ?", id);
            AddAudit("delete", "payments", "Payment", id, null, null, null, "حذف پرداخت " + Convert.ToInt64(p["amount"]).ToString("#,0") + " ریال به " + p["payee"] + " (" + Jalali.FromIso(p["paid_on"]) + ")");
            return true;
        }
    }
}
