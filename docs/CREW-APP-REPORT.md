# Slice crew-app — team view in the Android and Windows apps

Date: November 14, 2026. Repo `/home/errin/tolkienai-clients`, branch `slice-crew-app` (from master `896cc98`).
**Status: complete. All four acceptance tests pass in both apps. Stopped here; nothing merged, nothing further started.**
*Dreamed by Tolkien · Coded by Muse & Claude.*

This is the app half only. `/home/errin/tolkienai` was read, never written to (two caveats in section 4, item 12).
The live service on 8787 was never called, restarted or changed. `~/.tolkienai/secrets.env` was not opened.

## 1. What was built

Both apps now open on the team, built on the existing code: the pairing and Status screens and the token stores are unchanged, and the API clients were extended, not replaced.

| # | Asked for | Android (Compose) | Windows (WPF) |
|---|---|---|---|
| 1 | Team list is home; the chief first | Home screen "Your team": one card per bot with a code-drawn avatar (colour + glyph), name, role tag, last-activity preview, thread count, a "needs you" mark | The sidebar inbox is the team list, same card content; the chief's chat opens first |
| 2 | Sidebar: groups, Tools, owner | Drawer: search, Inbox grouped by the bot's `group`, Tools (Team map, Approvals History, Status), owner profile + Unpair | Sidebar: search, groups, Tools, owner profile |
| 3 | Chat pane | Bubbles with timestamps, the bot's avatar, composer with attachment + voice buttons and an @ hint (chips for bots, departments, `@everyone`) | Same; the existing find / copy / download menu still works |
| 4 | Team map | Chief card, a "hands work to …" arrow, department cards holding bot cards (avatar, role, model badge), "+ Add" on the map and on each department | Same |
| 5 | Bottom bar | "To review" pill with the count + "+ New" (bot or task). In a chat the pill moves into the header, since the composer takes the bottom | "To review" + "New" at the foot of the sidebar |
| 6 | Bot detail panel | Slides in from the right; collapsible Overview, Identity, Soul, Skills, Model, Access, History, Usage | Docked right-hand panel, same eight sections |
| 7 | Assign a task; approvals | A message in a bot's chat is a task; "+ New → task" for one bot or "let the chief pick"; `@bot`, `@department`, `@everyone` in the chief's chat. Approvals are inline where asked, pinned above the composer while pending, answerable from "To review"; past ones in Approvals History | Same |
| 8 | Look | Existing palette (`#15171a` / `#1e2126` / sage `#6fb39f`). Every icon and avatar is drawn in code | Same |
| 9 | Pairing and Status unchanged | Unchanged | Unchanged |

Also in the branch:

- **One set of rules, twice.** Grouping, @ tags, the order of a chat, and the session that carries out a tap live in
  plain classes with no UI in them (`android/…/crew/Crew.kt` + `CrewController.kt`; `windows/TolkienAI.Client.Core/Crew.cs`
  + `CrewSession.cs`). The screens draw their state. The acceptance tests drive those same classes.
- **`tools/crew_rig.py`** — a scratch TolkienAI 0.5.0: the real backend code from the live repo (routes, crew loop, tool
  gate, approval queue, sandbox) in a throwaway home on loopback, with only the brain replaced by a stand-in. No tokens
  spent, your real bots and data never opened. `tools/run-acceptance.sh` starts it and runs both apps' tests.
- **`docs/API-CONTRACT.md`** — new section 6: the crew endpoints the apps use and the rules they follow.
- **No built-in bots.** A fresh service shows the chief alone and a line saying the team is yours to build. The names in
  the tests and screenshots (Wren, Ada, Quill; groups "writing", "apps") are the backend's own test fixtures plus one I
  made up. Nothing came from MausBot — I have not seen your MausBot bots or groups.

**Not in this slice, as instructed:** Memory, Library, Routines, Permissions, Voice & alerts. Both panels say so in one line.
The Windows panel's old placeholder tabs (Screen, Routines, Browser, Data, Connected apps, Tool servers, Webhooks) are gone;
the eight real sections replace them.

## 2. Acceptance tests

