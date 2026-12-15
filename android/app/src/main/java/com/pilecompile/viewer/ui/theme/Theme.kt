package com.pilecompile.viewer.ui.theme

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp
import com.pilecompile.viewer.R

// The desktop app's dark palette and its orange accent
val Accent = Color(0xFFE8920C)
val Background = Color(0xFF141413)
val Surface = Color(0xFF1E1E1C)
val SurfaceVariant = Color(0xFF2A2A27)
val CardBorder = Color(0xFF34342F)
val TextPrimary = Color(0xFFECEAE6)
val TextMuted = Color(0xFFA19D95)
val TextSubtle = Color(0xFF75716A)
val Success = Color(0xFF22C55E)
val Info = Color(0xFF38BDF8)
val Purple = Color(0xFFA78BFA)
val Pink = Color(0xFFF472B6)
val Warning = Color(0xFFF59E0B)
val Danger = Color(0xFFEF4444)
val ChartColors = listOf(Info, Success, Purple, Pink, Accent, Warning, Color(0xFF34D399), Color(0xFFFB7185))
/** One colour per menu section, like the desktop side menu */
val SectionColors = listOf(Accent, Info, Success, Purple, Pink, Warning, Color(0xFF34D399), Color(0xFFFB7185))

val Vazir = FontFamily(Font(R.font.vazirmatn_regular, FontWeight.Normal), Font(R.font.vazirmatn_bold, FontWeight.Bold))

private fun style(size: Int, weight: FontWeight = FontWeight.Normal) =
    TextStyle(fontFamily = Vazir, fontSize = size.sp, fontWeight = weight, lineHeight = (size * 1.6).sp)

private val type = Typography(
    displaySmall = style(30, FontWeight.Bold), headlineSmall = style(22, FontWeight.Bold),
    titleLarge = style(19, FontWeight.Bold), titleMedium = style(16, FontWeight.Bold), titleSmall = style(14, FontWeight.Bold),
    bodyLarge = style(15), bodyMedium = style(14), bodySmall = style(12),
    labelLarge = style(14, FontWeight.Bold), labelMedium = style(12), labelSmall = style(11),
)

@Composable
fun PileCompileTheme(content: @Composable () -> Unit) = MaterialTheme(
    colorScheme = darkColorScheme(
        primary = Accent, onPrimary = Background, primaryContainer = Color(0xFF3D2800), onPrimaryContainer = Color(0xFFFFDDB0),
        secondary = Info, background = Background, onBackground = TextPrimary, surface = Surface, onSurface = TextPrimary,
        surfaceVariant = SurfaceVariant, onSurfaceVariant = TextMuted, outline = CardBorder, outlineVariant = CardBorder,
        surfaceContainer = Surface, surfaceContainerHigh = SurfaceVariant, surfaceContainerLow = Surface,
        error = Danger,
    ),
    typography = type,
    content = content,
)
