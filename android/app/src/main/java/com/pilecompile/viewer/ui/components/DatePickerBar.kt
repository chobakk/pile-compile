package com.pilecompile.viewer.ui.components

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.CalendarMonth
import androidx.compose.material.icons.filled.ChevronLeft
import androidx.compose.material.icons.filled.ChevronRight
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import com.pilecompile.viewer.data.DateMode
import com.pilecompile.viewer.data.Jalali
import com.pilecompile.viewer.data.Period
import com.pilecompile.viewer.data.fa
import com.pilecompile.viewer.ui.theme.*
import java.time.LocalDate

/** The date control of a page: range presets + calendar, a month stepper, or a day stepper. */
@Composable
fun PeriodBar(mode: DateMode, period: Period, onChange: (Period) -> Unit, modifier: Modifier = Modifier) {
    when (mode) {
        DateMode.NONE -> {}
        DateMode.RANGE -> RangeBar(period, onChange, modifier)
        DateMode.MONTH -> MonthBar(period, onChange, modifier)
        DateMode.DAY -> DayBar(period, onChange, modifier)
    }
}

private data class Preset(val label: String, val period: () -> Period)

private val presets = listOf(
    Preset("امروز") { Period.day(LocalDate.now()) },
    Preset("دیروز") { Period.day(LocalDate.now().minusDays(1)) },
    Preset("۷ روز اخیر") { Period(LocalDate.now().minusDays(6), LocalDate.now()) },
    Preset("این ماه") { Period.thisMonth() },
    Preset("ماه قبل") { Jalali.of(LocalDate.now()).let { if (it.m > 1) Period.month(it.y, it.m - 1) else Period.month(it.y - 1, 12) } },
    Preset("امسال") { Jalali.of(LocalDate.now()).let { Period(Jalali.toDate(it.y, 1, 1), LocalDate.now()) } },
    Preset("همه") { Period.ALL },
)

@Composable
private fun RangeBar(period: Period, onChange: (Period) -> Unit, modifier: Modifier) {
    var pick by remember { mutableStateOf(false) }
    Column(modifier) {
        Row(Modifier.horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp, vertical = 6.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            presets.forEach { p ->
                val sel = p.period().let { it.start == period.start && it.end == period.end }
                Chip(p.label, sel) { onChange(p.period()) }
            }
        }
        Row(
            Modifier.fillMaxWidth().padding(horizontal = 12.dp).clip(RoundedCornerShape(12.dp)).background(Surface)
                .border(1.dp, CardBorder, RoundedCornerShape(12.dp)).clickable { pick = true }.padding(horizontal = 14.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Icon(Icons.Default.CalendarMonth, null, tint = Accent, modifier = Modifier.size(20.dp))
            Text(if (period == Period.ALL) "همه تاریخ‌ها" else "از ${Jalali.format(period.start)}  تا  ${Jalali.format(period.end)}",
                style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
            Text("انتخاب تاریخ", color = Accent, style = MaterialTheme.typography.labelMedium)
        }
    }
    if (pick) CalendarDialog(range = true, initial = period, onDismiss = { pick = false }) { onChange(it); pick = false }
}

@Composable
private fun MonthBar(period: Period, onChange: (Period) -> Unit, modifier: Modifier) {
    var pick by remember { mutableStateOf(false) }
    Stepper(Jalali.monthTitle(period.jy, period.jm), modifier,
        prev = { onChange(if (period.jm > 1) Period.month(period.jy, period.jm - 1) else Period.month(period.jy - 1, 12)) },
        next = { onChange(if (period.jm < 12) Period.month(period.jy, period.jm + 1) else Period.month(period.jy + 1, 1)) },
        open = { pick = true })
    if (pick) MonthDialog(period.jy, period.jm, onDismiss = { pick = false }) { y, m -> onChange(Period.month(y, m)); pick = false }
}

@Composable
private fun DayBar(period: Period, onChange: (Period) -> Unit, modifier: Modifier) {
    var pick by remember { mutableStateOf(false) }
    Stepper(Jalali.long(period.start), modifier,
        prev = { onChange(Period.day(period.start.minusDays(1))) },
        next = { onChange(Period.day(period.start.plusDays(1))) },
        open = { pick = true })
    if (pick) CalendarDialog(range = false, initial = period, onDismiss = { pick = false }) { onChange(Period.day(it.start)); pick = false }
}

/** ‹ title › — in RTL the right arrow goes back (earlier), like a Persian calendar. */
@Composable
private fun Stepper(title: String, modifier: Modifier, prev: () -> Unit, next: () -> Unit, open: () -> Unit) {
    Row(
        modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 6.dp).clip(RoundedCornerShape(12.dp)).background(Surface)
            .border(1.dp, CardBorder, RoundedCornerShape(12.dp)),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        IconButton(onClick = prev) { Icon(Icons.Default.ChevronRight, "قبلی", tint = Accent) }
        Row(Modifier.weight(1f).clickable(onClick = open).padding(vertical = 10.dp), horizontalArrangement = Arrangement.Center,
            verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Default.CalendarMonth, null, tint = TextMuted, modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(8.dp))
            Text(title, style = MaterialTheme.typography.titleSmall)
        }
        IconButton(onClick = next) { Icon(Icons.Default.ChevronLeft, "بعدی", tint = Accent) }
    }
}

@Composable
fun Chip(label: String, selected: Boolean, onClick: () -> Unit) {
    Box(
        Modifier.clip(RoundedCornerShape(50)).background(if (selected) Accent else Surface)
            .border(1.dp, if (selected) Accent else CardBorder, RoundedCornerShape(50)).clickable(onClick = onClick)
            .padding(horizontal = 14.dp, vertical = 7.dp)
    ) {
        Text(label, color = if (selected) Background else TextPrimary, style = MaterialTheme.typography.labelMedium,
            fontWeight = if (selected) FontWeight.Bold else FontWeight.Normal)
    }
}

