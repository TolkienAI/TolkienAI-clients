package ai.tolkien.client.voice

import ai.tolkien.client.crew.VoiceNotes
import android.content.Context
import android.media.MediaRecorder
import android.os.Build
import android.os.Handler
import android.os.Looper
import java.io.File

/**
 * Records a voice note to a file in the app's own cache (never uploaded — see [VoiceNotes]).
 * Thin Android glue only: duration formatting and the length cap live in [VoiceNotes] so they
 * stay unit-testable, same split as [AndroidVoiceInputController].
 */
class VoiceNoteRecorder(private val context: Context) {
    private var recorder: MediaRecorder? = null
    private var outFile: File? = null
    private var startedAtMs = 0L
    private val handler = Handler(Looper.getMainLooper())
    private var capRunnable: Runnable? = null

    /** Starts recording to a new cache file. [onCapReached] fires once if the max duration is hit. */
    fun start(onCapReached: () -> Unit): Boolean {
        if (recorder != null) return false
        val dir = File(context.cacheDir, "voice-notes").apply { mkdirs() }
        val file = File(dir, VoiceNotes.fileName(System.currentTimeMillis() / 1000.0))
        val r = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) MediaRecorder(context) else MediaRecorder()
        val ok = runCatching {
            r.setAudioSource(MediaRecorder.AudioSource.MIC)
            r.setOutputFormat(MediaRecorder.OutputFormat.MPEG_4)
            r.setAudioEncoder(MediaRecorder.AudioEncoder.AAC)
            r.setOutputFile(file.absolutePath)
            r.prepare()
            r.start()
        }.isSuccess
        if (!ok) {
            runCatching { r.release() }
            return false
        }
        recorder = r
        outFile = file
        startedAtMs = System.currentTimeMillis()
        val cap = Runnable { onCapReached() }
        capRunnable = cap
        handler.postDelayed(cap, VoiceNotes.MAX_DURATION_SECONDS * 1000L)
        return true
    }

    /** Stops recording and returns the file path and duration in seconds, or null if nothing was recording. */
    fun stop(): Pair<String, Int>? {
        val r = recorder ?: return null
        capRunnable?.let { handler.removeCallbacks(it) }
        capRunnable = null
        val elapsedSeconds = ((System.currentTimeMillis() - startedAtMs) / 1000).toInt()
        runCatching { r.stop() }
        runCatching { r.release() }
        recorder = null
        val path = outFile?.absolutePath
        outFile = null
        return path?.let { it to elapsedSeconds }
    }

    /** Discards the in-progress recording (permission denied mid-flow, screen left, etc.). */
    fun cancel() {
        val r = recorder ?: return
        capRunnable?.let { handler.removeCallbacks(it) }
        capRunnable = null
        runCatching { r.stop() }
        runCatching { r.release() }
        recorder = null
        outFile?.delete()
        outFile = null
    }

    val isRecording: Boolean get() = recorder != null
}
