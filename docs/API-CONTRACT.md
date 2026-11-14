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
| `PATCH /api/v1/bots/{id}` | `approvals` | The panel's Identity, Soul, Model and Access sections. Only changed fields are sent; `brain: null` means the chief's default; `tools: []` means chat-only. The chief accepts `avatar` and `group` only. |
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

## Versioning

Path-versioned (`/api/v1`). The two LIVE endpoints keep their unversioned paths. Additive fields are
non-breaking; clients ignore unknown fields.
