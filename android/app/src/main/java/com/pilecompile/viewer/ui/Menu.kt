package com.pilecompile.viewer.ui

import android.database.sqlite.SQLiteDatabase
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import com.pilecompile.viewer.data.*
import com.pilecompile.viewer.data.Money.range
import org.json.JSONObject
import java.time.LocalDate
import java.time.temporal.ChronoUnit

/** Every data page of the desktop menu, same sections and order. Entry-only pages (forms, importer, cleanup, backup) are left out. */
object Menu {
    val sections: List<Pair<String, List<Page>>> = listOf(
        "" to listOf(
            Page("dashboard", "داشبورد", Icons.Default.Dashboard, screen = { DashboardScreen(it) }),
            Page("project", "کنترل پروژه", Icons.Default.Insights, DateMode.DAY, initial = { Period.day(LocalDate.now().minusDays(1)) }, load = ::project),
        ),
        "تولید و نیرو" to listOf(
            Page("attendance", "حضور و غیاب", Icons.Default.EventAvailable, screen = { AttendanceScreen(it) }),
            Page("dailyform", "فرم آمار روزانه", Icons.Default.Assignment, DateMode.DAY, load = ::dailyForm),
            Page("piecework", "تولید پرسنل", Icons.Default.Construction, DateMode.MONTH, start = ::latest, load = ::piecework),
            Page("production", "تولید پیمانکاری", Icons.Default.Factory, DateMode.MONTH, start = ::latest, load = ::production),
            Page("search", "جستجوی نفر", Icons.Default.PersonSearch, screen = { PersonScreen(it) }),
            Page("employees", "پرسنل", Icons.Default.Groups, sub = "بانک اطلاعات پرسنل؛ کد ملی کلید هر نفر است", load = ::employees),
            Page("contractors", "پیمانکاران", Icons.Default.Engineering, load = ::contractors),
        ),
        "مالی" to listOf(
            Page("advances", "مساعده", Icons.Default.Payments, DateMode.MONTH, "پیش‌پرداخت حقوق؛ از حقوق همان ماه کسر می‌شود",
                start = { Money.latestAdvanceMonth(it).let { m -> Period.month(m.first, m.second) } }, load = ::advances),
            Page("payments", "پرداخت‌ها", Icons.Default.AccountBalanceWallet, DateMode.RANGE, initial = { Period.ALL }, load = ::payments),
            Page("finance", "هزینه و درآمد", Icons.Default.ReceiptLong, DateMode.MONTH, start = ::latest, load = ::finance),
            Page("statements", "صورت وضعیت", Icons.Default.Description, load = ::statements),
            Page("payroll", "کارکرد و حقوق", Icons.Default.RequestQuote, DateMode.MONTH, "همه پول‌ها اینجاست: حقوق پرسنل، کارکرد پیمانکاران، مبلغ تولید پرسنل",
                start = ::newestPayroll, load = ::payroll),
            Page("payday", "روز پرداخت", Icons.Default.Savings, DateMode.RANGE,
                "پرسنل محمودیان · پرداخت = جمع حقوق نهایی ماه‌ها − مساعده‌های همان ماه‌ها − بدهی قبلی · منفی یعنی بدهی به ما", start = ::newestPayroll, load = ::payday),
            Page("prices", "قیمت‌ها", Icons.Default.Sell, DateMode.DAY, "قیمت هر کار برای هر بازه؛ تولید هر روز با قیمت همان روز حساب می‌شود", load = ::prices),
        ),
        "اموال" to listOf(
            Page("exits", "خروج موقت", Icons.Default.Output, DateMode.RANGE, initial = { Period.ALL }, load = ::exits),
            Page("assets", "فهرست اموال", Icons.Default.Inventory2, load = ::assets),
        ),
        "گیت پاس" to listOf(
            Page("gatepass", "لیست اصلی", Icons.Default.Badge, load = { db, _ -> gatepass(db, "staff") }),
            Page("gporder", "سفارش گیت پاس", Icons.Default.PostAdd, load = ::gpOrders),
            Page("gpguests", "مهمان", Icons.Default.PersonAdd, load = { db, _ -> gatepass(db, "guest") }),
            Page("gpmedical", "طب کار", Icons.Default.MedicalServices, load = { db, _ -> gpDocs(db, true) }),
            Page("gpclass", "کلاس ایمنی", Icons.Default.HealthAndSafety, load = { db, _ -> gpDocs(db, false) }),
        ),
        "نامه و ورودی" to listOf(
            Page("letters", "نامه‌ها", Icons.Default.Mail, load = ::letters),
            Page("insurance", "بیمه پیمانکاران", Icons.Default.Shield, DateMode.RANGE,
                initial = { Jalali.of(LocalDate.now()).let { Money.prev(it.y, it.m) }.let { Period.month(it.first, it.second) } }, load = ::insurance),
            Page("inbound", "ورود کالا به سایت", Icons.Default.LocalShipping, load = ::inbound),
        ),
        "گزارشات" to listOf(
            Page("repmandays", "نفر روز و تولید کلی", Icons.Default.BarChart, load = ::manDays),
        ),
        "داده و سیستم" to listOf(
            Page("audit", "تاریخچه تغییرات", Icons.Default.History, sub = "هر افزودن، ویرایش، ورود اطلاعات و بازیابی ثبت می‌شود", load = ::audit),
            Page("about", "درباره", Icons.Default.Info, screen = { AboutScreen(it) }),
        ),
    )
    val home get() = sections[0].second[0]
    fun find(id: String) = sections.flatMap { it.second }.firstOrNull { it.id == id } ?: home
}