Every run below was against the scratch rig (real 0.5.0 backend, stand-in brain), not your live service.

| # | Test | Android | Windows |
|---|---|---|---|
| 1 | Team list renders the bots with avatars, roles, thread counts | **PASS** | **PASS** |
| 2 | Tapping a bot shows its threads; tapping a thread opens chat | **PASS** | **PASS** |
| 3 | Assigning a task from the app works end to end | **PASS** | **PASS** |
| 4 | "To review" shows a pending approval and the tap approves/denies it | **PASS** | **PASS** |

Each app was tested at two levels:

- **The app's own code against the backend** (`tools/run-acceptance.sh`, run on this machine): Android's `ApiClient` +
  `CrewController` on the JVM; Windows's `ApiClient` + `CrewSession` on .NET.
- **The real UI.** Android: the debug APK on the emulator, driven by taps found from the screen's own contents.
  Windows: the real `MainWindow`, built from its XAML on the Dell over SSH and driven by clicking its own buttons —
  offscreen, so nothing appeared on your desktop.

### 2a. Android — app code against the backend (JVM)

```
service 0.5.0 at http://127.0.0.1:28797 · paired as n-87460820 [chat, approvals, status] (code and token not shown)
=== 1. Team list renders the bots with avatars, roles, thread counts ===
fresh service: [TolkienAI] — no built-in bots, the chief alone
card  [T #6fb39f]  TolkienAI  role tag: chief              threads: 0  status: idle  preview: Talks with you, hands out the work, reports back.
card  [W #d98c5f]  Wren       role tag: drafts blog posts  threads: 1  status: idle  preview: draft a post about owls — Wren here. You said: draft a post about owls
card  [A #7aa2d6]  Ada        role tag: android builds     threads: 0  status: idle  preview: No tasks yet.
card  [Q #c58fc9]  Quill      role tag: proofreads copy    threads: 0  status: idle  preview: No tasks yet.
sidebar groups: Headquarters: TolkienAI | writing: Wren, Quill | apps: Ada
a second Wren is refused: 409 There is already a bot called 'Wren'.
PASS 1
  [TestNG] teamListRendersTheBotsWithAvatarsRolesAndThreadCounts PASSED
=== 2. Tapping a bot shows its threads; tapping a thread opens chat ===
tap Wren → 1 thread(s), 1 task(s); soul: "Dry wit. Short sentences."
thread  crew-wren-t-ff7a61c0  "draft a post about owls"  done · 1 task  preview: Wren here. You said: draft a post about owls
chat  you ▸ draft a post about owls   (8:33 AM)
chat  Wren ▸ Wren here. You said: draft a post about owls   (8:33 AM · gemini · 110 tok)
PASS 2
  [TestNG] tappingABotShowsItsThreadsAndTappingAThreadOpensChat PASSED
=== 3. Assigning a task from the app works end to end ===
composer in Wren's thread → chief: "Handing this to Wren (drafts blog posts). Task t-a8ef8c95. I will report back when it is done."
while it runs the chat shows: [working] Wren started
chat  you ▸ draft a post about owls
chat  Wren ▸ Wren here. You said: draft a post about owls
chat  you ▸ now tighten the first paragraph [slow]
chat  Wren ▸ Wren here. You said: now tighten the first paragraph [slow]
task t-a8ef8c95: done · gemini · 110 tokens · report: "Wren (drafts blog posts) finished task t-a8ef8c95 — “now tighten the first paragraph [slow]”:"
Wren's usage bucket: 2 turns · 220 tokens
+ New → task, chief picks → "I picked Quill (proofreads copy) for this: its role ("proofreads copy") matches "proofreads". Task t-eee1b948. I will report back when it is done."
chief chat: "@wren give me a title" → "Handing this to Wren (drafts blog posts). Task t-a08c630b. I will report back when it is done."  (handed to Wren · no brain called)
chief chat: "@writing say hello" → Handing this to Wren (drafts blog posts). Task t-fe0fc85d. I will report back when it is done. / Handing this to Quill (proofreads copy). Task t-18f84348. I will report back when it is done.
chief chat  you ▸ @Wren give me a title
chief chat  TolkienAI ▸ Handing this to Wren (drafts blog posts). Task t-a08c630b. I will report back when it is done.
chief chat  TolkienAI · report on Wren ▸ Wren (drafts blog posts) finished task t-a08c630b — “give me a title”:
chief chat  you ▸ @writing say hello
chief chat  TolkienAI ▸ Handing this to Wren (drafts blog posts). Task t-fe0fc85d. I will report back when it is done.
chief chat  TolkienAI · report on Wren ▸ Wren (drafts blog posts) finished task t-fe0fc85d — “say hello”:
chief chat  TolkienAI · report on Quill ▸ Quill (proofreads copy) finished task t-18f84348 — “say hello”:
an unknown tag: Not sent — @nobody is not a bot or a department here. Try @everyone, or a name from the team list.
PASS 3
  [TestNG] assigningATaskFromTheAppWorksEndToEnd PASSED
=== 4. "To review" shows a pending approval and the tap approves/denies it ===
To review pill: 0
To review pill: 1 → Ada asks [command] "touch app-approved.txt" for task "make the marker. run: touch app-approved.txt" (waiting-review)
   why: not one of the approved exact command forms · the brain says (unverified): you asked me to run it
inline in Ada's chat, in order: Message → Ask → Working · pinned: [a-7bbc116d]
tap Approve → approved by node:n-87460820
To review pill: 0 · the file exists on the service · the inline card now reads: Approved — done · by node:n-87460820 · 8:33 AM
To review pill: 1 → Ada asks "touch app-denied.txt"
tap Deny → denied by node:n-87460820
the task ends "done" with the tool [denied] — the bot was told no: "Finished. run_command: denied"
Approvals History  a-5a8ff418  "touch app-denied.txt"  Denied — nothing ran · by node:n-87460820 · 8:33 AM
Approvals History  a-7bbc116d  "touch app-approved.txt"  Approved — done · by node:n-87460820 · 8:33 AM
PASS 4
  [TestNG] toReviewShowsAPendingApprovalAndTheTapApprovesOrDeniesIt PASSED
BUILD SUCCESSFUL in 7s
```

