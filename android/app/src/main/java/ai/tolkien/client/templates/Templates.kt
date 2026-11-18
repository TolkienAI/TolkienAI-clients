package ai.tolkien.client.templates

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.TemplateCard
import ai.tolkien.client.api.TemplateFile
import ai.tolkien.client.api.TemplateLoaded
import ai.tolkien.client.api.ImportedTemplate
import ai.tolkien.client.api.exportTemplate
import ai.tolkien.client.api.importTemplates
import ai.tolkien.client.api.loadTemplate
import ai.tolkien.client.api.template
import ai.tolkien.client.api.templates
import ai.tolkien.client.settings.Load

/** The pure rules of the Explore list: categories, search, the folder's files. No Android, no network. */
object Templates {
    /** The spec's six, shown first (in this order) when the list holds them. */
    val STANDARD = listOf("Everyday", "Work", "Writing", "Design", "Sales", "Personal")
    const val ALL = "All"

    /** "All", then the standard categories that exist, then any other the list holds (alphabetical). */
    fun categories(cards: List<TemplateCard>): List<String> {
        val have = cards.map { it.category.trim() }.filter { it.isNotEmpty() }.distinctBy { it.lowercase() }
        val std = STANDARD.filter { s -> have.any { it.equals(s, ignoreCase = true) } }
        val rest = have.filter { h -> STANDARD.none { it.equals(h, ignoreCase = true) } }.sortedBy { it.lowercase() }
        return listOf(ALL) + std + rest
    }

    /** Cards of one kind, in [category] ("All" = every one), matching every word of [query] in name, blurb, description, category or connectors. */
    fun filter(cards: List<TemplateCard>, team: Boolean, category: String = ALL, query: String = ""): List<TemplateCard> {
        val words = query.lowercase().split(Regex("\\s+")).filter { it.isNotEmpty() }
        return cards.filter { it.isTeam == team }
            .filter { category == ALL || it.category.equals(category, ignoreCase = true) }
            .filter { c ->
                val hay = (listOf(c.name, c.blurb, c.description, c.category) + c.connectors).joinToString(" ").lowercase()
                words.all { it in hay }
            }
    }

    /** "3 bots · 2 playbooks · GitHub, Reddit" — a team's counts line. */
    fun teamLine(c: TemplateCard): String = buildList {
        add(if (c.bots == 1) "1 bot" else "${c.bots} bots")
        add(if (c.playbooks == 1) "1 playbook" else "${c.playbooks} playbooks")
        if (c.connectors.isNotEmpty()) add(c.connectors.joinToString(", "))
    }.joinToString(" · ")

    /** The files of a folder worth sending: .json / .yaml / .yml, not hidden, at most [maxFiles] and [maxBytes] each. */
    fun importable(names: List<String>): List<String> =
        names.filter { n -> val base = n.substringAfterLast('/'); !base.startsWith(".") &&
            base.substringAfterLast('.', "").lowercase() in setOf("json", "yaml", "yml") }

    const val MAX_FILES = 40
    const val MAX_FILE_BYTES = 256 * 1024

    /** Why a repository field cannot be sent, or null. The service has the last word. */
    fun repoProblem(input: String): String? {
        val r = input.trim()
        return if (r.isEmpty() || !r.removePrefix("https://").removePrefix("http://").removePrefix("github.com/").contains('/'))
            "Give it as owner/repo, or paste the repository's github.com address." else null
    }

    /** A safe file name for a shared template: "<name>.template.json". */
    fun fileName(name: String): String =
        name.lowercase().replace(Regex("[^a-z0-9]+"), "-").trim('-').ifEmpty { "template" } + ".template.json"
}

/** What the Templates page draws. */
data class TemplatesState(
    val list: Load<List<TemplateCard>> = Load.Idle,
    /** The template the owner tapped Add/Load on: what will be made, read in full, before they confirm. */
    val confirming: Load<TemplateCard>? = null,
)

/**
 * The Templates page's working parts: read the list, read one in full, load one, import, export. Plain
 * Kotlin like [ai.tolkien.client.crew.CrewController]; the view-model wraps it. Calls throw ApiException.
 */
class TemplatesController(
    private val api: ApiClient,
    private val token: () -> String,
    private val onChange: (TemplatesState) -> Unit = {},
) {
    var state = TemplatesState(); private set
    private fun set(next: TemplatesState) { state = next; onChange(next) }

    suspend fun refresh() {
        if (state.list !is Load.Ready) set(state.copy(list = Load.Loading))
        set(state.copy(list = Load.of("GET /api/v1/templates") { api.templates(token()) }))
    }

    /** Step one of Add/Load: read the template in full so the confirm shows what it will make. */
    suspend fun review(card: TemplateCard) {
        set(state.copy(confirming = Load.Ready(card)))   // the card is already enough to show; the full read adds the members
        val full = Load.of("GET /api/v1/templates/{id}") { api.template(token(), card.id) }
        if (state.confirming != null) set(state.copy(confirming = if (full is Load.Ready) Load.Ready(card.merge(full.value)) else Load.Ready(card)))
    }

    fun cancelReview() { set(state.copy(confirming = null)) }

    /** Step two: make it. */
    suspend fun confirm(id: String): TemplateLoaded {
        val done = api.loadTemplate(token(), id)
        set(state.copy(confirming = null))
        return done
    }

    suspend fun import(repo: String?, files: List<TemplateFile>?): List<ImportedTemplate> {
        if (repo != null) Templates.repoProblem(repo)?.let { throw IllegalArgumentException(it) }
        if (files != null) {
            require(files.isNotEmpty()) { "That folder has no .json or .yaml template files." }
            require(files.size <= Templates.MAX_FILES) { "That folder has more than ${Templates.MAX_FILES} template files." }
        }
        val got = api.importTemplates(token(), repo, files)
        refresh()
        return got
    }

    suspend fun export(id: String, from: String = ""): ByteArray = api.exportTemplate(token(), id, from)

    private fun TemplateCard.merge(full: TemplateCard) = if (full.id.isBlank()) this else
        copy(members = full.members, playbookList = full.playbookList,
            description = full.description.ifBlank { description }, notes = full.notes.ifEmpty { notes })
}