// ---------------------------------------------------------------- helpers
private fun c(k: String, t: String, kind: Kind = Kind.TEXT, total: Boolean = false) = Col(k, t, kind, total)
private fun m(k: String, t: String, total: Boolean = true) = Col(k, t, Kind.MONEY, total)
private fun n(k: String, t: String, total: Boolean = true) = Col(k, t, Kind.NUM, total)
private fun d(k: String, t: String = "تاریخ") = Col(k, t, Kind.DATE)
private fun one(cols: List<Col>, rows: List<Rec>, kpis: List<Pair<String, String>> = emptyList(), note: String? = null) = PageData(kpis, listOf("" to Table(cols, rows)), note)
private fun Any?.rial() = num().fa() + " ریال"
private fun ym(p: Period) = if (p.jm != 0) p.jy to p.jm else Money.ym(p.s)
private fun name(r: Rec) = "${r["first_name"] ?: ""} ${r["last_name"] ?: ""}".trim()
private fun latest(db: SQLiteDatabase) = Money.latestMonth(db).let { Period.month(it.first, it.second) }
private fun newestPayroll(db: SQLiteDatabase) = Money.payrollMonths(db).firstOrNull()?.let { Period.month(it.first, it.second) } ?: Period.thisMonth()
private fun setting(db: SQLiteDatabase, key: String) = (db.scalar("SELECT value FROM app_setting WHERE key = ?", key) as String?)?.trim('"')
private fun json(s: Any?): JSONObject? = try { (s as String?)?.let(::JSONObject) } catch (_: Exception) { null }

private val GROUPS = mapOf("basket" to "سبد بافی (خوشرو)", "concrete" to "بتن ریزی (دورقی)", "rebar_cut" to "برش میلگرد", "stirrup" to "خاموت",
    "box_weld" to "فول جوش باکس", "box_assembly" to "مونتاژ باکس")

private fun shortTitle(w: Money.Item): String {
    val p = w.code.split('_')
    if (w.group == "basket" || w.group == "concrete") return "پارت${p[1][1]} ${p[2]}".fa()
    return mapOf("tip" to "نوک", "mid" to "میانی", "hammer" to "چکش‌خور")[p.last()]
        ?: w.title.replace("برش ", "").replace("مونتاژ باکس ", "").replace("فول جوش باکس ", "")
}

// ---------------------------------------------------------------- کنترل پروژه (Entry.DayReport)
private val WORK = listOf("basket_p1_12", "basket_p1_15", "basket_p2_12", "basket_p2_15", "pour_p1_12", "pour_p1_15", "pour_p2_12", "pour_p2_15")
private val STAFF = listOf("جوشکار" to listOf("جوشکار"), "خاموت زن" to listOf("خاموت"), "فورمن" to listOf("فورمن"), "بویلر من" to listOf("بویلر"),
    "برش کار" to listOf("برش"), "اداری و مالی" to listOf("اداری", "مالی", "منشی"), "مدیریت" to listOf("مدیریت", "سرپرست"), "ایمنی" to listOf("ایمنی", "ايمني"))

private fun project(db: SQLiteDatabase, p: Period): PageData {
    val day = p.s
    val inCodes = WORK.joinToString(",") { "'$it'" }
    fun qty(op: String) = db.rows("""SELECT w.code, SUM(l.quantity) AS q FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id
            JOIN work_item w ON w.id = l.work_item_id WHERE r.report_date $op ? AND w.code IN ($inCodes) GROUP BY w.code""", day).associate { it["code"] as String to it["q"].num() }
    val before = qty("<"); val today = qty("=")
    val tot = WORK.map { (before[it] ?: 0.0) + (today[it] ?: 0.0) }
    val work = WORK.mapIndexed { i, code ->
        val s = code.split('_')
        mapOf("label" to (if (s[0] == "basket") "بافت کیج" else "بتن ریزی") + " پارت ${s[1][1]} - ${s[2]} متری", "before" to (before[code] ?: 0.0),
            "today" to (today[code] ?: 0.0), "total" to tot[i], "unit" to "عدد", "stock" to if (i < 4) tot[i] - tot[i + 4] else null)
    }
    fun heads(kind: String) = db.scalar("SELECT SUM(headcount) FROM daily_report WHERE report_date = ? AND contractor_id IN (${Money.kindIds(db, kind).joinToString(",").ifEmpty { "NULL" }})", day).num()
    val excluded = (Money.kindIds(db, "basket") + Money.kindIds(db, "concrete")).joinToString(",").ifEmpty { "NULL" }
    val emps = db.rows("SELECT id, job_title FROM employee WHERE active = 1 AND (contractor_id IS NULL OR contractor_id NOT IN ($excluded))")
    val present = db.rows("SELECT employee_id FROM attendance WHERE work_date = ? AND status = 'present'", day).map { it["employee_id"] }.toSet()
    val staff = listOf(mapOf("role" to "آرماتور بند", "total" to heads("basket"), "present" to heads("basket")),
        mapOf("role" to "قالب بند و بتن ریز", "total" to heads("concrete"), "present" to heads("concrete"))) +
        STAFF.map { (role, keys) ->
            val who = emps.filter { e -> keys.any { (e["job_title"] as String? ?: "").contains(it) } }
            mapOf("role" to role, "total" to who.size, "present" to who.count { it["id"] in present })
        }
    val saved = HashMap<String, Double>()
    db.rows("SELECT machines FROM project_day WHERE day <= ? ORDER BY day", day).forEach { r -> json(r["machines"])?.let { o -> o.keys().forEach { saved[it] = o.optDouble(it) } } }
    val machines = db.rows("SELECT * FROM machine WHERE active = 1 ORDER BY sort, id").map { mc ->
        val active = saved[mc["id"].toString()] ?: mc["default_active"].num()
        mapOf("name" to mc["name"], "active" to active, "ready" to if (mc["kind"] == "equipment") maxOf(mc["total"].num() - active, 0.0) else null, "unit" to mc["unit"])
    }
    val target = setting(db, "plan_daily_target")?.toDoubleOrNull() ?: 40.0
    val baseline = setting(db, "plan_baseline")?.toDoubleOrNull() ?: -576.0
    val baseDate = setting(db, "plan_baseline_date") ?: "2026-09-23"
    val days = db.rows("""SELECT r.report_date AS d, SUM(l.quantity) AS q FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id
            JOIN work_item w ON w.id = l.work_item_id WHERE w."group" = 'concrete' AND r.report_date BETWEEN ? AND ? GROUP BY r.report_date""", baseDate, day)
        .associate { it["d"] as String to it["q"].num() }
    val devToday = (days[day] ?: 0.0).let { if (it != 0.0) it - target else 0.0 }
    val devAll = baseline + days.values.filter { it != 0.0 }.sumOf { it - target }
    val poursBefore = (4..7).sumOf { before[WORK[it]] ?: 0.0 }; val poursToday = (4..7).sumOf { today[WORK[it]] ?: 0.0 }
    val problems = db.scalar("SELECT problems FROM project_day WHERE day = ?", day) as String?
    return PageData(
        kpis = listOf("تولید شمع تا دیروز" to poursBefore.fa(), "تولید شمع امروز" to poursToday.fa() + if (poursToday == 0.0) " (تعطیل)" else "",
            "مجموع" to (poursBefore + poursToday).fa(), "اختلاف امروز با برنامه" to devToday.fa(), "اختلاف کلی با برنامه" to devAll.fa(),
            "برنامه روزانه" to target.fa() + " شمع"),
        tabs = listOf(
            "کار های اجرایی" to Table(listOf(c("label", "کار"), n("before", "تا دیروز", false), n("today", "امروز", false), n("total", "مجموع", false), c("unit", "واحد"),
                n("stock", "کیج آماده بتن", false)), work),
            "نیروی انسانی" to Table(listOf(c("role", "سمت"), n("total", "تعداد کلی"), n("present", "حضور")), staff),
            "ماشین آلات" to Table(listOf(c("name", "نام"), n("active", "فعال", false), n("ready", "آماده به کار", false), c("unit", "واحد")), machines),
        ),
        note = problems?.takeIf { it.isNotBlank() }?.let { "موانع و مشکلات: " + Jalali.shamsiText(it) },
    )
}