### 2b. Android — the real app on the emulator (UI taps)

Debug APK `ai.tolkien.client` 0.3.0, emulator API 34, reached through `adb reverse` to the rig. Screenshots:
`docs/screenshots/crew-android/`. What the rig's backend recorded after each tap:

```
+ New → New bot (form filled by typing) → Create
  rig bots: ('wren', 'drafts blog posts', 'writing', 'Dry wit. Short sentences.', {'color': '#d98c5f', 'glyph': 'W'})
New thread with Wren → typed a task → Send
  rig task: t-c059cb86 done node:n-929ae861 app 'Wren here. You said: draft a post about owls [slow]'
Team list: ['TolkienAI' chief, 'Wren' drafts blog posts '1 thread', 'Ada' '0 threads', 'Quill' '0 threads'] · To review 0
Ada: a task that runs a command → the chat shows the request inline AND pinned; header shows "To review · 1"
  file exists before the tap: False
Team list → Ada "needs you" → To review (1) → sheet "Ada asks … touch from-phone" → tap Approve once
  approval a-738c8c9c done decided_by node:n-929ae861 | workspace: ['from-phone'] | task: done
  thread: 'Approved — done · by node:n-929ae861 · 7:45 AM', 'Finished. run_command: ok — (empty)'
Second request → tap Deny on the pinned card
  approval a-0b82e8c9 denied decided_by node:n-929ae861 | workspace: ['from-phone'] | tools_used: denied
  thread: 'Denied — nothing ran · by node:n-929ae861 · 7:46 AM', 'Finished. run_command: denied'
Bot panel → Soul → edited → Save   (a real PATCH from Android)
  rig: Wren's personality is now: 'Dry wit. Short sentences. Never uses exclamation m'
Chief chat: typed "@w" → chips [@wren, @writing] → @writing say hello → reports "report on Wren", "report on Quill"
Final APK (after the last fix), fresh rig: the old token was refused → "This phone is no longer paired… Pair again" →
  paired → To review 1 → Approve → thread: 'Approved — done · by node:n-36d6058e · 8:39 AM' · rig: ['final-check.txt'] done
```

