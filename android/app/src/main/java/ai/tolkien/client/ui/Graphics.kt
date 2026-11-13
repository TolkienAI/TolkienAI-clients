package ai.tolkien.client.ui

import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.material3.MaterialTheme
import kotlin.math.cos
import kotlin.math.sin

/** A four-point spark, the small gold accent of the TolkienAI mark. */
private fun DrawScope.spark(center: Offset, r: Float, color: Color) {
    val k = r * 0.28f
    val p = Path().apply {
        moveTo(center.x, center.y - r)
        lineTo(center.x + k, center.y - k); lineTo(center.x + r, center.y); lineTo(center.x + k, center.y + k)
        lineTo(center.x, center.y + r); lineTo(center.x - k, center.y + k); lineTo(center.x - r, center.y)
        lineTo(center.x - k, center.y - k); close()
    }
    drawPath(p, color)
}

/** The mark: a ring, a T, and a spark riding the ring. Same drawing as the launcher icon. */
private fun DrawScope.drawMark(ring: Color, ink: Color, gold: Color, sweep: Float = 0f) {
    val s = size.minDimension
    val c = Offset(size.width / 2, size.height / 2)
    val r = s * 0.40f
    withTransform({ rotate(sweep, c) }) {
        drawCircle(
            brush = Brush.sweepGradient(listOf(ring, ring.copy(alpha = 0.25f), ring), c),
            radius = r, center = c, style = Stroke(width = s * 0.05f),
        )
    }
    val barW = s * 0.07f
    drawRoundRect(ink, Offset(c.x - s * 0.17f, c.y - s * 0.17f), Size(s * 0.34f, barW),
        androidx.compose.ui.geometry.CornerRadius(barW / 3))
    drawRoundRect(ink, Offset(c.x - barW / 2, c.y - s * 0.17f), Size(barW, s * 0.38f),
        androidx.compose.ui.geometry.CornerRadius(barW / 3))
    val a = Math.toRadians(-45.0 + sweep.toDouble())
    spark(Offset(c.x + (r * cos(a)).toFloat(), c.y + (r * sin(a)).toFloat()), s * 0.075f, gold)
}

@Composable
fun BrandMark(size: Dp, modifier: Modifier = Modifier, spinning: Boolean = false) {
    val cs = MaterialTheme.colorScheme
    val gold = LocalExtra.current.gold
    val sweep = if (spinning) {
        rememberInfiniteTransition(label = "mark").animateFloat(
            0f, 360f, infiniteRepeatable(tween(14_000, easing = LinearEasing), RepeatMode.Restart), label = "sweep",
        ).value
    } else 0f
    Canvas(modifier.size(size)) { drawMark(cs.primary, cs.onSurface, gold, sweep) }
}

/** Pairing hero: the mark inside two slowly counter-rotating dashed orbits and a faint glow. */
@Composable
fun PairingHero(size: Dp, modifier: Modifier = Modifier) {
    val cs = MaterialTheme.colorScheme
    val gold = LocalExtra.current.gold
    val t = rememberInfiniteTransition(label = "hero")
    val a = t.animateFloat(0f, 360f, infiniteRepeatable(tween(40_000, easing = LinearEasing)), label = "a").value
    val pulse = t.animateFloat(0.55f, 1f, infiniteRepeatable(tween(3_200), RepeatMode.Reverse), label = "p").value
    Box(modifier.size(size)) {
        Canvas(Modifier.fillMaxSize()) {
            val c = Offset(this.size.width / 2, this.size.height / 2)
            val s = this.size.minDimension
            drawCircle(
                Brush.radialGradient(listOf(cs.primary.copy(alpha = 0.22f * pulse), Color.Transparent), c, s * 0.5f),
                radius = s * 0.5f, center = c,
            )
            val dash = androidx.compose.ui.graphics.PathEffect.dashPathEffect(floatArrayOf(s * 0.012f, s * 0.03f))
            rotate(a, c) { drawCircle(cs.outline, s * 0.47f, c, style = Stroke(s * 0.006f, pathEffect = dash)) }
            rotate(-a * 1.6f, c) { drawCircle(cs.outlineVariant, s * 0.36f, c, style = Stroke(s * 0.006f, pathEffect = dash)) }
            // orbiting dots
            for ((i, rad) in listOf(0.47f, 0.36f).withIndex()) {
                val ang = Math.toRadians((if (i == 0) a else -a * 1.6f).toDouble() + i * 120.0)
                drawCircle(if (i == 0) gold else cs.primary, s * 0.014f,
                    Offset(c.x + (s * rad * cos(ang)).toFloat(), c.y + (s * rad * sin(ang)).toFloat()))
            }
        }
        BrandMark(size * 0.62f, Modifier.align(androidx.compose.ui.Alignment.Center), spinning = true)
    }
}

enum class Illustration { Chat, Approvals, Status }

