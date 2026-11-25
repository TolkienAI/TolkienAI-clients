package ai.tolkien.client.ui

import ai.tolkien.client.api.Approval
import ai.tolkien.client.crew.ChatItem
import ai.tolkien.client.crew.ChatWidgetParser
import ai.tolkien.client.crew.MentionHint
import ai.tolkien.client.crew.Times
import ai.tolkien.client.crew.Transcript
import ai.tolkien.client.crew.VoiceNotes
import ai.tolkien.client.voice.AndroidVoiceInputController
import ai.tolkien.client.voice.ConversationModeSession
import ai.tolkien.client.voice.ConversationPhase
import ai.tolkien.client.voice.VoiceInputMerger
import android.Manifest
import android.content.pm.PackageManager
import android.speech.SpeechRecognizer
import androidx.compose.runtime.DisposableEffect
import androidx.core.content.ContextCompat
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AssistChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.IconButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import ai.tolkien.client.api.BrainStatus
import ai.tolkien.client.api.ChatAttachment
import ai.tolkien.client.api.VisionModelResolver
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.launch

/** Who is on the other side of a chat pane: drawn beside each of its bubbles. */
data class Speaker(val name: String, val color: String, val glyph: String, val isChief: Boolean, val avatar: ai.tolkien.client.api.Avatar? = null)

/**
 * The chat pane, the same for the chief and for a bot's thread: bubbles with timestamps, approvals
 * inline where they were asked, the pending ones pinned above the composer, long-press actions on
 * messages and approvals, and the composer itself (attachment and voice buttons, and the @ hint).
 */
