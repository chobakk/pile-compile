package com.pilecompile.viewer.data

import android.database.sqlite.SQLiteDatabase
import java.time.LocalDate

/** Port of the desktop Money.cs (keep in step). Rows are mutable maps like the C# Row. */
typealias MRow = MutableMap<String, Any?>

object Money {
    fun round(x: Double): Long = Math.rint(x).toLong()  // Python round(): half to even
    private fun l(v: Any?) = v.num().toLong()
    private fun truthy(v: Any?) = v != null && v.num() != 0.0
    fun k(y: Int, m: Int) = y * 100 + m
    fun next(y: Int, m: Int) = if (m == 12) y + 1 to 1 else y to m + 1
    fun prev(y: Int, m: Int) = if (m == 1) y - 1 to 12 else y to m - 1
    fun range(y: Int, m: Int) = Jalali.monthRange(y, m).let { it.first.toString() to it.second.toString() }
    fun ym(iso: String) = Jalali.of(LocalDate.parse(iso.substring(0, 10))).let { it.y to it.m }
    fun todayYM() = ym(LocalDate.now().toString())
    private val today get() = LocalDate.now().toString()
    const val NO_MONEY = "e.national_id NOT IN ('1284721191','4240090954')"  // managers paid outside the app
    private val FIXED_PAY = mapOf("1741869137" to 750_000_000L)
    private const val MANUAL_CDAYS = "روز کنتراتی دستی"

    // ---------------------------------------------------------------- prices
    class Price(val from: String, val to: String?, val unit: Long, val basis: String?)
    class Item(val id: Long, val code: String, val title: String, val group: String, val unit: String?, val perPerson: Boolean, val sort: Long, val active: Boolean)

    fun prices(db: SQLiteDatabase): Map<Long, List<Price>> =
        db.rows("SELECT work_item_id, effective_from, effective_to, unit_price, basis FROM price WHERE effective_to IS NULL OR effective_to >= effective_from ORDER BY id")
            .groupBy({ l(it["work_item_id"]) }) { Price(it["effective_from"] as String, it["effective_to"] as String?, l(it["unit_price"]), it["basis"] as String?) }

    fun hit(tab: Map<Long, List<Price>>, id: Long, d: String) = tab[id]?.firstOrNull { it.from <= d && (it.to == null || it.to >= d) }
    fun length(code: String, basis: String?) = if (basis == "per_meter") code.substringAfterLast('_').toInt() else 1
    fun value(tab: Map<Long, List<Price>>, w: Item, d: String, qty: Double): Long? {
        val h = hit(tab, w.id, d) ?: return null
        if (qty == 0.0) return null
        return round(qty * length(w.code, h.basis) * h.unit)
    }

    fun items(db: SQLiteDatabase): Map<Long, Item> = db.rows("SELECT id, code, title, \"group\" AS g, unit, per_person, sort, active FROM work_item ORDER BY id")
        .associate { l(it["id"]) to Item(l(it["id"]), it["code"] as String, it["title"] as String, it["g"] as String, it["unit"] as String?, truthy(it["per_person"]), l(it["sort"]), truthy(it["active"])) }

    fun servicePrice(db: SQLiteDatabase): Long {
        val r = db.rows("SELECT value FROM app_setting WHERE key='service_price'").firstOrNull() ?: return 10_000_000
        return r["value"].num().toLong()
    }

    private fun kind(label: Any?) = when ((label as String?)?.trim()) { "سبد باف" -> "basket"; "بتن ریز" -> "concrete"; else -> null }
    fun kindIds(db: SQLiteDatabase, k: String) = db.rows("SELECT id, workshop_label FROM contractor ORDER BY id").filter { kind(it["workshop_label"]) == k }.map { l(it["id"]) }
    fun kindName(db: SQLiteDatabase, k: String) = db.rows("SELECT name, workshop_label FROM contractor ORDER BY id").firstOrNull { kind(it["workshop_label"]) == k }?.get("name") as String?
        ?: if (k == "basket") "خوشرو" else "دورقی"
    private fun inList(ids: List<Long>) = ids.joinToString(",").ifEmpty { "NULL" }

