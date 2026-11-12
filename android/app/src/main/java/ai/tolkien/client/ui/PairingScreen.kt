package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp

@Composable
fun PairingScreen(vm: AppViewModel) {
    var url by rememberSaveable { mutableStateOf("https://") }
    // Deliberately not saveable: the one-time code should not outlive the screen.
    var code by androidx.compose.runtime.remember { mutableStateOf("") }
    Surface(Modifier.fillMaxSize()) {
        Column(Modifier.safeDrawingPadding().padding(24.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
            Text("Pair with TolkienAI", style = MaterialTheme.typography.headlineSmall)
            Text("Tailscale must be on. Create a one-time code on the server, then enter it here. " +
                "The code works once; this phone then keeps its own token in the Android Keystore.")
            OutlinedTextField(url, { url = it }, label = { Text("Tailnet address") },
                placeholder = { Text("https://inspiron.example.ts.net") }, singleLine = true,
                modifier = Modifier.fillMaxWidth())
            OutlinedTextField(code, { code = it }, label = { Text("One-time code") }, singleLine = true,
                modifier = Modifier.fillMaxWidth())
            Button(onClick = { vm.pair(url, code); code = "" },
                enabled = !vm.busy && code.isNotBlank() && url.length > 8, modifier = Modifier.fillMaxWidth()) {
                Text(if (vm.busy) "Pairing…" else "Pair")
            }
        }
    }
}
