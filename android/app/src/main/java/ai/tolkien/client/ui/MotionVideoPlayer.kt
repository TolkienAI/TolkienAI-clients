package ai.tolkien.client.ui

import ai.tolkien.client.R
import android.content.Context
import android.graphics.Matrix
import android.graphics.SurfaceTexture
import android.media.MediaPlayer
import android.provider.Settings
import android.view.Surface
import android.view.TextureView
import androidx.annotation.RawRes
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import kotlinx.coroutines.delay

/** Flat charcoal backdrop matching both Fable motion videos (#15171A) so they sit flush. */
private val MotionBackdrop = Color(0xFF15171A)
private val MotionText = Color(0xFFE8E6E1)
private val MotionMuted = Color(0xFF94908A)
private val MotionGold = Color(0xFFF0C060)
private val MotionOnGold = Color(0xFF1B1406)

/** Scale factors applied to a TextureView (pivoted at its center) to center-crop a video with zero letterboxing. */
data class CropScale(val scaleX: Float, val scaleY: Float)

object CenterCropMath {
    /**
     * Computes TextureView scale factors pivoted at (viewWidth / 2, viewHeight / 2).
     *
     * TextureView stretches the video buffer to fill its bounds by default. Multiplying the
     * over-compressed axis by (videoAspect / viewAspect) — or (viewAspect / videoAspect) on
     * ultra-wide screens — restores uniform 1:1 pixel aspect while filling 100% of the screen
     * and cropping only the outer margins (no letterboxing).
     *
     * For 1920x1080 landscape video on a 9:16 portrait phone (e.g. 1080x1920), the visible
     * horizontal slice is 607.5 px (~608 px), matching the center-safe guide of both videos.
     */
    fun computeScale(viewWidth: Int, viewHeight: Int, videoWidth: Int, videoHeight: Int): CropScale {
        if (viewWidth <= 0 || viewHeight <= 0 || videoWidth <= 0 || videoHeight <= 0) {
            return CropScale(1f, 1f)
        }
        val viewAspect = viewWidth.toFloat() / viewHeight.toFloat()
        val videoAspect = videoWidth.toFloat() / videoHeight.toFloat()
        return if (videoAspect > viewAspect) {
            CropScale(scaleX = videoAspect / viewAspect, scaleY = 1f)
        } else {
            CropScale(scaleX = 1f, scaleY = viewAspect / videoAspect)
        }
    }

    /** Source video width (in pixels) visible horizontally after center-cropping to the view. */
    fun visibleSourceWidth(viewWidth: Int, viewHeight: Int, videoWidth: Int, videoHeight: Int): Float {
        if (viewWidth <= 0 || viewHeight <= 0 || videoWidth <= 0 || videoHeight <= 0) return 0f
        val scale = computeScale(viewWidth, viewHeight, videoWidth, videoHeight)
        return videoWidth.toFloat() / scale.scaleX
    }
}

/** Pure playback phase machine for splash & onboarding videos (silent fallback on any failure). */
enum class MotionPlaybackPhase { Loading, Playing, Completed, Fallback }

object MotionPlaybackRules {
    fun initial(animationsEnabled: Boolean): MotionPlaybackPhase =
        if (animationsEnabled) MotionPlaybackPhase.Loading else MotionPlaybackPhase.Fallback

    fun onOpened(current: MotionPlaybackPhase): MotionPlaybackPhase =
        if (current == MotionPlaybackPhase.Loading) MotionPlaybackPhase.Playing else current

    fun onCompleted(current: MotionPlaybackPhase): MotionPlaybackPhase =
        if (current == MotionPlaybackPhase.Playing || current == MotionPlaybackPhase.Loading) MotionPlaybackPhase.Completed else current

    /** No-hard-no: any error or open timeout transitions silently to Fallback with zero error string. */
    fun onFailed(): MotionPlaybackPhase = MotionPlaybackPhase.Fallback

    fun onOpenTimeout(current: MotionPlaybackPhase): MotionPlaybackPhase =
        if (current == MotionPlaybackPhase.Loading) MotionPlaybackPhase.Fallback else current
}

internal fun animationsEnabled(context: Context): Boolean = runCatching {
    Settings.Global.getFloat(context.contentResolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) > 0f
}.getOrDefault(true)