    // ---------------------------------------------------------------- personnel piecework (ShareCut / PersonnelSheets)
    val PERSON_SHEETS = listOf("برش" to "rebar_cut", "خاموت" to "stirrup", "فول جوش" to "box_weld", "مونتاژ" to "box_assembly")
    private class Emp(val id: Long, val first: String?, val last: String?, val nid: String?) { val name get() = "${first ?: ""} ${last ?: ""}".trim() }
    private class Entry(val w: Item, val e: Emp, val d: String, val qty: Double?, val notes: String?, var payQty: Double = 0.0, var solo: Boolean = false, var crew: Long = 0)

    private fun shareCut(all: List<Entry>): List<Entry> {
        val out = ArrayList<Entry>()
        val solo = all.filter { it.w.group == "rebar_cut" && it.solo }.map { it.d + "|" + it.e.id }.toSet()
        all.filter { it.w.group == "rebar_cut" && (it.d + "|" + it.e.id) in solo }.forEach { it.solo = true; it.payQty = it.qty ?: 0.0; out += it }
        val entries = all.filterNot { it.w.group == "rebar_cut" && (it.d + "|" + it.e.id) in solo }
        // «گروه» (PC 1.9.35): same number that day = cut together, shared only among them; no number = the day's main crew
        val crewNo = entries.filter { it.crew > 0 }.groupBy { it.d + "|" + it.e.id }.mapValues { (_, v) -> v.maxOf { it.crew } }
        val crewKey = { x: Entry -> x.d + "|" + (crewNo[x.d + "|" + x.e.id] ?: 0L) }
        val totKeys = ArrayList<Pair<String, Item>>()
        val tot = HashMap<Pair<String, Long>, Double>()
        val own = HashMap<Triple<String, Long, Long>, Entry>()
        val crew = HashMap<String, MutableList<Emp>>()
        for (x in entries) {
            if (x.w.group != "rebar_cut") { x.payQty = x.qty ?: 0.0; out += x; continue }
            val ck = crewKey(x)
            val k = ck to x.w.id
            if (k !in tot) { tot[k] = 0.0; totKeys += ck to x.w }
            tot[k] = tot[k]!! + (x.qty ?: 0.0)
            own[Triple(x.d, x.w.id, x.e.id)] = x
            val c = crew.getOrPut(ck) { ArrayList() }
            if (c.none { it.id == x.e.id }) c += x.e
        }
        for ((ck, w) in totKeys) {
            val t = tot[ck to w.id]!!
            val c = crew[ck]!!
            val d = ck.substringBefore('|')
            val g = ck.substringAfter('|').toLong()
            for (e in c) {
                val o = own[Triple(d, w.id, e.id)]
                out += Entry(w, e, d, if (o != null) o.qty else 0.0, o?.notes, payQty = t / c.size, crew = g)
            }
        }
        return out.sortedWith(compareBy<Entry> { it.d }.thenBy { it.e.last ?: "" })
    }

