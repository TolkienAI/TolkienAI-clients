# Sessions (thread close/reopen/delete) API — the shapes this client reads

> **NOT CONFIRMED.** Unlike `TEMPLATES-API-ASSUMED.md`, this slice has not been checked against a running
> service. Dispatch job #43 (`slice-thread-close`) is the service half; the brief for workstream (12) says to
> build against "the contract in `thread-close-endpoint.md` (coordinator's copy)". That file does not exist
> anywhere under `C:\Users\tolki\build-queue` (checked twice, by name and by content, while building this). This
> client is built against the four endpoints and the semantics written in `wave2-desktop-rework.md` §(12) alone:
> `POST /api/v1/sessions/<id>/close`, `POST /api/v1/sessions/<id>/reopen`, `DELETE /api/v1/sessions/<id>`,
> `GET /api/v1/sessions` (`?include_closed=1`) — close keeps history and is restorable, delete does not and asks
> for confirmation first, and the service "keeps the session file, flagged closed". The JSON shapes below are
> this client's own best-effort guess, built the same way `TEMPLATES-API-ASSUMED.md` was before it was confirmed.
> **If the service differs, change it here and in `TolkienAI.Client.Core/Sessions.cs` only.**

A thread's id and a session's id are the same value in this codebase (`BotThread.Id` /
`ThreadRow.Id` already flow into `GET /api/v1/sessions/{id}/...`-shaped calls elsewhere, e.g. history). This
slice's endpoints are assumed to accept that same id.

`GET /api/v1/sessions` is a **top-level** endpoint, not nested under a bot, and the brief does not say it takes
a bot-scoping query parameter. This client asks for every session (`include_closed=true`) and filters to the
open bot's `bot_id` itself; a service that omits `bot_id` on each session will show an empty Closed view rather
than one bot's threads mixed with another's — reported honestly in the depth report, not patched over with a
guess.

All answers are assumed to carry `"ok": true`; errors are the usual `{"ok":false,"error","code"}` (matching
every other endpoint in `docs/API-CONTRACT.md`). A service older than this slice answers all four with 404
"No such page or endpoint." (`ApiException.IsMissingEndpoint()`), 405 or 501; the client says so in the UI
instead of pretending the action worked.

## GET /api/v1/sessions?include_closed=true|false
```json
{"ok":true,"sessions":[{
  "id":"t_abc123","bot_id":"wren","bot_name":"Wren","title":"draft the Q3 memo",
  "status":"done","closed":true,"closed_at":"2026-11-20T09:14:00-05:00",
  "created_at":"2026-11-18T10:00:00-05:00","updated_at":"2026-11-20T09:14:00-05:00",
  "task_count":3,"preview":"Here is the Q3 memo draft…"
}]}
```
`status` is the thread's own status word, the same vocabulary as `BotThread.Status` (`queued` / `running` /
`waiting-review` / `done` / `failed` / `idle`) — independent of `closed`. A thread can be closed while its last
task is `done` or `failed`; reopening is assumed to restore that status rather than resetting it.
`include_closed=false` is assumed to answer only open sessions (so a plain `GET /api/v1/sessions` could replace
a bot's `threads` list across the whole team, though this client does not use it that way — it keeps reading
`threads` from `GET /api/v1/bots/{id}` for the open list, and only uses this endpoint for the Closed view, to
touch as little of the existing, working contract as possible).

## POST /api/v1/sessions/{id}/close
Body `{}`. Answer: `{"ok":true,"session":{…one session, "closed":true…}}`. Assumed idempotent (closing an
already-closed session answers 200 again, not an error), matching the "exactly once, safe to retry" rule this
client follows for every mutating call.

## POST /api/v1/sessions/{id}/reopen
Body `{}`. Answer: `{"ok":true,"session":{…one session, "closed":false…}}`.

## DELETE /api/v1/sessions/{id}
No body. Answer: `{"ok":true}` (no `session` — there is nothing left to describe). The client asks the owner to
confirm before this call is ever made; the service is not asked to confirm a second time.
