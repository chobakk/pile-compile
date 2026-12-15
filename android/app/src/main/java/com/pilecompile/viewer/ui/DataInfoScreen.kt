package com.pilecompile.viewer.ui

import androidx.compose.foundation.layout.*
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.pilecompile.viewer.data.*
import com.pilecompile.viewer.ui.components.Section
import com.pilecompile.viewer.ui.theme.*
import java.time.LocalDateTime

private fun stamp(t: LocalDateTime?) = t?.let { Jalali.long(it.toLocalDate()) + " · ساعت " + "%02d:%02d".format(it.hour, it.minute).fa() } ?: "—"

/** When the phone's copy was made on Mahmoodi's PC, when it reached this phone, and how far its records go. */
@Composable
fun DataInfoScreen(version: Int) {
    var last by remember { mutableStateOf(emptyList<Pair<String, String>>()) }
    LaunchedEffect(version) {
        last = Repo.read { db ->
            listOf("آخرین حضور و غیاب" to "SELECT MAX(work_date) FROM attendance", "آخرین گزارش پیمانکار" to "SELECT MAX(report_date) FROM daily_report",
                "آخرین تولید پرسنل" to "SELECT MAX(work_date) FROM piecework_entry", "آخرین مساعده" to "SELECT MAX(paid_on) FROM advance",
                "آخرین هزینه" to "SELECT MAX(spent_on) FROM expense", "آخرین تغییر ثبت‌شده" to "SELECT MAX(at) FROM audit_log")
                .map { (t, q) -> t to Jalali.fromIso(db.scalar(q) as String?, withTime = t.contains("تغییر")).ifEmpty { "—" } }
        } ?: emptyList()
    }
    val s = Repo.settings
    Column {
        run {
            Section("اطلاعات روی این گوشی") {
                Line("ساخته‌شده روی رایانه محمودی", remember(version) { stamp(Settings.uploadedAt(s.asset)) })
                Line("دریافت روی گوشی", remember(version) { stamp(Settings.local(s.downloadedAt)) })
                Line("آخرین بررسی گیت‌هاب", stamp(Settings.local(s.checkedAt)))
                Line("حجم روی گوشی", (Repo.local.size / 1024).fa() + " کیلوبایت")
                Text("رایانه محمودی هر ۵ دقیقه که اطلاعات عوض شود نسخه تازه می‌فرستد. برنامه هنگام باز شدن و هر ۵ دقیقه آن را می‌گیرد؛ بدون اینترنت آخرین نسخه نمایش داده می‌شود.",
                    color = TextSubtle, style = MaterialTheme.typography.bodySmall, modifier = Modifier.padding(top = 10.dp))
            }
        }
        if (last.isNotEmpty()) run { Section("تا کجا ثبت شده") { last.forEach { (t, v) -> Line(t, v) } } }
    }
}

@Composable
private fun Line(label: String, value: String) {
    Row(Modifier.fillMaxWidth().padding(vertical = 8.dp)) {
        Text(label, Modifier.weight(1f), color = TextMuted, style = MaterialTheme.typography.bodyMedium)
        Text(value, style = MaterialTheme.typography.bodyMedium)
    }
    HorizontalDivider(color = CardBorder)
}
