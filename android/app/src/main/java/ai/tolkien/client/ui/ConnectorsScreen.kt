package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.Section
import ai.tolkien.client.relay.AndroidPhoneHelpers
import ai.tolkien.client.relay.ConnectorAlternative
import ai.tolkien.client.relay.ConnectorInfo
import ai.tolkien.client.relay.ConnectorState
import ai.tolkien.client.relay.DistributionChannel
import ai.tolkien.client.BuildConfig
import ai.tolkien.client.relay.ConnectorSignInGuard
import android.Manifest
import android.content.Intent
import android.net.Uri
import androidx.compose.material3.OutlinedTextField
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp

/**
 * App-level Connectors settings page on Android:
 * - Covers all 6 connectors (Gmail, Google Calendar, Google Drive, Slack, Phone messages (SMS), Phone calls).
 * - Shows connected / not connected / blocked-with-alternatives status (no-hard-no).
 * - Shows what each connector can read and what requires owner approval, plus where to turn it on per bot (OFF by default).
 * - Hosts the Android phone relay pairing flow (Keystore-sealed credential), SMS role/permission flow,
 *   Play-vs-sideload honesty, Calls ACTION_CALL permission flow, and optional Call Log sync.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun ConnectorsScreen(vm: AppViewModel) {
    val ctx = LocalContext.current
    val cs = MaterialTheme.colorScheme

    var showSmsRationale by remember { mutableStateOf(false) }
    var showCallsRationale by remember { mutableStateOf(false) }
    var showCallLogRationale by remember { mutableStateOf(false) }
    var showSideloadGuide by remember { mutableStateOf(false) }
    var confirmRevokeRelay by remember { mutableStateOf(false) }
    var confirmDisconnect by remember { mutableStateOf<ConnectorInfo?>(null) }
    var callbackCode by remember { mutableStateOf("") }

    val smsPermLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestMultiplePermissions(),
    ) { results ->
        val granted = AndroidPhoneHelpers.smsPermissions.all { results[it] == true } ||
            AndroidPhoneHelpers.hasAllSmsPermissions(ctx)
        vm.onSmsPermissionsResult(granted)
    }

    val smsRoleLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.StartActivityForResult(),
    ) {
        vm.refreshPhoneRelayPermissions()
    }

    val callPermLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestPermission(),
    ) { granted ->
        vm.onCallPermissionResult(granted || AndroidPhoneHelpers.hasCallPhonePermission(ctx))
    }

    val callLogPermLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestPermission(),
    ) { granted ->
        vm.onCallLogPermissionResult(granted || AndroidPhoneHelpers.hasReadCallLogPermission(ctx))
    }

    LaunchedEffect(Unit) {
        vm.refreshConnectors(quiet = true)
    }

    if (showSmsRationale) {
        AlertDialog(
            onDismissRequest = { showSmsRationale = false },
            icon = { Icon(Ico.Shield, null, tint = cs.primary) },
            title = { Text("Allow SMS permissions for Phone relay?") },
            text = {
                Text(
                    "TolkienAI asks Android for SEND_SMS, RECEIVE_SMS, and READ_SMS only because you are turning SMS relay on.\n\n" +
                        "• Incoming texts are forwarded only while this phone is paired.\n" +
                        "• Every outgoing text waits for your approval first, showing the full recipient and full message.\n" +
                        "• SMS bodies and phone numbers are redacted from logs.\n" +
                        "• You can turn this off anytime, or choose Compose in your SMS app instead without granting permissions.",
                )
            },
            confirmButton = {
                TextButton(
                    onClick = {
                        showSmsRationale = false
                        smsPermLauncher.launch(AndroidPhoneHelpers.smsPermissions)
                    },
                ) { Text("Continue to Android prompt") }
            },
            dismissButton = {
                TextButton(onClick = { showSmsRationale = false }) { Text("Not now") }
            },
        )
    }

    if (showCallsRationale) {
        AlertDialog(
            onDismissRequest = { showCallsRationale = false },
            icon = { Icon(Ico.Shield, null, tint = cs.primary) },
            title = { Text("Allow Phone calls permission?") },
            text = {
                Text(
                    "TolkienAI asks Android for CALL_PHONE only so your phone can dial an approved number (ACTION_CALL).\n\n" +
                        "• The phone dials and you talk — there is no AI call-answering.\n" +
                        "• Every call waits for your approval first with the full phone number shown.\n" +
                        "• Prefer not to grant CALL_PHONE? You can use Open system dialer instead (ACTION_DIAL, no permission needed).",
                )
            },
            confirmButton = {
                TextButton(
                    onClick = {
                        showCallsRationale = false
                        callPermLauncher.launch(Manifest.permission.CALL_PHONE)
                    },
                ) { Text("Continue to Android prompt") }
            },
            dismissButton = {
                TextButton(onClick = { showCallsRationale = false }) { Text("Not now") }
            },
        )
    }

    if (showCallLogRationale) {
        AlertDialog(
            onDismissRequest = { showCallLogRationale = false },
            icon = { Icon(Ico.Shield, null, tint = cs.primary) },
            title = { Text("Share device call history?") },
            text = {
                Text(
                    "This optional permission (READ_CALL_LOG) is separate from placing calls. " +
                        "If you allow it, TolkienAI can sync recent device call history to your service for your own review. " +
                        "Leave it off if you only want relay-placed calls logged.",
                )
            },
            confirmButton = {
                TextButton(
                    onClick = {
                        showCallLogRationale = false
                        callLogPermLauncher.launch(Manifest.permission.READ_CALL_LOG)
                    },
                ) { Text("Continue to Android prompt") }
            },
            dismissButton = {
                TextButton(onClick = { showCallLogRationale = false }) { Text("Keep off") }
            },
        )
    }

    if (showSideloadGuide) {
        AlertDialog(
            onDismissRequest = { showSideloadGuide = false },
            title = { Text("Direct sideloaded APK for full SMS relay") },
            text = {
                Text(
                    "Google Play restricts SEND_SMS / READ_SMS / RECEIVE_SMS for general companion apps.\n\n" +
                        "To run full SMS read & approved send on your own phone:\n" +
                        "1. Install the direct sideloaded TolkienAI Android APK from your self-hosted build.\n" +
                        "2. Open Settings → Connectors → Phone relay and pair with a 6-digit code.\n" +
                        "3. Switch SMS relay ON and allow Android's SMS permissions.\n\n" +
                        "Without sideloading, you can still use Compose in your SMS app or connect Gmail and Slack.",
                )
            },
            confirmButton = {
                TextButton(onClick = { showSideloadGuide = false }) { Text("Got it") }
            },
        )
    }

    if (confirmRevokeRelay) {
        AlertDialog(
            onDismissRequest = { confirmRevokeRelay = false },
            title = { Text("Revoke phone relay credential?") },
            text = {
                Text("This clears the Keystore-sealed relay credential on this phone and asks the service to revoke it. SMS and Calls relay will stop immediately until you pair again.")
            },
            confirmButton = {
                TextButton(
                    onClick = {
                        confirmRevokeRelay = false
                        vm.revokePhoneRelay()
                    },
                ) { Text("Revoke", color = cs.error) }
            },
            dismissButton = {
                TextButton(onClick = { confirmRevokeRelay = false }) { Text("Cancel") }
            },
        )
    }

    confirmDisconnect?.let { target ->
        AlertDialog(
            onDismissRequest = { confirmDisconnect = null },
            title = { Text("Disconnect ${target.name}?") },
            text = { Text("This disconnects ${target.name} on the service and wipes any locally sealed credentials in Android Keystore.") },
            confirmButton = {
                TextButton(onClick = { confirmDisconnect = null; vm.disconnectConnector(target.id, target.name) }) {
                    Text("Disconnect", color = cs.error)
                }
            },
            dismissButton = { TextButton(onClick = { confirmDisconnect = null }) { Text("Cancel") } },
        )
    }

    fun openSafeUrl(url: String) {
        if (!ConnectorSignInGuard.isSafeAuthUrl(url, allowLoopback = BuildConfig.ALLOW_LOOPBACK)) {
            vm.showFlash("Refused to open an unsafe sign-in URL.")
            return
        }
        runCatching { ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url))) }
            .onFailure { vm.showFlash("Could not open browser for sign-in.") }
    }

    val connectors = vm.connectors
    val connectedCount = connectors.count { it.state == ConnectorState.Connected }
    val smsPolicy = vm.smsRelayPolicy
    val callsPolicy = vm.callsRelayPolicy
    val pairingCode = vm.relayPairingCode

    fun handleAlternative(alt: ConnectorAlternative) {
        when (alt.actionKind) {
            "sideload_guide" -> showSideloadGuide = true
            "sms_composer" -> {
                if (!AndroidPhoneHelpers.openSmsComposerFallback(ctx)) {
                    vm.showFlash("No SMS app found on this device to open.")
                }
            }
            "open_dialer" -> {
                if (!AndroidPhoneHelpers.openDialerFallback(ctx)) {
                    vm.showFlash("No phone dialer found on this device.")
                }
            }
            "grant_permission" -> {
                if (alt.id == "grant_call") showCallsRationale = true else showSmsRationale = true
            }
            "request_sms_role" -> {
                val intent = AndroidPhoneHelpers.createSmsRoleRequestIntent(ctx)
                if (intent != null) smsRoleLauncher.launch(intent)
                else vm.showFlash("Default SMS role is already active or not required on this Android build.")
            }
            "use_gmail_slack" -> vm.showFlash("Scroll up to Gmail or Slack to enable those connectors instead.")
            "pair_relay" -> vm.generateRelayPairingCode()
        }
    }

    SectionPage {
        // Overview banner
        Surface(
            color = cs.primaryContainer,
            shape = RoundedCornerShape(22.dp),
            border = BorderStroke(1.dp, cs.primary.copy(alpha = 0.45f)),
            modifier = Modifier.fillMaxWidth().semantics { contentDescription = "Connectors overview" },
        ) {
            Column(Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Icon(Ico.Plug, null, tint = cs.primary, modifier = Modifier.size(20.dp))
                    Text("Connectors", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                    Spacer(Modifier.weight(1f))
                    Pill("$connectedCount of ${connectors.size} connected", if (connectedCount > 0) Tone.Ok else Tone.Neutral)
                }
                Text(
                    "Any everyday service plugs into the same connector framework. " +
                        "Abilities start OFF by default for every bot, and every send, post, call, create, update, or delete waits for your approval first.",
                    color = cs.onSurfaceVariant,
                    style = MaterialTheme.typography.bodySmall,
                )
                Text(
                    "OAuth and Slack tokens stay in your service vault — this phone shows status only.",
                    color = cs.onSurfaceVariant,
                    style = MaterialTheme.typography.labelSmall,
                )
            }
        }

        // Phone Relay card (SMS & Calls bridge on this Android phone)
        Caps("This phone · SMS & Calls relay")
        SettingCard(
            title = "Android phone relay",
            subtitle = if (vm.relayPaired) "Paired · credential sealed in Android Keystore"
            else "Unpaired · inert until you pair this phone",
            trailing = {
                Pill(
                    if (vm.relayPaired) "paired" else "unpaired",
                    if (vm.relayPaired) Tone.Ok else Tone.Neutral,
                    dot = vm.relayPaired,
                )
            },
        ) {
            val channelNote = if (smsPolicy.channel == DistributionChannel.PlayStore) {
                "Play Store build: Google Play blocks direct SMS relay. Use the sideloaded APK for full SMS, or pick an alternative below."
            } else {
                "Direct sideload build: full SMS and Calls relay supported once paired and allowed."
            }
            Surface(
                color = cs.surfaceContainerLow,
                shape = MaterialTheme.shapes.medium,
                border = BorderStroke(1.dp, cs.outlineVariant),
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(channelNote, Modifier.padding(10.dp), style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant)
            }

            // Pairing controls
            if (!vm.relayPaired) {
                if (pairingCode != null && !pairingCode.isExpired()) {
                    Surface(
                        color = cs.surfaceContainerLowest,
                        shape = MaterialTheme.shapes.medium,
                        border = BorderStroke(1.dp, cs.primary),
                        modifier = Modifier.fillMaxWidth().semantics { contentDescription = "Relay pairing code" },
                    ) {
                        Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                            Text("6-digit relay pairing code (5 min TTL)", style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
                            Text(
                                pairingCode.code.chunked(3).joinToString(" "),
                                fontFamily = Mono,
                                style = MaterialTheme.typography.headlineSmall,
                                fontWeight = FontWeight.Bold,
                            )
                            Faint("Enter this code in Connectors settings on desktop or confirm below to issue a Keystore-sealed 256-bit relay credential.")
                            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                Button(
                                    onClick = { vm.completeRelayPairingWithCode(pairingCode.code) },
                                    enabled = !vm.working,
                                ) { Text("Pair this phone now") }
                                OutlinedButton(onClick = { vm.generateRelayPairingCode() }) { Text("New code") }
                            }
                        }
                    }
                } else {
                    Button(
                        onClick = { vm.generateRelayPairingCode() },
                        modifier = Modifier.fillMaxWidth(),
                    ) { Text("Generate 6-digit relay pairing code") }
                }
            } else {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedButton(
                        onClick = { vm.pollPhoneRelayNow() },
                        enabled = !vm.working,
                    ) { Text("Check pending jobs") }
                    OutlinedButton(
                        onClick = { confirmRevokeRelay = true },
                        border = BorderStroke(1.dp, cs.error),
                    ) { Text("Revoke relay", color = cs.error) }
                }
            }

            HorizontalDivider(color = cs.outlineVariant)

            // SMS relay toggle (OFF by default)
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text("SMS relay (read & approved send)", style = MaterialTheme.typography.titleSmall)
                    Text(smsPolicy.statusSummary, style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant)
                }
                Switch(
                    checked = vm.smsRelayEnabled,
                    onCheckedChange = { wantOn ->
                        if (!wantOn) {
                            vm.toggleSmsRelay(false)
                        } else if (smsPolicy.channel == DistributionChannel.PlayStore) {
                            showSideloadGuide = true
                        } else if (!AndroidPhoneHelpers.hasAllSmsPermissions(ctx)) {
                            showSmsRationale = true
                        } else {
                            vm.toggleSmsRelay(true)
                        }
                    },
                    modifier = Modifier.semantics { contentDescription = "Toggle SMS relay" },
                )
            }
            if (smsPolicy.channel == DistributionChannel.Sideload && !smsPolicy.holdsDefaultSmsRole) {
                OutlinedButton(
                    onClick = {
                        val intent = AndroidPhoneHelpers.createSmsRoleRequestIntent(ctx)
                        if (intent != null) smsRoleLauncher.launch(intent)
                        else vm.showFlash("Default SMS role request is not needed on this device.")
                    },
                ) { Text("Request Default SMS role (optional)") }
            }

            HorizontalDivider(color = cs.outlineVariant)

            // Phone calls relay toggle (OFF by default)
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text("Phone calls relay (ACTION_CALL)", style = MaterialTheme.typography.titleSmall)
                    Text(
                        "${callsPolicy.statusSummary} · Your phone dials and you talk; no AI call-answering.",
                        style = MaterialTheme.typography.bodySmall,
                        color = cs.onSurfaceVariant,
                    )
                }
                Switch(
                    checked = vm.callsRelayEnabled,
                    onCheckedChange = { wantOn ->
                        if (!wantOn) {
                            vm.toggleCallsRelay(false)
                        } else if (!AndroidPhoneHelpers.hasCallPhonePermission(ctx)) {
                            showCallsRationale = true
                        } else {
                            vm.toggleCallsRelay(true)
                        }
                    },
                    modifier = Modifier.semantics { contentDescription = "Toggle Phone calls relay" },
                )
            }

            // Separate optional READ_CALL_LOG toggle (OFF by default)
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text("Share device call history (optional)", style = MaterialTheme.typography.titleSmall)
                    Text(
                        "Requests READ_CALL_LOG separately. Leave off to keep only relay-placed calls logged.",
                        style = MaterialTheme.typography.bodySmall,
                        color = cs.onSurfaceVariant,
                    )
                }
                Switch(
                    checked = vm.callLogSyncEnabled,
                    onCheckedChange = { wantOn ->
                        if (!wantOn) {
                            vm.toggleCallLogSync(false)
                        } else if (!AndroidPhoneHelpers.hasReadCallLogPermission(ctx)) {
                            showCallLogRationale = true
                        } else {
                            vm.toggleCallLogSync(true)
                        }
                    },
                    modifier = Modifier.semantics { contentDescription = "Toggle device call history sync" },
                )
            }

            if (vm.recentRelayCalls.isNotEmpty()) {
                HorizontalDivider(color = cs.outlineVariant)
                Text("Recent relay calls (numbers masked)", style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
                vm.recentRelayCalls.take(5).forEach { rec ->
                    Text(
                        "${rec.maskedNumber} · ${rec.status} · ${rec.at}",
                        style = MaterialTheme.typography.bodySmall,
                        fontFamily = Mono,
                        color = cs.onSurfaceVariant,
                    )
                }
            }
        }

        vm.activeConnectorSignIn?.let { (name, active) ->
            SettingCard(
                title = "Sign in to $name",
                subtitle = "No keys pasted in chat ? tokens sealed in Android Keystore or service vault",
                trailing = { TextButton(onClick = { callbackCode = ""; vm.cancelConnectorSignIn() }) { Text("Cancel") } },
            ) {
                Faint(active.note.ifBlank {
                    "Finish signing in using your browser. Tools stay OFF per bot until you enable them, and writes stay approval-gated."
                })
                if (active.isDeviceCode) {
                    Surface(
                        color = cs.surfaceContainerLowest,
                        shape = MaterialTheme.shapes.medium,
                        border = BorderStroke(1.dp, cs.primary),
                        modifier = Modifier.fillMaxWidth(),
                    ) {
                        Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                            Text("ONE-TIME DEVICE CODE", style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
                            Text(active.userCode, fontFamily = Mono, style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.Bold)
                        }
                    }
                }
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    if (active.launchUrl.isNotBlank()) {
                        Button(onClick = { openSafeUrl(active.launchUrl) }) { Text("Open sign-in page") }
                    }
                    OutlinedButton(onClick = { vm.pollConnectorSignIn() }, enabled = !vm.working) { Text("Check connection") }
                }
                OutlinedTextField(
                    value = callbackCode,
                    onValueChange = { callbackCode = it },
                    modifier = Modifier.fillMaxWidth(),
                    singleLine = true,
                    visualTransformation = PasswordVisualTransformation(),
                    label = { Text("One-time callback code (if prompted)") },
                    placeholder = { Text("Paste here, never in chat") },
                )
                Button(
                    onClick = { val c = callbackCode; callbackCode = ""; vm.completeConnectorSignIn(c) },
                    enabled = callbackCode.isNotBlank() && !vm.working,
                    modifier = Modifier.fillMaxWidth(),
                ) { Text("Complete sign-in") }
            }
        }

        // All 6 connectors
        Caps("All connectors (6 core services)")
        connectors.forEach { c ->
            ConnectorCard(
                connector = c,
                bots = vm.crew.bots,
                working = vm.working,
                onSignIn = { vm.startConnectorSignIn(c.id, c.name, ::openSafeUrl) },
                onDisconnect = { confirmDisconnect = c },
                onOpenBotPermissions = { botId -> vm.openSettings(botId, Section.Permissions) },
                onAlternative = ::handleAlternative,
            )
        }

        Spacer(Modifier.height(6.dp))
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun ConnectorCard(
    connector: ConnectorInfo,
    bots: List<ai.tolkien.client.api.Bot>,
    working: Boolean,
    onSignIn: () -> Unit,
    onDisconnect: () -> Unit,
    onOpenBotPermissions: (String) -> Unit,
    onAlternative: (ConnectorAlternative) -> Unit,
) {
    val cs = MaterialTheme.colorScheme
    var showGuide by remember { mutableStateOf(false) }

    val (badgeLabel, badgeTone) = when (connector.state) {
        ConnectorState.Connected -> "Connected" to Tone.Ok
        ConnectorState.NotConnected -> "Not connected" to Tone.Neutral
        ConnectorState.Blocked -> "Blocked · choices below" to Tone.Warn
    }

    val enabledBots = bots.filter { b ->
        connector.tools.any { tool -> b.tools.any { it.equals(tool, ignoreCase = true) } }
    }

    SettingCard(
        title = connector.name,
        subtitle = "${connector.category} · ${connector.statusLine}",
        trailing = { Pill(badgeLabel, badgeTone, dot = connector.state != ConnectorState.NotConnected) },
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Text("Read: ${connector.readSummary}", style = MaterialTheme.typography.bodySmall)
            Text("Write (approval-gated): ${connector.writeSummary}", style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant)
        }

        if (!connector.isPhoneRelay) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (connector.state != ConnectorState.Connected) {
                    Button(
                        onClick = onSignIn,
                        enabled = !working,
                        modifier = Modifier.semantics { contentDescription = "Sign in to connect ${connector.name}" },
                    ) { Text("Sign in to connect") }
                } else {
                    OutlinedButton(
                        onClick = onDisconnect,
                        enabled = !working,
                        modifier = Modifier.semantics { contentDescription = "Disconnect ${connector.name}" },
                    ) { Text("Disconnect") }
                }
            }
        }

        // Blocked state: never a hard no — always present concrete choices
        if (connector.state == ConnectorState.Blocked && connector.blockedReason.isNotBlank()) {
            Surface(
                color = cs.surfaceContainerLow,
                shape = MaterialTheme.shapes.medium,
                border = BorderStroke(1.dp, cs.tertiary),
                modifier = Modifier.fillMaxWidth(),
            ) {
                Column(Modifier.padding(10.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(connector.blockedReason, style = MaterialTheme.typography.bodySmall, color = cs.tertiary)
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        connector.alternatives.forEach { alt ->
                            OutlinedButton(onClick = { onAlternative(alt) }) {
                                Text(alt.label)
                            }
                        }
                    }
                }
            }
        }

        // Where to turn it on per bot (OFF by default)
        HorizontalDivider(color = cs.outlineVariant)
        Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
            val botLine = if (enabledBots.isEmpty()) {
                "Per-bot abilities: OFF for all bots by default. Pick a bot below to turn ${connector.name} tools on."
            } else {
                "Enabled on: ${enabledBots.joinToString(", ") { it.name }} · Other bots stay OFF."
            }
            Text(botLine, style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
            if (bots.isNotEmpty()) {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    bots.take(5).forEach { bot ->
                        OutlinedButton(
                            onClick = { onOpenBotPermissions(bot.id) },
                            modifier = Modifier.semantics { contentDescription = "Configure ${connector.name} for ${bot.name}" },
                        ) {
                            Text("${bot.name} → Permissions")
                        }
                    }
                }
            }
        }

        // Setup guide toggle
        Row(verticalAlignment = Alignment.CenterVertically) {
            TextButton(onClick = { showGuide = !showGuide }) {
                Text(if (showGuide) "Hide setup steps" else "Setup steps (${connector.setupDoc})")
            }
        }
        if (showGuide) {
            Column(verticalArrangement = Arrangement.spacedBy(3.dp)) {
                connector.setupSteps.forEachIndexed { idx, step ->
                    Text("${idx + 1}. $step", style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant)
                }
            }
        }
    }
}