// ---------------------------------------------------------------- تولید و نیرو
private fun dailyForm(db: SQLiteDatabase, p: Period): PageData {
    val main = db.scalar("SELECT id FROM contractor WHERE name = 'محمودیان'")
    val rows = db.rows("""SELECT e.first_name, e.last_name, e.national_id, e.job_title AS job, c.name AS contractor, e.contractor_id AS cid, a.lunch
            FROM attendance a JOIN employee e ON e.id = a.employee_id LEFT JOIN contractor c ON c.id = e.contractor_id
            WHERE a.work_date = ? AND a.status = 'present' ORDER BY c.id, e.last_name""", p.s).map { it + ("name" to name(it)) }
    val cols = listOf(c("name", "نام و نام خانوادگی"), c("national_id", "کد ملی"), c("job", "سمت"), c("contractor", "کارگاه"), c("lunch", "ناهار", Kind.BOOL))
    val empty = "برای این روز حضور و غیابی ثبت نشده است."
    return PageData(listOf("حاضر" to rows.size.fa() + " نفر"), listOf(
        "صفحه ۱ – محمودیان" to Table(cols, rows.filter { it["cid"] == main }, empty),
        "صفحه ۲ – سایر پیمانکاران" to Table(cols, rows.filter { it["cid"] != main }, empty)))
}

private fun piecework(db: SQLiteDatabase, p: Period): PageData {
    val sheets = Money.personnelSheets(db, p.s, p.e)
    val tabs = Money.PERSON_SHEETS.map { (title, group) ->
        val cols = listOf(c("name", "نام"), c("national_id", "کد ملی"), d("date")) + Money.sheetItems(db, group).map { n("q_" + it.code, shortTitle(it)) } +
            (if (group == "rebar_cut") listOf(n("crew", "گروه", total = false), c("solo", "تکی", Kind.BOOL)) else emptyList()) + c("notes", "توضیحات")
        title to Table(cols, sheets[title].orEmpty())
    } + ("کل" to Table(listOf(c("national_id", "کد ملی"), c("name", "نام"), n("q_rebar_cut", "برش"), n("q_stirrup", "خاموت"), n("q_box_weld", "فول جوش"),
        n("q_box_assembly", "مونتاژ")), sheets["کل"].orEmpty()))
    return PageData(tabs = tabs)
}

private fun production(db: SQLiteDatabase, p: Period): PageData {
    val days = generateSequence(p.start) { it.plusDays(1) }.takeWhile { it <= p.end }.map { it.toString() }.toList()
    val tabs = listOf("basket" to "سبد بافی – ${Money.kindName(db, "basket")}", "concrete" to "بتن ریزی – ${Money.kindName(db, "concrete")}").map { (kind, title) ->
        val byDay = Money.contractorSheet(db, p.s, p.e, kind).associateBy { it["date"] as String }
        val cols = listOf(d("date"), n("headcount", "تعداد نفر")) + (if (kind == "basket") listOf(n("transport", "تعداد سرویس")) else emptyList()) +
            Money.kindItems(db, kind).map { n("q_" + it.code, shortTitle(it)) } + c("notes", "توضیحات")
        title to Table(cols, days.map { byDay[it] ?: mapOf("date" to it) })
    }
    return PageData(tabs = tabs)
}

private fun employees(db: SQLiteDatabase, p: Period): PageData {
    val rows = db.rows("""SELECT e.national_id, e.first_name || ' ' || e.last_name AS name, e.father_name AS father, e.personnel_no, e.job_title AS job,
            c.name AS contractor, e.mobile, e.hire_date AS hire, e.card_no, e.iban, e.active FROM employee e LEFT JOIN contractor c ON c.id = e.contractor_id
            ORDER BY e.last_name, e.first_name""")
    val cols = listOf(c("national_id", "کد ملی"), c("name", "نام و نام خانوادگی"), c("father", "نام پدر"), c("personnel_no", "ش. پرسنلی"), c("job", "سمت"),
        c("contractor", "کارگاه"), c("mobile", "موبایل"), d("hire", "استخدام"), c("card_no", "شماره کارت"), c("iban", "شبا"))
    val active = rows.filter { it["active"] == 1L }
    return PageData(listOf("فعال" to active.size.fa() + " نفر", "غیرفعال / تسویه" to (rows.size - active.size).fa() + " نفر"),
        listOf("فعال" to Table(cols, active), "غیرفعال / تسویه" to Table(cols, rows.filter { it["active"] != 1L }), "همه" to Table(cols, rows)))
}