    fun personnelSheets(db: SQLiteDatabase, start: String, end: String): Map<String, List<MRow>> {
        val tab = prices(db)
        val items = items(db).values.filter { it.perPerson }.associateBy { it.id }
        val hasCrew = db.rows("PRAGMA table_info(piecework_entry)").any { it["name"] == "crew" }  // a copy from a PC before 1.9.35 has no «گروه»
        val entries = db.rows("""SELECT p.work_item_id, p.work_date, p.quantity, p.notes, p.solo, ${if (hasCrew) "p.crew" else "NULL AS crew"}, e.id, e.first_name, e.last_name, e.national_id
                FROM piecework_entry p JOIN employee e ON e.id = p.employee_id WHERE p.work_date BETWEEN ? AND ? ORDER BY p.work_date, e.last_name""", start, end)
            .mapNotNull { p ->
                val w = items[l(p["work_item_id"])] ?: return@mapNotNull null
                Entry(w, Emp(l(p["id"]), p["first_name"] as String?, p["last_name"] as String?, p["national_id"] as String?), p["work_date"] as String,
                    p["quantity"]?.num(), p["notes"] as String?, solo = truthy(p["solo"]), crew = l(p["crew"]))
            }
        val rows = LinkedHashMap<Triple<String, Long, String>, MRow>()
        val kol = LinkedHashMap<Long, MRow>()
        for (x in shareCut(entries)) {
            val r = rows.getOrPut(Triple(x.w.group, x.e.id, x.d)) {
                mutableMapOf("name" to x.e.name, "national_id" to x.e.nid, "date" to x.d, "employee_id" to x.e.id, "total" to 0L, "notes" to null)
            }
            val money = value(tab, x.w, x.d, x.payQty) ?: 0L
            if (x.qty != null && x.qty != 0.0) r["q_" + x.w.code] = (r["q_" + x.w.code]?.num() ?: 0.0) + x.qty
            r["m_" + x.w.code] = l(r["m_" + x.w.code]) + money
            r["total"] = l(r["total"]) + money
            if (r["notes"] == null) r["notes"] = x.notes
            if (x.solo) r["solo"] = 1L
            if (x.crew > 0) r["crew"] = x.crew
            val kr = kol.getOrPut(x.e.id) {
                mutableMapOf<String, Any?>("name" to x.e.name, "national_id" to x.e.nid, "total" to 0L).also { m -> PERSON_SHEETS.forEach { m[it.second] = 0L } }
            }
            kr[x.w.group] = l(kr[x.w.group]) + money
            kr["q_" + x.w.group] = (kr["q_" + x.w.group]?.num() ?: 0.0) + (x.qty ?: 0.0)
            kr["total"] = l(kr["total"]) + money
        }
        // «با هم کار کرد با»: the others in his برش group that day, by name (no group numbers on screen)
        val cut = rows.filterKeys { it.first == "rebar_cut" }.values
        cut.filter { it["crew"] != null }.forEach { r -> r["mates"] = cut.filter { it !== r && it["crew"] == r["crew"] && it["date"] == r["date"] }.joinToString("، ") { it["name"] as String } }
        val sheets = LinkedHashMap<String, List<MRow>>()
        PERSON_SHEETS.forEach { (t, g) -> sheets[t] = rows.filterKeys { it.first == g }.values.toList() }
        sheets["کل"] = kol.values.sortedBy { -l(it["total"]) }
        return sheets
    }

    fun sheetItems(db: SQLiteDatabase, group: String) = items(db).values.filter { it.perPerson && it.group == group }.sortedBy { it.sort }

    // ---------------------------------------------------------------- contractors
    fun kindItems(db: SQLiteDatabase, k: String) = items(db).values.filter { it.group == k && it.active }.sortedBy { it.sort }

    fun contractorSheet(db: SQLiteDatabase, start: String, end: String, k: String): List<MRow> {
        val tab = prices(db)
        val byId = kindItems(db, k).associateBy { it.id }
        val price = servicePrice(db)
        val lines = db.rows("SELECT l.report_id, l.work_item_id, l.quantity FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id WHERE r.report_date BETWEEN ? AND ? ORDER BY l.id", start, end)
            .groupBy { l(it["report_id"]) }
        return db.rows("SELECT id, report_date, contractor_id, headcount, transport_count, notes FROM daily_report WHERE report_date BETWEEN ? AND ? AND contractor_id IN (${inList(kindIds(db, k))}) ORDER BY report_date", start, end)
            .map { rep ->
                val d = rep["report_date"] as String
                val r: MRow = mutableMapOf("id" to rep["id"], "date" to d, "headcount" to rep["headcount"], "transport" to rep["transport_count"], "notes" to rep["notes"], "total" to 0L)
                for (ln in lines[l(rep["id"])].orEmpty()) {
                    val w = byId[l(ln["work_item_id"])] ?: continue
                    r["q_" + w.code] = ln["quantity"]
                    val m = value(tab, w, d, ln["quantity"].num())
                    r["m_" + w.code] = m
                    r["total"] = l(r["total"]) + (m ?: 0L)
                }
                if (k == "basket") {
                    val sc = l(rep["transport_count"]) * price
                    r["service_cost"] = if (sc == 0L) null else sc
                    r["total"] = l(r["total"]) + sc
                }
                r
            }
    }