@OptIn(ExperimentalFoundationApi::class, ExperimentalLayoutApi::class)
@Composable
fun ChatPane(
    items: List<ChatItem>, pinned: List<Approval>, speaker: Speaker, thinking: Boolean, busy: Boolean, canSend: Boolean,
    placeholder: String, hint: String, onSend: (String) -> Unit, decide: (String, Boolean) -> Unit,
    mentionHints: (String) -> List<MentionHint> = { emptyList() },
    commandHints: (String) -> List<ai.tolkien.client.api.CustomCommand> = { emptyList() },
    /** A strip above the composer: the brain, private mode, the token counter. */
    strip: @Composable () -> Unit = {},
    empty: @Composable () -> Unit = {},
    onFeedback: (String) -> Unit = {},
    onSendAttachments: ((String, List<ChatAttachment>) -> Unit)? = null,
    brains: List<BrainStatus> = emptyList(),
    activeBrain: String = "",
    defaultBrain: String = "",
    onSwitchBrain: (String) -> Unit = {},
    onOpenModelSettings: () -> Unit = {},
    isSpeaking: Boolean = false,
    speakingLabel: String = "",
    onReadAloud: ((ChatItem.Message) -> Unit)? = null,
    onStopSpeaking: () -> Unit = {},
    fileRefCandidates: (String) -> List<ai.tolkien.client.crew.FileRefCandidate> = { emptyList() },
    onSelectWorkspaceFile: (suspend (String, List<ChatAttachment>) -> Pair<ChatAttachment?, String?>)? = null,
    onSubmitCredential: (suspend (ai.tolkien.client.crew.ChatWidget, String) -> Result<Pair<String, String>>)? = null,
    /** Chief-only: the service has no audio endpoint, so bot threads don't offer this (null here hides the control). */
    onRecordVoiceNote: ((String, Int) -> Unit)? = null,
    onOpenDeliverable: (String) -> Unit = {},
    /** Hands-free Conversation mode (wake phrase + continuous voice) -- off unless the phone's switch is on. */
    conversationModeEnabled: Boolean = false,
    wakePhrase: String = "Tolkien",
) {
    var draft by rememberSaveable(stateSaver = TextFieldValue.Saver) { mutableStateOf(TextFieldValue("")) }
    val listState = rememberLazyListState()
    val scope = rememberCoroutineScope()
    val context = LocalContext.current
    val haptics = LocalHapticFeedback.current
    val clipboard = LocalClipboardManager.current
    val cs = MaterialTheme.colorScheme

    var activeMenuMessage by remember { mutableStateOf<ChatItem.Message?>(null) }
    var reactions by remember { mutableStateOf<Map<String, List<String>>>(emptyMap()) }
    var pinnedIds by remember { mutableStateOf<Set<String>>(emptySet()) }
    var submittedWidgets by remember(speaker.name) { mutableStateOf(mapOf<String, String>()) }
    var replyTarget by remember { mutableStateOf<Pair<String, String>?>(null) }
    var forkContext by remember { mutableStateOf<Pair<String, String>?>(null) }
    var attachments by remember { mutableStateOf<List<ChatAttachment>>(emptyList()) }
    var attachSheetOpen by remember { mutableStateOf(false) }

    var voiceListening by remember { mutableStateOf(false) }
    var voicePartial by remember { mutableStateOf("") }
    val conversationSession = remember(conversationModeEnabled, wakePhrase) {
        if (conversationModeEnabled) ConversationModeSession(wakePhrase) else null
    }
    fun micGranted() = ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
    // A forward reference so onState's own auto-restart (below) can call back into the controller
    // it belongs to, without Kotlin disallowing self-reference inside the val's own initializer.
    val voiceControllerRef = remember { arrayOfNulls<AndroidVoiceInputController>(1) }
    val voiceController = remember {
        AndroidVoiceInputController(
            context = context,
            onPartial = { voicePartial = it },
            onFinal = { heard ->
                val session = conversationSession
                if (session != null) {
                    val toSend = when (session.phase) {
                        ConversationPhase.ListeningForWake -> session.onHeardWhileWaitingForWake(heard)
                        ConversationPhase.ListeningForMessage -> session.onHeardMessage(heard)
                        else -> null
                    }
                    voicePartial = ""
                    if (toSend != null) onSend(toSend)
                } else {
                    val merged = VoiceInputMerger.append(draft.text, heard)
                    draft = TextFieldValue(merged, TextRange(merged.length))
                    voicePartial = ""
                }
            },
            onState = { listening, error ->
                voiceListening = listening
                if (!listening) voicePartial = ""
                if (error != null) onFeedback(error)
                val session = conversationSession
                if (!listening && session != null &&
                    (session.phase == ConversationPhase.ListeningForWake || session.phase == ConversationPhase.ListeningForMessage) &&
                    micGranted()
                ) {
                    voiceControllerRef[0]?.start()
                }
            },
        )
    }
    voiceControllerRef[0] = voiceController
    DisposableEffect(Unit) { onDispose { voiceController.destroy() } }
    val micPermissionLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        if (granted) voiceController.start()
        else onFeedback("Microphone access is needed for voice input — allow it in Settings to dictate.")
    }
    LaunchedEffect(conversationModeEnabled) {
        if (conversationModeEnabled) {
            conversationSession?.start()
            if (micGranted()) voiceController.start() else micPermissionLauncher.launch(Manifest.permission.RECORD_AUDIO)
        } else {
            conversationSession?.stop()
        }
    }
    var wasSpeaking by remember { mutableStateOf(false) }
    LaunchedEffect(isSpeaking) {
        val session = conversationSession
        if (session != null) {
            if (isSpeaking && !wasSpeaking) {
                session.onReplyReceived()
            } else if (!isSpeaking && wasSpeaking) {
                session.onSpeakingFinished()
                if (micGranted()) voiceController.start()
            }
        }
        wasSpeaking = isSpeaking
    }
    fun onMicTapped() {
        if (voiceListening) {
            voiceController.stop()
        } else if (!SpeechRecognizer.isRecognitionAvailable(context)) {
            onFeedback("Voice input isn't available on this device — type your message instead.")
        } else if (ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) {
            voiceController.start()
        } else {
            micPermissionLauncher.launch(Manifest.permission.RECORD_AUDIO)
        }
    }

    var recording by remember { mutableStateOf(false) }
    var recordedSeconds by remember { mutableStateOf(0) }
    val voiceNoteRecorder = remember { ai.tolkien.client.voice.VoiceNoteRecorder(context) }
    DisposableEffect(Unit) { onDispose { voiceNoteRecorder.cancel() } }
    LaunchedEffect(recording) {
        while (recording) {
            kotlinx.coroutines.delay(1000)
            recordedSeconds += 1
        }
    }
    fun stopVoiceNote() {
        recording = false
        val result = voiceNoteRecorder.stop()
        recordedSeconds = 0
        if (result != null) onRecordVoiceNote?.invoke(result.first, result.second)
    }
    fun startVoiceNote() {
        recordedSeconds = 0
        recording = voiceNoteRecorder.start(onCapReached = { stopVoiceNote() })
        if (!recording) onFeedback("Could not start recording — try again.")
    }
    val voiceNotePermissionLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        if (granted) startVoiceNote()
        else onFeedback("Microphone access is needed for voice notes — allow it in Settings to record one.")
    }
    fun onVoiceNoteTapped() {
        if (recording) {
            stopVoiceNote()
        } else if (ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) {
            startVoiceNote()
        } else {
            voiceNotePermissionLauncher.launch(Manifest.permission.RECORD_AUDIO)
        }
    }

    fun stageUri(uri: android.net.Uri?, fallbackMime: String) {
        if (uri == null) return
        readAttachmentFromUri(context, uri, attachments, fallbackMime)
            .onSuccess { added ->
                attachments = attachments + added
                onFeedback("Attached ${added.name}")
            }
            .onFailure { err ->
                onFeedback(err.message ?: "Could not attach that item — try choosing another file.")
            }
    }

    val pickImage = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        stageUri(uri, "image/png")
    }
    val pickFile = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        stageUri(uri, "application/octet-stream")
    }
    val visionDecision = remember(attachments, activeBrain, defaultBrain, brains) {
        VisionModelResolver.resolve(attachments, activeBrain, defaultBrain, brains)
    }

    if (attachSheetOpen) {
        AttachPickerSheet(
            hasClipboardImage = clipboardImageUri(context) != null,
            onPickImage = { pickImage.launch(arrayOf("image/*")) },
            onPickFile = { pickFile.launch(arrayOf("*/*")) },
            onPasteClipboardImage = {
                val uri = clipboardImageUri(context)
                if (uri != null) {
                    stageUri(uri, "image/png")
                } else {
                    onFeedback("No image on clipboard right now — choose Photo or image to pick from your device.")
                }
            },
            onDismiss = { attachSheetOpen = false },
        )
    }

    val pinnedMessages = remember(items, pinnedIds) {
        items.filterIsInstance<ChatItem.Message>().filter { it.key in pinnedIds }
    }

    val count = items.size + if (thinking) 1 else 0
    LaunchedEffect(count, pinned.size) { if (count > 0) listState.animateScrollToItem(count - 1) }

    activeMenuMessage?.let { target ->
        val who = if (target.fromOwner) "You" else speaker.name
        MessageLongPressSheet(
            who = who,
            message = target,
            isPinned = target.key in pinnedIds,
            onReact = { emoji -> reactions = ChatActionFormatter.toggleReaction(reactions, target.key, emoji) },
            onReply = {
                replyTarget = who to ChatActionFormatter.snippet(target.text, 120)
                onFeedback("Replying to $who")
            },
            onTogglePin = {
                val adding = target.key !in pinnedIds
                pinnedIds = ChatActionFormatter.togglePin(pinnedIds, target.key)
                onFeedback(if (adding) "Message pinned" else "Message unpinned")
            },
            onCopyText = {
                clipboard.setText(AnnotatedString(target.text))
                onFeedback("Copied message")
            },
            onCopyId = {
                clipboard.setText(AnnotatedString(target.key))
                onFeedback("Copied message ID")
            },
            onFork = {
                val ctx = ChatActionFormatter.buildForkContext(items, target.key, speaker.name)
                if (ctx.isNotBlank()) {
                    forkContext = "Forked from $who's message" to ctx
                    onFeedback("Conversation forked — send a message to continue")
                }
            },
            isSpeaking = isSpeaking,
            onReadAloud = onReadAloud?.let { fn -> { fn(target) } },
            onStopSpeaking = onStopSpeaking,
            onDismiss = { activeMenuMessage = null },
        )
    }

    Column(Modifier.fillMaxSize()) {
        if (pinnedMessages.isNotEmpty()) {
            Surface(color = cs.surfaceContainer, border = BorderStroke(1.dp, cs.outlineVariant), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(horizontal = 12.dp, vertical = 6.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text("PINNED IN THIS CHAT", style = MaterialTheme.typography.labelSmall, color = cs.primary)
                    pinnedMessages.forEach { pm ->
                        val pmWho = if (pm.fromOwner) "You" else speaker.name
                        Row(
                            Modifier.fillMaxWidth().clip(RoundedCornerShape(8.dp)).clickable {
                                val idx = items.indexOfFirst { it.key == pm.key }
                                if (idx >= 0) scope.launch { listState.animateScrollToItem(idx) }
                            }.padding(vertical = 2.dp),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                        ) {
                            Text("\uD83D\uDCCC $pmWho: ${ChatActionFormatter.snippet(pm.text, 64)}",
                                style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant,
                                maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                            TextButton({ pinnedIds = pinnedIds - pm.key }) { Text("Unpin", style = MaterialTheme.typography.labelSmall) }
                        }
                    }
                }
            }
        }
        Box(Modifier.weight(1f).fillMaxWidth()) {
            if (count == 0) {
                Box(Modifier.fillMaxSize().verticalScroll(rememberScrollState()), contentAlignment = Alignment.Center) { empty() }
            } else {
                LazyColumn(Modifier.fillMaxSize(), state = listState, contentPadding = ScreenPadding,
                    verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    items(items, key = { it.key }) { item ->
                        when (item) {
                            is ChatItem.Message -> Bubble(
                                m = item,
                                speaker = speaker,
                                isPinned = item.key in pinnedIds,
                                emojis = reactions[item.key].orEmpty(),
                                submittedWidgets = submittedWidgets,
                                widgetsEnabled = canSend,
                                isSpeaking = isSpeaking,
                                onReadAloud = onReadAloud,
                                onStopSpeaking = onStopSpeaking,
                                onWidgetSubmit = { stateKey, replyText, summary ->
                                    submittedWidgets = submittedWidgets + (stateKey to summary)
                                    onSend(replyText)
                                },
                                onSubmitCredential = onSubmitCredential,
                                onLongPress = {
                                    haptics.performHapticFeedback(HapticFeedbackType.LongPress)
                                    activeMenuMessage = item
                                },
                                onToggleEmoji = { emoji ->
                                    reactions = ChatActionFormatter.toggleReaction(reactions, item.key, emoji)
                                },
                            )
                            is ChatItem.Working -> Thinking(speaker, Transcript.statusWord(item.status), item.note)
                            is ChatItem.Ask -> ApprovalCard(item.approval, busy, decide, Modifier.padding(horizontal = 4.dp), onFeedback = onFeedback)
                            is ChatItem.Note -> Text(item.text, Modifier.fillMaxWidth().padding(horizontal = 24.dp, vertical = 2.dp),
                                color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodySmall,
                                textAlign = TextAlign.Center)
                            is ChatItem.VoiceNote -> VoiceNoteBubble(item)
                            is ChatItem.Deliverable -> DeliverableCard(item.path, onOpen = { onOpenDeliverable(item.path) })
                        }
                    }
                    if (thinking) item(key = "thinking") {
                        Thinking(speaker, if (pinned.isNotEmpty()) "waiting for your yes" else "thinking", "")
                    }
                }
            }
        }
        // Still waiting on the owner: always in reach, right above the composer.
        if (pinned.isNotEmpty()) {
            Column(Modifier.fillMaxWidth().heightIn(max = 260.dp).verticalScroll(rememberScrollState())
                .padding(horizontal = 12.dp, vertical = 4.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                pinned.forEach { ApprovalCard(it, busy, decide, compact = true, onFeedback = onFeedback) }
            }
        }
        val commands = commandHints(draft.text)
        if (commands.isNotEmpty()) {
            Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                commands.forEach { c ->
                    AssistChip(onClick = { draft = TextFieldValue("/" + c.name + " ", TextRange(c.name.length + 2)) },
                        label = { Text("/${c.name}  \u00b7  ${c.description}", maxLines = 1) })
                }
            }
        }
        if (isSpeaking) {
            Surface(
                color = cs.primaryContainer,
                shape = RoundedCornerShape(12.dp),
                modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 4.dp),
            ) {
                Row(
                    Modifier.padding(horizontal = 12.dp, vertical = 6.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    Icon(Ico.Mic, null, tint = cs.onPrimaryContainer, modifier = Modifier.size(16.dp))
                    Text(
                        text = if (speakingLabel.isNotBlank()) "Reading $speakingLabel aloud…" else "Reading aloud…",
                        style = MaterialTheme.typography.labelMedium,
                        color = cs.onPrimaryContainer,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f),
                    )
                    TextButton(onClick = onStopSpeaking) {
                        Text("Stop", color = cs.onPrimaryContainer, style = MaterialTheme.typography.labelMedium)
                    }
                }
            }
        }
        strip()
        val hints = mentionHints(draft.text)
        if (hints.isNotEmpty()) {
            Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                hints.forEach { h ->
                    AssistChip(onClick = { draft = TextFieldValue(h.tag + " ", TextRange(h.tag.length + 1)) },
                        label = { Text("${h.tag}  \u00b7  ${h.label}", maxLines = 1) })
                }
            }
        }
        val activeAt = ai.tolkien.client.crew.FileReferenceGuard.extractActiveAtQuery(draft.text)
        val stagedAsUserRefs = attachments.map {
            ai.tolkien.client.crew.FileRefCandidate(it.name, it.name, ai.tolkien.client.crew.FileRefSource.UserLocal, it.sizeBytes, it)
        }
        val fileHints = if (activeAt != null) {
            (fileRefCandidates(activeAt.second) + stagedAsUserRefs)
                .distinctBy { "${it.source}:${it.relativePath.lowercase()}" }
                .take(ai.tolkien.client.crew.FileReferenceGuard.MAX_SUGGESTIONS)
        } else emptyList()
        if (fileHints.isNotEmpty()) {
            val refScope = androidx.compose.runtime.rememberCoroutineScope()
            Row(
                Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp, vertical = 2.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                fileHints.forEach { candidate ->
                    AssistChip(
                        onClick = {
                            if (candidate.source == ai.tolkien.client.crew.FileRefSource.WorkspaceLibrary && onSelectWorkspaceFile != null) {
                                refScope.launch {
                                    val (att, err) = onSelectWorkspaceFile(candidate.relativePath, attachments)
                                    if (att != null) {
                                        attachments = attachments + att
                                        val next = ai.tolkien.client.crew.FileReferenceGuard.applyFileReferenceToDraft(draft.text, candidate)
                                        draft = TextFieldValue(next, TextRange(next.length))
                                    } else if (err != null) {
                                        onFeedback(err)
                                    }
                                }
                            } else {
                                val next = ai.tolkien.client.crew.FileReferenceGuard.applyFileReferenceToDraft(draft.text, candidate)
                                draft = TextFieldValue(next, TextRange(next.length))
                            }
                        },
                        label = { Text("${candidate.mentionToken}  ·  ${candidate.suggestionLabel}", maxLines = 1) },
                    )
                }
            }
        }
        replyTarget?.let { (who, snippet) ->
            Surface(color = cs.surfaceContainer, border = BorderStroke(1.dp, cs.primary.copy(alpha = 0.6f)),
                shape = RoundedCornerShape(12.dp), modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 3.dp)) {
                Row(Modifier.padding(horizontal = 12.dp, vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f)) {
                        Text("Replying to $who", style = MaterialTheme.typography.labelSmall, color = cs.primary, fontWeight = FontWeight.SemiBold)
                        Text(snippet, style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                    TextButton({ replyTarget = null }) { Text("Cancel") }
                }
            }
        }
        forkContext?.let { (label, _) ->
            Surface(color = cs.surfaceContainer, border = BorderStroke(1.dp, cs.tertiary.copy(alpha = 0.6f)),
                shape = RoundedCornerShape(12.dp), modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 3.dp)) {
                Row(Modifier.padding(horizontal = 12.dp, vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                    Text(label, style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant, modifier = Modifier.weight(1f))
                    TextButton({ forkContext = null }) { Text("Cancel") }
                }
            }
        }
        VisionStatusBanner(
            decision = visionDecision,
            onApplySuggested = { brainName ->
                onSwitchBrain(brainName)
                onFeedback("Selected $brainName as your chat LLM (brain).")
            },
            onOpenModelSettings = onOpenModelSettings,
            onRemoveImages = {
                attachments = attachments.filterNot { it.isImage }
                onFeedback("Removed images — ready to send text.")
            },
        )
        StagedAttachmentsStrip(
            attachments = attachments,
            onRemove = { id -> attachments = attachments.filterNot { it.id == id } },
        )
        Composer(
            text = draft,
            onText = { draft = it },
            canSend = canSend,
            hasAttachments = attachments.isNotEmpty(),
            placeholder = placeholder,
            hint = hint,
            onAttach = { attachSheetOpen = true },
            isListening = voiceListening,
            partialSpeech = voicePartial,
            onMic = { onMicTapped() },
            showVoiceNote = onRecordVoiceNote != null,
            isRecordingVoiceNote = recording,
            recordedSeconds = recordedSeconds,
            onVoiceNote = { onVoiceNoteTapped() },
            onSend = {
                val staged = attachments
                val outgoing = if (draft.text.isBlank()) "" else ChatActionFormatter.decorateOutgoing(
                    draft.text,
                    replyTarget?.first,
                    replyTarget?.second,
                    forkContext?.second,
                )
                replyTarget = null
                forkContext = null
                attachments = emptyList()
                draft = TextFieldValue("")
                if (staged.isNotEmpty() && onSendAttachments != null) {
                    onSendAttachments(outgoing, staged)
                } else {
                    onSend(outgoing)
                }
            },
        )
    }
}