private fun contractors(db: SQLiteDatabase, p: Period) = one(
    listOf(c("name", "نام"), c("label", "عنوان کارگاه"), c("role", "نقش"), n("people", "پرسنل فعال"), c("active", "فعال", Kind.BOOL), c("notes", "توضیحات")),
    db.rows("""SELECT c.name, c.workshop_label AS label, c.role, c.active, c.notes,
            (SELECT COUNT(*) FROM employee e WHERE e.contractor_id = c.id AND e.active = 1) AS people FROM contractor c ORDER BY c.id"""))

// ---------------------------------------------------------------- مالی
private fun advances(db: SQLiteDatabase, p: Period): PageData {
    val list = Money.listAdvances(db, p.s, p.e)
    val bal = Money.advanceBalances(db)
    return PageData(
        kpis = listOf("جمع مساعده ماه" to list.sumOf { it["amount"].num() }.rial(), "تعداد نفرات" to list.map { it["national_id"] }.distinct().size.fa(),
            "تعداد پرداخت" to list.size.fa(), "بدهی همه به ما" to bal.sumOf { it["owed"].num() }.rial()),
        tabs = listOf(
            "مساعده‌های ماه" to Table(listOf(d("date"), c("national_id", "کد ملی"), c("name", "نام"), c("job", "سمت"), m("amount", "مبلغ (ریال)"), c("status", "وضعیت"),
                c("account", "حساب / کارت"), c("receipt", "رسید"), n("receipts", "فایل رسید", false), c("notes", "توضیحات")), list),
            "بدهی هر نفر" to Table(listOf(c("national_id", "کد ملی"), c("name", "نام"), c("job", "سمت"), m("owed", "بدهی به ما"), n("open_count", "تعداد مساعده باز"),
                m("open_amount", "مساعده کسرنشده"), m("total", "جمع همه مساعده‌ها"), d("last", "آخرین مساعده")), bal),
        ))
}

private val PAYEE = mapOf("personnel" to "پرسنل", "contractor" to "پیمانکار", "other" to "سایر")
private fun payments(db: SQLiteDatabase, p: Period): PageData {
    val files = Money.receiptCounts(db, "payment")
    val rows = db.rows("SELECT * FROM payment WHERE paid_on BETWEEN ? AND ? ORDER BY paid_on DESC, id DESC", p.s, p.e)
        .map { it + mapOf("kind" to (PAYEE[it["payee_kind"]] ?: it["payee_kind"]), "receipts" to (files[it["id"].num().toLong()] ?: 0L)) }
    return one(listOf(d("paid_on"), c("kind", "نوع"), c("payee", "گیرنده"), c("national_id", "کد ملی"), m("amount", "مبلغ (ریال)"), c("method", "روش"),
        c("account", "حساب"), c("ref_no", "شماره پیگیری"), c("purpose", "بابت"), c("notes", "توضیحات"), n("receipts", "رسید", false)), rows,
        listOf("جمع پرداخت‌ها" to rows.sumOf { it["amount"].num() }.rial(), "پرسنل" to rows.filter { it["payee_kind"] == "personnel" }.sumOf { it["amount"].num() }.rial(),
            "پیمانکار و سایر" to rows.filter { it["payee_kind"] != "personnel" }.sumOf { it["amount"].num() }.rial()))
}

private fun finance(db: SQLiteDatabase, p: Period): PageData {
    val ef = Money.receiptCounts(db, "expense"); val inf = Money.receiptCounts(db, "income")
    val exp = db.rows("""SELECT id, spent_on AS date, ledger, person, account, category, title, qty, unit, unit_price, amount, receipt_ref, notes
            FROM expense WHERE spent_on BETWEEN ? AND ? ORDER BY spent_on DESC, id DESC""", p.s, p.e)
        .map { it + mapOf("ledger_title" to when (it["ledger"]) { "card" -> "هزینه کارت"; "tax" -> "هزینه مالیاتی"; else -> it["ledger"] }, "receipts" to (ef[it["id"].num().toLong()] ?: 0L)) }
    val inc = db.rows("SELECT id, received_on AS date, kind, payer, amount, notes FROM income WHERE received_on BETWEEN ? AND ? ORDER BY received_on DESC, id DESC", p.s, p.e)
        .map { it + ("receipts" to (inf[it["id"].num().toLong()] ?: 0L)) }
    val byCat = db.rows("""SELECT coalesce(category, '—') AS category, sum(CASE WHEN spent_on BETWEEN ? AND ? THEN amount ELSE 0 END) AS month,
            sum(amount) AS total, count(*) AS n FROM expense GROUP BY coalesce(category, '—') ORDER BY total DESC""", p.s, p.e)
    val expAll = db.scalar("SELECT coalesce(sum(amount), 0) FROM expense").num(); val incAll = db.scalar("SELECT coalesce(sum(amount), 0) FROM income").num()
    return PageData(
        kpis = listOf("هزینه این ماه" to exp.sumOf { it["amount"].num() }.rial(), "درآمد این ماه" to inc.sumOf { it["amount"].num() }.rial(),
            "جمع همه هزینه‌ها" to expAll.rial(), "مانده" to (incAll - expAll).rial()),
        tabs = listOf(
            "هزینه‌ها" to Table(listOf(d("date"), c("ledger_title", "دفتر"), c("category", "نوع هزینه"), c("title", "بابت"), c("person", "نام"), c("account", "کارت / حساب"),
                n("qty", "تعداد", false), c("unit", "واحد"), m("unit_price", "فی", false), m("amount", "مبلغ (ریال)"), n("receipts", "رسید", false), c("notes", "توضیحات")), exp),
            "درآمد (ورودی)" to Table(listOf(d("date"), c("kind", "نوع"), c("payer", "از طرف"), m("amount", "مبلغ دریافتی"), n("receipts", "رسید", false), c("notes", "توضیحات")), inc),
            "خلاصه بر اساس نوع هزینه" to Table(listOf(c("category", "نوع هزینه"), m("month", "این ماه"), m("total", "از ابتدا"), n("n", "تعداد")), byCat),
        ))
}

