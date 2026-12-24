package com.pilecompile.viewer.data

import android.content.Context
import android.database.Cursor
import android.database.sqlite.SQLiteDatabase
import com.pilecompile.viewer.BuildConfig
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.time.LocalDate

/** Rows of a query as column-name maps (numbers as Long/Double, text as String). */
fun SQLiteDatabase.rows(sql: String, vararg args: Any?): List<Rec> =
    rawQuery(sql, args.map { it?.toString() }.toTypedArray()).use { c ->
        val out = ArrayList<Rec>(c.count)
        while (c.moveToNext()) out += (0 until c.columnCount).associate { c.getColumnName(it) to c.value(it) }
        out
    }

fun SQLiteDatabase.scalar(sql: String, vararg args: Any?): Any? = rows(sql, *args).firstOrNull()?.values?.firstOrNull()

private fun Cursor.value(i: Int): Any? = when (getType(i)) {
    Cursor.FIELD_TYPE_INTEGER -> getLong(i)
    Cursor.FIELD_TYPE_FLOAT -> getDouble(i)
    Cursor.FIELD_TYPE_NULL -> null
    else -> getString(i)
}

fun Any?.num(): Double = when (this) { is Number -> toDouble(); is String -> toDoubleOrNull() ?: 0.0; else -> 0.0 }

object Repo {
    lateinit var local: LocalDb; private set
    lateinit var settings: Settings; private set

    fun init(context: Context) {
        if (::local.isInitialized) return
        local = LocalDb(context.applicationContext)
        settings = Settings(context.applicationContext)
    }

    enum class Outcome { UPDATED, UP_TO_DATE, NOTHING_UPLOADED, NO_KEY }

    /** Fetch the newest copy from GitHub if it differs from the one on the phone. */
    suspend fun sync(progress: (Float) -> Unit = {}): Outcome = withContext(Dispatchers.IO) {
        val token = BuildConfig.VIEWER_TOKEN
        if (token.isBlank()) return@withContext Outcome.NO_KEY
        val gh = GitHubClient(token)
        val a = gh.latest() ?: return@withContext Outcome.NOTHING_UPLOADED
        settings.checkedAt = System.currentTimeMillis()
        if (a.name == settings.asset && local.exists) return@withContext Outcome.UP_TO_DATE
        progress(0f)
        local.replace { gh.download(a, it, progress) }
        settings.asset = a.name
        settings.downloadedAt = System.currentTimeMillis()
        Outcome.UPDATED
    }

    /** A newer app on the release «viewer-app» (pile-viewer-00002.apk = versionCode 2), or null. */
    suspend fun appUpdate(): GitHubClient.Asset? = withContext(Dispatchers.IO) {
        if (BuildConfig.VIEWER_TOKEN.isBlank()) return@withContext null
        GitHubClient(BuildConfig.VIEWER_TOKEN).latest(GitHubClient.APP_TAG, ".apk")
            ?.takeIf { (Regex("\\d+").findAll(it.name).lastOrNull()?.value?.toIntOrNull() ?: 0) > BuildConfig.VERSION_CODE }
    }

    /** Downloads the update into cache/updates; the caller hands it to the system installer. */
    suspend fun downloadApp(context: Context, a: GitHubClient.Asset, progress: (Float) -> Unit): java.io.File = withContext(Dispatchers.IO) {
        val dir = java.io.File(context.cacheDir, "updates").apply { mkdirs() }
        dir.listFiles()?.forEach { it.delete() }  // only our own old update files
        java.io.File(dir, a.name).also { GitHubClient(BuildConfig.VIEWER_TOKEN).download(a, it, progress) }
    }

    suspend fun <T> read(block: (SQLiteDatabase) -> T): T? = withContext(Dispatchers.IO) { local.read(block) }

    // ------------------------------------------------------------------ dashboard (Ops.cs Dashboard, same numbers)
    data class Dash(
        val pours: Map<String, Double>, val baskets: Map<String, Double>, val heads: Map<String, Double>,
        val transport: Double, val presentDays: Double, val workforce: Map<String, Double>, val active: Double,
        val monthly: List<Pair<String, Map<String, Double>>>, val perDay: List<Pair<LocalDate, Double>>,
        val top: List<Rec>, val recent: List<Rec>, val lastDay: LocalDate?, val lastDayPresent: Double,
        val meals: List<Rec>,
    )