/**
 * Plays a local bundled raw MP4 resource using Android's built-in MediaPlayer + TextureView with
 * exact center-crop scaling. No URLs, no network, no external dependencies, no audio focus theft.
 * Any error or exception invokes [onFailed] silently.
 */
@Composable
fun LocalCenterCropVideo(
    @RawRes rawResId: Int,
    contentDescription: String,
    onOpened: () -> Unit,
    onCompleted: () -> Unit,
    onFailed: () -> Unit,
    modifier: Modifier = Modifier,
    loop: Boolean = false,
) {
    val latestOnOpened by rememberUpdatedState(onOpened)
    val latestOnCompleted by rememberUpdatedState(onCompleted)
    val latestOnFailed by rememberUpdatedState(onFailed)

    val holder = remember(rawResId, loop) { MediaPlayerHolder(rawResId, loop) }

    DisposableEffect(holder) {
        onDispose { holder.release() }
    }

    AndroidView(
        modifier = modifier.semantics { this.contentDescription = contentDescription },
        factory = { ctx ->
            TextureView(ctx).apply {
                isOpaque = false
                surfaceTextureListener = object : TextureView.SurfaceTextureListener {
                    override fun onSurfaceTextureAvailable(surface: SurfaceTexture, width: Int, height: Int) {
                        holder.attach(
                            context = ctx,
                            textureView = this@apply,
                            surfaceTexture = surface,
                            viewWidth = width,
                            viewHeight = height,
                            onOpened = { latestOnOpened() },
                            onCompleted = { latestOnCompleted() },
                            onFailed = { latestOnFailed() },
                        )
                    }

                    override fun onSurfaceTextureSizeChanged(surface: SurfaceTexture, width: Int, height: Int) {
                        holder.updateTransform(this@apply, width, height)
                    }

                    override fun onSurfaceTextureDestroyed(surface: SurfaceTexture): Boolean {
                        holder.release()
                        return true
                    }

                    override fun onSurfaceTextureUpdated(surface: SurfaceTexture) = Unit
                }
            }
        },
    )
}

private class MediaPlayerHolder(@RawRes private val rawResId: Int, private val loop: Boolean) {
    private var player: MediaPlayer? = null
    private var surface: Surface? = null
    private var videoWidth: Int = 0
    private var videoHeight: Int = 0
    private var viewWidth: Int = 0
    private var viewHeight: Int = 0
    private var failedNotified: Boolean = false

    fun attach(
        context: Context,
        textureView: TextureView,
        surfaceTexture: SurfaceTexture,
        viewWidth: Int,
        viewHeight: Int,
        onOpened: () -> Unit,
        onCompleted: () -> Unit,
        onFailed: () -> Unit,
    ) {
        release()
        this.viewWidth = viewWidth
        this.viewHeight = viewHeight
        failedNotified = false

        val mp = MediaPlayer()
        val surf = Surface(surfaceTexture)
        player = mp
        surface = surf

        try {
            val afd = context.resources.openRawResourceFd(rawResId)
            if (afd == null) {
                failSilently(onFailed)
                return
            }
            afd.use {
                mp.setDataSource(it.fileDescriptor, it.startOffset, it.length)
            }
            mp.setSurface(surf)
            mp.setVolume(0f, 0f)
            mp.isLooping = loop
            mp.setOnVideoSizeChangedListener { _, w, h ->
                videoWidth = w
                videoHeight = h
                updateTransform(textureView, this.viewWidth, this.viewHeight)
            }
            mp.setOnPreparedListener { ready ->
                videoWidth = ready.videoWidth
                videoHeight = ready.videoHeight
                updateTransform(textureView, this.viewWidth, this.viewHeight)
                runCatching {
                    ready.start()
                    onOpened()
                }.onFailure {
                    failSilently(onFailed)
                }
            }
            mp.setOnCompletionListener {
                onCompleted()
            }
            mp.setOnErrorListener { _, _, _ ->
                // Return true so Android never pops up a default media error dialog.
                failSilently(onFailed)
                true
            }
            mp.prepareAsync()
        } catch (_: Throwable) {
            failSilently(onFailed)
        }
    }