private fun statements(db: SQLiteDatabase, p: Period): PageData {
    val lines = db.rows("SELECT l.*, s.number FROM statement_line l JOIN statement s ON s.id = l.statement_id ORDER BY s.number DESC, l.row_no")
        .map { it + ("amount" to it["quantity"].num() * (it["weight"]?.num() ?: 1.0) * it["unit_price"].num()) }
    val by = lines.groupBy { it["statement_id"] }
    val rows = db.rows("SELECT * FROM statement ORDER BY number DESC, id DESC").map { s ->
        val ls = by[s["id"]].orEmpty()
        s + mapOf("items" to ls.filter { !(it["description"] as String?).isNullOrBlank() }.joinToString("، ") { "${it["description"]} ${it["quantity"].num().fa()}" },
            "total" to ls.sumOf { it["amount"].num() })
    }
    return PageData(tabs = listOf(
        "صورت وضعیت‌ها" to Table(listOf(c("number", "شماره"), c("period", "دوره"), c("sheet_date", "تاریخ"), c("contractor", "پیمانکار"), c("subject", "موضوع"),
            c("items", "اقلام"), m("total", "مبلغ (ریال)"), c("notes", "توضیحات")), rows),
        "ریز اقلام" to Table(listOf(c("number", "صورت وضعیت"), n("row_no", "ردیف", false), c("description", "شرح"), c("unit", "واحد"), n("quantity", "مقدار", false),
            n("weight", "ضریب", false), m("unit_price", "فی", false), m("amount", "مبلغ"), c("approved", "تأیید"), c("item_code", "کد"), c("notes", "توضیحات")), lines),
    ))
}

private fun payroll(db: SQLiteDatabase, p: Period): PageData {
    val (y, mo) = ym(p)
    val (a, b) = range(y, mo)
    val pay = Money.payrollMonth(db, y, mo)
    val tabs = mutableListOf<Pair<String, Table>>()
    tabs += "حقوق پرسنل" to Table(listOf(c("national_id", "کد ملی"), c("name", "نام"), c("job", "سمت"), m("daily_wage", "مزد روزانه", false),
        n("attendance_days", "روز حضور"), n("contract_days", "روز کنتراتی"), n("wage_days", "روز مزد"), n("hourly_deduction_h", "کسر ساعتی", false),
        n("incentive_ot_h", "اضافه‌کار تشویقی", false), n("hourly_ot_h", "اضافه‌کار ساعتی", false), n("final_hours", "ساعت نهایی"), m("piecework_amount", "کنتراتی"),
        m("final_pay", "حقوق نهایی"), m("advance", "مساعده ماه"), m("debt", "بدهی ماه قبل"), m("net_pay", "خالص پرداختی")), pay)
    for (kind in listOf("basket", "concrete")) {
        val who = Money.kindName(db, kind)
        val (months, rows) = Money.contractorSummary(db, kind, y, mo)
        tabs += "کارکرد $who" to Table(listOf(c("label", "")) + months.mapIndexed { i, mm -> n("m$i", Jalali.months[mm - 1], false) } + n("total", "جمع", false), rows,
            "برای امسال گزارشی ثبت نشده")
        tabs += "ریز $who – ${Jalali.months[mo - 1]}" to Table(listOf(c("item", "کار"), n("quantity", "تعداد"), n("meters", "متراژ"), m("unit_price", "قیمت واحد", false),
            c("basis", "مبنا"), m("piece_price", "قیمت هر عدد", false), m("amount", "مبلغ (ریال)")), Money.contractorPay(db, a, b, kind))
    }
    tabs += "مبلغ تولید پرسنل" to Table(listOf(c("national_id", "کد ملی"), c("name", "نام"), m("rebar_cut", "برش"), m("stirrup", "خاموت"), m("box_weld", "فول جوش"),
        m("box_assembly", "مونتاژ"), m("total", "جمع کل")), Money.personnelSheets(db, a, b)["کل"].orEmpty())
    return PageData(
        kpis = listOf("جمع حقوق نهایی" to pay.sumOf { it["final_pay"].num() }.rial(), "جمع خالص پرداختی" to pay.sumOf { it["net_pay"].num() }.rial(), "نفرات" to pay.size.fa()),
        tabs = tabs,
        note = "فقط پرسنل محمودیان · ساعت نهایی = (روز حضور − روز کنتراتی) × ۱۰ − کسورات + اضافه‌کار · حقوق نهایی = ساعت نهایی × مزد روزانه ÷ ۱۰ + کنتراتی · خالص = حقوق نهایی − مساعده − بدهی ماه قبل",
    )
}

private fun payday(db: SQLiteDatabase, p: Period): PageData {
    val from = if (p == Period.ALL) Money.payrollMonths(db).lastOrNull() ?: Money.todayYM() else Money.ym(p.s)
    val to = if (p == Period.ALL) Money.todayYM() else Money.ym(p.e)
    val (months, rows) = Money.payDay(db, from, to)
    return one(listOf(c("name", "نام"), c("national_id", "کد ملی"), m("daily_wage", "مزد روزانه", false)) +
        months.mapIndexed { i, (yy, mm) -> m("m$i", "حقوق نهایی ${Jalali.monthTitle(yy, mm)}") } +
        listOf(m("advance", "مساعده"), m("debt", "بدهی قبلی"), m("pay", "پرداخت (ریال)"), m("owed", "بدهی به ما"), c("card_no", "شماره کارت"), c("iban", "شماره شبا")), rows,
        listOf("جمع پرداختی" to rows.sumOf { it["pay"].num() }.rial(), "جمع بدهی به ما" to rows.sumOf { it["owed"].num() }.rial(), "تعداد نفرات" to rows.size.fa()),
        "ماه‌ها: " + months.joinToString("، ") { Jalali.monthTitle(it.first, it.second) })
}

