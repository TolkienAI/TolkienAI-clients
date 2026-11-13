package ai.tolkien.client.api

import kotlinx.serialization.json.JsonObject

/** Shapes from the served contract (tolkienai/docs/API-CONTRACT.md, v0.4.0). Unknown fields ignored. */

data class PairResult(val nodeId: String, val token: String, val name: String, val capabilities: List<String>)

data class Bucket(
    val turns: Long = 0, val inputTokens: Long = 0, val outputTokens: Long = 0,
    val totalTokens: Long = 0, val estCostUsd: Double = 0.0, val turnsUsageUnknown: Long = 0,
) {
    companion object {
        fun from(o: JsonObject?) = if (o == null) Bucket() else Bucket(
            o.long("turns"), o.long("input_tokens"), o.long("output_tokens"),
            o.long("total_tokens"), o.dbl("est_cost_usd"), o.long("turns_usage_unknown"),
        )
    }
}

data class BrainStatus(
    val name: String, val label: String, val kind: String, val model: String,
    val state: String, val detail: String, val ownerAction: String,
) {
    val ready: Boolean get() = state == "ready"
}

data class ServiceStatus(
    val version: String, val startedAt: String, val defaultBrain: String,
    val brains: List<BrainStatus>, val commandPolicy: String, val approvalsPending: Int,
    val doors: Map<String, Boolean>, val pairedNodes: Int,
    val allTime: Bucket, val sinceReset: Bucket,
) {
    companion object {
        fun from(o: JsonObject): ServiceStatus {
            val brainsObj = o.obj("brains") ?: JsonObject(emptyMap())
            val brains = brainsObj.keys.map { name ->
                val b = brainsObj.obj(name) ?: JsonObject(emptyMap())
                BrainStatus(name, b.str("label"), b.str("kind"), b.str("model"), b.str("state"),
                    b.str("detail"), b.str("owner_action"))
            }
            val doorsObj = o.obj("doors") ?: JsonObject(emptyMap())
            val usage = o.obj("usage")
            return ServiceStatus(
                version = o.str("version"), startedAt = o.str("started_at"),
                defaultBrain = o.str("default_brain"), brains = brains,
                commandPolicy = o.obj("policy")?.str("command_policy") ?: "",
                approvalsPending = o.long("approvals_pending").toInt(),
                doors = doorsObj.keys.associateWith { doorsObj.bool(it) },
                pairedNodes = o.long("paired_nodes").toInt(),
                allTime = Bucket.from(usage?.obj("all_time")?.obj("total")),
                sinceReset = Bucket.from(usage?.obj("since_reset")?.obj("total")),
            )
        }
    }
}

data class Approval(
    val id: String, val status: String, val kind: String, val action: String,
    val whyAsked: String, val agentReason: String, val effects: String,
    val createdAt: String, val expiresAt: String, val expiresEpoch: Double,
    val session: String, val door: String, val brain: String,
    val decidedBy: String, val jobId: String,
) {
    val pending: Boolean get() = status == "pending"
    val isBuildMerge: Boolean get() = kind == "build_merge"

    companion object {
        fun from(o: JsonObject) = Approval(
            o.str("id"), o.str("status"), o.str("kind"), o.str("action"),
            o.str("why_asked"), o.str("agent_reason"), o.str("effects"),
            o.str("created_at"), o.str("expires_at"), o.dbl("expires_epoch"),
            o.str("session"), o.str("door"), o.str("brain"),
            o.str("decided_by"), o.str("job_id"),
        )
    }
}

/** Reply to approve/deny. [mergeNote] is set for build_merge approvals (the contract's `merge` object). */
data class Decision(val approval: Approval, val mergeStarted: Boolean?, val mergeNote: String)

data class ToolUse(val tool: String, val status: String, val action: String)

data class ChatReply(
    val turnId: String, val brain: String, val model: String, val text: String, val status: String,
    val note: String, val toolsUsed: List<ToolUse>, val turn: Bucket, val session: Bucket,
    val reminder: String,
)

data class HistoryMessage(val fromOwner: Boolean, val text: String, val at: String, val brain: String)

data class NodeInfo(val id: String, val name: String, val platform: String, val capabilities: List<String>)
