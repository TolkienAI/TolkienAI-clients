package ai.tolkien.client.ui

import ai.tolkien.client.api.Avatar
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.RectangleShape
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.unit.Dp
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.sin

/**
 * TolkienAI's mascots: a body, a face and an optional frame, all drawn here in code. The bodies and
 * faces are this app's own designs (the spark comes from the TolkienAI mark). Nothing is an image file.
 */

/** Where the face sits on each body, as a fraction of the drawing, and how big it is. */
private data class FaceSpot(val x: Float, val y: Float, val scale: Float)

private fun spot(body: String) = when (body) {
    "drop" -> FaceSpot(0.5f, 0.60f, 0.9f)
    "leaf" -> FaceSpot(0.47f, 0.55f, 0.85f)
    "bell" -> FaceSpot(0.5f, 0.56f, 0.9f)
    "kite" -> FaceSpot(0.5f, 0.44f, 0.8f)
    "cloud" -> FaceSpot(0.5f, 0.58f, 0.9f)
    "star" -> FaceSpot(0.5f, 0.52f, 0.8f)
    else -> FaceSpot(0.5f, 0.52f, 1f)
}

/** The body outline in an [s] x [s] square at [o]. */
private fun bodyPath(body: String, o: Offset, s: Float): Path {
    fun x(f: Float) = o.x + f * s
    fun y(f: Float) = o.y + f * s
    return Path().apply {
        when (body) {
            "star" -> {
                // the four-point spark of the TolkienAI mark, plumped so a face fits
                moveTo(x(0.5f), y(0.03f))
                cubicTo(x(0.60f), y(0.30f), x(0.70f), y(0.40f), x(0.97f), y(0.5f))
                cubicTo(x(0.70f), y(0.60f), x(0.60f), y(0.70f), x(0.5f), y(0.97f))
                cubicTo(x(0.40f), y(0.70f), x(0.30f), y(0.60f), x(0.03f), y(0.5f))
                cubicTo(x(0.30f), y(0.40f), x(0.40f), y(0.30f), x(0.5f), y(0.03f))
                close()
            }
            "pebble" -> {
                moveTo(x(0.5f), y(0.12f))
                cubicTo(x(0.86f), y(0.10f), x(0.97f), y(0.40f), x(0.92f), y(0.62f))
                cubicTo(x(0.87f), y(0.86f), x(0.66f), y(0.92f), x(0.48f), y(0.92f))
                cubicTo(x(0.24f), y(0.92f), x(0.05f), y(0.82f), x(0.06f), y(0.56f))
                cubicTo(x(0.07f), y(0.30f), x(0.22f), y(0.13f), x(0.5f), y(0.12f))
                close()
            }
            "orb" -> addOval(Rect(x(0.08f), y(0.08f), x(0.92f), y(0.92f)))
            "leaf" -> {
                moveTo(x(0.90f), y(0.08f))
                cubicTo(x(0.92f), y(0.60f), x(0.70f), y(0.92f), x(0.36f), y(0.92f))
                cubicTo(x(0.17f), y(0.92f), x(0.07f), y(0.78f), x(0.08f), y(0.60f))
                cubicTo(x(0.10f), y(0.25f), x(0.45f), y(0.08f), x(0.90f), y(0.08f))
                close()
            }
            "drop" -> {
                moveTo(x(0.5f), y(0.04f))
                cubicTo(x(0.62f), y(0.24f), x(0.88f), y(0.42f), x(0.88f), y(0.62f))
                cubicTo(x(0.88f), y(0.83f), x(0.71f), y(0.96f), x(0.5f), y(0.96f))
                cubicTo(x(0.29f), y(0.96f), x(0.12f), y(0.83f), x(0.12f), y(0.62f))
                cubicTo(x(0.12f), y(0.42f), x(0.38f), y(0.24f), x(0.5f), y(0.04f))
                close()
            }
            "tile" -> addRoundRect(androidx.compose.ui.geometry.RoundRect(x(0.10f), y(0.10f), x(0.90f), y(0.90f), CornerRadius(s * 0.22f)))
            "hex" -> {
                val c = Offset(x(0.5f), y(0.5f)); val r = s * 0.45f
                for (i in 0..5) {
                    val a = PI / 3 * i - PI / 2
                    val p = Offset(c.x + r * cos(a).toFloat(), c.y + r * sin(a).toFloat())
                    if (i == 0) moveTo(p.x, p.y) else lineTo(p.x, p.y)
                }
                close()
            }
            "cloud" -> {
                addOval(Rect(x(0.10f), y(0.38f), x(0.52f), y(0.86f)))
                addOval(Rect(x(0.28f), y(0.16f), x(0.76f), y(0.64f)))
                addOval(Rect(x(0.50f), y(0.36f), x(0.92f), y(0.86f)))
                addRoundRect(androidx.compose.ui.geometry.RoundRect(x(0.22f), y(0.52f), x(0.80f), y(0.88f), CornerRadius(s * 0.16f)))
            }
            "bell" -> {
                moveTo(x(0.5f), y(0.08f))
                cubicTo(x(0.74f), y(0.08f), x(0.80f), y(0.30f), x(0.80f), y(0.52f))
                cubicTo(x(0.80f), y(0.68f), x(0.86f), y(0.76f), x(0.93f), y(0.82f))
                quadraticBezierTo(x(0.95f), y(0.90f), x(0.86f), y(0.90f))
                lineTo(x(0.14f), y(0.90f))
                quadraticBezierTo(x(0.05f), y(0.90f), x(0.07f), y(0.82f))
                cubicTo(x(0.14f), y(0.76f), x(0.20f), y(0.68f), x(0.20f), y(0.52f))
                cubicTo(x(0.20f), y(0.30f), x(0.26f), y(0.08f), x(0.5f), y(0.08f))
                close()
            }
            "kite" -> {
                moveTo(x(0.5f), y(0.04f))
                quadraticBezierTo(x(0.70f), y(0.20f), x(0.88f), y(0.40f))
                quadraticBezierTo(x(0.92f), y(0.45f), x(0.86f), y(0.52f))
                lineTo(x(0.55f), y(0.94f))
                quadraticBezierTo(x(0.5f), y(0.99f), x(0.45f), y(0.94f))
                lineTo(x(0.14f), y(0.52f))
                quadraticBezierTo(x(0.08f), y(0.45f), x(0.12f), y(0.40f))
                quadraticBezierTo(x(0.30f), y(0.20f), x(0.5f), y(0.04f))
                close()
            }
            else -> addOval(Rect(x(0.08f), y(0.08f), x(0.92f), y(0.92f)))
        }
    }
}

