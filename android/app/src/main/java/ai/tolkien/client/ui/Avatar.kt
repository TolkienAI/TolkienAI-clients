package ai.tolkien.client.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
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
import ai.tolkien.client.crew.MascotReactionEngine
import ai.tolkien.client.crew.MascotReactionKind
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.layout.offset
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.draw.scale
import androidx.compose.ui.draw.clip
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/** "#rrggbb" from the service as a colour; sage if it cannot be read. */
fun botColor(hex: String): Color {
    val h = hex.trim().removePrefix("#")
    val v = if (h.length == 6) h.toLongOrNull(16) else null
    return if (v == null) Color(0xFF6FB39F) else Color(0xFF000000 or v)
}

/** A bot's uploaded picture or its built-in avatar, with an optional status dot. */
@Composable
fun BotAvatar(
    avatar: ai.tolkien.client.api.Avatar,
    size: Dp,
    modifier: Modifier = Modifier,
    status: String? = null,
    botId: String? = null,
    isChief: Boolean = false,
    animate: Boolean = false,
    appearance: BuiltInAvatar = avatarAppearance(botId, isChief),
    botName: String = "",
) {
    val pictures = LocalAvatarImages.current
    val img = if (avatar.hasImage) pictures.images[avatar.imageKey] else null
    if (avatar.hasImage && img == null) LaunchedEffect(avatar.imageKey) { pictures.request(avatar) }
    val dot = statusDot(status, botColor(avatar.color))
    val ground = MaterialTheme.colorScheme.background
    Box(modifier.size(size), contentAlignment = Alignment.Center) {
        if (img != null) {
            Image(img, "${botName.ifBlank { "Bot" }} picture",
                Modifier.fillMaxSize().clip(avatarFrame(avatar.shape, size)), contentScale = ContentScale.Crop)
        } else {
            BuiltInAvatarArt(appearance, size, status)
            if (animate && !avatar.hasImage) AvatarMotion(appearance, avatar.glyph, status, size, botName = botName)
        }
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
        "working", "running", "typing" -> tint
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

/**
 * Silent animated wrapper around [BotAvatar] for live mascot reactions.
 * Performs zero animation work when [reaction] is [MascotReactionKind.Idle].
 */
@Composable
fun AnimatedBotAvatar(
    avatar: ai.tolkien.client.api.Avatar,
    size: Dp,
    reaction: MascotReactionKind,
    modifier: Modifier = Modifier,
    status: String? = null,
    botId: String? = null,
    isChief: Boolean = false,
) {
    val spec = MascotReactionEngine.specFor(reaction)
    if (!spec.shouldAnimate) {
        BotAvatar(avatar, size, modifier, status, botId, isChief)
        return
    }
    if (spec.isLooping) {
        val transition = rememberInfiniteTransition(label = "mascot_loop_${reaction.name}")
        val half = (spec.durationMs / 2).coerceAtLeast(180)
        val scale by transition.animateFloat(
            initialValue = 1f,
            targetValue = spec.scalePeak,
            animationSpec = infiniteRepeatable(tween(half, easing = FastOutSlowInEasing), RepeatMode.Reverse),
            label = "mascot_scale",
        )
        val dy by transition.animateFloat(
            initialValue = 0f,
            targetValue = spec.offsetYDp,
            animationSpec = infiniteRepeatable(tween(half, easing = FastOutSlowInEasing), RepeatMode.Reverse),
            label = "mascot_dy",
        )
        BotAvatar(avatar, size, modifier.scale(scale).offset(y = dy.dp), status, botId, isChief)
    } else {
        val scale = remember(reaction) { Animatable(1f) }
        val dx = remember(reaction) { Animatable(0f) }
        LaunchedEffect(reaction) {
            if (reaction == MascotReactionKind.Problem) {
                val amp = spec.shakeXDp
                dx.animateTo(-amp, tween(70))
                dx.animateTo(amp, tween(90))
                dx.animateTo(-amp * 0.5f, tween(80))
                dx.animateTo(0f, tween(70))
            } else {
                val half = (spec.durationMs / 2).coerceAtLeast(150)
                scale.animateTo(spec.scalePeak, tween(half, easing = FastOutSlowInEasing))
                scale.animateTo(1f, tween(half, easing = FastOutSlowInEasing))
            }
        }
        BotAvatar(avatar, size, modifier.scale(scale.value).offset(x = dx.value.dp), status, botId, isChief)
    }
}
