# TolkienAI client API contract (v1)

One contract for both clients (Android, Windows). No client invents its own endpoints.

Each endpoint is marked:
- **LIVE** — exists in the live service today, verified by reading the code. (Written against v0.3.0; the
  service is now 0.5.0 and serves every endpoint below — see section 6 and the served contract.)
- **PROPOSED** — does not exist on the server yet. The clients are coded to this shape; the server side
  must be built in the live repo by a later slice. Field names mirror the server's existing internal
  records (`approvals.py`, `usage.py`, `agent.py`) so the server can return them nearly as-is.

## Transport

- JSON over HTTP(S), UTF-8. `Content-Type: application/json` on every body.
- **Tailnet only.** The service binds `127.0.0.1:8787` today. PROPOSED exposure: `tailscale serve` on the
  server fronting that port, giving `https://<machine>.<tailnet>.ts.net`. Never Funnel, never a public
  port. Clients refuse a base URL that is not either `https://*.ts.net` or a `100.64.0.0/10` tailnet
  address (plain `http` allowed only for those addresses, since WireGuard already encrypts).
- Auth: `Authorization: Bearer <token>` on everything except `GET /api/health` and `POST /api/v1/pair`.
- Errors: non-2xx with `{"ok": false, "error": "<human text>", "code": "<machine_code>"}`.
  Codes: `unauthorized` (401), `forbidden` (403), `not_found` (404), `conflict` (409),
  `rate_limited` (429), `brain_blocked` / `brain_error` (502/503), `bad_request` (400).

## 1. Pairing — PROPOSED

Owner creates a one-time code on the server (PROPOSED CLI: `tolkienai pair --name "Pixel"`; code is
short-lived, single-use, shown only in that terminal). The device sends it once:

`POST /api/v1/pair` (no auth)

```json
{"code": "ABCD-1234", "device_name": "Pixel 9", "platform": "android"}
```

`platform` is `android` or `windows`. Response `200`:

```json
{"ok": true, "node_id": "n-1a2b3c4d", "token": "<opaque bearer token>", "capabilities": ["chat", "approvals", "status"]}
```

- The token is returned exactly once. The client stores it only in Android Keystore-protected storage /
  Windows Credential Manager. It is never logged, never written to a plain file.
- Wrong, used or expired code → `401 unauthorized`. Server should rate-limit (`429`).
- `DELETE /api/v1/pair` (auth) — PROPOSED: revoke this device's own token ("unpair"). `200 {"ok": true}`.

## 2. Health — LIVE

`GET /api/health` (no auth) → `{"ok": true, "name": "tolkienai", "version": "0.3.0", "pid": 123, "uptime_s": 12.3}`

## 3. Status — LIVE (auth requirement PROPOSED)

`GET /api/status` → as served today:

```json
{
  "ok": true, "version": "0.3.0", "pid": 123, "started_at": "2026-11-11T18:00:00-0500",
  "brains": {"gemini": {"label": "...", "kind": "standard", "model": "...", "state": "ready", "detail": "", "owner_action": ""}},
  "default_brain": "gemini",
  "policy": {"command_policy": "STRICT", "command_execution_enabled": true, "allowlist_version": 1, "allowlisted_forms": 0, "allowlist_problem": null},
  "tools": ["..."],
  "approvals_pending": 0,
  "audit_file": "...",
  "doors": {"test_chat": true, "telegram": false, "web": false, "watch": false, "public_tryit": false},
  "paired_nodes": 0,
  "usage": {
    "file": "...",
    "all_time": {"total": {"turns": 0, "input_tokens": 0, "output_tokens": 0, "total_tokens": 0, "est_cost_usd": 0.0, "turns_usage_unknown": 0}},
    "since_reset": {"total": {"...": "same bucket"}, "brains": {"gemini": {"...": "same bucket"}}},
    "sessions": {"<session_id>": {"...": "same bucket"}}
  }
}
```

Today it is unauthenticated because it is loopback-only. Once exposed on the tailnet it must require the
bearer token (PROPOSED). Clients always send the token when they have one and treat unknown fields as
optional. `brains.*.state` values other than `ready` are shown verbatim with `detail` / `owner_action`.

## 4. Chat — PROPOSED

`POST /api/v1/chat` (auth)

```json
{"session_id": "android-1a2b3c4d", "text": "hello", "brain": "gemini"}
```

