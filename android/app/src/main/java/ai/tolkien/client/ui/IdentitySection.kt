package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.BotUpdate
import androidx.compose.ui.graphics.asImageBitmap
import ai.tolkien.client.crew.Departments
import ai.tolkien.client.crew.AvatarPalette
import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.ByteArrayOutputStream

/** Identity: name, the one-line blurb, the group, and how the bot looks. */
@OptIn(ExperimentalLayoutApi::class, androidx.compose.material3.ExperimentalMaterial3Api::class)
@Composable
fun IdentitySection(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val load = vm.settings.settings
    val settings = load.valueOrNull ?: return SectionPage { Loaded(load, "Identity", { vm.reloadSection() }) {} }
    val bot = settings.bot
    val id = settings.identity
    val opts = id?.options
    val editable = id?.editable ?: if (bot.isChief) listOf("avatar") else listOf("name", "blurb", "avatar")
    val start = settings.look.let { it.copy(color = it.color.ifBlank { "#6fb39f" }, glyph = it.glyph.ifBlank { bot.name.take(1).uppercase() },
        style = it.style.ifBlank { "glyph" }, shape = it.shape.ifBlank { "circle" }, body = it.body.ifBlank { "pebble" },
        expression = it.expression.ifBlank { "calm" }, features = it.features.ifBlank { "light" }) }
    val key = settings.look.toString()
    val savedPick = BuiltInAvatar.resolve(vm.avatarPicks[bot.id], bot.isChief)
    var pickedId by rememberSaveable(bot.id, key, savedPick.id) { mutableStateOf(savedPick.id) }
    val picked = BuiltInAvatar.resolve(pickedId, bot.isChief)
    var name by rememberSaveable(bot.id, bot.name) { mutableStateOf(bot.name) }
    var blurb by rememberSaveable(bot.id, settings.blurb) { mutableStateOf(settings.blurb) }
    var group by rememberSaveable(bot.id, bot.group) { mutableStateOf(bot.group) }
    var color by rememberSaveable(bot.id, key) { mutableStateOf(start.color) }
    var glyph by rememberSaveable(bot.id, key) { mutableStateOf(start.glyph) }
    var showPicture by rememberSaveable(bot.id, key) { mutableStateOf(start.hasImage) }
    var imageNote by remember { mutableStateOf("") }
    var removing by remember { mutableStateOf(false) }
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val maxBytes = opts?.imageMaxBytes?.takeIf { it > 0 } ?: 196_608L
    val pick = rememberLauncherForActivityResult(ActivityResultContracts.PickVisualMedia()) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        imageNote = "Preparing the picture…"
        scope.launch {
            val prepared = withContext(Dispatchers.Default) { runCatching { avatarJpeg(context, uri, maxBytes) }.getOrNull() }
            if (prepared == null) imageNote = "That picture could not be read. Try a PNG, JPEG or WebP."
            else { imageNote = ""; vm.uploadPicture(prepared.first, prepared.second.asImageBitmap(), maxBytes) }
        }
    }
    if (removing) ConfirmDialog("Remove the picture?", "${bot.name} goes back to its built-in avatar.", "Remove", onYes = { vm.removePicture() }, onNo = { removing = false })

    val modern = id != null
    val canPicture = modern && "avatar" in editable
    val look = start.copy(color = color, glyph = glyph.trim(),
        style = if (showPicture) "image" else if (start.hasImage) "glyph" else start.style)
    val lookChanged = color != start.color || glyph.trim() != start.glyph || showPicture != start.hasImage
    val pickChanged = !showPicture && picked != savedPick
    val nameChanged = "name" in editable && name.trim() != bot.name && name.isNotBlank()
    val blurbChanged = "blurb" in editable && blurb.trim() != settings.blurb.trim()
    val groupChanged = group.trim() != bot.group
    val update = BotUpdate(
        name = name.trim().takeIf { nameChanged }, blurb = blurb.trim().takeIf { blurbChanged },
        look = (if (modern) look.copy(imageUrl = "", imageStamp = "") else Avatar(color, glyph.trim())).takeIf { lookChanged && "avatar" in editable },
        group = group.trim().takeIf { groupChanged },
    )

    SectionPage(action = {
        SaveBar(vm, !update.isEmpty || pickChanged, "Save identity") {
            vm.saveBot(update, "Identity saved.", avatarPick = picked.id.takeIf { pickChanged })
        }
    }) {
        Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant), modifier = Modifier.fillMaxWidth()) {
            Column(Modifier.padding(16.dp), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(10.dp)) {
                BotAvatar(look, 132.dp, appearance = picked, botName = name)
                if (canPicture) Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedButton({ pick.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) }, enabled = !vm.working) {
                        Icon(Ico.Upload, null, modifier = Modifier.size(18.dp)); Text("  Upload picture")
                    }
                    if (start.imageUrl.isNotBlank()) TextButton({ removing = true }, enabled = !vm.working) { Text("Remove picture") }
                }
                Faint(imageNote.ifBlank {
                    if (canPicture) "PNG, JPEG or WebP from this phone. It is cropped square and shrunk here, then saved on the service at once."
                    else "Picture uploads need an updated service."
                })
            }
        }

        if ("name" !in editable) Faint(if (bot.isChief) "The chief is TolkienAI: its name and blurb are fixed. Its look and group are yours." else "The service does not let this bot's name change here.")
        else OutlinedTextField(name, { if (it.length <= 32) name = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text("Name") })
        if ("blurb" in editable) OutlinedTextField(blurb, { if (it.length <= 120) blurb = it.replace('\n', ' ') }, Modifier.fillMaxWidth(),
            label = { Text("Blurb — one line on what it is for") }, placeholder = { Text("e.g. drafts and tightens blog posts") }, maxLines = 3,
            supportingText = { Text("Shown on team cards and the team map, and read by the chief when it picks a bot. Standing instructions go in Soul.") })
        GroupPicker(group, Departments.groupNames(vm.crew.bots)) { group = it }

        if ("avatar" in editable) {
            Caps("Built-in avatars")
            FlowRow(Modifier.selectableGroup(), horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp)) {
                BuiltInAvatar.entries.forEach { appearance ->
                    Tile(selected = !showPicture && picked == appearance, label = appearance.label,
                        onClick = { pickedId = appearance.id; showPicture = false }) {
                        BuiltInAvatarArt(appearance, 46.dp, contentDescription = null)
                    }
                }
                if (start.imageUrl.isNotBlank()) {
                    Tile(selected = showPicture, label = "Picture", onClick = { showPicture = true }) {
                        BotAvatar(start.copy(style = "image"), 46.dp, appearance = savedPick)
                    }
                }
            }
            if (!showPicture && picked == BuiltInAvatar.Murmur) {
                OutlinedTextField(glyph, { if (it.length <= 2) glyph = it }, Modifier.width(140.dp),
                    singleLine = true, label = { Text("Letter") })
            }
            Caps("Colour")
            FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                (opts?.colors?.ifEmpty { null } ?: AvatarPalette).forEach { hex ->
                    Box(Modifier.size(36.dp).clip(CircleShape).background(botColor(hex))
                        .border(3.dp, if (hex.equals(color, ignoreCase = true)) cs.onSurface else Color.Transparent, CircleShape)
                        .clickable { color = hex }.semantics { contentDescription = "colour $hex" })
                }
            }
        }

        // The hook for generated avatars: off, with the service's reason. The app never picks a provider.
        SettingCard("Generate with AI", trailing = { Pill(if (id?.generateAvailable == true) "ready" else "off", Tone.Neutral) }) {
            OutlinedTextField("", {}, Modifier.fillMaxWidth(), enabled = false, placeholder = { Text("Describe the look you want") })
            Faint(id?.generateWhy?.ifBlank { null } ?: if (id == null)
                "Off: your service does not offer image generation (it has no bot-settings endpoints yet), and TolkienAI never picks a provider for you."
            else "Off: no image provider is set up on the service, and TolkienAI never picks one for you.")
        }
    }
}