    fun contractorPay(db: SQLiteDatabase, start: String, end: String, k: String): List<MRow> {
        val tab = prices(db)
        val items = items(db)
        val cids = inList(kindIds(db, k))
        data class Key(val sort: Long, val id: Long, val unit: Long, val basis: String?)
        val acc = LinkedHashMap<Key, MRow>()
        for (ln in db.rows("""SELECT l.quantity, r.report_date, l.work_item_id FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id
                JOIN work_item w ON w.id = l.work_item_id WHERE r.report_date BETWEEN ? AND ? AND r.contractor_id IN ($cids) AND w."group" = ? ORDER BY l.id""", start, end, k)) {
            if (!truthy(ln["quantity"])) continue
            val w = items[l(ln["work_item_id"])]!!
            val h = hit(tab, w.id, ln["report_date"] as String)
            val r = acc.getOrPut(Key(w.sort, w.id, h?.unit ?: 0, h?.basis)) {
                val len = length(w.code, h?.basis)
                mutableMapOf("item" to w.title, "quantity" to 0.0, "meters" to null, "unit_price" to h?.unit, "_len" to len,
                    "piece_price" to h?.let { it.unit * len },
                    "basis" to when (h?.basis) { "per_meter" -> "هر متر"; "per_piece" -> "هر عدد"; else -> "قیمت ثبت نشده" }, "amount" to null)
            }
            r["quantity"] = r["quantity"].num() + ln["quantity"].num()
        }
        val rows = acc.entries.sortedWith(compareBy<Map.Entry<Key, MRow>> { it.key.sort }.thenBy { it.key.id }.thenBy { it.key.unit }).map { (_, r) ->
            val n = r.remove("_len") as Int
            if (r["basis"] == "هر متر") r["meters"] = r["quantity"].num() * n
            if (r["unit_price"] != null) r["amount"] = round(r["quantity"].num() * n * l(r["unit_price"]))
            r
        }.toMutableList()
        val services = l(db.scalar("SELECT SUM(transport_count) FROM daily_report WHERE report_date BETWEEN ? AND ? AND contractor_id IN ($cids)", start, end))
        if (k == "basket" && services != 0L) {
            val price = servicePrice(db)
            rows += mutableMapOf("item" to "سرویس ایاب‌وذهاب", "quantity" to services, "unit_price" to price, "basis" to "هر سرویس", "amount" to services * price)
        }
        return rows
    }

