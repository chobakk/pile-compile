package com.pilecompile.viewer.ui.components

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.pilecompile.viewer.data.fa
import com.pilecompile.viewer.ui.theme.*

/** Headline number that counts up when it appears. */
@Composable
fun Kpi(label: String, value: Double, color: Color, unit: String = "", modifier: Modifier = Modifier) {
    val a = remember { Animatable(0f) }
    LaunchedEffect(value) { a.animateTo(value.toFloat(), tween(900, easing = FastOutSlowInEasing)) }
    KpiBox(label, color, modifier) {
        Row(verticalAlignment = Alignment.Bottom) {
            Text(Math.round(a.value).fa(), style = MaterialTheme.typography.headlineSmall)
            if (unit.isNotEmpty()) Text(" $unit", color = TextMuted, style = MaterialTheme.typography.labelMedium, modifier = Modifier.padding(bottom = 4.dp))
        }
    }
}

/** Headline text value (money, dates) without the count-up. */
@Composable
fun KpiText(label: String, value: String, color: Color, modifier: Modifier = Modifier) =
    KpiBox(label, color, modifier) { Text(value, style = MaterialTheme.typography.titleMedium) }

@Composable
private fun KpiBox(label: String, color: Color, modifier: Modifier, content: @Composable () -> Unit) {
    Column(
        modifier.clip(RoundedCornerShape(16.dp)).background(Surface).border(1.dp, CardBorder, RoundedCornerShape(16.dp))
            .drawBehind { drawRect(Brush.radialGradient(listOf(color.copy(alpha = .16f), Color.Transparent), center = Offset(size.width, 0f), radius = size.width)) }
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(6.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(8.dp).clip(CircleShape).background(color))
            Spacer(Modifier.width(8.dp))
            Text(label, color = TextMuted, style = MaterialTheme.typography.labelMedium, maxLines = 1)
        }
        content()
    }
}

@Composable
fun Section(title: String, modifier: Modifier = Modifier, content: @Composable ColumnScope.() -> Unit) {
    Column(
        modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 6.dp).clip(RoundedCornerShape(16.dp)).background(Surface)
            .border(1.dp, CardBorder, RoundedCornerShape(16.dp)).padding(16.dp)
    ) {
        Text(title, style = MaterialTheme.typography.titleSmall, color = TextMuted)
        Spacer(Modifier.height(12.dp))
        content()
    }
}

/** label — bar — value rows, bars grow in. */
@Composable
fun HBars(data: List<Pair<String, Double>>, unit: String = "", colors: List<Color> = ChartColors) {
    val max = data.maxOfOrNull { it.second }?.takeIf { it > 0 } ?: 1.0
    Column(verticalArrangement = Arrangement.spacedBy(9.dp)) {
        data.forEachIndexed { i, (label, v) ->
            val f by animateFloatAsState((v / max).toFloat(), tween(900), label = "bar")
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(label, Modifier.width(112.dp), style = MaterialTheme.typography.bodySmall, maxLines = 1)
                Box(Modifier.weight(1f).height(12.dp).clip(RoundedCornerShape(6.dp)).background(SurfaceVariant)) {
                    Box(Modifier.fillMaxHeight().fillMaxWidth(f).clip(RoundedCornerShape(6.dp)).background(colors[i % colors.size]))
                }
                Text(v.fa() + unit, Modifier.width(64.dp).padding(start = 8.dp), style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.Bold)
            }
        }
    }
}

/** Area chart of daily values. */
@Composable
fun Sparkline(points: List<Double>, color: Color = Accent, modifier: Modifier = Modifier) {
    if (points.size < 2) return
    val max = points.max().takeIf { it > 0 } ?: 1.0
    val grow by animateFloatAsState(1f, tween(1000), label = "spark")
    Canvas(modifier) {
        val step = size.width / (points.size - 1)
        val pts = points.mapIndexed { i, v -> Offset(size.width - i * step, size.height - (v / max).toFloat() * size.height * .9f * grow) }  // RTL: oldest on the right
        val area = Path().apply { moveTo(pts[0].x, size.height); pts.forEach { lineTo(it.x, it.y) }; lineTo(pts.last().x, size.height); close() }
        drawPath(area, Brush.verticalGradient(listOf(color.copy(alpha = .4f), Color.Transparent)))
        val line = Path().apply { moveTo(pts[0].x, pts[0].y); pts.drop(1).forEach { lineTo(it.x, it.y) } }
        drawPath(line, color, style = Stroke(width = 5f))
        drawCircle(color, 8f, pts.last())
    }
}

/** One stacked bar per month (codes in a fixed order and colour). */
@Composable
fun StackedBars(months: List<Pair<String, Map<String, Double>>>, codes: List<Pair<String, String>>) {
    val max = months.maxOfOrNull { it.second.values.sum() }?.takeIf { it > 0 } ?: 1.0
    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        months.forEach { (label, by) ->
            val total = by.values.sum()
            val grow by animateFloatAsState(1f, tween(900), label = "stack")
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(label, Modifier.width(92.dp), style = MaterialTheme.typography.bodySmall, maxLines = 1)
                Row(Modifier.weight(1f).height(18.dp).clip(RoundedCornerShape(6.dp)).background(SurfaceVariant)) {
                    codes.forEachIndexed { i, (code, _) ->
                        val w = ((by[code] ?: 0.0) / max).toFloat() * grow
                        if (w > 0f) Box(Modifier.fillMaxHeight().weight(w).background(ChartColors[i % ChartColors.size]))
                    }
                    val rest = 1f - (total / max).toFloat() * grow
                    if (rest > 0f) Spacer(Modifier.weight(rest))
                }
                Text(total.fa(), Modifier.width(48.dp).padding(start = 8.dp), style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.Bold)
            }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp), modifier = Modifier.padding(top = 4.dp)) {
            codes.forEachIndexed { i, (_, title) ->
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.size(8.dp).clip(CircleShape).background(ChartColors[i % ChartColors.size]))
                    Spacer(Modifier.width(4.dp))
                    Text(title, color = TextMuted, style = MaterialTheme.typography.labelSmall)
                }
            }
        }
    }
}