`brain` optional (server default). `session_id` is client-chosen, stable per device conversation.
Response `200`:

```json
{
  "ok": true, "turn_id": "t-...", "session_id": "android-1a2b3c4d", "brain": "gemini",
  "text": "the full reply", "note": "",
  "tools_used": [{"status": "ran", "action": "..."}],
  "counter": {"turn": {"...": "bucket"}, "session": {"...": "bucket"}}
}
```

- v1 is request/response (no streaming). A turn may block up to **600 s** when a tool call is waiting on
  an approval, so clients use a read timeout ≥ 660 s and keep polling approvals while a turn is in flight.
- `brain_blocked` (door disabled / brain not ready) and `brain_error` carry `error` plus optional
  `owner_action` text to show the owner.
- Streaming (SSE at `POST /api/v1/chat/stream`) is deferred; not in v1.
- `GET /api/v1/chat/history?session_id=…&limit=…` → `{"ok": true, "messages": [{"role": "user|assistant", "text": "...", "at": "..."}]}` — PROPOSED, optional for v1; clients tolerate `404`.

## 5. Approvals — PROPOSED

`GET /api/v1/approvals?include_closed=false` (auth) →

```json
{"ok": true, "approvals": [{
  "id": "a-1a2b3c4d", "status": "pending", "kind": "command", "action": "the exact action",
  "why_asked": "...", "agent_reason": "...", "effects": "...",
  "created_at": "...", "expires_at": "...", "expires_epoch": 1794000000.0,
  "session": "...", "door": "...", "brain": "..."
}]}
```

`POST /api/v1/approvals/{id}/approve` and `POST /api/v1/approvals/{id}/deny` (auth), body `{"note": ""}`
→ `{"ok": true, "approval": {...same record, new status...}}`.

- Request no longer pending (expired / abandoned / already decided) → `409 conflict` with the server's
  message ("…nothing changed and nothing will run"). Clients show it and refresh the list.
- The server records `decided_by` as the paired node id. Clients must show `action` in full before the
  approve button is usable — one yes is for one exact action.
- Clients poll every 5 s while the inbox is visible or a chat turn is in flight; no push in v1.

## 6. The crew — bots, tasks, review — LIVE from service 0.5.0

*Added by the crew-app slice (Nov 14 2026). The server's own write-up is the authority:
`tolkienai/docs/API-CONTRACT.md`, section 7. Everything above marked PROPOSED has been LIVE since 0.4.0;
where this file and the served contract differ, the served contract wins.*

Both apps use exactly these, and nothing else, for the team view:

| Call | Capability | Used for |
|---|---|---|
| `GET /api/v1/bots` | `chat` | The team list / inbox: every bot as a card (the chief first) plus `review_count` for the "To review" pill. A `404` means the service is older than 0.5.0: the apps show the chief alone and say so. |
| `GET /api/v1/bots/{id}` | `chat` | A bot's page and its detail panel: the card with `personality`, its `tasks` (newest first) and its `threads`. |
| `POST /api/v1/bots` | `approvals` | "+ New → bot" and "+ Add" on the team map. Only `name` is required. |
| `PATCH /api/v1/bots/{id}` | `approvals` | The panel's Identity, Soul, Model and Access sections. Only changed fields are sent; `brain: null` means the chief's default; `tools: []` means chat-only. The chief accepts `name`, `role`, `avatar`, `group`, `personality`, `brain` and `tools` (Chief-edit slice). |
| `POST /api/v1/bots/{id}/tasks` | `chat` | A message in a bot's chat (`thread` continues the open thread), "+ New → task" (`delegate: true` on the chief lets it pick by role), and a department / `@everyone` tag in the chief's chat (one task per bot, `session_id` = the chief conversation, so each report comes back there). |
| `GET /api/v1/review` | `approvals` | The "To review" pill and overlay: every pending approval with its `bot` and `task`. |
| `GET /api/v1/chat/history?session_id=<thread id>` | `chat` | Older turns of a bot's thread. |

Client rules (the same in both apps):

- **Bot card**: `avatar` is `{color, glyph}`; the app draws it. There are no image files and none are downloaded.
- **Groups** are the bot's `group` field. Naming a group on a bot creates it; a group with no bots does not exist.
  Bots are shown grouped in first-made order; the chief sits under "Headquarters" unless it has a group; bots
  with no group come last.
