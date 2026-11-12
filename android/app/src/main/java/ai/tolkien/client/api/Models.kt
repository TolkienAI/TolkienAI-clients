package ai.tolkien.client.api

import org.json.JSONObject

/** Shapes from docs/API-CONTRACT.md. Unknown fields are ignored; missing ones default. */

data class PairResult(val nodeId: String, val token: String)

data class Bucket(
    val turns: Long, val inputTokens: Long, val outputTokens: Long,
    val totalTokens: Long, val estCostUsd: Double, val turnsUsageUnknown: Long,
) {
    companion object {
        fun from(o: JSONObject?) = Bucket(
            o?.optLong("turns") ?: 0, o?.optLong("input_tokens") ?: 0, o?.optLong("output_tokens") ?: 0,
            o?.optLong("total_tokens") ?: 0, o?.optDouble("est_cost_usd", 0.0) ?: 0.0,
            o?.optLong("turns_usage_unknown") ?: 0,
        )
    }
}

data class BrainStatus(
    val name: String, val label: String, val model: String,
    val state: String, val detail: String, val ownerAction: String,
)

data class ServiceStatus(
    val version: String, val startedAt: String, val defaultBrain: String,
    val brains: List<BrainStatus>, val commandPolicy: String, val approvalsPending: Int,
    val doors: Map<String, Boolean>, val pairedNodes: Int,
    val allTime: Bucket, val sinceReset: Bucket,
) {
    companion object {
        fun from(o: JSONObject): ServiceStatus {
            val brainsObj = o.optJSONObject("brains") ?: JSONObject()
            val brains = brainsObj.keys().asSequence().map { name ->
                val b = brainsObj.optJSONObject(name) ?: JSONObject()
                BrainStatus(name, b.optString("label"), b.optString("model"), b.optString("state"),
                    b.optStringOrEmpty("detail"), b.optStringOrEmpty("owner_action"))
            }.toList()
            val doorsObj = o.optJSONObject("doors") ?: JSONObject()
            val usage = o.optJSONObject("usage")
            return ServiceStatus(
                version = o.optString("version"), startedAt = o.optString("started_at"),
                defaultBrain = o.optString("default_brain"), brains = brains,
                commandPolicy = o.optJSONObject("policy")?.optString("command_policy") ?: "",
                approvalsPending = o.optInt("approvals_pending"),
                doors = doorsObj.keys().asSequence().associateWith { doorsObj.optBoolean(it) },
                pairedNodes = o.optInt("paired_nodes"),
                allTime = Bucket.from(usage?.optJSONObject("all_time")?.optJSONObject("total")),
                sinceReset = Bucket.from(usage?.optJSONObject("since_reset")?.optJSONObject("total")),
            )
        }
    }
}

data class Approval(
    val id: String, val status: String, val kind: String, val action: String,
    val whyAsked: String, val agentReason: String, val effects: String,
    val createdAt: String, val expiresAt: String, val expiresEpoch: Double,
    val door: String, val brain: String,
) {
    companion object {
        fun from(o: JSONObject) = Approval(
            o.optString("id"), o.optString("status"), o.optString("kind"), o.optString("action"),
            o.optStringOrEmpty("why_asked"), o.optStringOrEmpty("agent_reason"), o.optStringOrEmpty("effects"),
            o.optString("created_at"), o.optString("expires_at"), o.optDouble("expires_epoch", 0.0),
            o.optStringOrEmpty("door"), o.optStringOrEmpty("brain"),
        )
    }
}

data class ToolUse(val status: String, val action: String)

data class ChatReply(
    val turnId: String, val brain: String, val text: String, val note: String,
    val toolsUsed: List<ToolUse>, val turn: Bucket, val session: Bucket,
)

/** org.json returns the string "null" for JSON null; this does not. */
internal fun JSONObject.optStringOrEmpty(key: String): String = if (isNull(key)) "" else optString(key)