    /** Months 1..upto of the Jalali year that have reports: (month numbers, rows with m0.., total). */
    fun contractorSummary(db: SQLiteDatabase, k: String, year: Int, upto: Int): Pair<List<Int>, List<MRow>> {
        val months = ArrayList<Int>(); val sheets = ArrayList<List<MRow>>()
        for (m in 1..upto) { val (a, b) = range(year, m); val rs = contractorSheet(db, a, b, k); if (rs.isNotEmpty()) { months += m; sheets += rs } }
        if (months.isEmpty()) return months to emptyList()
        val main = kindItems(db, k)
        fun row(label: String, f: (List<MRow>) -> Double): MRow {
            val r: MRow = mutableMapOf("label" to label)
            var tot = 0.0
            sheets.forEachIndexed { i, s -> val v = f(s); r["m$i"] = v; tot += v }
            r["total"] = tot
            return r
        }
        fun q(r: MRow, key: String) = r[key]?.num() ?: 0.0
        val out = ArrayList<MRow>()
        main.forEach { w -> val p = w.code.split('_'); out += row("پارت ${p[1][1]} – ${p[2]} متری") { rs -> rs.sumOf { q(it, "q_" + w.code) } } }
        out += row("متراژ کل (متر)") { rs -> rs.sumOf { r -> main.sumOf { q(r, "q_" + it.code) * length(it.code, "per_meter") } } }
        out += row("نفر روز") { rs -> rs.sumOf { it["headcount"].num() } }
        if (k == "basket") out += row("تعداد سرویس") { rs -> rs.sumOf { it["transport"].num() } }
        main.map { it.code.substringAfterLast('_') }.distinct().sorted().forEach { len ->
            val codes = main.filter { it.code.endsWith("_$len") }.map { it.code }
            out += row("مبلغ $len متری") { rs -> rs.sumOf { r -> codes.sumOf { q(r, "m_$it") } } }
        }
        if (k == "basket") out += row("هزینه سرویس") { rs -> rs.sumOf { it["service_cost"].num() } }
        out += row("جمع کل (ریال)") { rs -> rs.sumOf { it["total"].num() } }
        return months to out
    }

    // ---------------------------------------------------------------- payroll (AppMonths / ComputePayroll / EnsurePayroll), written into the phone copy
    private fun appMonths(db: SQLiteDatabase, until0: Pair<Int, Int>): List<Pair<Int, Int>> {
        val t = todayYM()
        val until = if (k(t.first, t.second) < k(until0.first, until0.second)) t else until0
        val last = db.rows("SELECT year, month FROM payroll_record WHERE source = 'import' ORDER BY year DESC, month DESC LIMIT 1").firstOrNull()
        val lm = if (last != null) l(last["year"]).toInt() to l(last["month"]).toInt() else {
            val first = db.scalar("SELECT MIN(work_date) FROM attendance") as String? ?: return emptyList()
            ym(first).let { prev(it.first, it.second) }
        }
        val out = ArrayList<Pair<Int, Int>>()
        var x = next(lm.first, lm.second)
        while (k(x.first, x.second) <= k(until.first, until.second)) { out += x; x = next(x.first, x.second) }
        return out
    }