The emulator's keyboard injection dropped a few typed characters (`from-phone.txt` arrived as `from-phone`, the Soul
edit lost its last five letters). The app sent exactly what was in its text box each time; this is the test tool, not the app.

### 2c. Windows — client core against the backend (.NET, run on this machine)

44 checks, all passed; the narration:

```
service 0.5.0 at http://127.0.0.1:28797 · paired as n-0156dbeb [chat, approvals, status] (code and token not shown)
=== 1. Team list renders the bots with avatars, roles, thread counts ===
card  [T #6fb39f]  TolkienAI  role tag: chief              threads: 0  status: idle  preview: Talks with you, hands out the work, reports back.
card  [W #d98c5f]  Wren       role tag: drafts blog posts  threads: 1  status: idle  preview: draft a post about owls — Wren here. You said: draft a post about owls
card  [A #7aa2d6]  Ada        role tag: android builds     threads: 0  status: idle  preview: No tasks yet.
card  [Q #c58fc9]  Quill      role tag: proofreads copy    threads: 0  status: idle  preview: No tasks yet.
sidebar groups: Headquarters: TolkienAI | writing: Wren, Quill | apps: Ada
a second Wren is refused: 409 There is already a bot called 'Wren'.
=== 2. Clicking a bot shows its threads; clicking a thread opens chat ===
click Wren → 1 thread(s), 1 task(s); soul: "Dry wit. Short sentences."
thread  crew-wren-t-1aa2e45e  "draft a post about owls"  done · 1 task  preview: Wren here. You said: draft a post about owls
chat  you ▸ draft a post about owls   (8:33 AM)
chat  Wren ▸ Wren here. You said: draft a post about owls   (8:33 AM · gemini · 110 tok)
=== 3. Assigning a task from the app works end to end ===
composer in Wren's thread → chief: "Handing this to Wren (drafts blog posts). Task t-81e667a8. I will report back when it is done."
while it runs the chat shows: [working] Wren started
chat  you ▸ draft a post about owls
chat  Wren ▸ Wren here. You said: draft a post about owls
chat  you ▸ now tighten the first paragraph [slow]
chat  Wren ▸ Wren here. You said: now tighten the first paragraph [slow]
task t-81e667a8: done · gemini · 110 tokens · report: "Wren (drafts blog posts) finished task t-81e667a8 — “now tighten the first paragraph [slow]”:"
Wren's usage bucket: 2 turns · 220 tokens
+ New → task, chief picks → "I picked Quill (proofreads copy) for this: its role ("proofreads copy") matches "proofreads". Task t-9c959179. I will report back when it is done."
chief chat: "@wren give me a title" → "Handing this to Wren (drafts blog posts). Task t-2cd4db23. I will report back when it is done."  (handed to Wren · no brain called)
chief chat: "@writing say hello" → Handing this to Wren (drafts blog posts). Task t-fe07a768. I will report back when it is done. / Handing this to Quill (proofreads copy). Task t-ca78b414. I will report back when it is done.
chief chat  you ▸ @Wren give me a title
chief chat  TolkienAI ▸ Handing this to Wren (drafts blog posts). Task t-2cd4db23. I will report back when it is done.
chief chat  TolkienAI · report on Wren ▸ Wren (drafts blog posts) finished task t-2cd4db23 — “give me a title”:
chief chat  you ▸ @writing say hello
chief chat  TolkienAI ▸ Handing this to Wren (drafts blog posts). Task t-fe07a768. I will report back when it is done.
chief chat  TolkienAI · report on Wren ▸ Wren (drafts blog posts) finished task t-fe07a768 — “say hello”:
chief chat  TolkienAI · report on Quill ▸ Quill (proofreads copy) finished task t-ca78b414 — “say hello”:
an unknown tag: Not sent — @nobody is not a bot or a department here. Try @everyone, or a name from the team list.
=== 4. "To review" shows a pending approval and the click approves/denies it ===
To review pill: 0
To review pill: 1 → Ada asks [command] "touch win-approved.txt" for task "make the marker. run: touch win-approved.txt" (waiting-review)
   why: not one of the approved exact command forms · the brain says (unverified): you asked me to run it
inline in Ada's chat, in order: Message → Ask → Working · pinned: [a-3968a5e4]
click Approve → approved by node:n-0156dbeb
To review pill: 0 · the file exists on the service · the inline card now reads: Approved — done · by node:n-0156dbeb
To review pill: 1 → Ada asks "touch win-denied.txt"
click Deny → denied by node:n-0156dbeb
the task ends "done" with the tool [denied] — the bot was told no: "Finished. run_command: denied"
Approvals History  a-0c389ac8  "touch win-denied.txt"  Denied — nothing ran · by node:n-0156dbeb
Approvals History  a-3968a5e4  "touch win-approved.txt"  Approved — done · by node:n-0156dbeb
ACCEPTANCE: ALL PASS (44 checks)
```