/** The extra marks some bodies carry: the acorn's cap, the lantern's handle, the leaf's vein. */
private fun DrawScope.bodyExtras(body: String, o: Offset, s: Float, color: Color, ink: Color) {
    fun p(fx: Float, fy: Float) = Offset(o.x + fx * s, o.y + fy * s)
    when (body) {
        "bell" -> drawCircle(lerpColor(color, Color.Black, 0.30f), s * 0.06f, p(0.5f, 0.94f))
        "leaf" -> drawLine(ink.copy(alpha = 0.18f), p(0.86f, 0.12f), p(0.18f, 0.86f), strokeWidth = s * 0.025f, cap = StrokeCap.Round)
        "star" -> drawCircle(Color(0xFFF0C060), s * 0.045f, p(0.80f, 0.20f))
    }
}

private fun lerpColor(a: Color, b: Color, t: Float) = Color(a.red + (b.red - a.red) * t, a.green + (b.green - a.green) * t,
    a.blue + (b.blue - a.blue) * t, 1f)

/** The ink of the face: [features] "light" / "dark", or the one that reads best on the body. */
fun faceInk(body: Color, features: String): Color = when (features) {
    "light" -> Color(0xFFF7F5F0)
    "dark" -> Color(0xFF17191C)
    else -> if (body.luminance() > 0.45f) Color(0xFF17191C) else Color(0xFFF7F5F0)
}

