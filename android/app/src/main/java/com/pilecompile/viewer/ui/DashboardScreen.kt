package com.pilecompile.viewer.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import com.pilecompile.viewer.data.*
import com.pilecompile.viewer.ui.components.*
import com.pilecompile.viewer.ui.theme.*

private val POURS = listOf("pour_p1_12" to "پارت ۱ – ۱۲م", "pour_p1_15" to "پارت ۱ – ۱۵م", "pour_p2_12" to "پارت ۲ – ۱۲م", "pour_p2_15" to "پارت ۲ – ۱۵م")

@Composable
fun DashboardScreen(version: Int) {
    var period by rememberSaveable(stateSaver = PeriodSaver) { mutableStateOf(Period.thisMonth()) }
    var d by remember { mutableStateOf<Repo.Dash?>(null) }
    LaunchedEffect(period, version) { d = Repo.read { Repo.dashboard(it, period) } }

    LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = 24.dp)) {
        item { PeriodBar(DateMode.RANGE, period, { period = it }) }
        val x = d ?: run { item { Box(Modifier.fillMaxWidth().padding(48.dp), Alignment.Center) { CircularProgressIndicator(color = Accent) } }; return@LazyColumn }

        item {
            val pours = x.pours.values.sum()
            val meters = x.pours.entries.sumOf { (k, v) -> v * if (k.endsWith("_15")) 15 else 12 }
            Column(Modifier.padding(horizontal = 12.dp, vertical = 6.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Kpi("شمع بتن‌ریزی‌شده", pours, Accent, "عدد", Modifier.weight(1f))
                    Kpi("متراژ بتن‌ریزی", meters, Info, "متر", Modifier.weight(1f))
                }
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Kpi("سبد بافته‌شده", x.baskets.values.sum(), Success, "عدد", Modifier.weight(1f))
                    Kpi("پرسنل فعال", x.active, Purple, "نفر", Modifier.weight(1f))
                }
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Kpi("پارت ۱", x.pours.filterKeys { it.startsWith("pour_p1") }.values.sum(), Info, "شمع", Modifier.weight(1f))
                    Kpi("پارت ۲", x.pours.filterKeys { it.startsWith("pour_p2") }.values.sum(), Success, "شمع", Modifier.weight(1f))
                }
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Kpi("نفر-روز حضور", x.presentDays, Pink, "", Modifier.weight(1f))
                    Kpi("نفر-روز پیمانکاران", x.heads.values.sum(), Warning, "", Modifier.weight(1f))
                }
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Kpi("سرویس ایاب‌وذهاب", x.transport, Warning, "", Modifier.weight(1f))
                    if (x.lastDay != null) KpiText("حاضر در ${Jalali.format(x.lastDay)}", x.lastDayPresent.fa() + " نفر", Success, Modifier.weight(1f))
                    else Spacer(Modifier.weight(1f))
                }
            }
        }
        if (x.meals.isNotEmpty()) item {
            Section("آمار روزانه غذا – در بازه") {
                MealRow("تاریخ", "حضور", "ناهار", TextMuted)
                Column(Modifier.heightIn(max = 320.dp).verticalScroll(rememberScrollState())) {
                    x.meals.forEach { MealRow(Jalali.fromIso(it["date"] as String), it["present"].num().fa(), it["lunch"].num().fa()) }
                }
                MealRow("جمع", x.meals.sumOf { it["present"].num() }.fa(), x.meals.sumOf { it["lunch"].num() }.fa(), Accent)
            }
        }
        if (x.monthly.isNotEmpty()) item { Section("بتن‌ریزی ماهانه به تفکیک پارت و طول") { StackedBars(x.monthly, POURS) } }
        if (x.perDay.size > 1) item {
            Section("روند حضور – ۳۰ روز آخر بازه") {
                Sparkline(x.perDay.map { it.second }, Accent, Modifier.fillMaxWidth().height(110.dp))
                Row(Modifier.fillMaxWidth().padding(top = 6.dp)) {
                    Text(Jalali.format(x.perDay.first().first), color = TextSubtle, style = MaterialTheme.typography.labelSmall)
                    Spacer(Modifier.weight(1f))
                    Text("بیشترین: " + x.perDay.maxOf { it.second }.fa() + " نفر", color = TextMuted, style = MaterialTheme.typography.labelSmall)
                    Spacer(Modifier.weight(1f))
                    Text(Jalali.format(x.perDay.last().first), color = TextSubtle, style = MaterialTheme.typography.labelSmall)
                }
            }
        }
        item {
            Section("جزئیات بازه") {
                HBars(POURS.map { (c, t) -> "بتن $t" to (x.pours[c] ?: 0.0) } + POURS.map { (c, t) -> "سبد $t" to (x.baskets[c.replace("pour", "basket")] ?: 0.0) })
            }
        }
        if (x.workforce.isNotEmpty()) item { Section("نیروی فعال به تفکیک پیمانکار") { HBars(x.workforce.toList(), " نفر") } }
        if (x.heads.isNotEmpty()) item { Section("نفر-روز ثبت‌شده در گزارش‌ها") { HBars(x.heads.toList()) } }
        if (x.top.isNotEmpty()) item {
            Section("پرکارترین‌های تولید پرسنل (روز کار)") {
                HBars(x.top.map { it["name"] as String to it["n"].num() }, " روز", listOf(Accent))
            }
        }
        if (x.recent.isNotEmpty()) item {
            Section("فعالیت‌های اخیر") {
                x.recent.forEach { r ->
                    Row(Modifier.padding(vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                        Box(Modifier.size(7.dp).clip(CircleShape).background(Accent))
                        Spacer(Modifier.width(10.dp))
                        Text(Jalali.shamsiText(r["text"] as String?), Modifier.weight(1f), style = MaterialTheme.typography.bodySmall)
                        Text(Jalali.fromIso(r["at"] as String?, true), color = TextSubtle, style = MaterialTheme.typography.labelSmall)
                    }
                    HorizontalDivider(color = CardBorder)
                }
            }
        }
    }
}

@Composable
private fun MealRow(day: String, present: String, lunch: String, color: Color = TextPrimary) {
    Row(Modifier.fillMaxWidth().padding(vertical = 8.dp)) {
        listOf(day, present, lunch).forEach { Text(it, Modifier.weight(1f), color = color, style = MaterialTheme.typography.bodySmall) }
    }
    HorizontalDivider(color = CardBorder)
}