    private fun computePayroll(db: SQLiteDatabase, year: Int, month: Int) {
        val (a, b) = range(year, month)
        if (l(db.scalar("SELECT COUNT(*) FROM payroll_record WHERE year=? AND month=? AND source='import'", year, month)) > 0) return
        val kol = personnelSheets(db, a, b)["کل"]!!.associate { it["national_id"] as String? to l(it["total"]) }
        val mah = db.scalar("SELECT id FROM contractor WHERE workshop_label = 'محمودیان'")
        val present = db.rows("""SELECT employee_id, COUNT(*) AS n FROM (SELECT employee_id, work_date FROM attendance WHERE work_date BETWEEN ? AND ? AND status='present'
                UNION SELECT employee_id, work_date FROM piecework_entry WHERE work_date BETWEEN ? AND ? AND day_wage = 1) GROUP BY employee_id""", a, b, a, b)
            .associate { l(it["employee_id"]) to l(it["n"]) }
        // same as PC Money.ComputePayroll: تولید پرسنل days in the month minus «روز مزد» days
        val pdays = db.rows("""SELECT p.employee_id, COUNT(DISTINCT p.work_date) AS n FROM piecework_entry p WHERE p.work_date BETWEEN ? AND ?
                AND NOT EXISTS (SELECT 1 FROM piecework_entry q WHERE q.employee_id = p.employee_id AND q.work_date = p.work_date AND q.day_wage = 1)
                GROUP BY p.employee_id""", a, b).associate { l(it["employee_id"]) to l(it["n"]) }
        val have = db.rows("SELECT * FROM payroll_record WHERE year=? AND month=?", year, month).associateBy { l(it["employee_id"]) }
        val ids = present.keys + pdays.keys + have.keys
        val now = java.time.LocalDateTime.now().format(java.time.format.DateTimeFormatter.ofPattern("yyyy-MM-dd HH:mm:ss")) + ".000000"
        val emps = if (mah == null) db.rows("SELECT id, national_id FROM employee WHERE contractor_id IS NULL ORDER BY id")
                   else db.rows("SELECT id, national_id FROM employee WHERE contractor_id = ? ORDER BY id", mah)
        for (e in emps) {
            val eid = l(e["id"]); if (eid !in ids) continue
            val nid = e["national_id"] as String?
            val old = have[eid]
            val wage = db.rows("""SELECT daily_wage FROM wage_rate WHERE employee_id = ? AND effective_from <= ? AND (effective_to IS NULL OR effective_to >= ?)
                    ORDER BY effective_from DESC""", eid, b, a).firstOrNull()?.get("daily_wage")
            val att = (present[eid] ?: 0L).toDouble()
            val cdays = if (old?.get("notes") == MANUAL_CDAYS) old["contract_days"].num() else (pdays[eid] ?: 0L).toDouble()
            val piece = kol[nid] ?: 0L
            val hours = maxOf(0.0, att - cdays) * 10 - old?.get("hourly_deduction_h").num() + old?.get("incentive_ot_h").num() + old?.get("hourly_ot_h").num()
            val pay: Long? = FIXED_PAY[nid] ?: if (truthy(wage)) round(hours * l(wage) / 10) + piece else null
            if (old == null) db.execSQL("""INSERT INTO payroll_record(employee_id, year, month, daily_wage, contract_days, attendance_days, final_hours, piecework_amount, final_pay, source, created_at, updated_at)
                    VALUES(?,?,?,?,?,?,?,?,?,'app',?,?)""", arrayOf(eid, year, month, wage, cdays, att, hours, piece, pay, now, now))
            else db.execSQL("UPDATE payroll_record SET daily_wage=?, contract_days=?, attendance_days=?, final_hours=?, piecework_amount=?, final_pay=? WHERE id=?",
                arrayOf(wage, cdays, att, hours, piece, pay, old["id"]))
        }
    }

    /** The desktop writes payroll rows only when a money page is opened; do the same on the downloaded copy so every month is current. */
    fun ensurePayroll(db: SQLiteDatabase) {
        db.beginTransaction()
        try { appMonths(db, todayYM()).forEach { computePayroll(db, it.first, it.second) }; db.setTransactionSuccessful() } finally { db.endTransaction() }
    }

    // ---------------------------------------------------------------- payroll month / carried debt / advances
    fun advanceTotals(db: SQLiteDatabase, start: String, end: String) =
        db.rows("SELECT employee_id, SUM(amount) AS s FROM advance WHERE paid_on BETWEEN ? AND ? AND deducted_on IS NULL GROUP BY employee_id", start, end)
            .associate { l(it["employee_id"]) to l(it["s"]) }

    fun carriedDebt(db: SQLiteDatabase, year: Int, month: Int): Map<Long, Long> {
        val start = range(year, month).first
        val per = HashMap<Pair<Long, Int>, LongArray>()
        db.rows("SELECT employee_id, year, month, final_pay, advance FROM payroll_record WHERE year*100+month < ?", k(year, month)).forEach {
            per[l(it["employee_id"]) to k(l(it["year"]).toInt(), l(it["month"]).toInt())] = longArrayOf(l(it["final_pay"]), l(it["advance"]))
        }
        val adv = HashMap<Pair<Long, Int>, Long>()
        db.rows("SELECT employee_id, paid_on, amount, deducted_on FROM advance WHERE paid_on < ?", start).forEach {
            if (it["deducted_on"] != null) return@forEach
            val j = ym(it["paid_on"] as String)
            val key = l(it["employee_id"]) to k(j.first, j.second)
            adv[key] = (adv[key] ?: 0L) + l(it["amount"])
        }
        val debt = HashMap<Long, Long>()
        (per.keys + adv.keys).sortedBy { it.second }.forEach { key ->
            val po = per[key] ?: longArrayOf(0, 0)
            val a = adv[key]?.takeIf { it != 0L } ?: po[1]
            val net = po[0] - a - (debt[key.first] ?: 0L)
            debt[key.first] = if (net < 0) -net else 0
        }
        return debt.filterValues { it != 0L }
    }