- **A bot's thread** is drawn from that bot's `tasks`: the owner's words (`text`), any approval the task asked for,
  then `result`, `error`, or — while it is open — its status and last `progress` note. Poll `GET /bots/{id}` every 5 s.
- **@ tags** in the chief's chat: `@<bot>` goes through `POST /api/v1/chat` as `@<bot id> …` (the chief hands it
  over and the server keeps the exchange in the history); `@<group>` and `@everyone` post one task per bot; an
  unknown tag is not sent. A bot's name wins over a group of the same name.
- **Approvals have no tab.** A request is shown inline in the chat whose session it carries (`session`,
  placed after the turn `turn_id`), stays pinned above that chat's composer while `pending`, and is listed
  under "To review". Past decisions are read with `GET /api/v1/approvals?include_closed=true` and shown in
  Approvals History. While any approval is `approved` or `running` the apps keep re-reading until it settles.
- **Abliterated brains**: `POST …/tasks` answers `503 brain_blocked` with `needs_confirmation` and `warning`,
  exactly like chat. The apps show the warning and resend with `confirm_warning: true` only on the owner's yes.
- **Not in the API** (so not in the apps): removing a bot, cancelling or reassigning a task, skills.

## 7. A bot's settings and files, /commands, the library, routines — from service branch `api-bot-settings`

Copied from section 10 of the served contract (`tolkienai/docs/API-CONTRACT.md`), which is the authority. The Windows client implements all of it (`windows/TolkienAI.Client.Core/Settings.cs`, `ApiClient.Settings.cs`).


Live at the service's next restart. Code: `tolkienai/crew/settings.py` (each bot's files),
`tolkienai/crew/routines.py`, `tolkienai/custom_commands.py`, the routes in `tolkienai/web/app.py`.
Tests: `tests/test_bot_settings.py`. Errors keep the usual shape `{"ok": false, "error": "…", "code": "…"}`
(`bad_request` 400, `unauthorized` 401, `forbidden` 403, `not_found` 404, `conflict` 409). Reads need the
`chat` capability; every change needs `approvals` and is written to the audit log.

Each bot's own files live in `~/.tolkienai/bots/<id>/` (folders 700, files 600). Nothing is read or written
outside that folder: names are checked, paths are resolved and checked again, symlinks are refused.

### 7.1 `GET /api/v1/bots/{id}` — now also carries the settings

The reply keeps `bot`, `tasks`, `threads` exactly as in section 7 and adds six sections:

```json
{
  "identity": {
    "name": "Wren", "blurb": "drafts blog posts",
    "avatar": {"color": "#d98c5f", "glyph": "W", "style": "mascot", "shape": "circle", "body": "drop",
               "expression": "wink", "features": "light",
               "image": null},
    "options": {"styles": ["glyph","mascot","image"], "shapes": ["mascot","circle","rounded","square"],
                "bodies": ["pebble","orb","tile","drop","bell","hex","kite","star","cloud","leaf"],
                "expressions": ["calm","happy","grin","wink","curious","focused","sleepy","surprised","proud","shy"],
                "features": ["light","dark"], "colors": ["#6fb39f", "…"],
                "image_types": ["image/png","image/jpeg","image/gif","image/webp"], "image_max_bytes": 196608},
    "generate": {"available": false, "provider": null, "why": "No image provider is configured on the service…"},
    "editable": ["name", "blurb", "avatar"]
  },
  "soul": {"text": "Dry wit.\nShort sentences.", "max_chars": 20000, "where": "added to this bot's prompt on every task"},
  "model": {"brain": null, "effective": "gemini", "kind": "standard", "editable": true, "note": "",
            "choices": [{"name": "gemini", "label": "Gemini (free API tier)", "kind": "standard",
                         "model": "gemini-flash-latest", "state": "ready", "configured": true, "available": true,
                         "missing": ""},
                        {"name": "radium", "label": "Radium", "kind": "standard", "model": "", "state": "not_configured",
                         "configured": false, "available": false, "missing": "There is no Radium brain in this service yet…"}]},
  "permissions": {"tools": ["read_file", "write_file"], "ask_first": ["write_file"], "editable": true,
                  "available": [{"name": "read_file", "family": "files", "description": "…",
                                 "policy": "runs without asking — inside the workspace folder only"}],
                  "policy": {"command_policy": "STRICT", "command_execution_enabled": true, "allowlisted_forms": 14}},
  "access": {"doors": {"app": true, "web": true}, "devices": null, "editable": true,
             "service_doors": {"app": true, "web": true, "telegram": true, "…": false},
             "telegram": {"available": false, "why": "The Telegram door talks to the chief only; …"}},
  "voice": {"read_aloud": false, "voice": "", "alerts": {"approval_needed": true, "task_done": true, "task_failed": true},
            "playback": {"available": false, "why": "Read-aloud is not built yet: …"}}
}
```

