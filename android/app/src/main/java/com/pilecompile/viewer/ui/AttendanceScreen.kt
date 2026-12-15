package com.pilecompile.viewer.ui

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.pilecompile.viewer.data.*
import com.pilecompile.viewer.ui.components.*
import com.pilecompile.viewer.ui.theme.*
import java.time.DayOfWeek
import java.time.LocalDate

@OptIn(ExperimentalFoundationApi::class)
@Composable
fun AttendanceScreen(version: Int) {
    var period by rememberSaveable(stateSaver = PeriodSaver) { mutableStateOf(Period.thisMonth()) }
    var cid by rememberSaveable { mutableStateOf<Long?>(null) }
    var data by remember { mutableStateOf<Pair<List<LocalDate>, List<Repo.AttRow>>?>(null) }
    var contractors by remember { mutableStateOf(emptyList<Rec>()) }
    LaunchedEffect(version) { contractors = Repo.read { Repo.contractors(it) } ?: emptyList() }
    LaunchedEffect(period, cid, version) { data = Repo.read { Repo.attendance(it, period, cid) } }

    val today = LocalDate.now()
    val scroll = rememberScrollState()
    Column(Modifier.fillMaxSize()) {
        PeriodBar(DateMode.MONTH, period, { period = it })
        Row(Modifier.horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp, vertical = 4.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Chip("همه", cid == null) { cid = null }
            contractors.forEach { c -> Chip(c["name"] as String, cid == c["id"]) { cid = c["id"] as Long } }
        }
        val (days, rows) = data ?: run { Box(Modifier.fillMaxWidth().padding(48.dp), Alignment.Center) { CircularProgressIndicator(color = Accent) }; return@Column }
        val presentTotal = rows.sumOf { it.present.size }
        val todayN = rows.count { today.toString() in it.present }
        Row(Modifier.padding(horizontal = 12.dp, vertical = 6.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Kpi("نفرات", rows.size.toDouble(), Purple, "نفر", Modifier.weight(1f))
            Kpi("نفر-روز حضور", presentTotal.toDouble(), Success, "", Modifier.weight(1f))
            if (period.start <= today && today <= period.end) Kpi("امروز حاضر", todayN.toDouble(), Accent, "نفر", Modifier.weight(1f))
        }
        if (rows.isEmpty()) { Empty("در این ماه کسی ثبت نشده"); return@Column }
        val pastDays = days.count { it <= today }
        Box(Modifier.fillMaxSize().padding(horizontal = 8.dp).clip(RoundedCornerShape(12.dp)).border(1.dp, CardBorder, RoundedCornerShape(12.dp))) {
            LazyColumn {
                stickyHeader {
                    Row(Modifier.background(SurfaceVariant)) {
                        Text("پرسنل", Modifier.width(128.dp).padding(10.dp), style = MaterialTheme.typography.labelMedium, color = TextMuted, fontWeight = FontWeight.Bold)
                        Row(Modifier.horizontalScroll(scroll)) {
                            days.forEach { d ->
                                Column(Modifier.width(34.dp).background(if (d == today) Accent.copy(alpha = .25f) else Color.Transparent).padding(vertical = 6.dp),
                                    horizontalAlignment = Alignment.CenterHorizontally) {
                                    Text(Jalali.of(d).d.toString().fa(), style = MaterialTheme.typography.labelSmall, fontWeight = FontWeight.Bold)
                                    Text(Jalali.weekdaysShort[Jalali.weekCol(d)], style = MaterialTheme.typography.labelSmall,
                                        color = if (d.dayOfWeek == DayOfWeek.FRIDAY) Danger else TextSubtle)
                                }
                            }
                            Text("جمع", Modifier.width(52.dp).padding(vertical = 10.dp), textAlign = TextAlign.Center, style = MaterialTheme.typography.labelMedium,
                                color = Accent, fontWeight = FontWeight.Bold)
                        }
                    }
                }
                itemsIndexed(rows) { n, r ->
                    Row(Modifier.background(if (n % 2 == 0) Surface else Background), verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.width(128.dp).padding(horizontal = 10.dp, vertical = 6.dp)) {
                            Text(r.name, style = MaterialTheme.typography.bodySmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            r.contractor?.let { Text(it, style = MaterialTheme.typography.labelSmall, color = TextSubtle, maxLines = 1) }
                        }
                        Row(Modifier.horizontalScroll(scroll), verticalAlignment = Alignment.CenterVertically) {
                            days.forEach { d ->
                                val iso = d.toString()
                                Box(Modifier.width(34.dp).height(40.dp).background(if (d == today) Accent.copy(alpha = .10f) else Color.Transparent), Alignment.Center) {
                                    when {
                                        iso in r.present -> Box(Modifier.size(22.dp).clip(CircleShape).background(Success.copy(alpha = .9f)), Alignment.Center) {
                                            Text("✓", color = Background, style = MaterialTheme.typography.labelSmall, fontWeight = FontWeight.Bold)
                                            if (iso in r.lunch) Box(Modifier.align(Alignment.BottomEnd).size(7.dp).clip(CircleShape).background(Accent))
                                        }
                                        d <= today -> Box(Modifier.size(6.dp).clip(CircleShape).background(Danger.copy(alpha = .55f)))  // غایب
                                    }
                                }
                            }
                            Text(r.present.size.fa(), Modifier.width(52.dp), textAlign = TextAlign.Center, style = MaterialTheme.typography.labelMedium,
                                fontWeight = FontWeight.Bold, color = Accent)
                        }
                    }
                }
                item {
                    Row(Modifier.padding(14.dp), verticalAlignment = Alignment.CenterVertically) {
                        Box(Modifier.size(14.dp).clip(CircleShape).background(Success)); Text("  حاضر   ", style = MaterialTheme.typography.labelSmall, color = TextMuted)
                        Box(Modifier.size(6.dp).clip(CircleShape).background(Danger)); Text("  غایب   ", style = MaterialTheme.typography.labelSmall, color = TextMuted)
                        Box(Modifier.size(7.dp).clip(CircleShape).background(Accent)); Text("  ناهار   ", style = MaterialTheme.typography.labelSmall, color = TextMuted)
                        Text("روزهای گذشته ماه: ${pastDays.fa()}", style = MaterialTheme.typography.labelSmall, color = TextSubtle)
                    }
                }
            }
        }
    }
}
