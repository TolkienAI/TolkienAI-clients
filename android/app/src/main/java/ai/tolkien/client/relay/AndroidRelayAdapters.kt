package ai.tolkien.client.relay

import ai.tolkien.client.BuildConfig
import ai.tolkien.client.settings.DevicePrefs
import android.Manifest
import android.app.role.RoleManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.CallLog
import android.provider.Telephony
import android.telephony.SmsManager
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import java.time.Instant

/**
 * Android platform SMS sender using [SmsManager].
 * Sends the EXACT approved text (using multipart delivery for >160-char messages so nothing is truncated).
 * Never logs phone numbers or SMS bodies.
 */
class AndroidSmsDispatcher(private val context: Context) : SmsDispatcher {
    override fun sendExact(to: String, body: String): Result<Unit> {
        if (context.checkSelfPermission(Manifest.permission.SEND_SMS) != PackageManager.PERMISSION_GRANTED) {
            return Result.failure(SecurityException("SEND_SMS permission is not granted."))
        }
        return runCatching {
            val manager = if (Build.VERSION.SDK_INT >= 31) {
                context.getSystemService(SmsManager::class.java)
            } else {
                @Suppress("DEPRECATION")
                SmsManager.getDefault()
            } ?: error("SMS service unavailable on this device.")

            val parts = manager.divideMessage(body)
            if (parts.size <= 1) {
                manager.sendTextMessage(to, null, body, null, null)
            } else {
                manager.sendMultipartTextMessage(to, null, parts, null, null)
            }
        }
    }
}

/**
 * Android platform call placer using [Intent.ACTION_CALL].
 * Scope: the phone dials the approved number and the owner talks — NO AI call-answering.
 * Never logs the phone number.
 */
class AndroidCallDispatcher(private val context: Context) : CallDispatcher {
    override fun placeCall(to: String): Result<Unit> {
        if (context.checkSelfPermission(Manifest.permission.CALL_PHONE) != PackageManager.PERMISSION_GRANTED) {
            return Result.failure(SecurityException("CALL_PHONE permission is not granted."))
        }
        return runCatching {
            val intent = Intent(Intent.ACTION_CALL, Uri.parse("tel:" + Uri.encode(to))).apply {
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            context.startActivity(intent)
        }
    }
}

/**
 * Permission, Default SMS Role, and no-hard-no alternative intent helpers.
 */
object AndroidPhoneHelpers {
    val smsPermissions = arrayOf(
        Manifest.permission.SEND_SMS,
        Manifest.permission.RECEIVE_SMS,
        Manifest.permission.READ_SMS,
    )

    fun hasAllSmsPermissions(context: Context): Boolean =
        smsPermissions.all { context.checkSelfPermission(it) == PackageManager.PERMISSION_GRANTED }

    fun hasCallPhonePermission(context: Context): Boolean =
        context.checkSelfPermission(Manifest.permission.CALL_PHONE) == PackageManager.PERMISSION_GRANTED

    fun hasReadCallLogPermission(context: Context): Boolean =
        context.checkSelfPermission(Manifest.permission.READ_CALL_LOG) == PackageManager.PERMISSION_GRANTED

    fun holdsDefaultSmsRole(context: Context): Boolean = runCatching {
        if (Build.VERSION.SDK_INT >= 29) {
            val rm = context.getSystemService(RoleManager::class.java)
            rm != null && rm.isRoleAvailable(RoleManager.ROLE_SMS) && rm.isRoleHeld(RoleManager.ROLE_SMS)
        } else {
            Telephony.Sms.getDefaultSmsPackage(context) == context.packageName
        }
    }.getOrDefault(false)

    /** Builds the system intent to request Android's Default SMS Role when needed. */
    fun createSmsRoleRequestIntent(context: Context): Intent? = runCatching {
        if (Build.VERSION.SDK_INT >= 29) {
            val rm = context.getSystemService(RoleManager::class.java)
            if (rm != null && rm.isRoleAvailable(RoleManager.ROLE_SMS) && !rm.isRoleHeld(RoleManager.ROLE_SMS)) {
                rm.createRequestRoleIntent(RoleManager.ROLE_SMS)
            } else {
                null
            }
        } else {
            Intent(Telephony.Sms.Intents.ACTION_CHANGE_DEFAULT).apply {
                putExtra(Telephony.Sms.Intents.EXTRA_PACKAGE_NAME, context.packageName)
            }
        }
    }.getOrNull()