    fun payrollMonth(db: SQLiteDatabase, year: Int, month: Int): List<MRow> {
        val (a, b) = range(year, month)
        val adv = advanceTotals(db, a, b)
        val debt = carriedDebt(db, year, month)
        return db.rows("""SELECT p.*, e.id AS eid, e.first_name, e.last_name, e.national_id, e.job_title FROM payroll_record p
                JOIN employee e ON e.id = p.employee_id WHERE p.year=? AND p.month=? AND $NO_MONEY ORDER BY e.last_name""", year, month).map { p ->
            val eid = l(p["eid"])
            val av = adv[eid]?.takeIf { it != 0L } ?: l(p["advance"])
            val d = debt[eid] ?: 0L
            p.toMutableMap().apply {
                put("name", "${p["first_name"] ?: ""} ${p["last_name"] ?: ""}".trim()); put("job", p["job_title"])
                put("wage_days", p["attendance_days"]?.let { it.num() - p["contract_days"].num() })
                put("advance", av); put("debt", d); put("net_pay", l(p["final_pay"]) - av - d)
            }
        }
    }

    fun payrollMonths(db: SQLiteDatabase) = db.rows("SELECT DISTINCT year, month FROM payroll_record ORDER BY year DESC, month DESC").map { l(it["year"]).toInt() to l(it["month"]).toInt() }

    private fun payrollKeys(db: SQLiteDatabase) = db.rows("SELECT employee_id, year, month FROM payroll_record").map { "${l(it["employee_id"])}/${l(it["year"])}/${l(it["month"])}" }.toSet()
    private fun advanceStatus(a: Rec, paid: Set<String>): Pair<Boolean, String> {
        val j = ym(a["paid_on"] as String)
        return when {
            a["deducted_on"] != null -> true to "کسر شد (تیک)"
            "${l(a["employee_id"])}/${j.first}/${j.second}" in paid -> true to "کسر از حقوق ${j.first}/${"%02d".format(j.second)}".fa()
            else -> false to "باز – کسر نشده"
        }
    }

    fun listAdvances(db: SQLiteDatabase, start: String, end: String): List<MRow> {
        val paid = payrollKeys(db)
        val files = receiptCounts(db, "advance")
        return db.rows("""SELECT a.*, e.first_name, e.last_name, e.national_id, e.job_title FROM advance a JOIN employee e ON e.id = a.employee_id
                WHERE a.paid_on BETWEEN ? AND ? AND $NO_MONEY ORDER BY a.paid_on DESC""", start, end).map { a ->
            mutableMapOf("date" to a["paid_on"], "name" to "${a["first_name"] ?: ""} ${a["last_name"] ?: ""}".trim(), "national_id" to a["national_id"],
                "job" to a["job_title"], "amount" to a["amount"], "status" to advanceStatus(a, paid).second, "account" to a["account"],
                "receipt" to a["receipt"], "receipts" to (files[l(a["id"])] ?: 0L), "notes" to a["notes"])
        }
    }