    fun updateTransform(textureView: TextureView, width: Int, height: Int) {
        viewWidth = width
        viewHeight = height
        if (width <= 0 || height <= 0 || videoWidth <= 0 || videoHeight <= 0) return
        val crop = CenterCropMath.computeScale(width, height, videoWidth, videoHeight)
        val matrix = Matrix().apply {
            setScale(crop.scaleX, crop.scaleY, width / 2f, height / 2f)
        }
        textureView.post { textureView.setTransform(matrix) }
    }

    private fun failSilently(onFailed: () -> Unit) {
        release()
        if (!failedNotified) {
            failedNotified = true
            onFailed()
        }
    }

    fun release() {
        val mp = player
        player = null
        runCatching { mp?.stop() }
        runCatching { mp?.reset() }
        runCatching { mp?.release() }
        val s = surface
        surface = null
        runCatching { s?.release() }
    }
}

/**
 * Full-screen launch splash playing the bundled Fable splash video (`res/raw/tolkienai_splash.mp4`,
 * 4.0 s, center-cropped for portrait). Tap anywhere to skip immediately. Falls back silently to the
 * static TolkienAI mark on any playback failure or reduced-motion setting.
 */
@Composable
fun SplashMotionOverlay(onDismiss: () -> Unit) {
    val context = LocalContext.current
    var phase by remember { mutableStateOf(MotionPlaybackRules.initial(animationsEnabled(context))) }
    val latestDismiss by rememberUpdatedState(onDismiss)

    // Open watchdog: if MediaPlayer does not open promptly, switch silently to static splash art.
    LaunchedEffect(phase) {
        when (phase) {
            MotionPlaybackPhase.Loading -> {
                delay(950)
                phase = MotionPlaybackRules.onOpenTimeout(phase)
            }
            MotionPlaybackPhase.Fallback -> {
                delay(1_300)
                latestDismiss()
            }
            MotionPlaybackPhase.Completed -> {
                delay(150)
                latestDismiss()
            }
            MotionPlaybackPhase.Playing -> Unit
        }
    }

    // Hard cap so launch is never blocked behind the splash overlay.
    LaunchedEffect(Unit) {
        delay(4_500)
        latestDismiss()
    }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(MotionBackdrop)
            .clickable(onClickLabel = "Skip splash", role = Role.Button) { latestDismiss() }
            .semantics { contentDescription = "TolkienAI is starting. Tap to skip." },
    ) {
        if (phase != MotionPlaybackPhase.Fallback) {
            LocalCenterCropVideo(
                rawResId = R.raw.tolkienai_splash,
                contentDescription = "TolkienAI launch video",
                onOpened = { phase = MotionPlaybackRules.onOpened(phase) },
                onCompleted = { phase = MotionPlaybackRules.onCompleted(phase) },
                onFailed = { phase = MotionPlaybackRules.onFailed() },
                modifier = Modifier.fillMaxSize(),
            )
        } else {
            StaticSplashFallback(Modifier.align(Alignment.Center))
        }

        Text(
            text = "Tap to skip",
            color = MotionMuted,
            style = MaterialTheme.typography.labelMedium,
            modifier = Modifier
                .align(Alignment.BottomCenter)
                .safeDrawingPadding()
                .padding(bottom = 24.dp),
        )
    }
}

@Composable
private fun StaticSplashFallback(modifier: Modifier = Modifier) {
    Column(
        modifier = modifier.padding(32.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        BrandMark(112.dp)
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("Tolkien", color = MotionText, fontSize = 30.sp, fontWeight = FontWeight.SemiBold)
            Text("AI", color = MotionGold, fontSize = 30.sp, fontWeight = FontWeight.SemiBold)
        }
    }
}

/**
 * Full-screen onboarding experience playing the bundled Fable onboarding video
 * (`res/raw/tolkienai_onboarding.mp4`, 11.8 s, center-cropped for portrait). Always shows a visible
 * Skip control; on failure or reduced-motion falls back silently to static onboarding copy.
 */
