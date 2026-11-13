# Slice C — Windows client report

Date: November 13, 2026. Repo: `C:\Users\suckd\tolkienai-clients`, branch `slice-c-windows` (from `70a37c1`).
**Status: all acceptance tests pass. Stopped here; nothing further started.**

`android/` was not touched. Nothing was written to `C:\Users\suckd\tolkienai` (read only). The live service
was not changed or restarted; it was used only through its API and the `tolkienai pair / nodes / status /
approvals` commands over SSH.

## 1. What was built

- **Toolchain.** .NET SDK 8.0.428 installed with `winget install Microsoft.DotNet.SDK.8` (free). WPF ships in
  the Windows SDK install — there is no separate workload to add. `windows/global.json` pins the 8.0 SDK.
- **First build.** `dotnet build TolkienAI.Clients.sln` succeeded on the first try: 0 errors, 0 warnings.
  The scaffold had no compile errors.
- **One real first-run bug, found on the first live pairing and fixed.** The client built its JSON bodies
  with `JsonContent.Create`, which sends `Transfer-Encoding: chunked`. The service reads bodies by
  `Content-Length` only, so every POST arrived empty; pairing answered
  `platform must be one of: web, android, windows`. Chat and approve/deny would have failed the same way.
  `ApiClient.SendAsync` now sends a buffered `StringContent` (with `Content-Length`). A self-test guards it.
- **Credential Manager token store.** The `CREDENTIALW` P/Invoke marshalling was correct as written; tested
  (section 2). The store now takes an optional credential name so the test never touches the real pairing.
- **Reconciled to the served contract** (`tolkienai/docs/API-CONTRACT.md`, section 8):

  | # | Served difference | Windows client |
  |---|---|---|
  | 1 | `platform` may be `web`; pair reply carries `name` | Sends `windows`; reads `name` and `capabilities` |
  | 2 | `decided_by` is `node:<id>` | Modelled as an opaque string; the app does not parse it |
  | 3 | Chat reply has `model`, `status`; tools have `tool` | Shown in the transcript (`status` only when not `complete`) |
  | 4 | Chat can answer `409` / `429` | Server's message shown in the error bar |
  | 5 | Abliterated warning handshake | `brain_blocked` + `needs_confirmation` shows the warning; only a Yes resends with `confirm_warning: true`. `reminder` is shown. **Not exercised live** — no abliterated brain is configured |
  | 6 | `build_merge` approval returns `merge` | The `merge.note` is shown in a dialog (started / NOT started); `409` goes to the error bar. **Not exercised live** |
  | 7 | `/me`, `/usage`, `/audit`, `/nodes`, `/builds` exist | `/api/v1/me` is used on the Status tab. The others are not used (see section 4) |
  | 8 | `internal_error` 500; 405/413 are `bad_request` | Any non-2xx shows the server's `error` text; no code is special-cased wrongly |
  | 9 | `/api/status` needs a token off the server | The app always sends its token |

- **Smaller changes.** `Pairing` and `PairResult` no longer print the token from `ToString()`. A `401` while
  paired tells the owner to unpair and pair again. Unreadable replies name the JSON field, never the body.
- **`TolkienAI.Windows.SelfTest`** — a console project (no test framework, no packages) added to the
  solution: credential round-trip, request framing, `--check` (is the real pairing stored — prints no
  secret), `--health <url>`.

## 2. Acceptance tests

### A. `dotnet build TolkienAI.Clients.sln` succeeds with no errors — PASS

```
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

### B. Credential Manager token store (advapi32 P/Invoke) — PASS

`dotnet run --project TolkienAI.Windows.SelfTest` (throwaway credential `TolkienAI/selftest`, dummy values):

```
PASS  Load on empty store returns null
PASS  Save then Load: pairing found
PASS  Token round-trips byte for byte
PASS  Node id round-trips (credential user name)
PASS  Base URL round-trips (credential comment)
PASS  Pairing.ToString does not contain the token
PASS  Save overwrites the existing credential
PASS  A new store instance reads the same credential
PASS  Clear removes it
PASS  Clear on a missing credential does not throw
PASS  POST /pair carries Content-Length, not chunked
PASS  POST /pair body has code, device_name, platform=windows
PASS  POST /pair sends no Authorization header
PASS  POST /chat sends confirm_warning as JSON true
PASS  POST /chat sends the bearer token in the header only
ALL PASS
```

### C. The WPF app launches; pairing succeeds against the live service — PASS

The app was driven through Windows UI Automation (the real controls: address box, code box, Pair button).
The one-time code came from `tolkienai pair --name "Windows test"` over SSH into a script variable and went
straight into the code box; it was never printed, logged or written to a file.

```
pairing panel visible before: True  main tabs visible: False
got a one-time code (length 9, not shown)
after pairing: pairing panel visible: False  main tabs visible: True
TolkienAI/pairing: present · node n-802aa2c8 · https://example-server.tailnet.ts.net:8443 · token stored (non-empty)
```

### D. Status shows real data — PASS

Text of the Status tab, read from the running app:

```
Connected to https://example-server.tailnet.ts.net:8443/
This PC: <this PC's name> (n-802aa2c8) · can: chat, approvals, status · last seen 2026-11-13T13:21:49-0800