### 2d. Windows — the real window, on the Dell, headless

`dotnet build TolkienAI.Clients.sln` on the Dell (.NET SDK 8.0.428): **Build succeeded, 0 warnings, 0 errors.**
Then `SelfTest --ui`: the real `MainWindow`, never shown, clicked through the same flows against the rig over an SSH
tunnel. Screenshots it rendered: `docs/screenshots/crew-windows/`.

```
8.0.428
Build succeeded.
    0 Warning(s)
    0 Error(s)
ALL PASS (72 checks)
service 0.5.0 through http://127.0.0.1:38787 · paired as n-f124a649 (code and token not shown) · window built from XAML, not shown
=== 1. Team list renders the bots with avatars, roles, thread counts ===
PASS  the shell is up and the pairing screen is gone
PASS  a fresh service: the chief alone, first in the inbox
PASS  …and the app says there are no built-in bots
PASS  + New offers a bot or a task
PASS  the new bot's page opens, with no threads yet
=== 3a. Assigning a task from the app (a bot's chat) ===
PASS  a new thread opens as an empty chat with Wren
PASS  the chief's hand-over line is shown in that chat
      chat: draft a post about owls  |  8:32 AM  |  Wren here. You said: draft a post about owls  |  gemini · 110 tok  |  8:32 AM
PASS  the chat shows the owner's bubble, then Wren's answer
PASS  bubbles carry timestamps and the brain's small print
=== 1 (again, with bots). The inbox ===
      inbox: TolkienAI · chief · Talks with you, hands out the work, reports back.  |  1 · Wren · drafts blog posts · draft a post about owls — Wren here. You said: draft a post about owls  |  Quill · proofreads and tightens copy · No tasks yet.  |  Ada · android builds and releases · No tasks yet.
PASS  the chief is the first card, then the bots
PASS  each row draws an avatar
PASS  a row: name, role tag, last-activity preview, thread count
PASS  groups are the owner's own
=== 2. Clicking a bot shows its threads; clicking a thread opens chat ===
      thread: draft a post about owls · done · 1 task · 8:32 AM · Wren here. You said: draft a post about owls
PASS  the bot's page lists its thread: title, status, preview
PASS  clicking the thread opens the chat with that bot
=== 3b. + New → task, the chief picks; and the chief's chat with @ ===
      the chief said: I picked Quill (proofreads and tightens copy) for this: its role ("proofreads and tightens copy") matches "proofreads". Task t-55c2a250. I will report back when it is done.
PASS  the chief picked Quill by role match and the app opened Quill's thread, showing the chief's words
PASS  typing @ offers bots and departments
PASS  the chief handed it to the whole department, one task each
PASS  each bot's report is tagged with its name
=== 4. "To review" shows a pending approval and the click approves/denies it ===
PASS  To review reads 0
PASS  To review reads 1
PASS  the request is inline in Ada's chat, with the exact action
PASS  …and pinned above the composer while it waits
PASS  Ada's row says it is waiting for the owner
      To review: Open chat  |  Ada asks — for: make the marker. run: touch from-windows.txt  |  9:58 left — no answer means no.  |  Approval needed · command · a-2e3ffb73  |  touch from-windows.txt
PASS  To review lists it: who asks, for which task, the exact action
PASS  nothing ran while it waited
PASS  it ran on the service — once
      click Approve → the service recorded: done by node:n-f124a649
PASS  the click approved it, as this device
PASS  the overlay now says nothing is waiting
PASS  the inline card stays in the chat and says how it ended
PASS  nothing is pinned any more
PASS  the click denied it and nothing ran
=== The rest of the team view ===
PASS  Approvals History holds the past decisions, newest first
PASS  …and says who asked
      team map: hands work to writing  |  + Add  |  2 bots  |  writing  |  Wren  |  idle  |  drafts blog posts  |  gemini  |  Quill  |  idle  |  proofreads and tightens copy  |  gemini  |  hands work to apps  |  + Add  |  1 bot  |  apps  |  Ada  |  idle  |  android builds and releases  |  gemini
PASS  the team map: department cards holding bot cards
PASS  …with role tags, model badges and the flow from the chief
PASS  …and + Add, for the map and for a department
PASS  + Add on a department opens the new-bot form with that group
PASS  the panel has the eight sections of this slice
PASS  Overview reads from the service
PASS  Soul holds the persona the owner wrote
PASS  Model offers the chief's default and the configured brains
PASS  Access lists the chief's tools, none ticked (chat-only)
PASS  Save lights up once something changed
PASS  the Soul edit reached the service (PATCH)
PASS  the Access edit reached the service
PASS  Skills says plainly that the service has none yet
PASS  History lists the bot's threads
PASS  Usage shows the bot's own token bucket
PASS  the Status screen still works
UI SELF-TEST: ALL PASS (50 checks)
```

