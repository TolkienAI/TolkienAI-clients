# Flesh out the Android app — report

Date: November 15, 2026, 00:06–02:00 PST. Repo `tolkienai-clients`, branch **`flesh-android`** (cut from master `dd2f91f`).
**Status: done. All 13 bot-settings sections and the core-app items are built, wired to the service's real endpoints, unit-tested,
acceptance-tested against the real backend code, and clicked through on the emulator. Fresh debug APK built (0.4.0).**
Local only: nothing pushed, no remote added. `/home/errin/tolkienai` was not written to; the live service was not called or restarted.

## Before you test tomorrow (read this first)

1. **Install:** `/home/errin/tolkienai-clients/android/app/build/outputs/apk/debug/app-debug.apk` — `ai.tolkien.client` **0.4.0** (versionCode 4),
   9,748,668 bytes, sha256 `0a005d1f4c947a3b168ff8273786ec650f4e49ef40697d613313175eecd87bc7`. It installs over 0.3.0 (same debug key).
   Turn Tailscale on; the pairing screen now starts filled with `https://example-server.tailnet.ts.net:8443`. Get a code with `tolkienai pair --name "Pixel"`.
2. **Most settings need the service restarted on the desktop job's `api-bot-settings` branch.** Your live service is 0.5.0 without
   them. On it the app still works and says so plainly: the settings page shows one banner ("Most settings — not available … restarting the
   service on the bot-settings version fills them in"); Name, Blurb, Letter, Colour, Group, Soul (≤ 2,000), Model and Tools still save (through the
   crew's PATCH); Skills, Memory, Library, Routines and Commands say "not on your service yet — it has no /api/v1/…"; Usage and History show the bot's
   real crew numbers and threads and say that is where they came from; private mode is off with the reason. I tested the app against both codes.
3. **Android will ask for notifications** the first time you switch on an alert (or tap "Allow notifications" under Voice & alerts). Alerts only
   arrive while the app is open (it polls every 5 s; there is no push).
4. **Voice playback is not wired** (as the brief said): the read-aloud switch and voice choice save, and the page says the app does not speak yet.
5. The branch lives in a **separate worktree**: `/home/errin/tolkienai-clients-flesh-android` (see §7.1 for why). `git branch` in the main checkout
   shows it as `+ flesh-android`. Merge it like any branch; remove the worktree with `git worktree remove ../tolkienai-clients-flesh-android` once merged.

## 1. Step 0 — the inventory (what was there)

Read: `SLICE-C-ANDROID-REPORT.md`, `CREW-APP-REPORT.md`, `CREW-APP-MERGE-REPORT.md`, `API-CONTRACT.md`, all 9 reference photos, and every Android source file.

| Area (master `dd2f91f`) | State |
|---|---|
| Pairing, Keystore token store, unpair, Status | Working (Slice C). Debug build pre-filled the emulator address `http://127.0.0.1:8787` — wrong for a phone. |
| Team list home, drawer (inbox by group, tools, owner), team map, bot page + threads, chat bubbles, @-mention chips, `+ New` (bot / task), "To review" sheet, approvals inline + pinned, Approvals History | Working (crew-app). |
| Bot detail panel | A desktop-style slide-over (92 % width) with 8 collapsible sections: Overview, Identity (colour + glyph only), Soul (≤ 2,000), Skills (**stub**: "not in the service yet"), Model, Access (really the tool list), History, Usage. One line said Memory, Library, Routines, Permissions and Voice & alerts were "later slices". |
| Composer attach / voice buttons | Honest: a tap says they are not built. Kept. |
| Missing entirely | Mascot builder, picture upload, Memory, Library, Routines, Permissions (ask-first), real Access (doors/devices), Voice & alerts, custom /commands, private mode, chat brain picker, visible token counter. |

## 2. The contract I built against

The brief listed endpoint paths; the desktop job (which owns the server) wrote the exact shapes into the **served contract, section 10**
(`tolkienai/docs/API-CONTRACT.md` on `api-bot-settings`). Where the brief's short list and the served contract differ, the app follows the
served contract — same paths, the server's own shapes. The differences that mattered: settings come nested (`identity`, `soul`, `model`,
`permissions`, `access`, `voice`); memory bodies are `{"text"}`; the picture has its own endpoint (`PUT|GET|DELETE /bots/{id}/avatar`);
routines take a structured schedule and toggle with `PUT /routines/{id}`; history is `{conversations, tasks}`; a topic is created with
`POST /memory/topics`; voice & alert switches are kept on the service; `POST /api/v1/chat` takes `"private": true`; an undo past later changes
is a `409` that may be forced with `{"force": true}` after the owner agrees. I read their code and contract (never wrote there) and re-checked
at 01:33 for later changes; the undo-conflict rule appeared then and is handled.