/** A square choice in the builder: a drawing and its label, ringed when picked. */
@Composable
private fun Tile(selected: Boolean, label: String, onClick: () -> Unit, content: @Composable () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Column(Modifier.width(64.dp).clip(RoundedCornerShape(14.dp)).selectable(selected = selected, role = Role.RadioButton, onClick = onClick)
        .border(2.dp, if (selected) cs.primary else Color.Transparent, RoundedCornerShape(14.dp))
        .background(if (selected) cs.primaryContainer else cs.surfaceContainer, RoundedCornerShape(14.dp)).padding(vertical = 6.dp),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(2.dp)) {
        content()
        Text(label, style = MaterialTheme.typography.labelSmall, color = if (selected) cs.primary else cs.onSurfaceVariant, maxLines = 1)
    }
}

/**
 * A picked picture, ready to upload: cropped to the centre square, shrunk to at most 512 px, JPEG — made
 * smaller until it fits [maxBytes]. Returns the bytes and the bitmap (shown at once, before the service answers).
 */
private fun avatarJpeg(context: Context, uri: Uri, maxBytes: Long): Pair<ByteArray, Bitmap>? {
    val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
    context.contentResolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, bounds) }
    if (bounds.outWidth <= 0 || bounds.outHeight <= 0) return null
    var sample = 1
    while (minOf(bounds.outWidth, bounds.outHeight) / (sample * 2) >= 512) sample *= 2
    val src = context.contentResolver.openInputStream(uri)?.use {
        BitmapFactory.decodeStream(it, null, BitmapFactory.Options().apply { inSampleSize = sample })
    } ?: return null
    val side = minOf(src.width, src.height)
    val square = Bitmap.createBitmap(src, (src.width - side) / 2, (src.height - side) / 2, side, side)
    for ((px, quality) in listOf(512 to 88, 384 to 85, 256 to 82, 256 to 70, 192 to 65)) {
        val small = Bitmap.createScaledBitmap(square, minOf(px, side), minOf(px, side), true)
        // A see-through picture is laid on the dark ground first, so JPEG does not turn it black.
        val flat = Bitmap.createBitmap(small.width, small.height, Bitmap.Config.ARGB_8888).also {
            android.graphics.Canvas(it).apply { drawColor(0xFF15171A.toInt()); drawBitmap(small, 0f, 0f, null) }
        }
        val out = ByteArrayOutputStream()
        flat.compress(Bitmap.CompressFormat.JPEG, quality, out)
        if (out.size() <= maxBytes) return out.toByteArray() to flat
    }
    return null
}