### 2e. Unit tests (brains mocked — no brain is ever called)

| Suite | Where run | Result |
|---|---|---|
| Android `testDebugUnitTest` | this machine | **67 passed, 0 failed** (25 + 6 existing, 16 crew API, 20 crew rules). 5 more are opt-in and skip without a rig / live code |
| `TolkienAI.Client.Core.Tests` | this machine and the Dell | **72 checks, all passed**, both places |
| `./gradlew assembleDebug` | this machine | **BUILD SUCCESSFUL**, `android/app/build/outputs/apk/debug/app-debug.apk` |
| `dotnet build TolkienAI.Clients.sln` | this machine (Linux) and the Dell | **0 warnings, 0 errors**, both places |

### 2f. What I could not run here

- **The Windows app on your actual screen.** I did not open a window on the Dell's desktop; that is yours to see.
  The headless run proves the XAML loads and the controls work, not how it feels with a mouse.
- **The Credential Manager self-test on the Dell.** Over SSH Windows gives the session no credential vault
  (`Win32Exception 1312: A specified logon session does not exist`). `CredentialTokenStore.cs` is unchanged from the
  merged slice, where this test passed. It needs a normal desktop session: `dotnet run --project TolkienAI.Windows.SelfTest`.
- **Either app against the live service or over the tailnet name.** Everything ran against the rig on loopback, so
  no test bots landed in your real crew. The tailnet-only guard is unchanged and still unit-tested.
- **A physical phone**, the light theme, a release/signed build.
- **Abliterated-brain confirmation and `build_merge` approvals** end to end: no such brain or build exists on the rig.
  The request shapes are unit-tested against canned replies in both apps.

## 3. Dependencies added and licences

**None in either app.** No new Gradle dependency, no NuGet package, no asset, no icon library, no font.

| Thing | Where | Licence | Shipped? |
|---|---|---|---|
| .NET SDK 8.0.428, Linux x64 | `~/toolchain/dotnet` (578 MB; archive in `~/toolchain/dl/dotnet`, 208 MB) | MIT (read from its `LICENSE.txt`) | No — a build tool on this machine, so the Windows code compiles and its core tests run here |
| `Microsoft.WindowsDesktop.App.Ref` | `~/.nuget/packages`, fetched by the SDK when compiling WPF on Linux | MIT | No — reference assemblies for compiling only |

$0 spent. All code is original.

## 4. Deviations from the spec, and why

