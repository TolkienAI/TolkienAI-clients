package ai.tolkien.client.ui

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.ColorScheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Shapes
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/** The palette of the web face (tolkienai/web/static/app.css): sage on charcoal, warm paper in light. */
private val DarkScheme = darkColorScheme(
    primary = Color(0xFF6FB39F), onPrimary = Color(0xFF10221D),
    primaryContainer = Color(0xFF24302B), onPrimaryContainer = Color(0xFFE8E6E1),
    secondary = Color(0xFF9AA0A9), onSecondary = Color(0xFF15171A),
    secondaryContainer = Color(0xFF2A2E35), onSecondaryContainer = Color(0xFFE8E6E1),
    tertiary = Color(0xFFF0C060), onTertiary = Color(0xFF3A2F12),
    tertiaryContainer = Color(0xFF3A2F12), onTertiaryContainer = Color(0xFFF0C060),
    background = Color(0xFF15171A), onBackground = Color(0xFFE8E6E1),
    surface = Color(0xFF15171A), onSurface = Color(0xFFE8E6E1),
    surfaceVariant = Color(0xFF1E2126), onSurfaceVariant = Color(0xFF9AA0A9),
    surfaceContainerLowest = Color(0xFF111316), surfaceContainerLow = Color(0xFF1A1D21),
    surfaceContainer = Color(0xFF1E2126), surfaceContainerHigh = Color(0xFF24282E),
    surfaceContainerHighest = Color(0xFF2A2E35),
    outline = Color(0xFF4A4F58), outlineVariant = Color(0xFF343840),
    error = Color(0xFFFF8F85), onError = Color(0xFF3D1C1A),
    errorContainer = Color(0xFF3D1C1A), onErrorContainer = Color(0xFFFF8F85),
)

private val LightScheme = lightColorScheme(
    primary = Color(0xFF2F5D50), onPrimary = Color.White,
    primaryContainer = Color(0xFFE7EFE9), onPrimaryContainer = Color(0xFF1D1F23),
    secondary = Color(0xFF646A73), onSecondary = Color.White,
    secondaryContainer = Color(0xFFECEAE3), onSecondaryContainer = Color(0xFF1D1F23),
    tertiary = Color(0xFF9A5B00), onTertiary = Color.White,
    tertiaryContainer = Color(0xFFFFF4D6), onTertiaryContainer = Color(0xFF9A5B00),
    background = Color(0xFFF6F5F1), onBackground = Color(0xFF1D1F23),
    surface = Color(0xFFF6F5F1), onSurface = Color(0xFF1D1F23),
    surfaceVariant = Color(0xFFFFFFFF), onSurfaceVariant = Color(0xFF646A73),
    surfaceContainerLowest = Color(0xFFFFFFFF), surfaceContainerLow = Color(0xFFFBFAF7),
    surfaceContainer = Color(0xFFFFFFFF), surfaceContainerHigh = Color(0xFFF0EEE8),
    surfaceContainerHighest = Color(0xFFE9E6DD),
    outline = Color(0xFFB5B1A5), outlineVariant = Color(0xFFD9D6CD),
    error = Color(0xFFA3271F), onError = Color.White,
    errorContainer = Color(0xFFFDE8E6), onErrorContainer = Color(0xFFA3271F),
)

/** Colours the Material scheme has no slot for: "ok" green and the warm accent used on sparks. */
@Immutable
class ExtraColors(val ok: Color, val okContainer: Color, val gold: Color)

val LocalExtra = staticCompositionLocalOf { ExtraColors(Color.Unspecified, Color.Unspecified, Color.Unspecified) }

val Mono = FontFamily.Monospace

private val AppTypography = Typography().let { t ->
    t.copy(
        headlineMedium = t.headlineMedium.copy(fontWeight = FontWeight.SemiBold, letterSpacing = (-0.5).sp),
        titleLarge = t.titleLarge.copy(fontWeight = FontWeight.SemiBold),
        titleMedium = t.titleMedium.copy(fontWeight = FontWeight.Medium),
        labelSmall = TextStyle(fontSize = 11.sp, letterSpacing = 0.6.sp, fontWeight = FontWeight.Medium),
    )
}

private val AppShapes = Shapes(
    extraSmall = androidx.compose.foundation.shape.RoundedCornerShape(6.dp),
    small = androidx.compose.foundation.shape.RoundedCornerShape(10.dp),
    medium = androidx.compose.foundation.shape.RoundedCornerShape(14.dp),
    large = androidx.compose.foundation.shape.RoundedCornerShape(20.dp),
    extraLarge = androidx.compose.foundation.shape.RoundedCornerShape(28.dp),
)

@Composable
fun TolkienTheme(dark: Boolean = isSystemInDarkTheme(), content: @Composable () -> Unit) {
    val scheme: ColorScheme = if (dark) DarkScheme else LightScheme
    val extra = if (dark) ExtraColors(Color(0xFF7FD19B), Color(0xFF1B2E23), Color(0xFFF0C060))
    else ExtraColors(Color(0xFF1F6B3A), Color(0xFFE2F0E6), Color(0xFF9A5B00))
    androidx.compose.runtime.CompositionLocalProvider(LocalExtra provides extra) {
        MaterialTheme(colorScheme = scheme, typography = AppTypography, shapes = AppShapes, content = content)
    }
}
