package com.pilecompile.viewer.ui

import android.database.sqlite.SQLiteDatabase
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.Saver
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.unit.dp
import com.pilecompile.viewer.data.*
import com.pilecompile.viewer.ui.components.*
import com.pilecompile.viewer.ui.theme.*
import java.time.LocalDate

val PeriodSaver = Saver<Period, List<Any>>(
    save = { listOf(it.s, it.e, it.jy, it.jm) },
    restore = { Period(LocalDate.parse(it[0] as String), LocalDate.parse(it[1] as String), it[2] as Int, it[3] as Int) },
)

/** A menu page. Either a table page (load) or a page with its own screen (screen). */
class Page(
    val id: String, val title: String, val icon: ImageVector,
    val mode: DateMode = DateMode.NONE,
    val sub: String = "",
    val initial: () -> Period = { if (mode == DateMode.DAY) Period.day(LocalDate.now()) else if (mode == DateMode.NONE) Period.ALL else Period.thisMonth() },
    /** Opening period read from the data (e.g. the newest month that has entries), like the desktop. */
    val start: ((SQLiteDatabase) -> Period)? = null,
    val load: ((SQLiteDatabase, Period) -> PageData)? = null,
    val screen: (@Composable (version: Int) -> Unit)? = null,
)

@Composable
fun PageScreen(page: Page, version: Int) {
    page.screen?.let { it(version); return }
    var picked by rememberSaveable(page.id, stateSaver = PeriodSaver) { mutableStateOf(Period.ALL) }
    var chosen by rememberSaveable(page.id) { mutableStateOf(false) }
    var data by remember(page.id) { mutableStateOf<PageData?>(null) }
    var error by remember(page.id) { mutableStateOf<String?>(null) }
    var tab by rememberSaveable(page.id) { mutableIntStateOf(0) }
    LaunchedEffect(page.id) {
        if (!chosen) { picked = page.start?.let { s -> Repo.read(s) } ?: page.initial(); chosen = true }
    }
    val period = picked
    LaunchedEffect(page.id, period, chosen, version) {
        if (!chosen) return@LaunchedEffect
        error = null; data = null
        data = try { Repo.read { page.load!!(it, period) } } catch (e: Exception) { error = e.message ?: e.toString(); null }
    }

    Column(Modifier.fillMaxSize()) {
        if (page.sub.isNotEmpty()) Text(page.sub, Modifier.padding(horizontal = 16.dp, vertical = 4.dp), color = TextSubtle, style = MaterialTheme.typography.labelMedium)
        if (chosen) PeriodBar(page.mode, period, { picked = it })
        val d = data
        when {
            error != null -> Empty("خطا در خواندن اطلاعات: $error")
            d == null -> Box(Modifier.fillMaxWidth().padding(48.dp), Alignment.Center) { CircularProgressIndicator(color = Accent) }
            else -> {
                if (d.kpis.isNotEmpty()) Row(Modifier.horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp, vertical = 6.dp),
                    horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    d.kpis.forEachIndexed { i, (k, v) -> KpiText(k, v, ChartColors[i % ChartColors.size], Modifier.widthIn(min = 140.dp)) }
                }
                d.note?.let { Text(it, Modifier.padding(horizontal = 16.dp, vertical = 4.dp), color = TextMuted, style = MaterialTheme.typography.bodySmall) }
                if (d.tabs.size > 1) Row(Modifier.horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp, vertical = 4.dp),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    d.tabs.forEachIndexed { i, (name, _) -> Chip(name, i == tab) { tab = i } }
                }
                d.tabs.getOrNull(tab.coerceAtMost(d.tabs.lastIndex))?.let { DataTable(it.second, Modifier.weight(1f)) }
            }
        }
    }
}