@Composable
private fun SpeakerMark(
    speaker: Speaker,
    modifier: Modifier = Modifier,
    spinning: Boolean = false,
    reaction: ai.tolkien.client.crew.MascotReactionKind = ai.tolkien.client.crew.MascotReactionKind.Idle,
) {
    val effectiveReaction = if (spinning && reaction == ai.tolkien.client.crew.MascotReactionKind.Idle) {
        ai.tolkien.client.crew.MascotReactionKind.Working
    } else {
        reaction
    }
    val own = speaker.avatar?.takeIf { it.isMascot || it.hasImage }
    if (own != null) AnimatedBotAvatar(own, 28.dp, effectiveReaction, modifier)
    else if (speaker.isChief) BrandMark(28.dp, modifier, spinning = spinning)
    else if (speaker.avatar != null) AnimatedBotAvatar(speaker.avatar, 28.dp, effectiveReaction, modifier)
    else BotAvatar(speaker.color, speaker.glyph, 28.dp, modifier)
}

@OptIn(ExperimentalFoundationApi::class, ExperimentalLayoutApi::class)
@Composable
private fun Bubble(
    m: ChatItem.Message,
    speaker: Speaker,
    isPinned: Boolean = false,
    emojis: List<String> = emptyList(),
    submittedWidgets: Map<String, String> = emptyMap(),
    widgetsEnabled: Boolean = true,
    isSpeaking: Boolean = false,
    onReadAloud: ((ChatItem.Message) -> Unit)? = null,
    onStopSpeaking: () -> Unit = {},
    onWidgetSubmit: (String, String, String) -> Unit = { _, _, _ -> },
    onSubmitCredential: (suspend (ai.tolkien.client.crew.ChatWidget, String) -> Result<Pair<String, String>>)? = null,
    onLongPress: () -> Unit = {},
    onToggleEmoji: (String) -> Unit = {},
) {
    val cs = MaterialTheme.colorScheme
    val mine = m.fromOwner
    val time = if (m.epoch > 0) Times.short(m.epoch) else ""
    val shape = RoundedCornerShape(
        topStart = 18.dp, topEnd = 18.dp,
        bottomStart = if (mine) 18.dp else 4.dp, bottomEnd = if (mine) 4.dp else 18.dp,
    )
    Row(Modifier.fillMaxWidth(), horizontalArrangement = if (mine) Arrangement.End else Arrangement.Start,
        verticalAlignment = Alignment.Top) {
        if (!mine) SpeakerMark(
            speaker,
            Modifier.padding(top = 4.dp, end = 8.dp),
            reaction = if (m.isError) ai.tolkien.client.crew.MascotReactionKind.Problem else ai.tolkien.client.crew.MascotReactionKind.Idle,
        )
        Column(horizontalAlignment = if (mine) Alignment.End else Alignment.Start, modifier = Modifier.widthIn(max = 320.dp)) {
            Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.padding(bottom = if (isPinned || (!mine && m.isReport)) 4.dp else 0.dp)) {
                if (!mine && m.isReport) Pill(m.speaker.substringAfter("\u00b7 ").ifBlank { "report" }, Tone.Accent)
                if (isPinned) Pill("\uD83D\uDCCC Pinned", Tone.Warn)
            }
            val parsedWidgets = remember(m.key, m.text, mine) {
                ChatWidgetParser.parse(m.text, allowWidgets = !mine)
            }
            if (parsedWidgets.displayText.isNotBlank() || parsedWidgets.widgets.isEmpty()) {
                Surface(
                    color = if (mine) cs.primaryContainer else if (m.isError) cs.errorContainer else cs.surfaceContainer,
                    shape = shape,
                    border = if (mine) null else BorderStroke(1.dp, if (m.isError) cs.error.copy(alpha = 0.5f) else cs.outlineVariant),
                    modifier = Modifier.clip(shape).combinedClickable(
                        onClick = {},
                        onLongClick = onLongPress,
                        onLongClickLabel = "Message actions",
                    ),
                ) {
                    Column(Modifier.padding(horizontal = 14.dp, vertical = 10.dp)) {
                        Text(parsedWidgets.displayText, style = MaterialTheme.typography.bodyLarge)
                        if (m.footer.isNotBlank()) {
                            Spacer(Modifier.size(6.dp))
                            Text(m.footer, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                        }
                    }
                }
            }
            if (!mine && parsedWidgets.widgets.isNotEmpty()) {
                Column(
                    modifier = Modifier.padding(top = 6.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp),
                ) {
                    parsedWidgets.widgets.forEach { w ->
                        val wKey = "${m.key}::${w.id}"
                        ChatWidgetCard(
                            messageKey = m.key,
                            widget = w,
                            submittedSummary = submittedWidgets[wKey],
                            enabled = widgetsEnabled,
                            onSubmitReply = onWidgetSubmit,
                            onSubmitCredential = onSubmitCredential,
                        )
                    }
                }
            }
            if (emojis.isNotEmpty()) {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(4.dp),
                    modifier = Modifier.padding(top = 4.dp)) {
                    emojis.forEach { emoji ->
                        Surface(
                            color = cs.surfaceContainer,
                            shape = RoundedCornerShape(50),
                            border = BorderStroke(1.dp, cs.outlineVariant),
                            modifier = Modifier.clip(RoundedCornerShape(50)).clickable { onToggleEmoji(emoji) },
                        ) {
                            Text("$emoji 1", Modifier.padding(horizontal = 8.dp, vertical = 2.dp), style = MaterialTheme.typography.labelSmall)
                        }
                    }
                }
            }
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(4.dp),
                modifier = Modifier.padding(top = 2.dp, start = 4.dp, end = 4.dp),
            ) {
                if (time.isNotEmpty()) Text(time, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                if (!mine && !m.isError && m.text.isNotBlank()) {
                    IconButton(
                        onClick = {
                            if (isSpeaking) onStopSpeaking() else onReadAloud?.invoke(m)
                        },
                        modifier = Modifier.size(24.dp).semantics {
                            contentDescription = if (isSpeaking) "Stop reading aloud" else "Read message aloud"
                        },
                    ) {
                        Icon(
                            if (isSpeaking) Ico.Stop else Ico.Speaker,
                            null,
                            tint = if (isSpeaking) cs.primary else cs.onSurfaceVariant.copy(alpha = 0.7f),
                            modifier = Modifier.size(14.dp),
                        )
                    }
                }
            }
        }
    }
}