private fun prices(db: SQLiteDatabase, p: Period): PageData {
    val rows = db.rows("""SELECT w."group" AS grp, w.title AS item, w.unit, p.unit_price AS price, p.basis, p.effective_from AS since FROM work_item w
            LEFT JOIN price p ON p.id = (SELECT MAX(id) FROM price q WHERE q.work_item_id = w.id AND q.effective_from <= ?1 AND (q.effective_to IS NULL OR q.effective_to >= ?1))
            WHERE w.active = 1 AND w."group" IN ('basket','concrete','rebar_cut','stirrup','box_weld','box_assembly') ORDER BY w.sort, w.id""", p.s)
        .map { it + mapOf("group" to (GROUPS[it["grp"]] ?: it["grp"]), "basis_t" to when (it["basis"]) { "per_meter" -> "هر متر شمع"; "per_piece" -> "هر ${it["unit"] ?: ""}"; else -> "" }) }
    val hist = db.rows("""SELECT w.title AS item, p.effective_from AS "from", p.effective_to AS "to", p.unit_price AS price, p.notes FROM price p
            JOIN work_item w ON w.id = p.work_item_id WHERE p.effective_to IS NULL OR p.effective_to >= p.effective_from ORDER BY w.sort, w.id, p.effective_from DESC, p.id DESC""")
    return PageData(listOf("سرویس ایاب‌وذهاب (خوشرو)" to Money.servicePrice(db).rial(), "قاعده سرویس" to "هر ۵ نفر حاضر = ۱ سرویس"), listOf(
        "قیمت‌ها در این تاریخ" to Table(listOf(c("group", "گروه"), c("item", "کار"), m("price", "قیمت (ریال)", false), c("basis_t", "واحد قیمت"), d("since", "از تاریخ")), rows),
        "سابقه قیمت‌ها" to Table(listOf(c("item", "کار"), d("from", "از"), d("to", "تا"), m("price", "قیمت", false), c("notes", "توضیحات")), hist),
    ))
}

// ---------------------------------------------------------------- اموال
private fun exitRows(db: SQLiteDatabase, from: String, to: String): List<Rec> {
    val items = db.rows("SELECT * FROM exit_item ORDER BY form_id, row_no, id").groupBy { it["form_id"] }
    return db.rows("SELECT * FROM exit_form WHERE form_date BETWEEN ? AND ? ORDER BY form_date DESC, id DESC", from, to).map { f ->
        val its = items[f["id"]].orEmpty()
        val out = its.count { it["back_date"] == null }
        f + mapOf("items" to its.joinToString("، ") { "${it["description"] ?: ""} (${it["quantity"].num().fa()} ${it["unit"] ?: ""})" },
            "serials" to its.mapNotNull { (it["serial"] as String?)?.takeIf { s -> s.isNotBlank() } }.joinToString(" · "),
            "out" to out, "status" to when { its.isEmpty() -> ""; out == 0 -> "عودت شد"; out == its.size -> "بیرون"; else -> "بخشی عودت شد" },
            "back" to its.mapNotNull { it["back_date"] as String? }.map { Jalali.fromIso(it) }.distinct().joinToString("، "))
    }
}

private fun exits(db: SQLiteDatabase, p: Period): PageData {
    val rows = exitRows(db, p.s, p.e)
    val cols = listOf(d("form_date"), c("person", "شخص"), c("items", "اقلام"), c("serials", "سریال"), c("status", "وضعیت"), c("back", "تاریخ عودت"),
        c("company", "شرکت"), c("gate", "درب"), c("purpose", "علت"), c("notes", "توضیحات"))
    return PageData(listOf("همه فرم‌ها" to rows.size.fa(), "بیرون" to rows.count { it["status"] == "بیرون" }.fa(), "هنوز چیزی بیرون است" to rows.count { it["out"].num() > 0 }.fa()),
        listOf("همه" to Table(cols, rows), "فقط بیرون" to Table(cols, rows.filter { it["out"].num() > 0 })))
}

private fun key(s: Any?): String = (s?.toString() ?: "").map { ch -> "۰۱۲۳۴۵۶۷۸۹".indexOf(ch).let { if (it >= 0) '0' + it else ch } }.joinToString("")
    .replace('ي', 'ی').replace('ى', 'ی').replace('ك', 'ک').replace('ة', 'ه').replace('ۀ', 'ه').replace('أ', 'ا').replace('إ', 'ا').replace('آ', 'ا')
    .replace(Regex("[‌‏‎\\s]"), "").lowercase()

private fun assets(db: SQLiteDatabase, p: Period): PageData {
    val outBy = HashMap<String, String>()
    exitRows(db, "2000-01-01", "2100-01-01").filter { it["out"].num() > 0 }.forEach { f ->
        key(f["serials"]).split(Regex("[^0-9a-z]+")).filter { it.isNotEmpty() }.forEach { outBy.putIfAbsent(it, Jalali.fromIso(f["form_date"] as String?)) }
    }
    val rows = db.rows("SELECT code, name, serial, model, brand, notes FROM asset ORDER BY CAST(code AS INTEGER), code, name, id").map { a ->
        a + ("state" to ((outBy[key(a["code"])] ?: outBy[key(a["serial"])])?.let { "بیرون از $it" } ?: ""))
    }
    return one(listOf(c("code", "کد"), c("name", "نام"), c("serial", "سریال"), c("model", "مدل"), c("brand", "برند"), c("notes", "توضیحات"), c("state", "وضعیت")), rows,
        listOf("اموال" to rows.size.fa(), "بیرون" to rows.count { (it["state"] as String).isNotEmpty() }.fa()))
}

// ---------------------------------------------------------------- گیت پاس
private val jnum = Regex("(\\d{2,4})\\D+(\\d{1,2})\\D+(\\d{1,2})")
private fun jText(s: Any?): Triple<Int, Int, Int>? = jnum.find(key(s))?.destructured?.let { (a, b, c) ->
    val x = a.toInt(); val z = c.toInt()
    if (x >= 1000) Triple(x, b.toInt(), z) else if (z >= 1000) Triple(z, b.toInt(), x) else null
}