    fun advanceBalances(db: SQLiteDatabase): List<MRow> {
        val t = todayYM()
        val owed = carriedDebt(db, next(t.first, t.second).first, next(t.first, t.second).second)
        val paid = payrollKeys(db)
        val per = LinkedHashMap<Long, MRow>()
        db.rows("SELECT a.*, e.first_name, e.last_name, e.national_id, e.job_title FROM advance a JOIN employee e ON e.id = a.employee_id WHERE $NO_MONEY ORDER BY a.paid_on").forEach { a ->
            val eid = l(a["employee_id"])
            val r = per.getOrPut(eid) {
                mutableMapOf("name" to "${a["first_name"] ?: ""} ${a["last_name"] ?: ""}".trim(), "national_id" to a["national_id"], "job" to a["job_title"],
                    "open_count" to 0L, "open_amount" to 0L, "total" to 0L, "last" to null, "owed" to (owed[eid] ?: 0L))
            }
            r["total"] = l(r["total"]) + l(a["amount"]); r["last"] = a["paid_on"]
            if (!advanceStatus(a, paid).first) { r["open_count"] = l(r["open_count"]) + 1; r["open_amount"] = l(r["open_amount"]) + l(a["amount"]) }
        }
        return per.values.sortedWith(compareBy<MRow> { -l(it["owed"]) }.thenBy { -l(it["open_amount"]) }.thenBy { it["name"] as String })
    }

    fun receiptCounts(db: SQLiteDatabase, owner: String) =
        db.rows("SELECT owner_id, COUNT(*) AS n FROM receipt WHERE owner = ? GROUP BY owner_id", owner).associate { l(it["owner_id"]) to l(it["n"]) }

    fun latestMonth(db: SQLiteDatabase): Pair<Int, Int> {
        val best = listOf("SELECT MAX(report_date) FROM daily_report WHERE report_date <= ?", "SELECT MAX(work_date) FROM attendance WHERE work_date <= ?",
            "SELECT MAX(work_date) FROM piecework_entry WHERE work_date <= ?").mapNotNull { db.scalar(it, today) as String? }.maxOrNull()
        return if (best == null) todayYM() else ym(best)
    }

    fun latestAdvanceMonth(db: SQLiteDatabase) = (db.scalar("SELECT MAX(paid_on) FROM advance WHERE paid_on <= ?", today) as String?)?.let { ym(it) } ?: todayYM()

    /** PayDay(from..to): months titles and rows. */
    fun payDay(db: SQLiteDatabase, from: Pair<Int, Int>, to: Pair<Int, Int>): Pair<List<Pair<Int, Int>>, List<MRow>> {
        val months = ArrayList<Pair<Int, Int>>()
        var x = from
        while (k(x.first, x.second) <= k(to.first, to.second)) { months += x; x = next(x.first, x.second) }
        if (months.isEmpty()) return months to emptyList()
        val debt = carriedDebt(db, from.first, from.second)
        val adv = advanceTotals(db, range(from.first, from.second).first, range(to.first, to.second).second)
        val rows = LinkedHashMap<Long, MRow>()
        db.rows("""SELECT p.year, p.month, p.final_pay, p.daily_wage, e.id, e.first_name, e.last_name, e.national_id, e.card_no, e.iban
                FROM payroll_record p JOIN employee e ON e.id = p.employee_id WHERE p.year*100+p.month BETWEEN ? AND ? AND $NO_MONEY ORDER BY p.id""",
            k(from.first, from.second), k(to.first, to.second)).forEach { p ->
            val r = rows.getOrPut(l(p["id"])) {
                mutableMapOf("name" to "${p["first_name"] ?: ""} ${p["last_name"] ?: ""}".trim(), "national_id" to p["national_id"], "card_no" to p["card_no"], "iban" to p["iban"])
            }
            r["m" + months.indexOf(l(p["year"]).toInt() to l(p["month"]).toInt())] = p["final_pay"]
            r["daily_wage"] = p["daily_wage"]
        }
        rows.forEach { (eid, r) ->
            val earned = months.indices.sumOf { l(r["m$it"]) }
            val a = adv[eid] ?: 0L; val d = debt[eid] ?: 0L
            val net = earned - a - d
            r["advance"] = a; r["debt"] = d; r["pay"] = maxOf(net, 0); r["owed"] = maxOf(-net, 0)
        }
        return months to rows.values.sortedWith(compareBy<MRow> { -l(it["pay"]) }.thenBy { l(it["owed"]) }.thenBy { it["name"] as String })
    }
}