/** The three dots, with what the bot is doing right now beside them. */
@Composable
private fun Thinking(speaker: Speaker, status: String, note: String) {
    val cs = MaterialTheme.colorScheme
    val t = rememberInfiniteTransition(label = "dots")
    Row(verticalAlignment = Alignment.CenterVertically) {
        SpeakerMark(speaker, Modifier.padding(end = 8.dp), spinning = true)
        Surface(color = cs.surfaceContainer, shape = RoundedCornerShape(18.dp), border = BorderStroke(1.dp, cs.outlineVariant)) {
            Row(Modifier.padding(horizontal = 16.dp, vertical = 12.dp), horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalAlignment = Alignment.CenterVertically) {
                for (i in 0..2) {
                    val a = t.animateFloat(0.4f, 1f, infiniteRepeatable(tween(600, delayMillis = i * 160), RepeatMode.Reverse), label = "d$i").value
                    Box(Modifier.size(8.dp).scale(a).clip(CircleShape).background(cs.primary.copy(alpha = a), CircleShape))
                }
                Spacer(Modifier.size(4.dp))
                Column(Modifier.widthIn(max = 230.dp)) {
                    Text(status, color = if (status.startsWith("waiting")) cs.tertiary else cs.onSurfaceVariant,
                        style = MaterialTheme.typography.labelMedium)
                    if (note.isNotBlank()) Text(note, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall, maxLines = 3)
                }
            }
        }
    }
}