    /** No-permission alternative (no-hard-no): opens the phone's default SMS composer prefilled. */
    fun openSmsComposerFallback(context: Context, to: String = "", body: String = ""): Boolean = runCatching {
        val uri = Uri.parse("smsto:" + Uri.encode(to))
        val intent = Intent(Intent.ACTION_SENDTO, uri).apply {
            if (body.isNotBlank()) putExtra("sms_body", body)
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        context.startActivity(intent)
        true
    }.getOrDefault(false)

    /** No-permission alternative (no-hard-no): opens the phone's system dialer prefilled (ACTION_DIAL). */
    fun openDialerFallback(context: Context, number: String = ""): Boolean = runCatching {
        val uri = Uri.parse("tel:" + Uri.encode(number))
        val intent = Intent(Intent.ACTION_DIAL, uri).apply {
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        context.startActivity(intent)
        true
    }.getOrDefault(false)

    /** Reads recent device call log entries ONLY when READ_CALL_LOG has been explicitly granted. */
    fun readRecentDeviceCallLog(context: Context, limit: Int = 25): List<CallLogEntry> {
        if (!hasReadCallLogPermission(context)) return emptyList()
        val entries = mutableListOf<CallLogEntry>()
        val projection = arrayOf(
            CallLog.Calls._ID,
            CallLog.Calls.NUMBER,
            CallLog.Calls.TYPE,
            CallLog.Calls.DURATION,
            CallLog.Calls.DATE,
        )
        runCatching {
            context.contentResolver.query(
                CallLog.Calls.CONTENT_URI,
                projection,
                null,
                null,
                "${CallLog.Calls.DATE} DESC",
            )?.use { cursor ->
                val idIdx = cursor.getColumnIndex(CallLog.Calls._ID)
                val numIdx = cursor.getColumnIndex(CallLog.Calls.NUMBER)
                val typeIdx = cursor.getColumnIndex(CallLog.Calls.TYPE)
                val durIdx = cursor.getColumnIndex(CallLog.Calls.DURATION)
                val dateIdx = cursor.getColumnIndex(CallLog.Calls.DATE)
                while (cursor.moveToNext() && entries.size < limit) {
                    val number = if (numIdx >= 0) cursor.getString(numIdx).orEmpty() else ""
                    if (number.isBlank()) continue
                    val id = if (idIdx >= 0) cursor.getString(idIdx).orEmpty() else "${entries.size}"
                    val rawType = if (typeIdx >= 0) cursor.getInt(typeIdx) else CallLog.Calls.OUTGOING_TYPE
                    val direction = when (rawType) {
                        CallLog.Calls.INCOMING_TYPE -> "incoming"
                        CallLog.Calls.MISSED_TYPE -> "missed"
                        else -> "outgoing"
                    }
                    val duration = if (durIdx >= 0) cursor.getInt(durIdx).coerceAtLeast(0) else 0
                    val epochMs = if (dateIdx >= 0) cursor.getLong(dateIdx) else System.currentTimeMillis()
                    entries += CallLogEntry(
                        number = number,
                        direction = direction,
                        durationSeconds = duration,
                        at = Instant.ofEpochMilli(epochMs).toString(),
                        deviceCallId = "call-$id",
                    )
                }
            }
        }
        return entries
    }
}

/**
 * Receives incoming SMS broadcasts when the owner has paired the relay AND turned SMS relay ON.
 * Security invariants:
 * - Unpaired or disabled => returns immediately and does NOTHING.
 * - Never logs sender phone numbers or SMS message bodies.
 */
class InboundSmsReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action != Telephony.Sms.Intents.SMS_RECEIVED_ACTION) return
        val prefs = DevicePrefs(context)
        if (!prefs.smsRelayEnabled) return
        val store = KeystoreRelayCredentialStore(context)
        if (!store.isPaired) return
        val baseUrl = store.baseUrl ?: return
        val messages = Telephony.Sms.Intents.getMessagesFromIntent(intent)
        if (messages.isNullOrEmpty()) return

        // Reassemble multi-part SMS from the same broadcast by sender + timestamp.
        val grouped = linkedMapOf<String, MutableList<android.telephony.SmsMessage>>()
        for (msg in messages) {
            val sender = msg.originatingAddress.orEmpty()
            if (sender.isBlank()) continue
            val key = "$sender|${msg.timestampMillis / 1000}"
            grouped.getOrPut(key) { mutableListOf() }.add(msg)
        }
        if (grouped.isEmpty()) return

        val pending = goAsync()
        CoroutineScope(Dispatchers.IO).launch {
            try {
                val gateway = RelayApiClient(baseUrl, allowLoopback = BuildConfig.ALLOW_LOOPBACK)
                val engine = PhoneRelayEngine(
                    credentials = store,
                    gateway = gateway,
                    smsSender = AndroidSmsDispatcher(context),
                    callPlacer = AndroidCallDispatcher(context),
                    log = AndroidRelayLog,
                ).apply {
                    smsRelayEnabled = true
                }
                for ((_, parts) in grouped) {
                    val first = parts.first()
                    val from = first.originatingAddress.orEmpty()
                    val body = parts.joinToString("") { it.messageBody.orEmpty() }
                    val ts = first.timestampMillis
                    val deviceMsgId = "sms-${ts}-${from.hashCode().toUInt()}-${body.length}"
                    engine.forwardInboundSms(
                        InboundSms(
                            from = from,
                            body = body,
                            receivedAt = Instant.ofEpochMilli(ts).toString(),
                            deviceMessageId = deviceMsgId,
                        ),
                    )
                }
            } catch (_: Exception) {
                AndroidRelayLog.record(RelayLogLevel.ERROR, "inbound_sms_receiver_failed")
            } finally {
                pending.finish()
            }
        }
    }
}
