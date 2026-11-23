package ai.tolkien.client.ui

import android.content.ClipboardManager
import android.content.Context
import android.net.Uri
import android.provider.OpenableColumns
import android.util.Base64
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import ai.tolkien.client.api.AttachmentRules
import ai.tolkien.client.api.ChatAttachment
import ai.tolkien.client.api.VisionDecision
import ai.tolkien.client.api.VisionState
import java.io.ByteArrayOutputStream
import java.util.UUID

/** Reads an image or file URI into a staged [ChatAttachment], enforcing [AttachmentRules]. */
internal fun readAttachmentFromUri(
    context: Context,
    uri: Uri,
    existing: List<ChatAttachment>,
    fallbackMime: String = "application/octet-stream",
): Result<ChatAttachment> = runCatching {
    val resolver = context.contentResolver
    val mime = resolver.getType(uri)?.takeIf { it.isNotBlank() } ?: fallbackMime
    var name = ""
    var reportedSize = -1L
    resolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { c ->
        if (c.moveToFirst()) {
            val nameIdx = c.getColumnIndex(OpenableColumns.DISPLAY_NAME)
            val sizeIdx = c.getColumnIndex(OpenableColumns.SIZE)
            if (nameIdx >= 0) name = c.getString(nameIdx).orEmpty()
            if (sizeIdx >= 0 && !c.isNull(sizeIdx)) reportedSize = c.getLong(sizeIdx)
        }
    }
    if (name.isBlank()) {
        name = uri.lastPathSegment?.substringAfterLast('/')?.ifBlank { null }
            ?: if (mime.startsWith("image/")) "pasted-image.png" else "attachment"
    }
    if (reportedSize > 0L) {
        AttachmentRules.validateAdd(existing, name, mime, reportedSize)?.let { throw IllegalArgumentException(it) }
    }
    val bytes = resolver.openInputStream(uri)?.use { input ->
        val out = ByteArrayOutputStream()
        val buf = ByteArray(16 * 1024)
        var total = 0L
        while (true) {
            val n = input.read(buf)
            if (n < 0) break
            total += n
            if (total > AttachmentRules.MAX_FILE_BYTES) {
                throw IllegalArgumentException(
                    "$name is over the ${AttachmentRules.formatSize(AttachmentRules.MAX_FILE_BYTES)} per-file limit — resize it or share a smaller excerpt.",
                )
            }
            out.write(buf, 0, n)
        }
        out.toByteArray()
    } ?: throw IllegalArgumentException("Could not open $name — try picking it again from your files.")

    AttachmentRules.validateAdd(existing, name, mime, bytes.size.toLong())?.let { throw IllegalArgumentException(it) }

    val textPreview = if (AttachmentRules.isTextLike(name, mime) && bytes.size <= AttachmentRules.MAX_INLINE_TEXT_BYTES) {
        bytes.toString(Charsets.UTF_8)
    } else {
        null
    }
    val encoded = Base64.encodeToString(bytes, Base64.NO_WRAP)
    ChatAttachment(
        id = UUID.randomUUID().toString(),
        name = name,
        mimeType = mime,
        sizeBytes = bytes.size.toLong(),
        base64Data = encoded,
        textPreview = textPreview,
    )
}

/** Checks the Android clipboard for an image URI (e.g. screenshot or copied photo). */
internal fun clipboardImageUri(context: Context): Uri? {
    val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager ?: return null
    val clip = cm.primaryClip ?: return null
    for (i in 0 until clip.itemCount) {
        val uri = clip.getItemAt(i)?.uri ?: continue
        val mime = context.contentResolver.getType(uri).orEmpty()
        if (mime.startsWith("image/", ignoreCase = true) || clip.description.hasMimeType("image/*")) {
            return uri
        }
    }
    return null
}