/** A file the bot's own answer named, that is really in the workspace library: a card to open it, not just a path in text. */
@Composable
private fun DeliverableCard(path: String, onOpen: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Row(Modifier.fillMaxWidth().padding(horizontal = 4.dp)) {
        Surface(color = cs.surfaceContainerHigh, shape = RoundedCornerShape(14.dp), border = BorderStroke(1.dp, cs.outlineVariant),
            modifier = Modifier.widthIn(max = 320.dp).clickable(onClick = onOpen)) {
            Row(Modifier.padding(horizontal = 14.dp, vertical = 10.dp), horizontalArrangement = Arrangement.spacedBy(10.dp),
                verticalAlignment = Alignment.CenterVertically) {
                Icon(Ico.Shelf, contentDescription = null, tint = cs.primary, modifier = Modifier.size(22.dp))
                Column(Modifier.weight(1f)) {
                    Text("Deliverable", style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
                    Text(path.substringAfterLast('/'), style = MaterialTheme.typography.bodyMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
                TextButton(onClick = onOpen) { Text("Open") }
            }
        }
    }
}

@Composable
private fun Composer(
    text: TextFieldValue,
    onText: (TextFieldValue) -> Unit,
    canSend: Boolean,
    hasAttachments: Boolean,
    placeholder: String,
    hint: String,
    onAttach: () -> Unit,
    isListening: Boolean = false,
    partialSpeech: String = "",
    onMic: () -> Unit = {},
    showVoiceNote: Boolean = false,
    isRecordingVoiceNote: Boolean = false,
    recordedSeconds: Int = 0,
    onVoiceNote: () -> Unit = {},
    onSend: () -> Unit,
) {
    val cs = MaterialTheme.colorScheme
    var notYet by rememberSaveable { mutableStateOf("") }
    Surface(color = cs.surfaceContainerLow, tonalElevation = 0.dp) {
        Column(Modifier.fillMaxWidth().padding(start = 6.dp, end = 12.dp, top = 8.dp, bottom = 8.dp)) {
            Row(verticalAlignment = Alignment.Bottom, horizontalArrangement = Arrangement.spacedBy(2.dp)) {
                IconButton(
                    onClick = { notYet = ""; onAttach() },
                    modifier = Modifier.size(44.dp).semantics { contentDescription = "Attach image or file" },
                ) {
                    Icon(Ico.Attach, null, tint = if (hasAttachments) cs.primary else cs.onSurfaceVariant)
                }
                OutlinedTextField(
                    value = text, onValueChange = { onText(it); notYet = "" }, modifier = Modifier.weight(1f),
                    placeholder = { Text(placeholder, maxLines = 1) }, maxLines = 5, shape = RoundedCornerShape(24.dp),
                    keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences, imeAction = ImeAction.Default),
                )
                IconButton(
                    onClick = { notYet = ""; onMic() },
                    modifier = Modifier.size(44.dp).semantics {
                        contentDescription = if (isListening) "Stop voice input" else "Voice input"
                    },
                ) {
                    Icon(Ico.Mic, null, tint = if (isListening) cs.error else cs.onSurfaceVariant)
                }
                if (showVoiceNote) {
                    IconButton(
                        onClick = { notYet = ""; onVoiceNote() },
                        modifier = Modifier.size(44.dp).semantics {
                            contentDescription = if (isRecordingVoiceNote) "Stop recording voice note" else "Record voice note"
                        },
                    ) {
                        Icon(Ico.Waveform, null, tint = if (isRecordingVoiceNote) cs.error else cs.onSurfaceVariant)
                    }
                }
                IconButton(
                    onClick = onSend, enabled = (text.text.isNotBlank() || hasAttachments) && canSend, modifier = Modifier.size(48.dp),
                    colors = IconButtonDefaults.filledIconButtonColors(
                        containerColor = cs.primary, contentColor = cs.onPrimary,
                        disabledContainerColor = cs.surfaceContainerHighest, disabledContentColor = cs.onSurfaceVariant),
                ) { Icon(Ico.Send, "Send") }
            }
            val shown = when {
                isRecordingVoiceNote -> "Recording voice note… ${VoiceNotes.formatDuration(recordedSeconds)} — tap to stop"
                isListening -> partialSpeech.ifBlank { "Listening…" }
                else -> notYet.ifBlank { hint }
            }
            Text(shown, Modifier.padding(start = 10.dp, top = 5.dp),
                color = if (isListening || isRecordingVoiceNote) cs.error else if (notYet.isBlank()) cs.onSurfaceVariant else cs.tertiary,
                style = MaterialTheme.typography.labelSmall, maxLines = 2)
        }
    }
}

/** A recorded voice memo bubble: play/pause, duration, and a plain note that it stays on this device only. */
@Composable
private fun VoiceNoteBubble(item: ChatItem.VoiceNote) {
    val cs = MaterialTheme.colorScheme
    var playing by remember(item.key) { mutableStateOf(false) }
    val player = remember(item.key) { android.media.MediaPlayer() }
    DisposableEffect(item.key) {
        onDispose { runCatching { player.release() } }
    }
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.End) {
        Surface(
            color = cs.primaryContainer,
            shape = RoundedCornerShape(topStart = 18.dp, topEnd = 18.dp, bottomStart = 18.dp, bottomEnd = 4.dp),
            modifier = Modifier.widthIn(max = 260.dp),
        ) {
            Column(Modifier.padding(horizontal = 14.dp, vertical = 10.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    IconButton(
                        onClick = {
                            if (playing) {
                                runCatching { player.pause() }
                                playing = false
                            } else {
                                runCatching {
                                    if (!player.isPlaying) {
                                        player.reset()
                                        player.setDataSource(item.filePath)
                                        player.setOnCompletionListener { playing = false }
                                        player.prepare()
                                    }
                                    player.start()
                                    playing = true
                                }.onFailure { playing = false }
                            }
                        },
                        modifier = Modifier.size(32.dp).semantics { contentDescription = if (playing) "Pause voice note" else "Play voice note" },
                    ) {
                        Icon(if (playing) Ico.Pause else Ico.Play, null, tint = cs.onPrimaryContainer)
                    }
                    Text(VoiceNotes.formatDuration(item.durationSeconds),
                        color = cs.onPrimaryContainer, style = MaterialTheme.typography.bodyMedium)
                }
                Text("Voice note · local only, not sent to the chief", color = cs.onPrimaryContainer.copy(alpha = 0.75f),
                    style = MaterialTheme.typography.labelSmall, modifier = Modifier.padding(top = 2.dp))
            }
        }
    }
}
