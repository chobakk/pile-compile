package com.pilecompile.viewer.data

import java.time.LocalDate
import java.time.temporal.ChronoUnit
import java.util.Locale

/** Jalali dates with the desktop app's leap rule (jdatetime: year % 33 in 1,5,9,13,17,22,26,30); port of Jalali.cs. */
object Jalali {
    val months = listOf("فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند")
    val weekdaysShort = listOf("ش", "ی", "د", "س", "چ", "پ", "ج")  // week starts on Saturday
    private val epoch = LocalDate.of(2021, 3, 21)  // 1400/01/01

    data class JDate(val y: Int, val m: Int, val d: Int)

    fun isLeap(y: Int): Boolean = Math.floorMod(y, 33) in setOf(1, 5, 9, 13, 17, 22, 26, 30)
    private fun yearDays(y: Int) = if (isLeap(y)) 366 else 365
    fun monthDays(y: Int, m: Int) = if (m <= 6) 31 else if (m <= 11) 30 else if (isLeap(y)) 30 else 29

    fun of(g: LocalDate): JDate {
        var n = ChronoUnit.DAYS.between(epoch, g).toInt()
        var y = 1400
        while (n < 0) { y--; n += yearDays(y) }
        while (n >= yearDays(y)) { n -= yearDays(y); y++ }
        var m = 1
        while (n >= monthDays(y, m)) { n -= monthDays(y, m); m++ }
        return JDate(y, m, n + 1)
    }

    fun toDate(y: Int, m: Int, d: Int): LocalDate {
        var n = (d - 1).toLong()
        for (i in 1 until m) n += monthDays(y, i)
        for (i in 1400 until y) n += yearDays(i)
        for (i in y until 1400) n -= yearDays(i)
        return epoch.plusDays(n)
    }

    fun monthRange(y: Int, m: Int): Pair<LocalDate, LocalDate> = toDate(y, m, 1) to toDate(y, m, monthDays(y, m))

    /** Saturday = 0 … Friday = 6 */
    fun weekCol(g: LocalDate) = (g.dayOfWeek.value + 1) % 7

    fun format(g: LocalDate): String = of(g).let { String.format(Locale.US, "%04d/%02d/%02d", it.y, it.m, it.d) }.fa()
    fun long(g: LocalDate): String = of(g).let { "${it.d} ${months[it.m - 1]} ${it.y}".fa() }
    fun monthTitle(y: Int, m: Int) = "${months[m - 1]} $y".fa()

    /** '2026-04-21' or '2026-12-07 12:07:21.000000' -> '۱۴۰۵/۰۲/۰۱' [+ ' ۱۲:۰۷'] */
    fun fromIso(iso: String?, withTime: Boolean = false): String {
        if (iso == null || iso.length < 10) return ""
        val r = format(LocalDate.parse(iso.substring(0, 10)))
        return if (withTime && iso.length >= 16) r + " " + iso.substring(11, 16).fa() else r
    }

    private val isoInText = Regex("""\b(19|20)\d\d-\d\d-\d\d\b""")
    /** Stored summaries keep ISO dates; on screen every yyyy-mm-dd inside text is shown as Shamsi (like the desktop app). */
    fun shamsiText(s: String?): String = (s ?: "").replace(isoInText) { fromIso(it.value) }.fa()
}

private const val PERSIAN_DIGITS = "۰۱۲۳۴۵۶۷۸۹"
fun String.fa(): String = map { if (it in '0'..'9') PERSIAN_DIGITS[it - '0'] else it }.joinToString("")
fun Number.fa(): String {
    val v = toDouble()
    // Locale.US: a Persian-locale phone would otherwise format with its own digits and separators first
    val s = if (v == Math.floor(v) && !v.isInfinite()) String.format(Locale.US, "%,d", v.toLong()) else String.format(Locale.US, "%,.1f", v)
    return s.replace(',', '٬').fa()
}
