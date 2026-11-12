# TolkienAI client API contract (v1)

One contract for both clients (Android, Windows). No client invents its own endpoints.

Each endpoint is marked:
- **LIVE** — exists in the live service today (`tolkienai/service.py`, v0.3.0), verified by reading the code.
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

## Versioning

Path-versioned (`/api/v1`). The two LIVE endpoints keep their unversioned paths. Additive fields are
non-breaking; clients ignore unknown fields.
