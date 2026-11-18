package ai.tolkien.client.api

import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/**
 * Templates: ready-made bots and team templates. The shapes are the ones docs/TEMPLATES-API-ASSUMED.md
 * writes down, confirmed against the service's contract §10.11 (2026-11-17); readers tolerate anything else.
 */

/** One template as the Explore list and the confirm step show it. */
data class TemplateCard(
    val id: String,
    /** "bot" or "team". */
    val kind: String,
    val name: String,
    val blurb: String,
    val category: String,
    val description: String,
    val tryText: String,
    val notes: List<String>,
    val color: String,
    val glyph: String,
    val bots: Int,
    val playbooks: Int,
    val connectors: List<String>,
    /** "builtin" or "imported". */
    val source: String,
    /** Only on the full template (GET /templates/{id}). */
    val members: List<TemplateMember> = emptyList(),
    val playbookList: List<TemplatePlaybook> = emptyList(),
) {
    val isTeam: Boolean get() = kind == "team"
    val isBot: Boolean get() = !isTeam

    companion object {
        fun from(o: JsonObject): TemplateCard {
            val av = o.obj("avatar")
            val kind = if (o.str("kind") == "team") "team" else "bot"
            // "playbooks" is a count on the list and a list on the full template.
            val pbList = o.objs("playbooks")
            return TemplateCard(
                id = o.str("id"), kind = kind, name = o.str("name"), blurb = o.str("blurb"),
                category = o.str("category"), description = o.str("description"), tryText = o.str("try"),
                notes = o.strList("notes"), color = av?.str("color") ?: "", glyph = av?.str("glyph") ?: "",
                bots = o.long("bots").toInt().let { if (it == 0 && kind == "bot") 1 else it },
                playbooks = if (pbList.isNotEmpty()) pbList.size else o.long("playbooks").toInt(),
                connectors = o.strList("connectors"), source = o.str("source", "builtin"),
                members = o.objs("members").map { TemplateMember(it.str("name"), it.str("blurb")) },
                playbookList = pbList.map { TemplatePlaybook(it.str("title"), it.str("summary"), it.strList("steps")) },
            )
        }
    }
}

data class TemplateMember(val name: String, val blurb: String)
data class TemplatePlaybook(val title: String, val summary: String, val steps: List<String>)

/** What a load made: the bots now on the team. */
data class TemplateLoaded(val kind: String, val botIds: List<String>, val botNames: List<String>)

data class ImportedTemplate(val id: String, val kind: String, val name: String)

/** A file the owner handed over from a folder. */
data class TemplateFile(val path: String, val text: String)

private fun ApiClient.tpl(id: String) = "/api/v1/templates/${enc(id)}"

suspend fun ApiClient.templates(token: String): List<TemplateCard> =
    call("GET", "/api/v1/templates", token, null).objs("templates").map(TemplateCard::from)

suspend fun ApiClient.template(token: String, id: String): TemplateCard =
    TemplateCard.from(call("GET", tpl(id), token, null).obj("template") ?: JsonObject(emptyMap()))

suspend fun ApiClient.loadTemplate(token: String, id: String): TemplateLoaded {
    val r = call("POST", "${tpl(id)}/load", token, JsonObject(emptyMap()))
    val bots = r.objs("bots")
    val ids = bots.map { it.str("id") }.ifEmpty { r.strList("created") }
    return TemplateLoaded(r.str("kind"), ids.filter { it.isNotBlank() }, bots.map { it.str("name") }.filter { it.isNotBlank() })
}

/** A github repository ("owner/repo" or an address) or a folder's files — exactly one. */
suspend fun ApiClient.importTemplates(token: String, repo: String?, files: List<TemplateFile>?): List<ImportedTemplate> {
    require((repo != null) != (files != null)) { "Import takes a repository or a folder, not both." }
    val body = if (repo != null) JsonObject(mapOf("repo" to JsonPrimitive(repo.trim())))
    else JsonObject(mapOf("files" to JsonArray(files!!.map { f ->
        JsonObject(mapOf("path" to JsonPrimitive(f.path), "text" to JsonPrimitive(f.text))) as JsonElement })))
    return call("POST", "/api/v1/templates/import", token, body).objs("imported")
        .map { ImportedTemplate(it.str("id"), it.str("kind"), it.str("name")) }
}

/** The template file for [id]; [from] is "bot" or "team" when sharing something built here, "" for a template. */
suspend fun ApiClient.exportTemplate(token: String, id: String, from: String = ""): ByteArray =
    callBytes(tpl(id) + "/export" + if (from.isNotEmpty()) "?from=${enc(from)}" else "", token, maxBytes = 2 * 1024 * 1024)
