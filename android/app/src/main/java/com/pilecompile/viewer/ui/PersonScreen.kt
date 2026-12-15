package com.pilecompile.viewer.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.ArrowForward
import androidx.compose.material.icons.filled.Search
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.pilecompile.viewer.data.*
import com.pilecompile.viewer.ui.components.Empty
import com.pilecompile.viewer.ui.theme.*
import java.time.LocalDate

/** جستجوی نفر: pick a person, then their days and jobs in a date range (ApiOps person_jobs). */
@Composable
fun PersonScreen(version: Int) {
    var id by rememberSaveable { mutableStateOf<Long?>(null) }
    var people by remember { mutableStateOf(emptyList<Rec>()) }
    LaunchedEffect(version) {
        people = Repo.read { it.rows("""SELECT e.id, e.first_name || ' ' || e.last_name AS name, e.national_id, e.job_title, c.name AS contractor, e.active
                FROM employee e LEFT JOIN contractor c ON c.id = e.contractor_id ORDER BY e.active DESC, e.last_name, e.first_name""") } ?: emptyList()
    }
    val chosen = people.firstOrNull { it["id"] == id }
    if (chosen == null) { PersonList(people) { id = it }; return }
    Column {
        Row(Modifier.fillMaxWidth().clickable { id = null }.padding(horizontal = 12.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Default.ArrowForward, "بازگشت", tint = Accent)
            Spacer(Modifier.width(10.dp))
            Column {
                Text(chosen["name"] as String, style = MaterialTheme.typography.titleMedium)
                Text(listOfNotNull(chosen["job_title"], chosen["contractor"], (chosen["national_id"] as String?)?.fa()).joinToString(" · ").let { Jalali.shamsiText(it) },
                    color = TextMuted, style = MaterialTheme.typography.labelMedium)
            }
        }
        val pid = chosen["id"] as Long
        PageScreen(remember(pid) {
            Page("person-$pid", "", Icons.Default.Search, DateMode.RANGE,
                initial = { Jalali.of(LocalDate.now()).let { Period(Jalali.toDate(it.y, it.m, 1), LocalDate.now()) } },
                load = { db, p -> personJobs(db, pid, p) })
        }, version)
    }
}

@Composable
private fun PersonList(people: List<Rec>, onPick: (Long) -> Unit) {
    var q by rememberSaveable { mutableStateOf("") }
    Column {
        OutlinedTextField(q, { q = it }, Modifier.fillMaxWidth().padding(12.dp), singleLine = true, placeholder = { Text("نام یا کد ملی…", color = TextSubtle) },
            leadingIcon = { Icon(Icons.Default.Search, null, tint = TextMuted) }, shape = RoundedCornerShape(12.dp),
            colors = OutlinedTextFieldDefaults.colors(unfocusedBorderColor = CardBorder, focusedBorderColor = Accent, unfocusedContainerColor = Surface, focusedContainerColor = Surface))
        val shown = people.filter { q.isBlank() || (it["name"] as String).contains(q.trim()) || (it["national_id"] as String? ?: "").contains(q.trim()) }
        if (shown.isEmpty()) Empty("کسی پیدا نشد")
        LazyColumn(contentPadding = PaddingValues(bottom = 24.dp)) {
            items(shown, key = { it["id"] as Long }) { p ->
                Row(Modifier.fillMaxWidth().clickable { onPick(p["id"] as Long) }.padding(horizontal = 16.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.size(38.dp).clip(CircleShape).background(if (p["active"] == 1L) Accent.copy(alpha = .18f) else SurfaceVariant), Alignment.Center) {
                        Text((p["name"] as String).trim().take(1), color = if (p["active"] == 1L) Accent else TextSubtle, fontWeight = FontWeight.Bold)
                    }
                    Spacer(Modifier.width(12.dp))
                    Column(Modifier.weight(1f)) {
                        Text(p["name"] as String, style = MaterialTheme.typography.bodyMedium, color = if (p["active"] == 1L) TextPrimary else TextSubtle)
                        Text(listOfNotNull(p["job_title"], p["contractor"]).joinToString(" · "), color = TextSubtle, style = MaterialTheme.typography.labelSmall)
                    }
                    Text((p["national_id"] as String? ?: "").fa(), color = TextMuted, style = MaterialTheme.typography.labelSmall)
                }
                HorizontalDivider(color = CardBorder)
            }
        }
    }
}

private val GROUP_T = mapOf("basket" to "سبد بافی (خوشرو)", "concrete" to "بتن ریزی (دورقی)", "rebar_cut" to "برش میلگرد", "stirrup" to "خاموت",
    "box_weld" to "فول جوش باکس", "box_assembly" to "مونتاژ باکس")

private fun personJobs(db: android.database.sqlite.SQLiteDatabase, id: Long, p: Period): PageData {
    val att = db.rows("SELECT work_date, status, notes FROM attendance WHERE employee_id = ? AND work_date BETWEEN ? AND ?", id, p.s, p.e)
    val piece = db.rows("""SELECT p.work_date, w."group" AS grp, w.title AS item, w.unit, p.quantity, p.notes FROM piecework_entry p JOIN work_item w ON w.id = p.work_item_id
            WHERE p.employee_id = ? AND p.work_date BETWEEN ? AND ? ORDER BY p.work_date, w.sort, w.id""", id, p.s, p.e)
    val present = att.filter { it["status"] == "present" }.map { it["work_date"] as String }.toSet()
    val dates = (att.map { it["work_date"] as String } + piece.map { it["work_date"] as String }).toSortedSet()
    val byDay = piece.groupBy { it["work_date"] }
    val days = dates.map { dd ->
        val jobs = byDay[dd].orEmpty()
        mapOf("date" to dd, "status" to if (dd in present) "حاضر" else "غایب", "jobs" to jobs.joinToString("، ") { "${it["item"]} ${it["quantity"].num().fa()}" },
            "job_count" to jobs.size, "notes" to (att.filter { it["work_date"] == dd }.mapNotNull { it["notes"] } + jobs.mapNotNull { it["notes"] }).joinToString(" · "))
    }
    val first = if (p == Period.ALL) dates.firstOrNull()?.let(LocalDate::parse) else p.start
    val last = minOf(p.end, LocalDate.now())
    val span = if (first == null || last < first) 0L else java.time.temporal.ChronoUnit.DAYS.between(first, last) + 1
    val sums = piece.groupBy { Triple(it["grp"], it["item"], it["unit"]) }.map { (k, rs) ->
        mapOf("group" to (GROUP_T[k.first] ?: k.first), "item" to k.second, "unit" to k.third, "quantity" to rs.sumOf { it["quantity"].num() },
            "days" to rs.map { it["work_date"] }.distinct().size)
    }
    return PageData(
        kpis = listOf("حاضر" to present.size.fa() + " روز", "غایب" to maxOf(0L, span - present.size).fa() + " روز", "ثبت تولید" to piece.size.fa()),
        tabs = listOf(
            "روز به روز" to Table(listOf(Col("date", "تاریخ", Kind.DATE), Col("status", "وضعیت"), Col("jobs", "کارها"), Col("job_count", "تعداد کار", Kind.NUM), Col("notes", "توضیحات")), days),
            "جمع هر کار" to Table(listOf(Col("group", "گروه"), Col("item", "کار"), Col("unit", "واحد"), Col("quantity", "مقدار", Kind.NUM, true), Col("days", "روز", Kind.NUM)), sums),
        ))
}