@Composable
fun OnboardingMotionOverlay(onDone: () -> Unit) {
    val context = LocalContext.current
    var replayKey by remember { mutableIntStateOf(0) }
    var phase by remember(replayKey) { mutableStateOf(MotionPlaybackRules.initial(animationsEnabled(context))) }
    val latestDone by rememberUpdatedState(onDone)

    LaunchedEffect(phase, replayKey) {
        if (phase == MotionPlaybackPhase.Loading) {
            delay(1_200)
            phase = MotionPlaybackRules.onOpenTimeout(phase)
        }
    }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(MotionBackdrop)
            .semantics { contentDescription = "TolkienAI onboarding" },
    ) {
        if (phase != MotionPlaybackPhase.Fallback) {
            androidx.compose.runtime.key(replayKey) {
                LocalCenterCropVideo(
                    rawResId = R.raw.tolkienai_onboarding,
                    contentDescription = "TolkienAI onboarding video",
                    onOpened = { phase = MotionPlaybackRules.onOpened(phase) },
                    onCompleted = { phase = MotionPlaybackRules.onCompleted(phase) },
                    onFailed = { phase = MotionPlaybackRules.onFailed() },
                    modifier = Modifier.fillMaxSize(),
                )
            }
        } else {
            StaticOnboardingFallback(
                onContinue = latestDone,
                modifier = Modifier.align(Alignment.Center),
            )
        }

        // Visible Skip control at top-right safe area while playing/loading
        if (phase != MotionPlaybackPhase.Fallback) {
            Row(
                modifier = Modifier
                    .align(Alignment.TopEnd)
                    .safeDrawingPadding()
                    .padding(horizontal = 16.dp, vertical = 12.dp),
            ) {
                OutlinedButton(
                    onClick = latestDone,
                    shape = RoundedCornerShape(50),
                    border = BorderStroke(1.dp, Color(0xFF4A4F58)),
                    colors = ButtonDefaults.outlinedButtonColors(
                        containerColor = Color(0xCC15171A),
                        contentColor = MotionText,
                    ),
                    modifier = Modifier.semantics { contentDescription = "Skip onboarding video" },
                ) {
                    Text(if (phase == MotionPlaybackPhase.Completed) "Continue" else "Skip")
                }
            }
        }

        // Bottom controls once the 11.8 s video completes so the user lands smoothly on the CTA
        if (phase == MotionPlaybackPhase.Completed) {
            Column(
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .fillMaxWidth()
                    .safeDrawingPadding()
                    .padding(horizontal = 24.dp, vertical = 28.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                Button(
                    onClick = latestDone,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = MotionGold,
                        contentColor = MotionOnGold,
                    ),
                    shape = RoundedCornerShape(50),
                    modifier = Modifier.fillMaxWidth().height(50.dp),
                ) {
                    Text("Get started", fontWeight = FontWeight.SemiBold)
                }
                TextButton(onClick = { replayKey++ }) {
                    Text("Replay video", color = MotionMuted)
                }
            }
        }
    }
}

@Composable
private fun StaticOnboardingFallback(onContinue: () -> Unit, modifier: Modifier = Modifier) {
    Column(
        modifier = modifier
            .fillMaxWidth()
            .safeDrawingPadding()
            .padding(horizontal = 32.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        BrandMark(88.dp)
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("Tolkien", color = MotionText, fontSize = 28.sp, fontWeight = FontWeight.SemiBold)
            Text("AI", color = MotionGold, fontSize = 28.sp, fontWeight = FontWeight.SemiBold)
        }
        Spacer(Modifier.height(6.dp))
        Text(
            "Your own AI team.",
            color = MotionText,
            style = MaterialTheme.typography.titleLarge,
            textAlign = TextAlign.Center,
        )
        Text(
            "On hardware you own. Nothing is kept anywhere but your home.",
            color = MotionMuted,
            style = MaterialTheme.typography.bodyMedium,
            textAlign = TextAlign.Center,
        )
        Spacer(Modifier.height(18.dp))
        Button(
            onClick = onContinue,
            colors = ButtonDefaults.buttonColors(
                containerColor = MotionGold,
                contentColor = MotionOnGold,
            ),
            shape = RoundedCornerShape(50),
            modifier = Modifier.fillMaxWidth().height(50.dp),
        ) {
            Text("Get started", fontWeight = FontWeight.SemiBold)
        }
    }
}