private fun gatepass(db: SQLiteDatabase, kind: String): PageData {
    fun latest(table: String, col: String) = db.rows("SELECT national_id, $col AS v FROM $table").groupBy { it["national_id"] }
        .mapValues { (_, rs) -> rs.maxByOrNull { r -> jText(r["v"])?.let { it.first * 10000 + it.second * 100 + it.third } ?: 0 }?.get("v") }
    val med = latest("gp_medical", "expiry"); val cls = latest("gp_class", "class_date")
    val today = LocalDate.now()
    val rows = db.rows("""SELECT g.*, COALESCE(g.first_name, e.first_name) AS fn, COALESCE(g.last_name, e.last_name) AS ln, COALESCE(g.father, e.father_name) AS fa_,
            COALESCE(g.birth_place, e.birth_place) AS bp, COALESCE(g.role, e.job_title) AS rl FROM gp_pass g LEFT JOIN employee e ON e.national_id = g.national_id
            WHERE g.kind = ? ORDER BY g.id""", kind).map { g ->
        val exp = jText(g["start_date"])?.let { (y, mo, dd) -> try { Jalali.toDate(y, mo, dd).plusDays(g["days"].num().toLong()) } catch (_: Exception) { null } }
        g + mapOf("first_name" to g["fn"], "last_name" to g["ln"], "father" to g["fa_"], "birth_place" to g["bp"], "role" to g["rl"],
            "expiry" to exp?.let { Jalali.format(it) }, "left" to exp?.let { ChronoUnit.DAYS.between(today, it) },
            "v_text" to (g["remark"] ?: "طب کار : ${med[g["national_id"]] ?: "رسید"} · کلاس ایمنی : ${cls[g["national_id"]] ?: "رسید"}"))
    }.let { rs -> if (kind == "staff") rs.sortedWith(compareBy(nullsLast()) { it["left"] as Long? }) else rs }
    val cols = listOf(c("first_name", "نام"), c("last_name", "نام خانوادگی"), c("national_id", "کد ملی"), c("id_no", "شماره شناسنامه"), c("father", "نام پدر"),
        c("b_day", "روز"), c("b_month", "ماه"), c("b_year", "سال"), c("birth_place", "محل تولد"), c("issue_place", "محل صدور"), c("father_place", "محل تولد پدر"),
        c("mother_place", "محل تولد مادر"), c("yellow", "پاس زرد", Kind.BOOL), c("white", "پاس سفید", Kind.BOOL), c("unit", "واحد / بخش"), c("start_date", "تاریخ"),
        n("days", "مدت (روز)", false), c("expiry", "تاریخ انقضا"), n("left", "روز مانده", false), c("role", "سمت"), c("face_place", "محل زدن فیس"), c("coding", "کدینگ"),
        c("tracking", "کد رهگیری"), c("v_text", "طب کار و کلاس ایمنی"), c("notes", "یادداشت"))
    val soon = rows.filter { (it["left"] as Long?)?.let { l -> l <= 7 } == true }
    return PageData(listOf("نفرات" to rows.size.fa(), "تمام شده" to rows.count { (it["left"] as Long? ?: 0) < 0 }.fa(),
        "۷ روز یا کمتر" to rows.count { (it["left"] as Long?)?.let { l -> l in 0..7 } == true }.fa()),
        listOf("همه" to Table(cols, rows), "تمام‌شده و ۷ روز مانده" to Table(cols, soon)))
}

private fun gpOrders(db: SQLiteDatabase, p: Period) = one(listOf(c("req_date", "تاریخ"), c("kind_t", "نوع"), n("people", "نفرات"), c("notes", "توضیحات")),
    db.rows("SELECT id, req_date, kind, people, notes FROM gp_request ORDER BY id DESC")
        .map { it + ("kind_t" to when (it["kind"]) { "new" -> "جدید"; "renew" -> "تمدید"; "guest" -> "مهمان"; else -> it["kind"] }) },
    note = "سفارش‌های چاپ‌شده گیت پاس (ساخت سفارش فقط روی رایانه)")

private fun gpDocs(db: SQLiteDatabase, medical: Boolean) = if (medical)
    one(listOf(c("name", "نام و نام خانوادگی"), c("national_id", "کد ملی"), c("date", "تاریخ انقضا"), c("company", "شرکت"), c("notes", "توضیحات")),
        db.rows("SELECT name, national_id, expiry AS date, company, notes FROM gp_medical ORDER BY id DESC"))
else one(listOf(c("name", "نام و نام خانوادگی"), c("national_id", "کد ملی"), c("date", "تاریخ کلاس"), c("notes", "توضیحات")),
    db.rows("SELECT name, national_id, class_date AS date, notes FROM gp_class ORDER BY id DESC"))

// ---------------------------------------------------------------- نامه و ورودی
private fun letters(db: SQLiteDatabase, p: Period): PageData {
    val files = Money.receiptCounts(db, "letter")
    val rows = db.rows("SELECT * FROM letter ORDER BY letter_date DESC, number DESC, id DESC").map { r ->
        val yy = (r["letter_date"] as String?)?.let { Jalali.of(LocalDate.parse(it.take(10))).y % 100 }?.let { "%02d".format(it) } ?: "??"
        r + mapOf("no" to "%03d/%s/ PSH-M".format(r["number"].num().toInt(), yy), "attach" to if (r["attachment"].num() != 0.0 || (r["attachment"] as? String)?.isNotBlank() == true) "دارد" else "ندارد",
            "sign" to when (r["signer"]) { "karvan" -> "احمدرضا کاروان"; "mahmoudian" -> "عنایت اله محمودیان مهر"; else -> r["signer"] }, "files" to (files[r["id"].num().toLong()] ?: 0L))
    }
    return one(listOf(c("no", "شماره"), d("letter_date"), c("recipient_name", "گیرنده"), c("subject", "موضوع"), c("attach", "پیوست"), c("sign", "امضا"),
        n("files", "فایل", false), c("recipient_title", "عنوان گیرنده"), c("notes", "توضیحات")), rows)
}

private fun insurance(db: SQLiteDatabase, p: Period): PageData {
    val cols = listOf(c("name", "نام"), c("id_no", "شماره شناسنامه"), c("national_id", "کد ملی"), c("father_name", "نام پدر"), c("insurance_no", "شماره بیمه"),
        c("job_title", "سمت"), d("hire_date", "شروع"), d("termination_date", "پایان"), n("days", "روز کارکرد"))
    val tabs = db.rows("SELECT id, name FROM contractor ORDER BY id").map { con ->
        con["name"] as String to Table(cols, db.rows("""SELECT e.*, COUNT(*) AS days FROM attendance a JOIN employee e ON e.id = a.employee_id
                WHERE e.contractor_id = ? AND a.status = 'present' AND a.work_date BETWEEN ? AND ? GROUP BY e.id ORDER BY e.last_name, e.first_name""", con["id"], p.s, p.e)
            .map { e -> val x = json(e["extra"]); e + mapOf("name" to name(e), "id_no" to (x?.optString("ش ش")?.takeIf { it.isNotBlank() } ?: e["national_id"]),
                "insurance_no" to (e["insurance_no"] ?: x?.optString("per_bime")?.takeIf { it.isNotBlank() })) })
    }
    return PageData(tabs = tabs)
}

