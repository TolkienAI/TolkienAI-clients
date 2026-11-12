package ai.tolkien.client

import ai.tolkien.client.ui.ApprovalsScreen
import ai.tolkien.client.ui.ChatScreen
import ai.tolkien.client.ui.PairingScreen
import ai.tolkien.client.ui.StatusScreen
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.viewModels
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier

class MainActivity : ComponentActivity() {
    private val vm: AppViewModel by viewModels()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            MaterialTheme(colorScheme = if (isSystemInDarkTheme()) darkColorScheme() else lightColorScheme()) {
                vm.error?.let { message ->
                    AlertDialog(
                        onDismissRequest = vm::clearError,
                        confirmButton = { TextButton(onClick = vm::clearError) { Text("OK") } },
                        text = { Text(message) },
                    )
                }
                if (!vm.paired) {
                    PairingScreen(vm)
                } else {
                    var tab by rememberSaveable { mutableIntStateOf(0) }
                    val pending = vm.approvals.size
                    val tabs = listOf("Chat", if (pending > 0) "Approvals ($pending)" else "Approvals", "Status")
                    Scaffold(bottomBar = {
                        NavigationBar {
                            tabs.forEachIndexed { i, label ->
                                NavigationBarItem(selected = tab == i, onClick = { tab = i },
                                    icon = {}, label = { Text(label) })
                            }
                        }
                    }) { inner ->
                        Box(Modifier.fillMaxSize().padding(inner)) {
                            when (tab) {
                                0 -> ChatScreen(vm)
                                1 -> ApprovalsScreen(vm)
                                else -> StatusScreen(vm)
                            }
                        }
                    }
                }
            }
        }
    }
}