/** Empty-state art, drawn in code so there are no image assets to license. */
@Composable
fun EmptyIllustration(kind: Illustration, size: Dp = 150.dp, modifier: Modifier = Modifier) {
    val cs = MaterialTheme.colorScheme
    val gold = LocalExtra.current.gold
    val drift = rememberInfiniteTransition(label = "ill").animateFloat(
        0f, 1f, infiniteRepeatable(tween(4_000), RepeatMode.Reverse), label = "d").value
    Canvas(modifier.size(size)) {
        val s = this.size.minDimension
        val c = Offset(this.size.width / 2, this.size.height / 2)
        drawCircle(Brush.radialGradient(listOf(cs.primary.copy(alpha = 0.16f), Color.Transparent), c, s / 2),
            radius = s / 2, center = c)
        drawCircle(cs.outlineVariant, s * 0.42f, c, style = Stroke(s * 0.008f))
        val stroke = Stroke(s * 0.035f, cap = StrokeCap.Round, join = StrokeJoin.Round)
        when (kind) {
            Illustration.Chat -> {
                val bubble = Path().apply {
                    val l = c.x - s * 0.22f; val r = c.x + s * 0.22f; val t = c.y - s * 0.16f; val b = c.y + s * 0.10f
                    moveTo(l + s * 0.06f, t); lineTo(r - s * 0.06f, t); quadraticTo(r, t, r, t + s * 0.06f)
                    lineTo(r, b - s * 0.06f); quadraticTo(r, b, r - s * 0.06f, b)
                    lineTo(c.x - s * 0.02f, b); lineTo(c.x - s * 0.12f, b + s * 0.11f); lineTo(c.x - s * 0.11f, b)
                    lineTo(l + s * 0.06f, b); quadraticTo(l, b, l, b - s * 0.06f)
                    lineTo(l, t + s * 0.06f); quadraticTo(l, t, l + s * 0.06f, t); close()
                }
                drawPath(bubble, cs.primary.copy(alpha = 0.12f))
                drawPath(bubble, cs.primary, style = stroke)
                for (i in -1..1) drawCircle(cs.onSurface, s * 0.022f, Offset(c.x + i * s * 0.1f, c.y - s * 0.03f))
                spark(Offset(c.x + s * 0.27f, c.y - s * 0.24f - drift * s * 0.02f), s * 0.06f, gold)
            }
            Illustration.Approvals -> {
                val shield = Path().apply {
                    moveTo(c.x, c.y - s * 0.26f)
                    lineTo(c.x + s * 0.2f, c.y - s * 0.17f)
                    lineTo(c.x + s * 0.2f, c.y + s * 0.02f)
                    cubicTo(c.x + s * 0.2f, c.y + s * 0.15f, c.x + s * 0.1f, c.y + s * 0.23f, c.x, c.y + s * 0.27f)
                    cubicTo(c.x - s * 0.1f, c.y + s * 0.23f, c.x - s * 0.2f, c.y + s * 0.15f, c.x - s * 0.2f, c.y + s * 0.02f)
                    lineTo(c.x - s * 0.2f, c.y - s * 0.17f); close()
                }
                drawPath(shield, cs.primary.copy(alpha = 0.12f))
                drawPath(shield, cs.primary, style = stroke)
                val tick = Path().apply {
                    moveTo(c.x - s * 0.09f, c.y + s * 0.0f); lineTo(c.x - s * 0.02f, c.y + s * 0.07f)
                    lineTo(c.x + s * 0.1f, c.y - s * 0.07f)
                }
                drawPath(tick, cs.onSurface, style = stroke)
                spark(Offset(c.x - s * 0.30f, c.y - s * 0.20f - drift * s * 0.02f), s * 0.05f, gold)
            }
            Illustration.Status -> {
                val pulse = Path().apply {
                    moveTo(c.x - s * 0.32f, c.y)
                    lineTo(c.x - s * 0.16f, c.y); lineTo(c.x - s * 0.09f, c.y - s * 0.17f)
                    lineTo(c.x + s * 0.02f, c.y + s * 0.17f); lineTo(c.x + s * 0.09f, c.y)
                    lineTo(c.x + s * 0.32f, c.y)
                }
                drawPath(pulse, cs.primary, style = stroke)
                spark(Offset(c.x + s * 0.28f, c.y - s * 0.26f - drift * s * 0.02f), s * 0.055f, gold)
            }
        }
    }
}

/** Faint constellation behind a header: fixed points, so it never shimmers or re-lays out. */
@Composable
fun Constellation(modifier: Modifier = Modifier) {
    val cs = MaterialTheme.colorScheme
    Canvas(modifier) {
        val pts = listOf(0.08f to 0.30f, 0.22f to 0.70f, 0.38f to 0.25f, 0.55f to 0.62f, 0.70f to 0.20f, 0.86f to 0.55f, 0.95f to 0.18f)
            .map { Offset(it.first * size.width, it.second * size.height) }
        for (i in 0 until pts.size - 1) drawLine(cs.primary.copy(alpha = 0.10f), pts[i], pts[i + 1], strokeWidth = 1.2f)
        pts.forEachIndexed { i, p -> drawCircle(cs.primary.copy(alpha = if (i % 3 == 0) 0.5f else 0.25f), if (i % 3 == 0) 3.2f else 2f, p) }
    }
}
