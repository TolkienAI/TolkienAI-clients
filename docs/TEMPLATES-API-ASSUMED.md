# Templates API — the shapes the clients assume

The service half (`/home/errin/templates-spec.md`) names five endpoints but not their JSON. Until the
service's own contract section lands, both clients (Android `TemplatesApi.kt`, Windows `ApiClient.Templates.cs`)
read and send exactly the shapes below. Every reader is tolerant (unknown fields ignored, missing fields
defaulted), so the service may add fields freely. **If the service differs, change it in these two files only.**

All answers carry `"ok": true`; errors are the usual `{"ok":false,"error","code"}`.

## GET /api/v1/templates
```json
{"ok":true,"templates":[{
  "id":"trip-planner","kind":"bot","name":"…","blurb":"one-line role","category":"Everyday",
  "description":"a short paragraph","try":"example prompt","notes":["Works with …","Includes a paused routine"],
  "avatar":{"color":"#6fb39f","glyph":"T"},
  "bots":1,"playbooks":0,"connectors":["GitHub"],"source":"builtin"
}]}
```
`kind` is `"bot"` or `"team"`. `category` is free text (the Explore chips are built from what the list holds;
the spec's six — Everyday, Work, Writing, Design, Sales, Personal — are shown first when present).
`source` is `"builtin"` or `"imported"`.

## GET /api/v1/templates/{id}
`{"ok":true,"template":{…card fields…,"members":[{"name","blurb"}],"playbooks":[{"title","summary","steps":["…"]}]}}`
Used for the confirm step (what will be created).

## POST /api/v1/templates/{id}/load
Body `{}`. Answer: `{"ok":true,"kind":"bot|team","bots":[<bot card as in GET /bots>]}` (or `"created":["id",…]`).
The client refreshes the team list afterwards, so only the count and names matter.

## POST /api/v1/templates/import
One of `{"repo":"owner/repo"}` (a github.com address is also sent as typed) or
`{"files":[{"path":"team.json","text":"…"}]}` (a folder upload: every `.json`, `.yaml`, `.yml` file, as text).
Answer: `{"ok":true,"imported":[{"id","kind","name"}]}`.

## GET /api/v1/templates/{id}/export
The template file itself (bytes, JSON). `id` is a template id. To share something *built here*, the clients ask
`GET /api/v1/templates/{bot id}/export?from=bot` (a bot you made) or
`GET /api/v1/templates/team/export?from=team` (the whole current team). **This `?from=` convention is the
client's assumption — confirm with the service half.**