1. **Skills is a section with nothing behind it.** The spec asks for install / list / run and per-bot skill sets. Service
   0.5.0 has no skills endpoints, and I was told not to invent any. Both panels show "No skills installed — not in the
   service yet". It needs a backend skills slice first.
2. **PLAN.md and the crew spec disagree, and PLAN.md wins.** PLAN.md says TolkienAI has "no plugin marketplace, no
   self-writing skills, no desktop app". The spec asks for a Skills system and this job extends a desktop app. The
   desktop app was already merged before this job, so I built on it. The skills question is yours — see item 1.
3. **Attachment and voice buttons do nothing yet.** The service takes text only. On Android a tap says so; on Windows
   they stay disabled with a tooltip, as before.
4. **Removing a bot, and cancelling or reassigning a task, are not in the apps.** The API does not offer them
   (terminal only: `tolkienai bot remove`, `tolkienai task cancel | reassign`).
5. **`@department` and `@everyone` are done by the app**, one task per bot, since the server has no such call. Each
   bot spends its own tokens. The owner's own line for these is not in the server's history, so after a restart you
   see the reports but not your message. `@bot` goes through the chief and is kept.
6. **In a bot's own chat, @ tags are not read** — everything there goes to that bot. Tagging others is in the chief's chat.
7. **Tapping the chief opens its chat directly**, not a thread list. Its own task threads are under History in its panel.
8. **Team-map arrows show one thing: the chief hands work to each department.** That is the only flow that exists
   (bots do not talk to each other in v1). There are no bot-to-bot arrows.
9. **The owner's name is written into both apps** ("Errin Tolkien", "ET"). The Windows app already did this; the API
   has no owner name to read. Worth changing before anyone else uses it.
10. **Android's `ApiClient` is now `open`, for one line.** A desktop JDK refuses the PATCH verb, so the JVM tests
    override how the verb is set. On Android the stock line is used; the emulator run confirmed a real PATCH works.
11. **Two bugs found by running it, both fixed in both apps:** an approved request's inline card could stay on
    "Approved — running" (the poll now keeps reading until it settles); and on Android, tapping an @ chip was undone
    by the keyboard's half-typed word.
12. **Things I touched that I should name:**
    - My first rig start used port 18787, which is the `/tmp/tolkienai-slice1` service you told me not to touch. Two
      requests reached it before I noticed: a pairing POST with an empty code and a `GET /api/v1/bots` with no valid
      token. Nothing was paired or changed, but its log will show one failed pairing attempt. The rig now defaults to 28787.
    - I ran `git status` and `git log` in `/home/errin/tolkienai` early on. `git status` refreshes the index, so `.git`
      was written to once. No tracked file changed. After that I stopped running git there, and the rig imports the
      backend with bytecode caching off so no `__pycache__` is written.
    - On the Dell I copied `windows/` to `%TEMP%\tolkienai-crew-app`, built and tested there, then deleted the folder
      (verified gone). Your clone at `C:\Users\suckd\tolkienai-clients` was not touched.
    - The emulator had the old 0.2.0 app, signed with a different debug key; I uninstalled it there to install this build.

## 5. What you need to do next

- **Look at the Windows app on the Dell.** Pull `slice-crew-app`, `dotnet run --project windows/TolkienAI.Windows`,
  and run `dotnet run --project windows/TolkienAI.Windows.SelfTest` in a normal session for the credential test.
- **Install the APK on your phone** if you want it there: `android/app/build/outputs/apk/debug/app-debug.apk`
  (it is a build output, not in git — rebuild with `./gradlew assembleDebug`).
- **Decide on Skills** (item 1 and 2 above): build a backend skills slice, or drop the section.
- **Starter bots** are still your call. The apps ship with none.
- **Merge** when you are happy. Nothing was merged or pushed. Android is version 0.3.0, Windows 0.2.0.
- Optional: delete `~/toolchain/dotnet` and `~/toolchain/dl/dotnet` if you do not want the .NET SDK on this machine.

To re-run the acceptance tests yourself: `tools/run-acceptance.sh` (both), or `… android` / `… windows`.