private fun inbound(db: SQLiteDatabase, p: Period): PageData {
    val items = db.rows("SELECT * FROM entry_item ORDER BY form_id, row_no, id").groupBy { it["form_id"] }
    val rows = db.rows("SELECT * FROM entry_form ORDER BY form_date DESC, number DESC, id DESC").map { f ->
        val its = items[f["id"]].orEmpty()
        f + mapOf("items" to its.joinToString("، ") { "${it["description"] ?: ""} (${it["quantity"].num().fa()} ${it["unit"] ?: ""})" },
            "serials" to its.flatMap { listOf(it["registry"], it["serial"]) }.mapNotNull { (it as String?)?.takeIf { s -> s.isNotBlank() } }.joinToString(" · "), "count" to its.size)
    }
    return one(listOf(c("code", "کد"), d("form_date"), c("items", "اقلام"), c("serials", "شماره ثبت / سریال"), n("count", "تعداد ردیف", false), c("notes", "توضیحات")), rows)
}

// ---------------------------------------------------------------- گزارشات
private val MANDAYS = listOf(
    Triple("بتن ریزی پارت 1 12متری", "pour_p1_12", listOf(0, 110, 375, 417, 609, 441)), Triple("بتن ریزی پارت 1 15متری", "pour_p1_15", listOf(0, 0, 0, 0, 0, 61)),
    Triple("بتن ریزی پارت 2 12متری", "pour_p2_12", listOf(0, 0, 0, 41, 329, 22)), Triple("بتن ریزی پارت 2 15متری", "pour_p2_15", listOf(0, 100, 379, 398, 262, 472)),
    Triple("تعداد نفر روز خوشرو", "خوشرو", listOf(0, 137, 244, 266, 259, 330)), Triple("تعداد نفر روز دورقی", "دورقی", listOf(0, 114, 295, 356, 389, 318)),
    Triple("تعداد نفر روز محمودیان(تولید شمع)", "محمودیان", listOf(0, 214, 311, 417, 428, 339)),
    Triple("تعداد نفر روز محمودیان(ساخت حوضچه)", null, listOf(264, 113, 69, 0, 5, 0)), Triple("تعداد نفر روز محمودیان(در اختیار شرکت)", null, listOf(3, 20, 3, 21, 0, 0)))

private fun manDays(db: SQLiteDatabase, p: Period): PageData {
    val last = listOfNotNull(db.scalar("SELECT MAX(work_date) FROM attendance") as String?, db.scalar("SELECT MAX(report_date) FROM daily_report") as String?).maxOrNull()
    val months = ArrayList<Pair<Int, Int>>()
    if (last != null) { var x = 1405 to 8; val end = Money.ym(last); while (Money.k(x.first, x.second) <= Money.k(end.first, end.second)) { months += x; x = Money.next(x.first, x.second) } }
    val data = months.map { (y, mo) ->
        val (a, b) = range(y, mo)
        db.rows("""SELECT w.code AS k, SUM(l.quantity) AS v FROM daily_report_line l JOIN daily_report d ON d.id = l.report_id JOIN work_item w ON w.id = l.work_item_id
                WHERE w."group" = 'concrete' AND d.report_date BETWEEN ? AND ? GROUP BY w.code""", a, b).associate { it["k"] as String to it["v"].num() } +
        db.rows("""SELECT c.name AS k, COUNT(*) AS v FROM attendance t JOIN employee e ON e.id = t.employee_id JOIN contractor c ON c.id = e.contractor_id
                WHERE t.status = 'present' AND t.work_date BETWEEN ? AND ? GROUP BY c.name""", a, b).associate { it["k"] as String to it["v"].num() }
    }
    val fixed = listOf("اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر")
    val rows = MANDAYS.mapIndexed { i, (title, k, vals) ->
        val r = mutableMapOf<String, Any?>("n" to i + 1, "title" to title)
        vals.forEachIndexed { j, v -> r["h$j"] = v }
        data.forEachIndexed { j, dm -> r["d$j"] = k?.let { Math.round(dm[it] ?: 0.0) } ?: 0 }
        r["total"] = vals.sum() + data.indices.sumOf { (r["d$it"] as Number).toLong() }
        r
    }
    return one(listOf(n("n", "ردیف", false), c("title", "شرح")) + fixed.mapIndexed { j, t -> n("h$j", t, false) } +
        months.mapIndexed { j, (y, mo) -> n("d$j", Jalali.months[mo - 1] + if (y > 1405) " ${y.toString().fa()}" else "", false) } + n("total", "جمع", false), rows)
}

// ---------------------------------------------------------------- داده و سیستم
private val ACTIONS = mapOf("create" to "افزودن", "update" to "ویرایش", "deactivate" to "غیرفعال‌سازی", "activate" to "فعال‌سازی", "import" to "ورود اکسل",
    "backup" to "پشتیبان", "restore" to "بازیابی")

private fun audit(db: SQLiteDatabase, p: Period): PageData = one(listOf(c("at", "زمان", Kind.DATETIME), c("action_t", "عمل"), c("module", "بخش"), c("summary_t", "شرح"), c("changes", "تغییرات")),
    db.rows("SELECT at, action, module, summary, reason, old_value, new_value FROM audit_log ORDER BY id DESC LIMIT 3000").map { r ->
        val o = json(r["old_value"]); val nw = json(r["new_value"])
        r + mapOf("action_t" to (ACTIONS[r["action"]] ?: r["action"]),
            "summary_t" to "${r["summary"] ?: ""}${(r["reason"] as String?)?.takeIf { it.isNotBlank() }?.let { " (دلیل: $it)" } ?: ""}",
            "changes" to if (o != null && nw != null && o.length() > 0 && nw.length() > 0) nw.keys().asSequence().joinToString("، ") { "$it: ${o.opt(it) ?: ""} ← ${nw.opt(it)}" }.take(400) else "")
    })
