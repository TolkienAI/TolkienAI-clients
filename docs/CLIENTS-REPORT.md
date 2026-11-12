# Slice C (1) — Clients report

Date: November 11, 2026. Repo: `/home/errin/tolkienai-clients` (separate from the live repo).
**Status: INCOMPLETE — first draft written before any scaffold, so a limit stop still leaves a report.**
Everything marked PENDING below is not done yet.

## 1. The check that contradicts the brief (read this first)

The brief says the clients "talk to TolkienAI's live API" and to read its "pairing-token auth, approvals
queue, chat path" over HTTP. Read-only inspection of `/home/errin/tolkienai` (version `0.3.0`) shows
**most of that HTTP API does not exist yet.** The check wins:

| Thing the clients need | What the live repo actually has | Where |
|---|---|---|
| HTTP server | stdlib `ThreadingHTTPServer`, bound to **`127.0.0.1:8787`** (loopback only, not the tailnet) | `tolkienai/service.py`, `config.default.json` → `service` |
| `GET /api/health` | EXISTS. `{ok, name, version, pid, uptime_s}`. No auth. | `service.py` |
| `GET /api/status` | EXISTS. Brains, policy, tools, `approvals_pending`, doors, `paired_nodes`, `usage`. No auth. | `service.py` |
| Pairing (one-time code → token) | **DOES NOT EXIST.** Only a config stub: `nodes.paired: []`, `pairing_requires_owner_approval: true`, `capabilities_default: "deny"` | `config.default.json` |
| Chat over HTTP | **DOES NOT EXIST.** Chat is the CLI door only (`tolkienai test-chat` → `Agent.turn(...)`). The `web` door is `enabled: false`. | `cli.py`, `agent.py` |
| Approvals over HTTP | **DOES NOT EXIST.** The queue is a file on disk, decided by CLI (`tolkienai approvals / approve <id> / deny <id>` → `ApprovalQueue.decide`). | `approvals.py`, `cli.py` |
| Any POST route, any auth | **None.** The handler only implements `do_GET`. | `service.py` |

`docs/PROTOCOL.md` in the live repo describes the *Hermes* backend, not TolkienAI's own API — it is not
the contract for these clients.

**Consequence:** both clients are built against a contract (`docs/API-CONTRACT.md`) in which two
endpoints are real today and the rest are a **proposal the server must implement** in a later slice of
the live repo. Until then the clients can show health/status only, and only if the service is reachable
(it is loopback-only today). I did not and will not add those endpoints to the live repo from here.

## 2. Server-side shapes the contract is modelled on (as found)

- **Approval record** (`ApprovalQueue.request`): `id` (`a-` + 8 hex), `status`
  (`pending|approved|denied|expired|abandoned|running|done`), `kind`, `action` (the exact thing that would
  happen), `why_asked`, `agent_reason` (unverified), `effects`, `created_at`, `expires_at`,
  `created_epoch`, `expires_epoch`, `session`, `turn_id`, `call_id`, `door`, `brain`, `decided_at`,
  `decided_by`, `decision_note`, optional `detached`, `meta`. Deadline max 600 s; no decision = no.
  `decide(id, approve, by=, note=)` raises if the request is no longer pending.
- **Token counter bucket** (`usage.py`): `turns`, `input_tokens`, `output_tokens`, `total_tokens`,
  `est_cost_usd`, `turns_usage_unknown`. `/api/status.usage` = `{file, all_time, since_reset, sessions}`.
- **Brain status** (`Agent.status`): per brain `label`, `kind`, `model`, `state`, `detail`, `owner_action`.
- **Chat turn** (`Agent.turn`): `session_id`, `text`, optional `brain`, `door_name`; streams deltas via a
  callback; result carries `note`, `tools_used[{status, action}]`, `counter`. A turn can block up to
  10 minutes waiting on an approval.

## 3. Planned shape of the two clients

- **Android** (`android/`): Kotlin + Jetpack Compose, single activity. Pairing screen → token encrypted
  with an Android Keystore key. Three tabs: Chat, Approvals, Status. Network via platform
  `HttpURLConnection` + `org.json` (no third-party network library).
- **Windows** (`windows/`): C# / .NET 8, WPF. `TolkienAI.Client.Core` (API client, no UI) +
  `TolkienAI.Windows` (WPF app). Token in Windows Credential Manager via `advapi32` P/Invoke. No NuGet
  packages.
- Both speak only `docs/API-CONTRACT.md`. Tailnet-only base URL.

## 4. Status

| Item | Status |
|---|---|
| Report (this file) | first draft |
| `docs/API-CONTRACT.md` | PENDING |
| Android scaffold | PENDING |
| Windows scaffold | PENDING |
| Dependency + license table | PENDING |
| Deviations | PENDING |
| Resume command | PENDING |