SERVICE
Version 0.4.0 · up since 2026-11-13T08:10:49-0800
Command policy STRICT · 0 approval(s) waiting · 3 paired device(s)

BRAINS
gemini (default): ready — Gemini (free API tier) gemini-flash-latest
    key present; model gemini-flash-latest
chatgpt: ready — ChatGPT (existing subscription, official Codex CLI sign-in) default
    Logged in using ChatGPT; model default

TOKEN COUNTER
Since reset: 38 turns · 136897 in / 7007 out / 143904 total tokens · est. $0.0000
All time: 38 turns · 136897 in / 7007 out / 143904 total tokens · est. $0.0000

DOORS
test_chat: on, telegram: off, web: on, app: on, watch: off, public_tryit: off
```

It matches `tolkienai status` run on hermes just before (same version, brains, 38 turns, 143,904 tokens).

### E. A chat round-trip returns a brain answer — PASS

```
You:
Reply with exactly one word: pong

TolkienAI:
pong
[note] answered by gemini-3.5-flash (still free tier) because the main model was busy
[gemini gemini-3.6-flash · turn 1043 tok · session 1043 tok]
```

### F. An approval request appears in the app — PASS

A chat message asked the brain to run `echo windows-approval-test`. While that turn was in flight the
Approvals tab showed it (header `Approvals (1)`), with the exact action above the buttons:

```
  text: command · a-74ecc582
  action box: echo windows-approval-test
  text: Why you are asked: not one of the approved exact command forms
  text: The brain says (unverified): Testing command execution as requested by Errin Tolkien.
  text: How it would run: in a sandbox: no network, secrets and sign-in folders hidden, folder /home/errin/tolkienai/workspace, 30 s limit, runs once
  text: Expires 2026-11-13T13:32:50-0800 — no answer means no.
  button: Deny
  button: Approve once
```

**Deny** was clicked in the app; the list emptied and the waiting chat turn returned:

```
TolkienAI:
The owner denied this command. Nothing ran.
[tool] run_command denied: run command: echo windows-approval-test
```

Only Deny was exercised. **Approve once was not clicked** — same endpoint shape, but not run live.

### G. The token is in Windows Credential Manager and survives an app restart — PASS

```
app stopped: True (old pid 14904)
app restarted: new pid 14292
pairing panel visible: False · main tabs visible: True
Connected to https://example-server.tailnet.ts.net:8443/
This PC: <this PC's name> (n-802aa2c8) · can: chat, approvals, status · last seen 2026-11-13T13:22:51-0800
...
TolkienAI/pairing: present · node n-802aa2c8 · https://example-server.tailnet.ts.net:8443 · token stored (non-empty)
```

`cmdkey /list`:

```
Target: LegacyGeneric:target=TolkienAI/pairing
Type: Generic
User: n-802aa2c8
Local machine persistence
```

## 3. Dependencies added and licenses

| Dependency | Used for | License |
|---|---|---|
| .NET SDK 8.0.428 (includes WPF / Windows Desktop) | build and run | MIT |
| `advapi32.dll` (Credential Manager) | token storage, via P/Invoke | part of Windows |
| UI Automation (`UIAutomationClient`, Windows PowerShell) | test driving only; not in the repo or the app | part of Windows / .NET Framework |

No NuGet packages. No test framework. All code is original. Cost: $0.

## 4. Deviations from the contract, and why

1. **`/usage`, `/usage/reset`, `/audit`, `/nodes`, `/builds`, chat `history` are not used.** They are
   additions outside this slice's acceptance tests. The Status tab still shows the token counter from
   `/api/status`. Chat history is in memory only and is empty after a restart.
2. **The session id is `windows-<node_id>`**, so re-pairing starts a new conversation.
3. **Request bodies are buffered, not streamed** (the bug in section 1). The served contract does not say the
   server needs `Content-Length`; the Android client should be checked for the same thing, and the contract
   or the server should say so.
4. **The clone of the live repo is at 0.5.0 (`aa54c94`); the running service reports 0.4.0.** The contract
   was read from the clone. Everything exercised live matched.

## 5. Side effects on this PC

- .NET SDK 8.0.428 is installed machine-wide.
- The first `dotnet` run created an ASP.NET Core HTTPS development certificate in the user store (not
  trusted, not used). `dotnet dev-certs https --clean` removes it.
- `dotnet sln add` wrote a UTF-8 BOM at the top of the `.sln`. Harmless.
- Credential `TolkienAI/pairing` is stored for this Windows user.

## 6. What the owner needs to do next

- **Decide about the test node.** `n-802aa2c8` ("Windows test", shown under this PC's name) is still paired
  and this PC still holds its token. Keep it as this PC's pairing, or remove it: `tolkienai unpair n-802aa2c8`
  on hermes, or "Unpair this PC" on the app's Status tab.
- **Review and merge `slice-c-windows`** when ready. Nothing was pushed.
- Optional: have the Android job check its POST bodies carry `Content-Length` (deviation 3).
- To run the app: `cd windows; dotnet run --project TolkienAI.Windows`.
