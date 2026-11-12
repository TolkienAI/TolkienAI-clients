# Slice C (1) — Clients report

Date: November 11, 2026. Repo: `/home/errin/tolkienai-clients` (separate from the live repo).
**Status: session 1 complete as scoped (scaffold only). Nothing here has been compiled or run — see section 4.**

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

## 4. What was actually built, and how far it is verified

**Nothing was compiled or run.** This box has no `java`, `gradle`, Android SDK or `dotnet` (`which`
returned nothing for all three). Checks actually done: every XML/XAML/csproj file parses; braces and
parentheses balance in every `.kt` / `.cs` / `.kts` file; a secret-pattern scan of the repo found
nothing. That is all. Expect first-build compile errors on both sides; none have been ruled out.

| Item | State |
|---|---|
| `docs/API-CONTRACT.md` | Written. 2 endpoints LIVE, the rest PROPOSED (server does not have them). |
| Android — Gradle setup | Written (`settings.gradle.kts`, root + `app/build.gradle.kts`). **No Gradle wrapper** (`gradlew` needs Gradle to generate). No launcher icon. |
| Android — API client | Real code: `api/ApiClient.kt`, `Models.kt`, `BaseUrlGuard.kt`. Uncompiled. |
| Android — token in Keystore | Real code: `auth/TokenStore.kt` (AES-256-GCM key in AndroidKeyStore; only ciphertext + IV in private prefs; `allowBackup=false`). Uncompiled, untested on a device. |
| Android — pairing screen | Real UI + flow (`ui/PairingScreen.kt`). Cannot succeed until the server has `POST /api/v1/pair`. |
| Android — chat / approvals / status | Skeleton screens wired to the client. Status would work against today's server if reachable; chat and approvals need the PROPOSED endpoints. Chat history is in memory only. |
| Windows — solution | `windows/TolkienAI.Clients.sln` hand-written, two projects. Unbuilt. |
| Windows — API client | Real code: `TolkienAI.Client.Core` (`net8.0`, no UI, no packages). Unbuilt. |
| Windows — token in Credential Manager | Real code: `CredentialTokenStore.cs`, `advapi32` `CredWriteW/CredReadW/CredDeleteW` via P/Invoke. Unbuilt, untested — the struct marshalling is the likeliest place for a first-run bug. |
| Windows — UI | WPF `MainWindow`: pairing panel, Chat / Approvals / Status tabs, code-behind. Unbuilt. |
| Tests | **None written**, for either client. |
| End-to-end against the live service | **Not done, not possible yet**: the service is loopback-only and has no pairing/chat/approvals routes. |

## 5. Dependencies and licenses

| Dependency | Used by | License |
|---|---|---|
| Android Gradle Plugin 8.7.2 | Android build | Apache-2.0 |
| Kotlin 2.0.21 (+ Compose compiler plugin) | Android build | Apache-2.0 |
| AndroidX Compose BOM 2024.10.01 (`ui`, `material3`) | Android | Apache-2.0 |
| `androidx.activity:activity-compose` 1.9.3 | Android | Apache-2.0 |
| `androidx.lifecycle:lifecycle-viewmodel-compose` 2.8.7 | Android | Apache-2.0 |
| `kotlinx-coroutines-android` 1.9.0 | Android | Apache-2.0 |
| Android platform APIs (`HttpURLConnection`, `org.json`, Keystore) | Android | part of the OS, no extra library |
| .NET 8 SDK/runtime, WPF (Windows Desktop) | Windows | MIT |
| `advapi32.dll` (Credential Manager) | Windows | part of Windows, called via P/Invoke |

No NuGet packages. No third-party network or JSON library on either side. Licenses are stated from
memory, not re-checked online this session; version numbers likewise are not verified to resolve —
the first Gradle sync will tell. No code was copied from MausBot, Hermes or anything else; the Hermes
source was not opened (only TolkienAI's own `docs/PROTOCOL.md` about it was skimmed).

## 6. Deviations and why

1. **"Talk to the live API" → mostly a proposed API.** See section 1. The server work (pairing, chat,
   approvals routes, token auth, tailnet exposure) is a prerequisite and belongs to the live repo.
2. **Chat is request/response, not streaming**, in contract v1. Simpler for both clients; the server
   already supports deltas internally, so SSE can be added later.
3. **Approvals are polled every 5 s**, no push. No Firebase (would be a new service dependency).
4. **Android allows cleartext at the manifest level**; the app-level `BaseUrlGuard` is what restricts
   `http://` to `100.64.0.0/10`. Android's network-security config cannot express an IP range. If you
   will always use the `https://….ts.net` name, flip `usesCleartextTraffic` to false.
5. **WPF, not WinUI 3.** WPF ships with the .NET SDK and needs no extra packages or workloads.
6. **Git identity**: this repo had none, so `user.name` / `user.email` were set repo-locally by copying
   the last commit's author from the live repo's `git log` (read-only). No global config was changed.
7. **Three checkpoint commits** carry the "incomplete — limit stop" message (made early as insurance);
   the final commit carries the requested message.

## 7. Separation checks

- Nothing was written to `/home/errin/tolkienai`; its HEAD is still `5638499`, `tolkienai.service` is
  still `active` and was not restarted. `.build/` was not opened, listed, or grepped.
- That repo shows two untracked files, `live-view.sh` and `sliceB-resume2-check.sh`. They are not from
  this session.
- `~/.tolkienai`, `~/.ssh`, `~/.gnupg`, `~/.hermes` were not read. `docs/PROTOCOL.md` records an
  absolute path under `~/.hermes`; it was read as text only, the path was not followed.

## 8. Open decisions for Errin

- Who builds the server side of the contract, and in which slice? Until then the clients are shells.
- Is `tailscale serve` (HTTPS on the tailnet) the accepted way to expose `127.0.0.1:8787`?
- `/api/status` is unauthenticated today; it must require the token before it leaves loopback.

## 9. Resume

Next session (still no SDKs on this box, so the useful work is contract review, tests, and fixes found
by the first real builds):

```
cd /home/errin/tolkienai-clients && claude -p "Resume Slice C. Read docs/CLIENTS-REPORT.md and docs/API-CONTRACT.md first, then continue from section 4 and section 8." --model fable > logs/clients-run.json 2> logs/clients-run.err
```

First builds, where the toolchains live:

- Dell (Windows, .NET 8 SDK): `cd windows; dotnet build TolkienAI.Clients.sln` then
  `dotnet run --project TolkienAI.Windows`
- Android (machine with Android Studio): open `android/`, let it create the Gradle wrapper and sync,
  then run the `app` configuration.
