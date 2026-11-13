# Slice C — Windows client report

Date: November 13, 2026. Repo: `C:\Users\suckd\tolkienai-clients`, branch `slice-c-windows` (from `70a37c1`).
**Status: all acceptance tests pass, before and after the restyle (section 7). Stopped here; nothing further started.**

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

- **Decide about the test node.** The first test node (`n-802aa2c8`) was unpaired from the app during the
  restyle re-test. The current one, `n-e0976226` ("Windows test", shown under this PC's name), is still paired
  and this PC holds its token. Keep it as this PC's pairing, or remove it: `tolkienai unpair n-e0976226` on
  hermes, or Status -> "Unpair this PC" in the app.
- **Review and merge `slice-c-windows`** when ready. Nothing was pushed.
- Optional: have the Android job check its POST bodies carry `Content-Length` (deviation 3).
- To run the app: `cd windows; dotnet run --project TolkienAI.Windows`.

## 7. The restyle (visual pass + layout)

The bare WPF scaffold was replaced with a dark shell. Layout and mechanics follow the reference screenshots
(`docs/reference/`); the palette, mark, wording and every line of XAML and C# are our own. Nothing was taken
from the reference app: no assets, no text, no code. No packages, no icon library, no image downloads.

### What changed

| Area | Before | Now |
|---|---|---|
| Window | White, default chrome | `#15171a` background, `#1e2126` cards, sage `#6fb39f` accent, dark title bar (DWM), dark inputs, thin dark scroll bars. No white anywhere, including dialogs (the system message boxes are replaced by an in-app dark dialog) |
| Brand | None | Ring-and-T mark and TolkienAI wordmark drawn as XAML vectors (`App.xaml`, `BrandMark`). App icon is the same mark, drawn by `windows/tools/make-icon.ps1` into `Assets/tolkienai.ico` |
| Navigation | Three tabs | Left sidebar: Search, Inbox with the bot list under a section header (one bot: the chief, avatar + live status line), a Tools section (Team map, Approvals History, Status), the owner's profile at the bottom |
| Chat | One read-only text box | Bubbles (yours right, the chief's left with its avatar), timestamps, small print for notes / tools / token counter, animated typing indicator, composer with attachment and voice buttons and the @ hint |
| Approvals | A separate live tab | **No tab.** The card appears inline in the thread where it was asked and is also pinned above the composer while pending. It shows the exact action in full, why you are asked, the brain's (unverified) reason, how it would run, a live countdown, and "Approve — run it once" / "Deny — nothing runs". Once decided it stays in the thread with how it was decided |
| Approvals History | — | Tools page: closed requests only (decision, action, when, who decided, which door asked, why). Pending ones never appear there |
| Status | Text dump | Dashboard cards: Service, This PC (with Unpair), Brains with state badges, Token counters, Doors |
| Team map | — | Honest empty state: says the view arrives with the crew backend, with disabled, unlabelled placeholder department cards. No invented bots |
| Pairing | Plain panel | Welcome card with the mark, styled address and code fields, "Pair this PC", inline error line, and the line that the token is sealed in Credential Manager |
| Avatars | — | Colored vector marks drawn in code (`Avatars.Make(color)`), one color per bot |

Screenshots: `docs/screenshots/windows/` (`pairing`, `chat-decided`, `approval`, `history`, `team`).

### What did not change

Same API calls, same pairing flow, same token store, same 5 s approval poll. New file: `ViewModels.cs`
(bubble, approval card, dashboard rows). `Models.cs` gained one field the server already sends
(`expires_epoch`, for the countdown).

### Judgement calls

1. **Attachment and voice buttons are shown but disabled** (tooltip: not available yet). The API has no
   upload or voice endpoint, and the brief said not to change what the app does.
2. **@ tags.** A leading `@chief` is stripped and the rest is sent as before. Any other leading `@name` is
   not sent; the thread shows "Not sent — @name is not here yet." and the draft is kept.
3. **Approvals from other doors** (for example asked in the browser) also appear as cards in this thread
   while pending, since there is no longer a tab for them. If one is decided elsewhere or expires, its card
   closes with the server's record.
4. **Approval polling also runs whenever the chat is on screen** (before: only on the Approvals tab or
   during a turn) — the chat is now where approvals live. Same endpoint, same 5 s interval.
5. **The chief's status line and brain chip** come from one `GET /api/status` at start-up.
6. **The owner's name in the sidebar is fixed text**; the API has no owner field.
7. **Approvals History reads `GET /api/v1/approvals?include_closed=true`** — an existing call — and shows the
   door that asked plus the server's `decided_by` (`node:<id>` or `cli:<user>`).
8. **Search** filters the bot list (one bot today).

### Acceptance tests re-run after the restyle — all PASS

```
Build succeeded.    0 Warning(s)    0 Error(s)
SelfTest: 15 checks, ALL PASS
```

Pairing (old node unpaired from Status first; a wrong code, then a real one-time code — never printed):

```
dialog: Unpair this PC from TolkienAI?
pairing view: True  shell: False
error line: That pairing code is wrong, already used or expired. Make a new one on the server:  tolkienai pair --name NAME
got a one-time code (length 9, not shown)
after pairing: pairing view: False  shell: True
TolkienAI/pairing: present · node n-e0976226 · https://example-server.tailnet.ts.net:8443 · token stored (non-empty)
```

Status dashboard (read from the running app): version 0.4.0, device `n-e0976226`, gemini (default) ready,
chatgpt ready, 147,243 tokens over 40 turns since reset and all time, doors `test_chat` on, `telegram` off,
`web` on, `app` on, `watch` off, `public_tryit` off.

Chat round-trip (`@chief Reply with exactly one word: pong`):

```
box: pong
text: note: answered by gemini-flash-lite-latest (still free tier) because the main model was busy
      gemini gemini-3.5-flash-lite · turn 958 tok · session 958 tok
```

`@scout hello` → `Not sent — @scout is not here yet. Only @chief answers for now; the rest arrive with the crew.`

Approval inline and pinned, countdown live, Deny from the pinned card:

```
13:50:27 pinned card present: True · sidebar: waiting for your yes (1)
  text: 9:54 left — no answer means no.
  text: Approval needed · command · a-9978a7b1
  box: echo windows-approval-test-2
  text: Why you are asked: not one of the approved exact command forms
  button: Approve — run it once (enabled=True)
  button: Deny — nothing runs (enabled=True)
13:50:34 six seconds later, untouched:
  text: 9:48 left — no answer means no.
inline card still pending (buttons in thread): 2
13:50:34 clicking Deny on the pinned card
13:50:37 after Deny: buttons left in pinned: 0 · in thread: 0
  text: Denied — nothing ran · by node:n-e0976226 · Nov 13, 1:50 PM
  box: The command was denied by the owner. Nothing ran.
```

Approvals History top row afterwards: `Denied · command · a-9978a7b1 · echo windows-approval-test-2 ·
Decided by: node:n-e0976226 · Asked through: app · gemini`.

Restart: `app restarted · pairing view: False · shell: True · chief: ready · gemini`; credential still present.

### The approved test command (resolved)

During the first post-restyle run, approval `a-899d102e` (`echo windows-approval-test`, sandboxed) was
approved from this PC and the command ran (`run_command ok`, output `windows-approval-test`). The test
script did not click Approve in that run; the owner confirmed clicking it on the visible card. So the
Approve path is verified end to end by a real click, which section 2 had left untested.

## 8. The right side: chief panel, header menu, find

Added from the owner's second set of reference screenshots, under the same rules as section 7: layout and
mechanics only, our own look, wording and code; no behavior change to chat, pairing or approvals; nothing
faked. Where the service has real data it is shown; where a feature does not exist the app says "not built
yet" and the control is disabled.

### What was added

| Element | What it is in TolkienAI | Real or placeholder |
|---|---|---|
| Panel button in the chat header | Opens / closes a 350 px panel on the right for the selected bot (the chief) | Real |
| Panel tabs: Settings · Screen · Routines · Browser · Data | Settings is the default | Settings real; the other four are empty states that say what will show there |
| Settings → Tools | The tool names the service reports (`list_files`, `read_file`, `write_file`, `run_command`, `web_fetch` today) | Real, read-only. Narrowing the set from the app is not built |
| Settings → Always allowed | Command policy, execution on/off, and how many exact command forms run without asking | Real, read-only |
| Settings → Paired apps | How many devices are paired with the chief | Real, read-only |
| Settings → Connected apps, Browser | Cards with a disabled off switch and "Not built yet" | Placeholder — no app names invented |
| Settings → Tool servers, Webhooks | "None. … not built yet." | Placeholder |
| "More" (⋯) menu → Find in conversation (Ctrl+F) | Find bar under the header: counts matching messages, Next / Enter cycles, Esc closes, scrolls the match into view | Real (local) |
| ⋯ → Copy as Markdown / Download as .md | The thread — your messages, the chief's, each approval and how it ended — as Markdown to the clipboard or a file you choose | Real (local). Download uses the Windows save dialog |
| ⋯ → Usage | Token total for this conversation, from the last reply's counter | Real |
| ⋯ → Start fresh, Activity | Shown disabled with a tooltip | Placeholder: the chief keeps one conversation per device, and the audit log is not wired into this app |

Left out on purpose: the reference's plan-specific research switch and its debugging inspector have no
counterpart in TolkienAI, so there is nothing honest to show for them.

### What did not change

No new endpoints. The panel reads the same `GET /api/status` the app already calls (once more when the
panel opens). `Models.cs` gained two fields the server already sends: `tools` and `policy.allowlisted_forms`.
New file: `MainWindow.Panel.cs`. The token is not part of the Markdown export.

### Re-verified after this change — all PASS

```
Build succeeded.    0 Warning(s)    0 Error(s)
SelfTest: 15 checks, ALL PASS
restart: shell True · pairing False · chief: ready · gemini
TolkienAI/pairing: present · node n-e0976226 · https://example-server.tailnet.ts.net:8443 · token stored (non-empty)
```

Chat round-trip: `pong` (`turn 1,059 tok · session 8,572 tok`).

Panel, read from the running app:

```
Tools — 5 tool(s) the chief can use … list_files · read_file · write_file · run_command · web_fetch
Always allowed — Command policy STRICT · command execution on. 14 exact command form(s) run without asking.
Paired apps — 3 device(s) paired with the chief, this PC included.
Connected apps — Not built yet …      Browser — Not built yet …
Tool servers — None …                 Webhooks — None …
TabScreen -> No live screen yet   TabRoutines -> No routines yet   TabBrowser -> No browser yet   TabData -> No data view yet
```

Menu and find: `usage line: 8,572 tok this conversation` · `find count: 2 of 2 message(s)` for "pong".

Approval with the panel open: `pinned: True · inline buttons: 2`, Deny clicked on the pinned card →
`Denied — nothing ran · by node:n-e0976226`, chat answered "The command was denied by the owner. Nothing ran."

Not exercised by the test run: Copy as Markdown and Download as .md (they touch the owner's clipboard and
open a system file dialog). The Markdown builder is plain string code over the same thread the screen shows.

Screenshots: `docs/screenshots/windows/panel.png`, `menu.png`.
