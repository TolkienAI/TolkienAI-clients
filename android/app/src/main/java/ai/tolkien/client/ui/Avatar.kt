package ai.tolkien.client.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.size
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.sp

/** "#rrggbb" from the service as a colour; sage if it cannot be read. */
fun botColor(hex: String): Color {
    val h = hex.trim().removePrefix("#")
    val v = if (h.length == 6) h.toLongOrNull(16) else null
    return if (v == null) Color(0xFF6FB39F) else Color(0xFF000000 or v)
}

/**
 * A bot's avatar, drawn here from its colour and glyph: a soft tinted tile, an open ring in the bot's
 * colour, the glyph in the middle, and a status dot. No image files anywhere.
 * [status] is the bot's status word; null draws no dot.
 */
@Composable
fun BotAvatar(avatar: ai.tolkien.client.api.Avatar, size: Dp, modifier: Modifier = Modifier, status: String? = null) {
    if (!avatar.isMascot && !avatar.hasImage) return BotAvatar(avatar.color, avatar.glyph, size, modifier, status)
    // (a picture still loading falls back to the letter inside MascotView)
    val cs = MaterialTheme.colorScheme
    val dot = statusDot(status, botColor(avatar.color))
    val ground = cs.background
    Box(modifier.size(size), contentAlignment = Alignment.Center) {
        MascotView(avatar, size)
        if (dot != null) Canvas(Modifier.fillMaxSize()) {
            val s = this.size.minDimension
            val c = Offset(s * 0.88f, s * 0.88f)
            drawCircle(ground, s * 0.16f, c)
            drawCircle(dot, s * 0.105f, c)
        }
    }
}

@Composable
private fun statusDot(status: String?, tint: Color): Color? {
    val cs = MaterialTheme.colorScheme
    return when (status) {
        null -> null
        "working", "running" -> tint
        "waiting-review" -> cs.tertiary
        "queued" -> cs.onSurfaceVariant
        else -> cs.outline
    }
}

@Composable
fun BotAvatar(color: String, glyph: String, size: Dp, modifier: Modifier = Modifier, status: String? = null) {
    val tint = botColor(color)
    val cs = MaterialTheme.colorScheme
    val dot = statusDot(status, tint)
    val ground = cs.background
    Box(modifier.size(size), contentAlignment = Alignment.Center) {
        Canvas(Modifier.fillMaxSize()) {
            val s = this.size.minDimension
            val r = CornerRadius(s * 0.3f)
            drawRoundRect(Brush.linearGradient(listOf(tint.copy(alpha = 0.34f), tint.copy(alpha = 0.14f)),
                Offset.Zero, Offset(s, s)), cornerRadius = r)
            // an open ring: three quarters of a circle, as on the TolkienAI mark
            val w = s * 0.055f
            drawArc(tint, startAngle = -30f, sweepAngle = 285f, useCenter = false, topLeft = Offset(s * 0.13f, s * 0.13f),
                size = Size(s * 0.74f, s * 0.74f), style = Stroke(w, cap = StrokeCap.Round))
            if (dot != null) {
                val c = Offset(s * 0.88f, s * 0.88f)
                drawCircle(ground, s * 0.16f, c)
                drawCircle(dot, s * 0.105f, c)
            }
        }
        Text(glyph.ifBlank { "?" }, color = tint, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center, maxLines = 1,
            fontSize = (size.value * (if (glyph.length > 1 && glyph.all { it.code < 0x2000 }) 0.30f else 0.40f)).sp)
    }
}