- `identity.blurb` is the bot's `role` from section 7 — the one line shown in rosters and used by the chief to
  pick a bot. `identity.avatar.color` / `glyph` are the card's avatar; the rest is the mascot look. `style`
  is what the apps draw: `glyph` (the letter tile — every bot's look until changed), `mascot` (body,
  expression, features, inside `shape`), or `image` (the uploaded picture; only when `image` is not null).
  `image`, when present, is `{"type", "bytes", "updated_at", "url": "/api/v1/bots/<id>/avatar"}`.
- `generate` is a hook only: no image provider is built in. The apps show it disabled with `why`.
- `soul.text` is the bot's `personality` (section 7), now up to 20,000 characters. The chief has one too: it
  is added to every turn the chief takes, through every door (`soul.where` says which).
- `model.choices` is every configured brain plus ChatGPT, Gemini and Radium when they are not configured.
  `available: false` comes with `missing`: what the owner has to do. Readiness is cached for 60 s.
- `permissions.ask_first`: tools that put every use in front of the owner as an approval (on top of the
  command policy; an action the policy already asks about is asked once).
- `access.doors`: which doors may hand this bot work — `app` (phone and desktop apps), `web` (the browser).
  `devices`: `null` = every paired device, or a list of device ids. A task from a door or device that is not
  allowed gets `403 forbidden`, and nothing is queued. The terminal always can. When the chief picks the bot
  (`delegate`), a bot that would refuse is not picked.