## 3. What was built, screen by screen

**Phone layout.** The slide-over panel is gone. A bot's gear (top right of its page, thread or the chief's chat) opens a full-screen
**Settings** page: the bot's look and blurb on top, then the 13 sections in five groups (Who it is · What it knows · What it does · How it runs ·
Its record), each row with a one-line summary read from the service ("1 skill · 1 on", "MEMORY.md 30 chars · 1 topic · 1 daily log", "Mon, Fri at
08:30"…). Each section is its own page with its Save pinned at the bottom, in thumb reach; Back walks out one level.

| # | Section | What it does |
|---|---|---|
| 1 | **Identity** | Name, blurb (the bot's one line, shown on cards and read by the chief), group. **Look:** Letter or Mascot (or Picture once uploaded). Mascot builder: frame (No frame / Circle / Rounded / Square), 10 bodies, 10 expressions, face ink (Light / Dark), colour — the option lists come from the service; every body and face is drawn in code, our own designs (the Star body is the TolkienAI spark). **Upload picture**: Android's photo picker → cropped square, shrunk to ≤ 512 px JPEG under the service's 196,608-byte limit → `PUT /avatar`; Remove → `DELETE /avatar`. Pictures are fetched once with the token and drawn everywhere the bot appears. **Generate with AI**: shown disabled with the service's own reason (no provider configured); the app never names a provider. The chief: look and group only (the service's rule). |
| 2 | **Soul** | Full-page editor, character and word count against the service's limit (20,000; 2,000 on the old service), where it goes in the service's words. The chief's soul is editable on the new service. |
| 3 | **Skills** | List (name, what it does, source), on/off switch, delete (confirmed), tap to read the SKILL.md, import from GitHub (`owner/repo`, `owner/repo/path`, or a github.com address) with the service's result ("Imported: …", "Updated: …") or refusal in its own words. |
| 4 | **Memory** | MEMORY.md editor with Save/Discard; topic files (list with size and age, Add by name — the service's slug is shown before saving, open in an editor, save, delete); daily logs (list, open read-only); Changes (who, what, when, `+a −r`, "show the change" diff, Undo with a confirm; a second confirm when the service says later changes would be lost, then a forced undo). |
| 5 | **Library** | The service's workspace files with Find; tap to read a text file; non-text files say so. Also in the drawer. |
| 6 | **Routines** | The bot's routines (when, in the service's words; next and last run; last error), on/off switch, delete; New routine: what to do, optional title, Every day / Weekly (days) / Every N hours, at HH:MM; reports go to this phone's chat with the chief. The engine's own note is shown. Also in the drawer (all bots). |
| 7 | **Access** | Doors that may hand the bot work (the apps, the browser) with each door's state in the service; Telegram shown off with the service's reason (it talks to the chief only); who may hand it work: every paired device, or picked devices (list from `/api/v1/nodes`, "this phone" marked, a warning if you leave this phone out). The chief: read-only. |
| 8 | **Model** | The bot's brain: "the chief's default" or one of the service's list. A brain that is not available is greyed and says what is missing, in the service's words (e.g. Radium: "no Radium adapter is built, and no RADIUM_API_KEY is set…"). Abliterated brains get a warning line. The chief: read-only. |
| 9 | **Permissions** | Every tool with the service's description and its policy text ("runs without asking — inside the workspace folder only", "N exact read-only command forms run without asking; every other command asks you first"…), on/off, and **Ask me first, every time** per tool. The chief: read-only. |
| 10 | **Voice & alerts** | Read aloud on/off and a voice from this phone's installed text-to-speech voices; three alerts (needs your yes / finishes a task / a task fails). Kept on the service (shared with the desktop); on the old service, on this phone. Alerts post real Android notifications while the app is open. Playback: not wired, said on the page. |
| 11 | **History** | Tasks (tap → its thread) and, for the chief, conversations from every door (tap → read-only transcript). |
| 12 | **Usage** | Since reset / all time (turns, tokens, est. cost, in/out), tokens by brain (thin sage bars, the numbers beside them), the latest turns. |
| 13 | **Commands** | Your `/commands`: list, tap to change, delete, write (name, one line, prompt with an "Insert {input}" button). In any chat, typing `/` offers them; `/tldr the owl post` is sent as the prompt with `{input}` filled in. Unknown `/words` are sent as typed (the service has `/task` of its own). Also in the drawer. |

**Core app, finished:**
- **Pairing** pre-fills the tailnet address (debug builds still accept the emulator's loopback; the hint says so).
- **Chief's chat strip** above the composer: **brain picker** (the service's list, unavailable ones explained), **private switch**, and the **token
  counter** (this chat's tokens and the service's since-reset total, both live). A bot's thread shows its brain (tap → Model) and its tokens (tap → Usage).
- **Private mode** (per phone): sends `"private": true` in its own conversation; no @tags, no hand-offs; each answer is marked "Q&A only, confirmed
  by the service" (or flagged if a service does not confirm). On a service without the feature the switch is off with the reason — nothing is sent.
- **Inbox, team map, @-mentions, approvals** (inline, pinned while pending, "To review", Approvals History): kept from crew-app, verified again.
  Mascots and pictures now show on team cards, the drawer, chat bubbles, headers and the map.
- Sidebar gains **Commands, Library, Routines**.

No new dependencies (no Gradle, no assets, no fonts). Photo picker and text-to-speech are Android's own. All code is original; nothing from MausBot.

## 4. Honest-empty and not wired (and why)

| What | What the app shows / does | Why |
|---|---|---|
| Voice playback | Switch and voice save; the page says the app does not speak yet | Out of scope by the brief |
| Generate with AI | Disabled, with the service's reason | No image provider on the service; the app never picks one |
| Alerts with the app closed | Nothing arrives; said on the page | No push in v1 (polling only while open) |
| Composer attach / voice input | A tap says they are not built | The service takes text only |
| Telegram door for a bot | Off, with the service's reason | The service routes Telegram to the chief only |
| Library file that is not text | "This file is not text…" with the service's note | The service sends text only |
| Every new section on the old 0.5.0 service | "not on your service yet — it has no /api/v1/…" (or the PATCH fallback / crew data, labelled) | Needs the restart on `api-bot-settings` |
| Removing a bot, cancelling/reassigning a task | Not offered | Not in the API (terminal only), as before |

## 5. Verification

### 5.1 Unit tests (`./gradlew clean testDebugUnitTest assembleDebug`, final tree)

**111 tests: 102 passed, 0 failed, 9 skipped.** The 9 are the opt-in rig/live tests, which skip without `TOLKIENAI_RIG_*`/`TOLKIENAI_LIVE_*`
(they pass when pointed at the rig — §5.2). Baseline on master was 72 (67 passed, 5 skipped).

| Suite | Tests | New? | Covers |
|---|---|---|---|
| ApiClientSettingsTest | 16 | new | Every section-10 call against a fake service answering the served shapes: what is sent (each PUT section, base64 picture, `{"text"}`, schedules, `{"force":true}`), what is read; the PATCH fallback on 405 **and 501**; refusal of what only PUT can store, with nothing half-saved |
| SettingsControllerTest | 8 | new | Old service → every section honest-empty, usage/history from real crew data; refusals in the service's words; 401 not swallowed; topic creation; viewers; forms checked before sending |
| SettingsLogicTest | 11 | new | /command expansion and hints, topic slugs, routine rules, brain availability, alerts fire only on what changed, missing-endpoint detection, the tailnet address passes the release guard |
| SettingsAcceptanceTest | 4 | new | Opt-in, §5.2 |
| ApiClientTest, ApiClientCrewTest, BaseUrlGuardTest, CrewLogicTest | 25 + 16 + 6 + 20 | existing | Unchanged, all pass |
| CrewAcceptanceTest, LiveServiceTest | 4 + 1 | existing | Opt-in |

### 5.2 Acceptance against the real backend code (JVM, `tools/run-acceptance.sh android`)

The repo's scratch rig runs the service's real routes in a throwaway home with a stand-in brain (no tokens). I pointed it at a **read-only
copy** of the desktop job's working tree (taken at 00:46 and again at 01:33; their own 44 settings tests pass in that copy) — not at their live
folder, and never at port 8787. Ports 29787/29797 so I could not collide with the desktop job.

- **Bot-settings code (01:33 copy): 8/8 pass** — crew 4/4, settings 4/4. The settings run saved a mascot, uploaded and fetched back a picture,
  removed it, saved a 2,519-character soul, brain, tools + ask-first, doors + devices, voice + alerts; MEMORY.md, a topic (`My Clients` → `my-clients`),
  two edits, an undo refused with the service's 409 and then forced; a `/tldr` task whose text arrived expanded, its daily-log line, usage and
  history; library; a weekly routine (on/off/delete); skills; a private chat answered with `private: true` and absent from the history.
- **Pre-settings code (`main`, = your live 0.5.0): crew 4/4 pass; settings 4 skip themselves** ("this service has no bot settings yet").

### 5.3 The real app on the emulator (API 34, debug APK, taps found from the screen's own text)

Against the seeded rig on the bot-settings code, then on the pre-settings code. Each change was checked on the service with a separate probe
device, not just on screen. Screenshots (half size): `docs/screenshots/flesh-android/` (56 files, 2.9 MB).

## 6. Clickthrough checklist

✓ = done in the real app and confirmed on the service. ○ = works, honest by design (reason in §4).

| Screen | Control | Result |
|---|---|---|
| Pairing | Address (pre-filled tailnet), code, **Pair** | ✓ paired (`01`, `02`) |
| Team | Bot cards (mascot/picture/letter), **To review**, **+ New → New bot → Create** | ✓ (`39`; Moth created on the service) |
| Drawer | Inbox, groups, Team map, Approvals History, **Commands, Library, Routines**, Status, **Unpair** | ✓ each opened (`47–53`); Unpair removed the node on the service, app back at pairing |
| Bot page | Threads, **New thread**, gear | ✓ (`03`) |
| Settings list | 13 rows with live summaries; Back keeps the scroll place | ✓ (`04`, `04b`) |
| Identity | Name, blurb, group, Letter/Mascot, frame, body, expression, face, colour, **Save** | ✓ service: `mascot/circle/star/wink` (`05`, `06b`) |
| Identity | **Upload picture** (photo picker) / **Remove picture** | ✓ service: `image/jpeg 3,977 bytes` → removed, back to mascot (`57`) |
| Identity | Generate with AI | ○ disabled, service's reason |
| Soul | Editor, **Save soul** | ✓ service: text saved (`09`, chief `55`) |
| Skills | **Import** `anthropics/skills` | ○ refused by the service in its words: one SKILL.md in that repo is 105,146 bytes (limit 65,536) (`11`) |
| Skills | **Import** `anthropics/skills/skills/pdf`, switch off/on, **Read**, delete | ✓ imported; service `enabled` False→True; SKILL.md shown (`12`, `13`) |
| Memory | MEMORY.md **Save**; topic **Add** → editor → **Save**; **Undo** (+ confirm); daily log open | ✓ service text matches; undo restored the topic; log line read (`14–18`) |
| Library | Find, open file | ✓ (`19`, `20`) |
| Routines | New weekly Mon+Fri 08:30 → **Save**; switch off; (delete in acceptance) | ✓ service: `Mon, Fri at 08:30`, next run computed, `session_id` = this phone's chat, then `enabled` False (`21`, `22`) |
| Commands | Write `/tldr` → **Save**; in a thread type `/tl` → chip → send | ✓ service task text: "Sum this up in three short bullet points: barn owls hear mice under snow" (`23–26`) |
| Model | Pick brain → **Save**; tap unavailable Radium | ✓ service `brain: gemini`; Radium does nothing, says what is missing (`28`) |
| Permissions | read_file + write_file on, write_file **Ask me first** → **Save** | ✓ service `tools [read_file, write_file]`, `ask_first [write_file]` (`29`, `30`) |
| Access | Browser off, **Only the devices I pick** → this phone → **Save** | ✓ service doors/devices saved; a task from the other paired device then got **403** "Nothing was queued" (`31`, `32`) |
| Voice & alerts | Read aloud on; **Allow notifications**; alerts | ✓ service `read_aloud: true`; Android permission granted; a real notification "Wren finished a task" posted (`33`, `35`). Voice list: ○ the emulator has no TTS voices (said on screen). Playback: ○ |
| History | Open a past task | ✓ opened its thread (`36`) |
| Usage | Tiles, by brain, latest turns | ✓ service numbers (`37`) |
| Chief chat | **Brain chip** → sheet → pick | ✓ ChatGPT/Radium listed as unavailable with reasons (`40`) |
| Chief chat | Send; token counter | ✓ "110 tok this chat · 330 since reset" (`38`) |
| Chief chat | **Private** on → ask | ✓ reply "Q&A only, confirmed by the service"; the service's history has no record (`41`) |
| Chief chat | `@q` → chip → send | ✓ handed to Quill; report came back (`42`) |
| Approvals | `@ada … run: touch flesh-marker.txt` → **To review** → **Open chat** → pinned **Approve once** | ✓ file created on the service, `done`, decided by this phone (`43–46`); Approvals History lists it (`48`) |
| Approvals | Second request → **Deny** | ✓ service `denied`, no file |
| Composer | Attach, voice buttons | ○ say they are not built |
| Chief settings | Identity (look/group only), Soul, Model (read-only) | ✓ (`54`, `55`) |
| Old service | Settings banner, Soul/Model/Tools save via PATCH, mascot off with reason, Radium "not set up", private off | ✓ (`60`, `62`, `63`) |

## 7. Deviations, bugs found, and things I touched

1. **Worktree.** The desktop, Android and iOS jobs were all started at 00:06 on the **same working tree**, each to switch it to its own branch
   (it was on `layout-ios-macos` within minutes, then `flesh-desktop`). To keep three jobs from carrying each other's uncommitted files between
   branches, I worked in `git worktree add -b flesh-android ../tolkienai-clients-flesh-android master` — same repo, same branch name, its own
   folder. Only my APK copy (a gitignored build output) went into the main checkout.
2. **Bugs found by running it** (all fixed): the old service answers a PUT with **501** (it has no PUT handler), which would have failed every save
   tomorrow — now treated like 405 and saved through PATCH; header avatar on Settings showed the letter, not the look; faces were small; the frame
   option "Mascot" beside the look option "Mascot" (now "No frame"); Soul wording; routine text shown twice; the chat brain picker did not
   explain unconfigured brains; private mode on an old service would have sent the message with the full prompt (now refused before sending).
3. **`tools/crew_rig.py` fix:** `service.make_server` builds its own app and crew, which hook the agent's per-turn calls (`standing`,
   `after_turn`) to *its* files; the rig serves its own app, so turns read and logged into the wrong folder (daily logs came back empty). The rig now
   points both hooks at its crew. Rig-only; the service is not affected. `run-acceptance.sh` also runs the settings tests, always re-runs, and
   honours `TOLKIENAI_REPO`.
4. **Reads of the service repo:** I read its code and contract and copied its tree to `/tmp` (tar, no `.git`) twice, and used
   `git archive main` (reads objects only) for the pre-settings copy. No git command that writes, no file written there. Copies deleted at the end.
5. **Network:** the skills import made the rig fetch from public GitHub (`anthropics/skills`, read-only SKILL.md files). Nothing else left the machine.
6. **Rig scratch data:** I put one note file into the rig's own temp workspace (`/tmp/tmp9cb5rkhb/…`, identified by its creation time) to test
   the library viewer. The emulator's gallery has a test picture I generated (a gold disc on sage), used for the upload.
7. **Server-side notes for the desktop job** (not changed by me): an import is all-or-nothing — one oversized SKILL.md refuses the whole
   repository; the bot card now carries a `look` object that section 10 does not mention yet (the app reads it if present).
8. Untouched as instructed: the credit line in `PairingScreen.kt`, `windows/`, the iOS/macOS layout, `docs/API-CONTRACT.md` (the desktop job is
   editing it on its branch; I did not want a merge conflict — section 10 of the served contract is the reference).

## 8. What is left

- **End-to-end on your real service** after it is restarted on `api-bot-settings`, and on a physical phone over the tailnet (both untested here:
  everything ran on loopback through `adb reverse`).
- Read-aloud playback; push alerts with the app closed (needs a foreground service or push); image generation (needs a provider and an endpoint).
- The Windows side and the merge order are the desktop job's; nothing in this branch depends on theirs beyond the served contract.
- Optional cleanup: `docs/screenshots/flesh-android/` is 2.9 MB; the emulator AVD in `~/toolchain/avd` was left stopped.

To re-run: `cd android && JAVA_HOME=~/toolchain/jdk ./gradlew testDebugUnitTest assembleDebug`; acceptance:
`tools/run-acceptance.sh android` (add `TOLKIENAI_REPO=<path>` to run the rig on another copy of the service).
