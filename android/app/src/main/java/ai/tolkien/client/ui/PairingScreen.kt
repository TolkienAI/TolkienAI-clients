package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.BuildConfig
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/** The service's address on the tailnet; Tailscale must be on for the phone to reach it. */
const val TAILNET_ADDRESS = "https://example-server.tailnet.ts.net:8443"

/** Where the app first opens. A one-time code from `tolkienai pair` turns this phone into a paired node. */
@Composable
fun PairingScreen(vm: AppViewModel) {
    // The server on the tailnet (tailscale serve fronts the service there). The emulator instead reaches it
    // through `adb reverse` at http://127.0.0.1:8787, which only debug builds accept.
    var url by rememberSaveable { mutableStateOf(TAILNET_ADDRESS) }
    var code by rememberSaveable { mutableStateOf("") }
    val cs = MaterialTheme.colorScheme
    Box(
        Modifier.fillMaxSize().background(Brush.verticalGradient(listOf(cs.surfaceContainerLow, cs.background))),
    ) {
        Constellation(Modifier.fillMaxWidth().height(200.dp))
        Column(
            Modifier.fillMaxSize().safeDrawingPadding().imePadding().verticalScroll(rememberScrollState())
                .padding(horizontal = 24.dp, vertical = 16.dp),
            horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
        ) {
            PairingHero(210.dp)
            Text("TolkienAI", style = MaterialTheme.typography.headlineMedium)
            Text("Dreamed by Tolkien · Coded by Muse & Claude", color = cs.onSurfaceVariant,
                style = MaterialTheme.typography.bodySmall, letterSpacing = 0.5.sp)
            Spacer(Modifier.height(24.dp))
            Panel(Modifier.fillMaxWidth()) {
                Column(Modifier.padding(18.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                    Text("Pair this phone", style = MaterialTheme.typography.titleMedium)
                    Text("On the server, run  tolkienai pair --name \"Pixel\"  and type the code it shows. " +
                        "It works once, for ten minutes. Turn Tailscale on first: the address is on your tailnet." +
                        if (BuildConfig.ALLOW_LOOPBACK) " (On the emulator, use http://127.0.0.1:8787 with adb reverse.)" else "",
                        color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
                    OutlinedTextField(
                        value = url, onValueChange = { url = it }, singleLine = true,
                        label = { Text("Address") }, placeholder = { Text("https://machine.tailnet.ts.net") },
                        modifier = Modifier.fillMaxWidth(),
                        keyboardOptions = KeyboardOptions(autoCorrectEnabled = false,
                            keyboardType = androidx.compose.ui.text.input.KeyboardType.Uri),
                    )
                    OutlinedTextField(
                        value = code, onValueChange = { code = it.uppercase() }, singleLine = true,
                        label = { Text("One-time code") }, placeholder = { Text("ABCD-2345") },
                        modifier = Modifier.fillMaxWidth(),
                        textStyle = MaterialTheme.typography.titleMedium.copy(fontFamily = Mono, letterSpacing = 2.sp),
                        keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Characters,
                            autoCorrectEnabled = false, keyboardType = androidx.compose.ui.text.input.KeyboardType.Ascii),
                    )
                    Button(
                        onClick = { vm.pair(url, code) },
                        enabled = !vm.busy && url.isNotBlank() && code.isNotBlank(),
                        modifier = Modifier.fillMaxWidth().height(50.dp),
                    ) {
                        if (vm.busy) CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp,
                            color = cs.onPrimary) else Text("Pair")
                    }
                }
            }
            Spacer(Modifier.height(16.dp))
            Text("Tailnet only. The token is sealed in this phone's Keystore and never leaves it.",
                color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall, textAlign = TextAlign.Center)
        }
    }
}
