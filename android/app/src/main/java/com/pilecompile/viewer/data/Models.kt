package com.pilecompile.viewer.data

import java.time.LocalDate

/** How a page picks its dates (each desktop page uses one of these). */
enum class DateMode { NONE, DAY, MONTH, RANGE }

/** The dates a page shows. MONTH keeps its Jalali year/month; start/end are always the Gregorian bounds used in SQL. */
data class Period(val start: LocalDate, val end: LocalDate, val jy: Int = 0, val jm: Int = 0) {
    val s get() = start.toString()
    val e get() = end.toString()

    companion object {
        fun month(y: Int, m: Int) = Jalali.monthRange(y, m).let { Period(it.first, it.second, y, m) }
        fun thisMonth() = Jalali.of(LocalDate.now()).let { month(it.y, it.m) }
        fun day(d: LocalDate) = Period(d, d).let { j -> Jalali.of(d).let { j.copy(jy = it.y, jm = it.m) } }
        val ALL = Period(LocalDate.of(2000, 1, 1), LocalDate.of(2100, 1, 1))
    }
}

enum class Kind { TEXT, NUM, MONEY, DATE, DATETIME, BOOL }

data class Col(val key: String, val title: String, val kind: Kind = Kind.TEXT, val total: Boolean = false)

typealias Rec = Map<String, Any?>

/** One table as the desktop shows it: columns, rows, optional totals row. */
data class Table(val cols: List<Col>, val rows: List<Rec>, val empty: String = "داده‌ای نیست")

/** A page's content: optional headline numbers, then one or more tables (several = tabs). */
data class PageData(val kpis: List<Pair<String, String>> = emptyList(), val tabs: List<Pair<String, Table>>, val note: String? = null)

data class SyncState(val busy: Boolean = false, val message: String? = null, val error: Boolean = false)
