package ai.tolkien.client.ui

import ai.tolkien.client.R
import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.Bot
import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.RectangleShape
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.unit.Dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import androidx.lifecycle.compose.LocalLifecycleOwner
import kotlinx.coroutines.delay
import java.time.Duration
import java.time.Instant

enum class BuiltInAvatar(val id: String, val label: String, val still: Int) {
    Robot("faces-robot", "Robot", R.drawable.avatar_robot_idle),
    Murmur("letter", "Murmur", R.drawable.avatar_murmur),
    Hollow("faces-hollow", "Hollow", R.drawable.avatar_hollow),
    Facet("faces-facet", "Facet", R.drawable.avatar_facet);

    companion object {
        fun resolve(saved: String?, isChief: Boolean): BuiltInAvatar =
            entries.firstOrNull { it.id == saved } ?: if (isChief && saved.isNullOrEmpty()) Robot else Murmur
    }
}

class AvatarImages(val images: Map<String, ImageBitmap>, val request: (Avatar) -> Unit)

val LocalAvatarImages = staticCompositionLocalOf { AvatarImages(emptyMap()) {} }
val LocalAvatarPick = staticCompositionLocalOf<(String) -> String?> { { null } }
val LocalAnimatedAvatars = staticCompositionLocalOf { true }

@Composable
fun avatarAppearance(botId: String?, isChief: Boolean): BuiltInAvatar =
    BuiltInAvatar.resolve(botId?.let(LocalAvatarPick.current), isChief)

/** Matches desktop AvatarsFor.Letter: explicit glyph first, else first letter of bot name, uppercased. */
fun murmurLetter(glyph: String, botName: String = ""): Char? =
    glyph.trim().firstOrNull()?.uppercaseChar() ?: botName.trim().firstOrNull()?.uppercaseChar()

@androidx.annotation.RawRes
fun avatarMotionClip(appearance: BuiltInAvatar, glyph: String, status: String?, botName: String = ""): Int? = when (appearance) {
    BuiltInAvatar.Robot -> if (status == "typing") R.raw.avatar_motion_robot_typing else RobotState.resolve(status).clip
    BuiltInAvatar.Murmur -> if (status == "failed") null else when (murmurLetter(glyph, botName)) {
        'M' -> R.raw.avatar_motion_murmur_m
        'E' -> R.raw.avatar_motion_murmur_e
        'T' -> R.raw.avatar_motion_murmur_t
        else -> null
    }
    BuiltInAvatar.Hollow, BuiltInAvatar.Facet -> null
}

fun avatarFrame(shape: String, size: Dp): Shape = when (shape) {
    "square" -> RectangleShape
    "rounded" -> RoundedCornerShape(size * 0.26f)
    else -> CircleShape
}

/** The same brief done and failed states the desktop shows after a run. */
fun avatarStatus(bot: Bot, typing: Boolean = false, now: Instant = Instant.now()): String {
    if (bot.status in listOf("working", "running", "queued", "waiting-review")) return bot.status
    if (typing) return "typing"
    val last = bot.lastActivity ?: return bot.status
    val ended = runCatching { Instant.parse(last.at) }.getOrNull() ?: return bot.status
    val age = Duration.between(ended, now)
    if (age < Duration.ofMinutes(-5)) return bot.status
    return when {
        last.status == "done" && age <= Duration.ofMinutes(30) -> "done"
        last.status == "failed" && age <= Duration.ofHours(24) -> "failed"
        else -> bot.status
    }
}

private enum class RobotState(val still: Int, val clip: Int?) {
    Idle(R.drawable.avatar_robot_idle, R.raw.avatar_motion_robot_idle),
    Working(R.drawable.avatar_robot_working, R.raw.avatar_motion_robot_working),
    Thinking(R.drawable.avatar_robot_thinking, R.raw.avatar_motion_robot_thinking),
    Done(R.drawable.avatar_robot_done, R.raw.avatar_motion_robot_done),
    NeedsYou(R.drawable.avatar_robot_needs_you, R.raw.avatar_motion_robot_needs_you),
    Failed(R.drawable.avatar_robot_failed, null);

    companion object {
        fun resolve(status: String?) = when (status) {
            "working", "running", "typing" -> Working
            "thinking", "queued" -> Thinking
            "done" -> Done
            "waiting-review" -> NeedsYou
            "failed" -> Failed
            else -> Idle
        }
    }
}

@Composable
fun BuiltInAvatarArt(
    appearance: BuiltInAvatar,
    size: Dp,
    status: String? = null,
    contentDescription: String? = "${appearance.label} avatar",
) {
    val still = if (appearance == BuiltInAvatar.Robot) RobotState.resolve(status).still else appearance.still
    Image(painterResource(still), contentDescription, Modifier.size(size).clip(CircleShape))
}

@Composable
fun AvatarMotion(appearance: BuiltInAvatar, glyph: String, status: String?, size: Dp, botName: String = "") {
    val clip = avatarMotionClip(appearance, glyph, status, botName) ?: return
    val animatedOn = LocalAnimatedAvatars.current
    val lifecycle = LocalLifecycleOwner.current.lifecycle
    val context = LocalContext.current
    var active by remember(lifecycle) { mutableStateOf(lifecycle.currentState.isAtLeast(Lifecycle.State.RESUMED)) }
    DisposableEffect(lifecycle) {
        val observer = LifecycleEventObserver { _, _ -> active = lifecycle.currentState.isAtLeast(Lifecycle.State.RESUMED) }
        lifecycle.addObserver(observer)
        onDispose { lifecycle.removeObserver(observer) }
    }
    var failed by remember(clip) { mutableStateOf(false) }
    if (!active || failed || !animatedOn || !animationsEnabled(context)) return
    var opened by remember(clip) { mutableStateOf(false) }
    LaunchedEffect(clip, opened) {
        if (!opened) {
            delay(2500)
            failed = true
        }
    }
    androidx.compose.runtime.key(clip) {
        LocalCenterCropVideo(clip, "${appearance.label} animated avatar", onOpened = { opened = true },
            onCompleted = {}, onFailed = { failed = true }, modifier = Modifier.size(size).clip(CircleShape), loop = true)
    }
}