/** Eyes and mouth for one expression, centred on [c], [u] being one face unit. */
private fun DrawScope.face(expression: String, c: Offset, u: Float, ink: Color, body: Color) {
    val ex = u * 1.15f; val ey = -u * 0.25f
    val left = Offset(c.x - ex, c.y + ey); val right = Offset(c.x + ex, c.y + ey)
    val mouth = Offset(c.x, c.y + u * 0.95f)
    val w = u * 0.32f
    fun dot(at: Offset, r: Float = u * 0.36f) = drawCircle(ink, r, at)
    fun lid(at: Offset, up: Boolean) = drawArc(ink, if (up) 200f else 20f, 140f, false,
        Offset(at.x - u * 0.45f, at.y - u * 0.35f), Size(u * 0.9f, u * 0.7f), style = Stroke(w, cap = StrokeCap.Round))
    fun smile(width: Float = 1f, depth: Float = 0.55f) = drawArc(ink, 20f, 140f, false,
        Offset(mouth.x - u * 0.7f * width, mouth.y - u * depth), Size(u * 1.4f * width, u * depth * 1.6f), style = Stroke(w, cap = StrokeCap.Round))
    fun flat(width: Float = 0.55f) = drawLine(ink, Offset(mouth.x - u * width, mouth.y), Offset(mouth.x + u * width, mouth.y), w, StrokeCap.Round)
    when (expression) {
        "happy" -> { lid(left, up = true); lid(right, up = true); smile() }
        "grin" -> {
            dot(left); dot(right)
            val d = Path().apply {
                moveTo(mouth.x - u * 0.75f, mouth.y - u * 0.2f); lineTo(mouth.x + u * 0.75f, mouth.y - u * 0.2f)
                cubicTo(mouth.x + u * 0.7f, mouth.y + u * 0.75f, mouth.x - u * 0.7f, mouth.y + u * 0.75f, mouth.x - u * 0.75f, mouth.y - u * 0.2f)
                close()
            }
            drawPath(d, ink)
        }
        "curious" -> {
            dot(left, u * 0.30f); dot(right, u * 0.46f)
            drawLine(ink, Offset(right.x - u * 0.45f, right.y - u * 0.85f), Offset(right.x + u * 0.4f, right.y - u * 1.0f), w, StrokeCap.Round)
            drawCircle(ink, u * 0.24f, Offset(mouth.x + u * 0.15f, mouth.y), style = Stroke(w))
        }
        "focused" -> {
            drawLine(ink, Offset(left.x - u * 0.45f, left.y), Offset(left.x + u * 0.45f, left.y), w * 1.3f, StrokeCap.Round)
            drawLine(ink, Offset(right.x - u * 0.45f, right.y), Offset(right.x + u * 0.45f, right.y), w * 1.3f, StrokeCap.Round)
            flat(0.4f)
        }
        "sleepy" -> {
            lid(left, up = false); lid(right, up = false)
            drawCircle(ink, u * 0.18f, mouth, style = Stroke(w * 0.9f))
        }
        "wink" -> { dot(left); lid(right, up = true); smile(0.9f) }
        "surprised" -> {
            drawCircle(ink, u * 0.5f, left); drawCircle(ink, u * 0.5f, right)
            drawCircle(body, u * 0.16f, Offset(left.x + u * 0.16f, left.y - u * 0.16f))
            drawCircle(body, u * 0.16f, Offset(right.x + u * 0.16f, right.y - u * 0.16f))
            drawOval(ink, Offset(mouth.x - u * 0.3f, mouth.y - u * 0.25f), Size(u * 0.6f, u * 0.75f))
        }
        "proud" -> {
            // eyes half-closed, chin up, a one-sided smile
            drawArc(ink, 200f, 140f, false, Offset(left.x - u * 0.45f, left.y - u * 0.2f), Size(u * 0.9f, u * 0.5f), style = Stroke(w, cap = StrokeCap.Round))
            drawArc(ink, 200f, 140f, false, Offset(right.x - u * 0.45f, right.y - u * 0.2f), Size(u * 0.9f, u * 0.5f), style = Stroke(w, cap = StrokeCap.Round))
            drawArc(ink, 10f, 110f, false, Offset(mouth.x - u * 0.2f, mouth.y - u * 0.55f), Size(u * 1.0f, u * 0.8f), style = Stroke(w, cap = StrokeCap.Round))
        }
        "shy" -> {
            dot(left, u * 0.26f); dot(right, u * 0.26f)
            drawCircle(Color(0xFFE88A8A).copy(alpha = 0.55f), u * 0.36f, Offset(left.x - u * 0.35f, left.y + u * 0.75f))
            drawCircle(Color(0xFFE88A8A).copy(alpha = 0.55f), u * 0.36f, Offset(right.x + u * 0.35f, right.y + u * 0.75f))
            smile(0.5f, 0.4f)
        }
        else -> { dot(left); dot(right); smile(0.8f, 0.45f) } // calm
    }
}