/** Staged attachment chips rendered above the chat composer, with shape-distinct IMG / FILE badges. */
@Composable
internal fun StagedAttachmentsStrip(
    attachments: List<ChatAttachment>,
    onRemove: (String) -> Unit,
    modifier: Modifier = Modifier,
) {
    if (attachments.isEmpty()) return
    val cs = MaterialTheme.colorScheme
    Row(
        modifier = modifier
            .fillMaxWidth()
            .horizontalScroll(rememberScrollState())
            .padding(horizontal = 12.dp, vertical = 4.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        attachments.forEach { att ->
            Surface(
                color = cs.surfaceContainer,
                shape = RoundedCornerShape(10.dp),
                border = BorderStroke(1.dp, if (att.isImage) cs.primary else cs.outlineVariant),
            ) {
                Row(
                    Modifier.padding(start = 8.dp, end = 2.dp, top = 4.dp, bottom = 4.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                ) {
                    // Distinct shape + text badge (never color alone)
                    Surface(
                        color = if (att.isImage) cs.primaryContainer else cs.surfaceContainerHighest,
                        shape = RoundedCornerShape(4.dp),
                    ) {
                        Row(
                            Modifier.padding(horizontal = 5.dp, vertical = 2.dp),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(3.dp),
                        ) {
                            Icon(
                                if (att.isImage) Ico.Spark else Ico.Doc,
                                contentDescription = null,
                                modifier = Modifier.size(12.dp),
                                tint = if (att.isImage) cs.primary else cs.onSurfaceVariant,
                            )
                            Text(
                                att.kindBadge,
                                style = MaterialTheme.typography.labelSmall,
                                fontWeight = FontWeight.SemiBold,
                                color = if (att.isImage) cs.primary else cs.onSurfaceVariant,
                            )
                        }
                    }
                    Column(Modifier.widthIn(max = 150.dp)) {
                        Text(
                            att.name,
                            style = MaterialTheme.typography.labelMedium,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                        Text(
                            AttachmentRules.formatSize(att.sizeBytes),
                            style = MaterialTheme.typography.labelSmall,
                            color = cs.onSurfaceVariant,
                            maxLines = 1,
                        )
                    }
                    IconButton(
                        onClick = { onRemove(att.id) },
                        modifier = Modifier.size(28.dp).semantics { contentDescription = "Remove ${att.name}" },
                    ) {
                        Icon(Ico.Close, contentDescription = null, modifier = Modifier.size(14.dp), tint = cs.onSurfaceVariant)
                    }
                }
            }
        }
    }
}

/** Shows whether a vision-capable LLM (brain) is active for staged images, or offers direct alternatives. */
@Composable
internal fun VisionStatusBanner(
    decision: VisionDecision,
    onApplySuggested: (String) -> Unit,
    onOpenModelSettings: () -> Unit,
    onRemoveImages: () -> Unit,
    modifier: Modifier = Modifier,
) {
    if (!decision.needed) return
    val cs = MaterialTheme.colorScheme
    val borderColor = when (decision.state) {
        VisionState.ACTIVE_READY -> cs.secondary
        VisionState.AUTO_SWITCHED -> cs.primary
        VisionState.MISSING_VISION_MODEL -> cs.tertiary
        VisionState.NOT_NEEDED -> cs.outlineVariant
    }
    val glyph = when (decision.state) {
        VisionState.ACTIVE_READY -> "✓"   // checkmark shape
        VisionState.AUTO_SWITCHED -> "⇄"  // switch arrows shape
        VisionState.MISSING_VISION_MODEL -> "▲" // triangle alert shape
        VisionState.NOT_NEEDED -> ""
    }
    Surface(
        color = cs.surfaceContainer,
        shape = RoundedCornerShape(10.dp),
        border = BorderStroke(1.dp, borderColor),
        modifier = modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 3.dp),
    ) {
        Column(Modifier.padding(horizontal = 10.dp, vertical = 7.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                Surface(color = cs.surfaceContainerHighest, shape = RoundedCornerShape(4.dp)) {
                    Text(
                        "$glyph ${decision.badge}",
                        Modifier.padding(horizontal = 6.dp, vertical = 2.dp),
                        style = MaterialTheme.typography.labelSmall,
                        fontWeight = FontWeight.SemiBold,
                        color = borderColor,
                    )
                }
                Text(
                    decision.message,
                    style = MaterialTheme.typography.bodySmall,
                    color = cs.onSurfaceVariant,
                    modifier = Modifier.weight(1f),
                )
            }
            if (decision.state == VisionState.AUTO_SWITCHED && decision.suggestedBrain != null) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    TextButton(onClick = { onApplySuggested(decision.suggestedBrain.name) }) {
                        Text("Keep ${decision.effectiveLabel} selected", style = MaterialTheme.typography.labelSmall)
                    }
                }
            } else if (decision.state == VisionState.MISSING_VISION_MODEL) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    TextButton(onClick = onOpenModelSettings) {
                        Text("Open LLM (brain) settings", style = MaterialTheme.typography.labelSmall)
                    }
                    TextButton(onClick = onRemoveImages) {
                        Text("Send text only", style = MaterialTheme.typography.labelSmall)
                    }
                }
            }
        }
    }
}

/** Bottom sheet for attaching an image, picking any file, or pasting an image from the clipboard. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun AttachPickerSheet(
    hasClipboardImage: Boolean,
    onPickImage: () -> Unit,
    onPickFile: () -> Unit,
    onPasteClipboardImage: () -> Unit,
    onDismiss: () -> Unit,
) {
    val cs = MaterialTheme.colorScheme
    ModalBottomSheet(onDismissRequest = onDismiss, containerColor = cs.surfaceContainer) {
        Column(
            Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp).padding(bottom = 20.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Text("Attach to message", style = MaterialTheme.typography.titleMedium)
            Text(
                "Images automatically use an active vision LLM (brain) when one is ready. Up to ${AttachmentRules.MAX_COUNT} files (${AttachmentRules.formatSize(AttachmentRules.MAX_FILE_BYTES)} each).",
                style = MaterialTheme.typography.bodySmall,
                color = cs.onSurfaceVariant,
            )
            AttachActionRow(
                icon = Ico.Spark,
                title = "Photo or image",
                subtitle = "PNG, JPEG, WebP, or screenshot from your device",
                onClick = { onDismiss(); onPickImage() },
            )
            AttachActionRow(
                icon = Ico.Doc,
                title = "File or document",
                subtitle = "Text, code, PDF, JSON, CSV, or logs",
                onClick = { onDismiss(); onPickFile() },
            )
            AttachActionRow(
                icon = Ico.Upload,
                title = if (hasClipboardImage) "Paste image from clipboard (ready)" else "Paste image from clipboard",
                subtitle = if (hasClipboardImage) "An image is on your clipboard right now"
                else "Copy a screenshot or photo first, or pick one above",
                onClick = { onDismiss(); onPasteClipboardImage() },
            )
            Spacer(Modifier.size(4.dp))
        }
    }
}

@Composable
private fun AttachActionRow(
    icon: androidx.compose.ui.graphics.vector.ImageVector,
    title: String,
    subtitle: String,
    onClick: () -> Unit,
) {
    val cs = MaterialTheme.colorScheme
    Surface(
        color = cs.surfaceContainerHigh,
        shape = RoundedCornerShape(12.dp),
        border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).clickable(onClick = onClick),
    ) {
        Row(
            Modifier.padding(horizontal = 14.dp, vertical = 12.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            Icon(icon, contentDescription = null, tint = cs.primary, modifier = Modifier.size(20.dp))
            Column(Modifier.weight(1f)) {
                Text(title, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold)
                Text(subtitle, style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant)
            }
        }
    }
}
