package com.pilecompile.viewer.ui.components

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.TableRows
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.pilecompile.viewer.data.*
import com.pilecompile.viewer.ui.theme.*

/** A value as the desktop shows it: Jalali dates, Persian digits, grouped money. */
fun cell(kind: Kind, v: Any?): String = when {
    v == null || v == "" -> ""
    kind == Kind.NUM || kind == Kind.MONEY -> v.num().fa()
    kind == Kind.DATE -> Jalali.fromIso(v.toString())
    kind == Kind.DATETIME -> Jalali.fromIso(v.toString(), withTime = true)
    kind == Kind.BOOL -> if (v == 1L || v == true || v == "1") "✓" else "—"
    else -> Jalali.shamsiText(v.toString())
}

private fun numeric(k: Kind) = k == Kind.NUM || k == Kind.MONEY

@OptIn(ExperimentalFoundationApi::class, ExperimentalMaterial3Api::class)
@Composable
fun DataTable(table: Table, modifier: Modifier = Modifier) {
    var query by rememberSaveable(table.cols) { mutableStateOf("") }
    var sortKey by remember(table.cols) { mutableStateOf<String?>(null) }
    var asc by remember(table.cols) { mutableStateOf(true) }
    var open by remember { mutableStateOf<Rec?>(null) }
    // select box at the start of every row (as on the PC): ticked rows are counted and the totals row adds only them
    val pos = remember(table) { java.util.IdentityHashMap<Rec, Int>().apply { table.rows.forEachIndexed { i, r -> put(r, i) } } }
    var picked by remember(table) { mutableStateOf(setOf<Int>()) }
    val tick = 44.dp

    val rows = remember(table, query, sortKey, asc) {
        val q = query.trim()
        var r = if (q.isEmpty()) table.rows else table.rows.filter { row ->
            table.cols.any { c -> cell(c.kind, row[c.key]).contains(q.fa()) || (row[c.key]?.toString() ?: "").contains(q) }
        }
        sortKey?.let { k ->
            val c = table.cols.first { it.key == k }
            r = if (numeric(c.kind)) r.sortedBy { it[k].num() } else r.sortedBy { it[k]?.toString() ?: "" }
            if (!asc) r = r.reversed()
        }
        r
    }
    val widths: List<Dp> = remember(table) {
        table.cols.map { c ->
            val longest = (listOf(c.title.length) + table.rows.take(300).map { cell(c.kind, it[c.key]).length }).max()
            (longest * 8 + 28).coerceIn(64, 260).dp
        }
    }
    val total = widths.fold(tick) { a, b -> a + b }
    val sel = rows.filter { pos[it] in picked }
    val box: @Composable (Boolean, () -> Unit) -> Unit = { on, flip ->
        Box(Modifier.width(tick), contentAlignment = Alignment.Center) { Checkbox(on, { flip() }, colors = CheckboxDefaults.colors(checkedColor = Accent)) }
    }

    Column(modifier) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            OutlinedTextField(
                value = query, onValueChange = { query = it }, singleLine = true, modifier = Modifier.weight(1f),
                placeholder = { Text("جستجو در جدول…", color = TextSubtle) }, leadingIcon = { Icon(Icons.Default.Search, null, tint = TextMuted) },
                shape = RoundedCornerShape(12.dp), textStyle = MaterialTheme.typography.bodyMedium,
                colors = OutlinedTextFieldDefaults.colors(unfocusedBorderColor = CardBorder, focusedBorderColor = Accent,
                    unfocusedContainerColor = Surface, focusedContainerColor = Surface),
            )
            Spacer(Modifier.width(10.dp))
            Text("${rows.size.fa()} ردیف" + if (sel.isNotEmpty()) " · ${sel.size.fa()} انتخاب‌شده" else "", color = TextMuted, style = MaterialTheme.typography.labelMedium)
        }
        if (table.rows.isEmpty()) {
            Empty(table.empty)
            return@Column
        }
        Box(Modifier.fillMaxSize().padding(horizontal = 8.dp).clip(RoundedCornerShape(12.dp)).border(1.dp, CardBorder, RoundedCornerShape(12.dp))
            .horizontalScroll(rememberScrollState())) {
            LazyColumn(Modifier.width(total).fillMaxHeight()) {
                stickyHeader {
                    Row(Modifier.background(SurfaceVariant), verticalAlignment = Alignment.CenterVertically) {
                        val all = rows.isNotEmpty() && sel.size == rows.size
                        box(all) { picked = if (all) picked - rows.mapNotNull { pos[it] }.toSet() else picked + rows.mapNotNull { pos[it] } }
                        table.cols.forEachIndexed { i, c ->
                            val arrow = if (sortKey == c.key) (if (asc) " ▲" else " ▼") else ""
                            Text(c.title + arrow, Modifier.width(widths[i]).clickable {
                                if (sortKey == c.key) asc = !asc else { sortKey = c.key; asc = true }
                            }.padding(horizontal = 10.dp, vertical = 10.dp), style = MaterialTheme.typography.labelMedium,
                                fontWeight = FontWeight.Bold, color = TextMuted, maxLines = 2)
                        }
                    }
                }
                itemsIndexed(rows) { n, row ->
                    Row(Modifier.background(if (n % 2 == 0) Surface else Background).clickable { open = row }, verticalAlignment = Alignment.CenterVertically) {
                        val p = pos[row] ?: -1
                        box(p in picked) { picked = if (p in picked) picked - p else picked + p }
                        table.cols.forEachIndexed { i, c ->
                            Text(cell(c.kind, row[c.key]), Modifier.width(widths[i]).padding(horizontal = 10.dp, vertical = 9.dp),
                                style = MaterialTheme.typography.bodySmall, maxLines = 2, overflow = TextOverflow.Ellipsis,
                                color = if (c.kind == Kind.MONEY) Accent else TextPrimary)
                        }
                    }
                }
                if (table.cols.any { it.total }) item {
                    Row(Modifier.background(SurfaceVariant)) {
                        Spacer(Modifier.width(tick))
                        table.cols.forEachIndexed { i, c ->
                            Text(if (c.total) sel.ifEmpty { rows }.sumOf { it[c.key].num() }.fa() else if (i == 0) "جمع" else "",
                                Modifier.width(widths[i]).padding(horizontal = 10.dp, vertical = 10.dp),
                                style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.Bold, color = Accent)
                        }
                    }
                }
                item { Spacer(Modifier.height(24.dp)) }
            }
        }
    }

    open?.let { row ->
        ModalBottomSheet(onDismissRequest = { open = null }, containerColor = Surface) {
            LazyColumn(Modifier.padding(horizontal = 20.dp).padding(bottom = 28.dp)) {
                itemsIndexed(table.cols) { _, c ->
                    val v = cell(c.kind, row[c.key])
                    if (v.isNotEmpty()) Column(Modifier.padding(vertical = 7.dp)) {
                        Text(c.title, color = TextMuted, style = MaterialTheme.typography.labelMedium)
                        Text(v, style = MaterialTheme.typography.bodyLarge, color = if (c.kind == Kind.MONEY) Accent else TextPrimary)
                        HorizontalDivider(Modifier.padding(top = 7.dp), color = CardBorder)
                    }
                }
            }
        }
    }
}

@Composable
fun Empty(text: String, modifier: Modifier = Modifier) {
    Column(modifier.fillMaxWidth().padding(48.dp), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Icon(Icons.Default.TableRows, null, tint = TextSubtle, modifier = Modifier.size(42.dp))
        Text(text, color = TextMuted, style = MaterialTheme.typography.bodyMedium)
    }
}
