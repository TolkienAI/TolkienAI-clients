package ai.tolkien.client

import ai.tolkien.client.ui.ApprovalsScreen
import ai.tolkien.client.ui.BrandMark
import ai.tolkien.client.ui.ChatScreen
import ai.tolkien.client.ui.PairingScreen
import ai.tolkien.client.ui.StatusScreen
import ai.tolkien.client.ui.TolkienTheme
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.isImeVisible
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.Column
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Badge
import androidx.compose.material3.BadgedBox
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.NavigationBarItemDefaults
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.unit.dp

class MainActivity : ComponentActivity() {
    private val vm: AppViewModel by viewModels()

    override fun onStart() { super.onStart(); vm.foreground = true; if (vm.paired) vm.refreshApprovals(quiet = true) }
    override fun onStop() { vm.foreground = false; super.onStop() }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            TolkienTheme {
              androidx.compose.material3.Surface(Modifier.fillMaxSize(), color = MaterialTheme.colorScheme.background) {
                vm.error?.let { message ->
                    AlertDialog(
                        onDismissRequest = vm::clearError,
                        confirmButton = { TextButton(onClick = vm::clearError) { Text("OK") } },
                        text = { Text(message) },
                    )
                }
                if (!vm.paired) PairingScreen(vm) else AppShell(vm)
              }
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
private fun AppShell(vm: AppViewModel) {
    var tab by rememberSaveable { mutableIntStateOf(0) }
    var menu by remember { mutableStateOf(false) }
    var confirmUnpair by remember { mutableStateOf(false) }
    val pending = vm.approvals.count { it.pending }
    val keyboard = WindowInsets.isImeVisible
    val cs = MaterialTheme.colorScheme

    if (confirmUnpair) AlertDialog(
        onDismissRequest = { confirmUnpair = false },
        title = { Text("Unpair this phone?") },
        text = { Text("Its token stops working at once. To use the app again you will need a new one-time code.") },
        confirmButton = { TextButton({ confirmUnpair = false; vm.unpair() }) { Text("Unpair", color = cs.error) } },
        dismissButton = { TextButton({ confirmUnpair = false }) { Text("Cancel") } },
    )

    Scaffold(
        modifier = Modifier.imePadding(),
        containerColor = cs.background,
        topBar = {
            TopAppBar(
                title = {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        BrandMark(30.dp)
                        Column {
                            Text("TolkienAI", style = MaterialTheme.typography.titleMedium)
                            Text(vm.baseUrl.removePrefix("https://").removePrefix("http://"),
                                style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant, maxLines = 1)
                        }
                    }
                },
                actions = {
                    Box {
                        IconButton({ menu = true }) { Icon(painterResource(R.drawable.ic_more), "Menu") }
                        DropdownMenu(menu, { menu = false }) {
                            DropdownMenuItem(text = { Text("Unpair this phone") },
                                leadingIcon = { Icon(painterResource(R.drawable.ic_unlink), null) },
                                onClick = { menu = false; confirmUnpair = true })
                        }
                    }
                },
                colors = TopAppBarDefaults.topAppBarColors(containerColor = cs.background),
            )
        },
        bottomBar = {
            if (!keyboard) NavigationBar(containerColor = cs.surfaceContainerLow) {
                val items = listOf(
                    Triple("Chat", R.drawable.ic_chat, 0), Triple("Approvals", R.drawable.ic_shield, pending),
                    Triple("Status", R.drawable.ic_pulse, 0),
                )
                items.forEachIndexed { i, (label, icon, badge) ->
                    NavigationBarItem(
                        selected = tab == i, onClick = { tab = i },
                        icon = {
                            BadgedBox(badge = { if (badge > 0) Badge(containerColor = cs.tertiary) { Text("$badge") } }) {
                                Icon(painterResource(icon), label)
                            }
                        },
                        label = { Text(label) },
                        colors = NavigationBarItemDefaults.colors(indicatorColor = cs.primaryContainer),
                    )
                }
            }
        },
    ) { inner ->
        Box(Modifier.fillMaxSize().padding(inner)) {
            when (tab) {
                0 -> ChatScreen(vm, onReviewApprovals = { tab = 1 })
                1 -> ApprovalsScreen(vm)
                else -> StatusScreen(vm)
            }
        }
    }
}