    fun dashboard(db: SQLiteDatabase, p: Period): Dash {
        fun qty(prefix: String) = db.rows(
            """SELECT w.code, SUM(l.quantity) AS q FROM daily_report_line l JOIN work_item w ON w.id = l.work_item_id
               JOIN daily_report r ON r.id = l.report_id WHERE r.report_date BETWEEN ? AND ? AND w.code LIKE ? GROUP BY w.code""",
            p.s, p.e, "$prefix%").associate { it["code"] as String to it["q"].num() }
        val monthly = sortedMapOf<Int, MutableMap<String, Double>>()
        db.rows("""SELECT r.report_date AS d, w.code, l.quantity AS q FROM daily_report r JOIN daily_report_line l ON l.report_id = r.id
                   JOIN work_item w ON w.id = l.work_item_id WHERE w.code LIKE 'pour_%' AND r.report_date BETWEEN ? AND ?""", p.s, p.e)
            .forEach {
                val j = Jalali.of(LocalDate.parse(it["d"] as String))
                val m = monthly.getOrPut(j.y * 100 + j.m) { mutableMapOf() }
                m[it["code"] as String] = (m[it["code"] as String] ?: 0.0) + it["q"].num()
            }
        val today = LocalDate.now()
        val last = if (p.end < today) p.end else today
        val from = maxOf(p.start, last.minusDays(29))
        val per = db.rows("SELECT work_date, COUNT(id) AS n FROM attendance WHERE work_date BETWEEN ? AND ? AND status='present' GROUP BY work_date",
            from.toString(), last.toString()).associate { it["work_date"] as String to it["n"].num() }
        val perDay = generateSequence(from) { it.plusDays(1) }.takeWhile { it <= last }.map { it to (per[it.toString()] ?: 0.0) }.toList()
        val lastDay = (db.scalar("SELECT max(work_date) FROM attendance WHERE status='present' AND work_date BETWEEN ? AND ?", p.s, p.e) as String?)
            ?.let(LocalDate::parse)
        return Dash(
            pours = qty("pour_"), baskets = qty("basket_"),
            heads = db.rows("""SELECT c.name, SUM(r.headcount) AS n FROM daily_report r JOIN contractor c ON c.id = r.contractor_id
                               WHERE r.report_date BETWEEN ? AND ? GROUP BY c.name""", p.s, p.e).associate { it["name"] as String to it["n"].num() },
            transport = db.scalar("SELECT SUM(transport_count) FROM daily_report WHERE report_date BETWEEN ? AND ?", p.s, p.e).num(),
            presentDays = db.scalar("SELECT COUNT(id) FROM attendance WHERE work_date BETWEEN ? AND ? AND status='present'", p.s, p.e).num(),
            workforce = db.rows("SELECT c.name, COUNT(e.id) AS n FROM contractor c JOIN employee e ON e.contractor_id = c.id WHERE e.active = 1 GROUP BY c.name")
                .associate { it["name"] as String to it["n"].num() },
            active = db.scalar("SELECT COUNT(id) FROM employee WHERE active = 1").num(),
            monthly = monthly.map { (k, v) -> Jalali.monthTitle(k / 100, k % 100) to v },
            perDay = perDay,
            top = db.rows("""SELECT e.first_name || ' ' || e.last_name AS name, e.job_title AS job, COUNT(DISTINCT p.work_date) AS n
                             FROM employee e JOIN piecework_entry p ON p.employee_id = e.id WHERE p.work_date BETWEEN ? AND ?
                             GROUP BY e.id ORDER BY n DESC LIMIT 6""", p.s, p.e),
            recent = db.rows("SELECT at, COALESCE(summary, action || ' ' || module) AS text FROM audit_log ORDER BY id DESC LIMIT 12"),
            lastDay = lastDay,
            lastDayPresent = lastDay?.let { db.scalar("SELECT COUNT(id) FROM attendance WHERE work_date = ? AND status='present'", it.toString()).num() } ?: 0.0,
            // same rule as the PC (Ops.cs meals): everyone present eats, the basket crew only when ticked
            meals = db.rows("""SELECT a.work_date AS date, COUNT(a.id) AS present,
                                 SUM(CASE WHEN a.lunch = 1 OR (COALESCE(c.name, '') <> 'خوشرو' AND COALESCE(c.workshop_label, '') <> 'سبد باف') THEN 1 ELSE 0 END) AS lunch
                               FROM attendance a JOIN employee e ON e.id = a.employee_id LEFT JOIN contractor c ON c.id = e.contractor_id
                               WHERE a.work_date BETWEEN ? AND ? AND a.status = 'present' GROUP BY a.work_date ORDER BY a.work_date DESC""", p.s, p.e),
        )
    }

    // ------------------------------------------------------------------ attendance grid (two states: present, or absent)
    data class AttRow(val id: Long, val name: String, val nid: String?, val contractor: String?, val present: Set<String>, val lunch: Set<String>)

    fun attendance(db: SQLiteDatabase, p: Period, contractorId: Long?): Pair<List<LocalDate>, List<AttRow>> {
        val days = generateSequence(p.start) { it.plusDays(1) }.takeWhile { it <= p.end }.toList()
        val marks = db.rows("SELECT employee_id AS id, work_date AS d, lunch FROM attendance WHERE status='present' AND work_date BETWEEN ? AND ?", p.s, p.e)
            .groupBy { it["id"] as Long }
        val people = db.rows("""SELECT e.id, e.first_name || ' ' || e.last_name AS name, e.national_id AS nid, e.active, c.name AS contractor, e.contractor_id AS cid
                                FROM employee e LEFT JOIN contractor c ON c.id = e.contractor_id ORDER BY e.last_name, e.first_name""")
        return days to people
            .filter { (contractorId == null || it["cid"] == contractorId) && (it["active"] == 1L || marks.containsKey(it["id"])) }
            .map { e ->
                val m = marks[e["id"]].orEmpty()
                AttRow(e["id"] as Long, e["name"] as String, e["nid"] as String?, e["contractor"] as String?,
                    m.map { it["d"] as String }.toSet(), m.filter { it["lunch"] == 1L }.map { it["d"] as String }.toSet())
            }
    }

    fun contractors(db: SQLiteDatabase) = db.rows("SELECT id, name FROM contractor WHERE active = 1 ORDER BY name")
}