- The chief: `identity.editable` is `["name", "blurb", "avatar"]`, `model.editable` and `permissions.editable` are
  `true`, and `access` is read-only (the doors are the service's settings). An older service says `["avatar"]` and
  `false`; the Windows panel follows these flags, so it is read-only against that service as before.
- Removing a bot (terminal only) sets its folder aside as `~/.tolkienai/bots/.removed-<id>-<time>` and drops its
  routines, so a new bot with the same name starts clean.
- On the ChatGPT brain the owner's block (soul, MEMORY.md, topics, skills) goes in with the conversation on
  stdin, never on the Codex command line; the rules stay where they were.

Every bot card (`GET /api/v1/bots`, and `bot` in the detail) also carries `"look": {"style", "shape", "body",
"expression", "features", "image": true|false, "image_updated_at"}`, so a list can draw each bot without
asking for its detail.

### 7.2 `PUT /api/v1/bots/{id}` (`approvals`)

Send any of the sections; inside each, only what changes:

```json
{"identity": {"name": "Wren", "blurb": "…", "avatar": {"color": "#d98c5f", "glyph": "W", "style": "mascot",
              "shape": "circle", "body": "drop", "expression": "wink", "features": "dark"}},
 "soul": {"text": "…"},
 "model": {"brain": "gemini"},
 "permissions": {"tools": ["read_file"], "ask_first": ["read_file"]},
 "access": {"doors": {"web": false}, "devices": ["n-1a2b3c4d"]},
 "voice": {"read_aloud": true, "voice": "Microsoft Zira Desktop", "alerts": {"task_done": false}}}
```

→ the same reply as `GET`, plus `"changed": ["avatar", "blurb", "soul", …]`. `model.brain: null` = the chief's
default. Turning a tool off drops it from `ask_first`. The chief accepts every section except `access` (its doors
are the service's own settings, changed on the server): since the Chief-edit slice its `identity.name` and
`identity.blurb`, `model.brain` (its default brain: `null` = the service's default) and `permissions.tools` /
`permissions.ask_first` are the owner's to set. The chief answers by them on every door: the brain it is
given when no chat picks one, only the tools left on (a tool left off is neither offered nor allowed), and
ask-first uses put to the owner. A chosen brain that is no longer available is said in the reply's `note` and the
turn answers on the default brain. The name is refused (`400`, or `409` for a clash) if it is empty, reserved
or another bot's; no bot may take the chief's current name. Setting the name, blurb, brain or tools back to what
ships removes the override. `PATCH` (section 7) still works as before.

### 7.3 The uploaded picture

- `PUT /api/v1/bots/{id}/avatar` (`approvals`) `{"image": "<base64>"}` — PNG, JPEG, GIF or WebP (read from the
  bytes), at most 196,608 bytes (the request limit is 256 KB: shrink first). Sets `style` to `image`. → the bot
  detail.
- `GET /api/v1/bots/{id}/avatar` (`chat`) → the picture's bytes with its `Content-Type`; `404` if none.
- `DELETE /api/v1/bots/{id}/avatar` (`approvals`) → the bot detail (`style` falls back to `mascot`).

### 7.4 Memory

- `GET /api/v1/bots/{id}/memory` → `{"ok", "file": "MEMORY.md", "text", "chars", "max_chars": 20000,
  "updated_at", "where"}`. MEMORY.md is added to every turn the bot takes.
- `PUT /api/v1/bots/{id}/memory` `{"text": "…"}` (the whole file) → the same plus `"change"` (or `null` if
  nothing changed).
- `GET /api/v1/bots/{id}/memory/topics` → `{"ok", "topics": [{"name", "file", "bytes", "updated_at"}]}`.
- `POST /api/v1/bots/{id}/memory/topics` `{"name": "My Clients", "text": ""}` — a new topic; the name is
  stored as `my-clients` (lower-case letters, digits, `.` `-` `_`); `409` if it exists.
- `GET | PUT | DELETE /api/v1/bots/{id}/memory/topics/{name}` — `PUT {"text"}` saves (and creates).
  `GET` → `{"ok", "topic": {"name", "file", "text", "chars", "max_chars": 50000, "updated_at"}}`; writes
  return `"change"`. A topic's text is added to a turn when the message is about it (its name, or a word of
  five letters or more from its name); otherwise only its name is listed to the bot.
- `GET /api/v1/bots/{id}/memory/logs` → `{"ok", "logs": [{"date": "2026-11-14", "bytes", "updated_at",
  "lines", "text", "truncated"}], "how"}`, newest first (60 days). The service writes one line for each turn
  the bot answers (what was asked, how it ended, brain, tokens; a private turn says only that it happened).
  A log is never added to a conversation.
- `GET /api/v1/bots/{id}/memory/changes` → `{"ok", "changes": [change, …]}`, newest first (the last 300).
  A change: `{"id": "c-1a2b3c4d", "at", "file": "MEMORY.md" | "topics/<name>.md", "action": "created" |
  "edited" | "deleted" | "undone", "by": "node:<id>", "by_name", "added", "removed", "diff", "summary",
  "undo_of", "undone_by"}`.
- `POST /api/v1/bots/{id}/memory/changes/{change}/undo` (`approvals`) — puts that file back exactly as it was
  before that change (deleting it if the change created it). The undo is itself a change (and can be undone).
  → `{"ok", "change", "changes"}`. `409` if the file is already that way. If the file was changed again after
  that change, undoing it would also lose the later changes: that is a `409` too (its message says "has changed
  since"), unless the body is `{"force": true}` — send it only after the owner agreed.

### 7.5 Skills

- `GET /api/v1/bots/{id}/skills` → `{"ok", "skills": [{"name", "description", "source", "enabled",
  "added_at", "updated_at", "bytes"}], "how"}`.
- `GET /api/v1/bots/{id}/skills/{name}` → `{"ok", "skill": {… , "text"}}` (the SKILL.md).
- `PUT /api/v1/bots/{id}/skills/{name}` `{"enabled": false}` · `DELETE /api/v1/bots/{id}/skills/{name}`.
- `POST /api/v1/bots/{id}/skills/import` `{"repo": "owner/repo"}` (also `owner/repo/path` or a
  `https://github.com/…` address, `…/tree/<branch>/<path>` too). The service reads SKILL.md files from the
  public repository — at the path, or one folder down, also inside a `skills/` folder; at most 20 — and
  nothing else: no script in the repository is ever run. → `{"ok", "repo", "imported": [skill], "updated":
  [skill], "skills": [skill]}`. `404` if there is no such public repository or no SKILL.md in it.
- An enabled skill's name and description are listed to the bot on every turn; its full text is added when
  the message is about it (its name, a long word of its name, or two longer words of its description). The
  service decides this before the brain is called.

### 7.6 Usage and history

- `GET /api/v1/bots/{id}/usage` → `{"ok", "bot", "since_reset": bucket, "all_time": bucket,
  "since_reset_by_brain": {brain: bucket}, "all_time_by_brain": {…}, "since_reset_at", "recent": [{"at",
  "session", "turn_id", "brain", "model", "input_tokens", "output_tokens", "total_tokens", "est_cost_usd",
  "usage_known"}]}` — the bot's own bucket from the token counter (the chief's is everything no bot spent).
- `GET /api/v1/bots/{id}/history?limit=50` → `{"ok", "bot", "conversations": [{"id", "door", "created_at",
  "updated_at", "messages", "preview"}], "tasks": [task]}`. Conversations are the chief's chats (any door);
  a bot has its tasks (and their threads in `GET /bots/{id}`).

### 7.7 Custom /commands

- `GET /api/v1/commands` → `{"ok", "commands": [{"name", "description", "prompt", "created_at",
  "updated_at"}]}`.
- `POST /api/v1/commands` `{"name": "tldr", "description": "one line", "prompt": "Summarise: {input}"}` —
  creates, or replaces the one with that name. → `{"ok", "command", "created", "commands"}`. Names: one word,
  `a-z 0-9 - _`, ≤ 32; TolkienAI's own words (`task`, `brain`, `usage`, `help`, …) are refused.
- `DELETE /api/v1/commands/{name}`.
- The apps expand them: `/tldr the post` sends the prompt with `{input}` → `the post` (or the words after
  the prompt when it has no `{input}`), as an ordinary message.

### 7.8 The library

- `GET /api/v1/library` → `{"ok", "root": "workspace", "files": [{"path", "bytes", "updated_at"}], "folders",
  "truncated", "how"}` — the workspace folder (the file tools' jail, shared by the chief and every bot with
  the file tools), 500 files, 6 folders deep; links are not followed.
- `GET /api/v1/library/file?path=notes/todo.md` → `{"ok", "path", "bytes", "readable", "truncated", "text",
  "note"}` (`text` is null for a file that is not UTF-8 text).

### 7.9 Routines

- `GET /api/v1/routines[?bot=<id>]` → `{"ok", "routines": [routine], "engine": {"running", "how"}}`.
- `POST /api/v1/routines` `{"bot": "wren", "text": "Summarise my inbox", "title": "", "schedule": {…},
  "enabled": true, "session_id": "windows-n-1a2b3c4d"}`. A schedule is `{"kind": "daily", "at": "08:30"}`,
  `{"kind": "weekly", "at": "08:30", "days": ["mon", "wed"]}` or `{"kind": "hourly", "hours": 3}`.
  `session_id` (optional) is the conversation the chief's reports go into.
- `GET | DELETE /api/v1/routines/{id}` · `PUT /api/v1/routines/{id}` `{"enabled": false}`.
- A routine: `{"id": "r-1a2b3c4d", "bot", "title", "text", "schedule", "when": "every day at 08:30",
  "enabled", "session_id", "created_at", "updated_at", "next_run_at", "last_run_at", "runs",
  "last_task_id", "last_error", "history": [{"at", "task_id", "error"}]}`.
- They run: the crew loop hands a due routine's task to its bot exactly as the owner would (`how: "routine"`,
  `door: "routine"`), so approvals, the token counter and the audit log apply. Times are the service
  machine's clock. A routine missed while the service was off runs once when it is back. A routine never
  confirms an abliterated brain: that run records `last_error` and nothing is sent.

### 7.10 Private (Q&A-only) chat

`POST /api/v1/chat` accepts `"private": true`: the brain gets this one message and nothing else — no system
prompt, no history, no soul, memory or skills, no tools — and no hand-over to a bot. The exchange is not
written into the conversation, so it never becomes context later. The token counter still counts it, and
the reply carries `"private": true`. It is per message: the app keeps the switch per device.

## Versioning

Path-versioned (`/api/v1`). The two LIVE endpoints keep their unversioned paths. Additive fields are
non-breaking; clients ignore unknown fields.