/** Jalali month calendar. range = tap the first day, then the last day. */
@Composable
fun CalendarDialog(range: Boolean, initial: Period, onDismiss: () -> Unit, onPick: (Period) -> Unit) {
    val start0 = if (initial == Period.ALL) LocalDate.now() else initial.start
    var shown by remember { mutableStateOf(Jalali.of(start0).let { it.y to it.m }) }
    var a by remember { mutableStateOf<LocalDate?>(if (initial == Period.ALL) null else initial.start) }
    var b by remember { mutableStateOf<LocalDate?>(if (initial == Period.ALL || !range) null else initial.end) }
    val today = LocalDate.now()

    AlertDialog(
        onDismissRequest = onDismiss, containerColor = Surface,
        confirmButton = {
            TextButton(enabled = a != null, onClick = { val s = a!!; val e = b ?: s; onPick(Period(minOf(s, e), maxOf(s, e))) }) {
                Text("تأیید", color = Accent, fontWeight = FontWeight.Bold)
            }
        },
        dismissButton = { TextButton(onClick = onDismiss) { Text("انصراف", color = TextMuted) } },
        title = {
            Text(when {
                a == null -> if (range) "روز اول را انتخاب کنید" else "روز را انتخاب کنید"
                range && b == null -> "از ${Jalali.format(a!!)} — روز آخر را انتخاب کنید"
                range -> "از ${Jalali.format(minOf(a!!, b!!))} تا ${Jalali.format(maxOf(a!!, b!!))}"
                else -> Jalali.long(a!!)
            }, style = MaterialTheme.typography.titleSmall)
        },
        text = {
            Column {
                val (y, m) = shown
                Row(verticalAlignment = Alignment.CenterVertically) {
                    IconButton(onClick = { shown = if (m > 1) y to m - 1 else y - 1 to 12 }) { Icon(Icons.Default.ChevronRight, "ماه قبل", tint = Accent) }
                    Text(Jalali.monthTitle(y, m), Modifier.weight(1f), textAlign = TextAlign.Center, style = MaterialTheme.typography.titleMedium)
                    IconButton(onClick = { shown = if (m < 12) y to m + 1 else y + 1 to 1 }) { Icon(Icons.Default.ChevronLeft, "ماه بعد", tint = Accent) }
                }
                Row { Jalali.weekdaysShort.forEach { Text(it, Modifier.weight(1f), textAlign = TextAlign.Center, color = TextSubtle, style = MaterialTheme.typography.labelSmall) } }
                val first = Jalali.toDate(y, m, 1)
                val cells = List(Jalali.weekCol(first)) { null } + (1..Jalali.monthDays(y, m)).map { first.plusDays(it - 1L) }
                cells.chunked(7).forEach { week ->
                    Row {
                        (0 until 7).forEach { i ->
                            val d = week.getOrNull(i)
                            val lo = a?.let { s -> b?.let { minOf(s, it) } ?: s }
                            val hi = a?.let { s -> b?.let { maxOf(s, it) } ?: s }
                            val edge = d != null && (d == a || d == b)
                            val inside = d != null && lo != null && hi != null && d > lo && d < hi
                            Box(
                                Modifier.weight(1f).aspectRatio(1f).padding(2.dp).clip(CircleShape)
                                    .background(when { edge -> Accent; inside -> Accent.copy(alpha = .22f); else -> Color.Transparent })
                                    .then(if (d == today && !edge) Modifier.border(1.dp, Accent, CircleShape) else Modifier)
                                    .then(if (d != null) Modifier.clickable {
                                        if (!range || a == null || b != null) { a = d; b = null } else b = d
                                    } else Modifier),
                                contentAlignment = Alignment.Center,
                            ) {
                                if (d != null) Text(Jalali.of(d).d.toString().fa(), color = if (edge) Background else TextPrimary,
                                    style = MaterialTheme.typography.bodySmall, fontWeight = if (edge) FontWeight.Bold else FontWeight.Normal)
                            }
                        }
                    }
                }
            }
        },
    )
}

@Composable
fun MonthDialog(year: Int, month: Int, onDismiss: () -> Unit, onPick: (Int, Int) -> Unit) {
    var y by remember { mutableIntStateOf(year) }
    AlertDialog(
        onDismissRequest = onDismiss, containerColor = Surface, confirmButton = {},
        dismissButton = { TextButton(onClick = onDismiss) { Text("انصراف", color = TextMuted) } },
        title = {
            Row(verticalAlignment = Alignment.CenterVertically) {
                IconButton(onClick = { y-- }) { Icon(Icons.Default.ChevronRight, "سال قبل", tint = Accent) }
                Text(y.toString().fa(), Modifier.weight(1f), textAlign = TextAlign.Center, style = MaterialTheme.typography.titleLarge)
                IconButton(onClick = { y++ }) { Icon(Icons.Default.ChevronLeft, "سال بعد", tint = Accent) }
            }
        },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Jalali.months.chunked(3).forEachIndexed { r, row ->
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        row.forEachIndexed { c, name ->
                            val m = r * 3 + c + 1
                            val sel = y == year && m == month
                            Box(Modifier.weight(1f).clip(RoundedCornerShape(10.dp)).background(if (sel) Accent else SurfaceVariant)
                                .clickable { onPick(y, m) }.padding(vertical = 12.dp), contentAlignment = Alignment.Center) {
                                Text(name, color = if (sel) Background else TextPrimary, style = MaterialTheme.typography.labelMedium)
                            }
                        }
                    }
                }
            }
        },
    )
}
