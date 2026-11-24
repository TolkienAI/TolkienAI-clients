package ai.tolkien.client.settings

/** One consult: a question, the bot's answer (if the service answered), no task and no polling. */
data class ConsultResult(
    val answered: Boolean,
    val answer: String,
    val botName: String? = null,
    val unsupportedEndpoint: Boolean = false,
    val botNotFound: Boolean = false,
)