/** Draws a mascot into this scope: frame (if any), body, extras and face. */
fun DrawScope.drawMascot(a: Avatar) {
    val s = size.minDimension
    val color = botColor(a.color)
    val framed = a.shape.isNotBlank() && a.shape != "mascot"
    if (framed) {
        val tile = Brush.linearGradient(listOf(color.copy(alpha = 0.34f), color.copy(alpha = 0.16f)), Offset.Zero, Offset(s, s))
        when (a.shape) {
            "circle" -> drawCircle(tile, s / 2, Offset(s / 2, s / 2))
            "square" -> drawRect(tile, size = Size(s, s))
            else -> drawRoundRect(tile, size = Size(s, s), cornerRadius = CornerRadius(s * 0.26f))
        }
    }
    val inner = if (framed) s * 0.72f else s * 0.96f
    val o = Offset((s - inner) / 2, (s - inner) / 2)
    val path = bodyPath(a.body, o, inner)
    drawPath(path, Brush.linearGradient(listOf(lerpColor(color, Color.White, 0.18f), color, lerpColor(color, Color.Black, 0.12f)),
        o, Offset(o.x + inner, o.y + inner)))
    val ink = faceInk(color, a.features)
    bodyExtras(a.body, o, inner, color, ink)
    val sp = spot(a.body)
    face(a.expression, Offset(o.x + sp.x * inner, o.y + sp.y * inner), inner * 0.105f * sp.scale, ink, color)
}

/** Uploaded pictures this phone has fetched (by [Avatar.imageKey]), and how to ask for one. */
class AvatarImages(val images: Map<String, ImageBitmap>, val request: (Avatar) -> Unit)

val LocalAvatarImages = staticCompositionLocalOf { AvatarImages(emptyMap()) {} }

fun frameShape(shape: String, size: Dp): Shape = when (shape) {
    "square" -> RectangleShape
    "rounded" -> RoundedCornerShape(size * 0.26f)
    else -> CircleShape
}

/** The mascot or uploaded picture on its own (no status dot). */
@Composable
fun MascotView(a: Avatar, size: Dp, modifier: Modifier = Modifier) {
    val pictures = LocalAvatarImages.current
    val img = if (a.hasImage) pictures.images[a.imageKey] else null
    if (a.hasImage && img == null) androidx.compose.runtime.LaunchedEffect(a.imageKey) { pictures.request(a) }
    if (img != null) {
        Image(img, null, modifier.size(size).clip(frameShape(a.shape, size)), contentScale = ContentScale.Crop)
    } else if (a.isMascot) {
        Box(modifier.size(size)) { Canvas(Modifier.fillMaxSize()) { drawMascot(a) } }
    } else {
        // a picture still on its way, or a look with no body: the letter tile meanwhile
        BotAvatar(a.color, a.glyph, size, modifier)
    }
}
