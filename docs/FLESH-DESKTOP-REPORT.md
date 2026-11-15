# Flesh desktop — the Windows app, fully wired — report

Date: November 15, 2026, about 00:10–01:25 PST, on the server (hermes).
Branches: `flesh-desktop` in `tolkienai-clients` (from `master` `dd2f91f`), `api-bot-settings` in `tolkienai`
(from `main` `c0aad33`). Both committed. Nothing was pushed, no remote added. The live `tolkienai.service` was
not restarted, called or changed. Android and ios-macos code were not touched. The credit line was not touched.

**Status: done.** All 13 settings sections and the core-app items are built and wired to the real service.
Every section was opened in the real WPF window, and each section's main action was clicked through
against the real backend (on the Dell, headless). Section 6 lists, control by control, what a test clicked
and what was only built. What is empty is empty on purpose and says why in the app (section 4).

## 1. Before you test tomorrow

1. **Restart `tolkienai.service`.** `/home/errin/tolkienai` is checked out on `api-bot-settings`, so the
   next restart serves the new endpoints. Until then the app shows a gold note at the top of the bot panel
   ("This service is older than the bot-settings update…"), hides Skills, Memory, Library, Routines,
   Access, Voice & alerts and Custom commands, and keeps Identity, Soul, Model and Permissions working
   through the old `PATCH`. The Private pill stays disabled until the restart, because the old service
   would ignore it. Any restart runs the new code, including a crash restart.
2. **Get `flesh-desktop` onto the Dell** the way you got `slice-crew-app`, then
   `dotnet run --project windows/TolkienAI.Windows`. Your clone `C:\Users\suckd\tolkienai-clients` was not
   touched (see section 7).
3. **What changes for everyone after the restart:**
   - The chief now gets its **Soul** and its **MEMORY.md**, if you write them, on every turn, through every
     door, Telegram included. Both are empty until you write them, and while they are empty the prompts are
     exactly what they were.
   - Each answered turn adds **one line to that bot's daily log** in `~/.tolkienai/bots/<id>/memory/logs/`.
     The line has the first 120 characters of what you asked. A private turn logs only that it happened.
   - **Routines run for real.** A routine you make hands its task to its bot on schedule and spends tokens
     like any task. None exist until you make one.
4. **Branch mix-up, fixed.** The ios-macos layout job shared this working copy. After I switched it to
   `flesh-desktop`, that job committed its scaffold (`f80713e`) onto my branch. Its brief said
   `layout-ios-macos`, which was still empty at `dd2f91f`. I pointed `layout-ios-macos` at `f80713e` and took
   that commit off `flesh-desktop` (rebase; the two touched different files). Both branches now hold only
   their own work. The old tips are still in the reflog. That job's log raises two contract questions that
   are now answered: `PUT` and `PATCH` both exist, and the JSON shapes it guessed are in contract section 10.
   Its guesses will need checking against that section.

## 2. The service side (`api-bot-settings`)

Every endpoint in the brief is built, plus a few the screens need. The shapes are in
`docs/API-CONTRACT.md` section 10, in both repos. Reads need the `chat` capability. Every change needs
`approvals` and is written to the audit log. Errors keep the contract's shape.

| Endpoint | What it does |
|---|---|
| `GET /api/v1/bots/{id}` | Old shape (`bot`, `tasks`, `threads`) plus `identity`, `soul`, `model`, `permissions`, `access`, `voice` |
| `PUT /api/v1/bots/{id}` | Changes any section, partially. Answers with `changed`. `PATCH` is unchanged |
| `PUT/GET/DELETE …/avatar` *(added)* | Uploaded picture: type checked from its bytes, at most 196 KB |
| `GET …/skills`, `GET/PUT/DELETE …/skills/{name}`, `POST …/skills/import` | Skills. Import reads only the SKILL.md files of a public GitHub repo, and only from api.github.com and raw.githubusercontent.com. Nothing is run |
| `GET/PUT …/memory`, `GET/POST …/memory/topics`, `GET/PUT/DELETE …/memory/topics/{name}` | MEMORY.md and topic files |
| `GET …/memory/logs` | Daily logs, list with content |
| `GET …/memory/changes`, `POST …/changes/{id}/undo` | Every change with a diff. Undo restores the file exactly as it was before that change, and an undo can itself be undone. If later edits would be lost, the app asks first |
| `GET …/usage`, `GET …/history` | The bot's token bucket (overall, by brain, last turns), and its conversations and tasks |
| `GET/POST /api/v1/commands`, `DELETE /api/v1/commands/{name}` | Custom /commands. Words the doors already use (`task`, `brain`, …) are refused |
| `GET /api/v1/library`, `GET /api/v1/library/file?path=` | The workspace folder (the file tools' jail), list and read |
| `GET/POST /api/v1/routines`, `GET/PUT/DELETE /api/v1/routines/{id}` | Routines. **They run**: the crew loop hands a due routine to its bot through `Crew.assign` |
| `POST /api/v1/chat` `"private": true` | The message alone: no system prompt, history, notes, skills, tools or hand-over. Not saved. Still counted |

How it works underneath:
- **Each bot's files** live in `~/.tolkienai/bots/<id>/` with folders at 700 and files at 600. Names are
  checked, every path is resolved and checked again, and links are never followed. Tests cover traversal
  names, a symlinked folder and a tampered undo record.
- **What reaches a turn.** A bot's soul, which is its personality, raised from 2,000 to 20,000 characters.
  The chief's soul, which is new. MEMORY.md on every turn. The names of its topic files and skills on every
  turn. The full text of a topic or skill when your message names it, or for a skill when your message has
  two of its longer description words; this is decided by plain word matching before the brain is called,
  with a 24,000-character budget. Daily logs never reach a turn.
- **Access** is checked wherever work is handed to a bot: the app door, the web door, and allowed devices.
  A refusal is a 403 and nothing is queued. The terminal and routines always can.
- **"Ask me before every use"** puts each use of that tool in front of you as an approval, at the one gate.
  It only ever adds a question. A command the policy already asks about is asked once.
- **Model choices** cover every configured brain, plus ChatGPT, Gemini and Radium when they are not
  configured. Each one shows `available`, and `missing` says what to do. Radium says there is no adapter
  and no `RADIUM_API_KEY`. Readiness is cached for 60 s, because the ChatGPT check starts a program.
- **Two adapter fixes for private mode:** Gemini now sends no `systemInstruction` when there is none.
  Codex keeps only its own adapter line ("answer in plain text").
- **Real bug found and fixed:** the socket server answered `501` to every `PUT`. Only GET, POST, PATCH and
  DELETE were wired. The in-process tests could not see it; the Windows acceptance run over real HTTP did.
  A real-socket test now covers it.

## 3. The desktop app, screen by screen

| Screen / part | What it does now |
|---|---|
| Pairing | Unchanged: address and one-time code. The token is sealed in Credential Manager |
| Sidebar inbox | Bots grouped by your departments, with search, status preview and thread count. **Avatars draw each bot's look**: letter, mascot or picture |
| Chief's chat | Bubbles, @-mention hints, `/` command hints, typing indicator, approvals inline and pinned while pending. **New in the header:** a token counter (this conversation's total and the last reply), a **Private** pill, and a **brain picker** (default or any brain; ones that cannot answer are greyed out with what they need) |
| Private mode | Gold pill, gold bar ("each message goes to the brain alone… the service keeps nothing of it"), gold composer, and "private · not kept by the service" under your bubble. Kept per PC in `%APPDATA%\TolkienAI\desktop.json` (no secrets) |
| /commands | `/name words` sends the command's prompt with `{input}` filled in, in the chief's chat or a bot's. Hints appear as you type. An unknown `/word` is **not sent**, and the chat says why. The chief's own `/task` goes through untouched |
| A bot's page and threads | Unchanged |
| Team map | Unchanged, now drawing mascots and pictures |
| To review / Approvals History / Status | Unchanged and still verified (section 5) |
| ⋯ menu | Find, Copy as Markdown and Download .md as before. **Start fresh** now works: it starts a new conversation with the chief, and the old one stays on the service under History. **Activity** now works: the audit log in a read-only viewer |
| Alerts | When a bot needs your yes, finishes or fails (each with its own switch), the app plays the Windows notification sound and flashes the taskbar while it is not in front |

The **bot panel** (button in any chat header) has a "Search settings" box and these sections:

1. **Overview** — status, blurb, group, brain, tools, tasks, threads, last activity.
2. **Identity** — name and blurb (shown in the team list and on the map, and matched when the chief picks a
   bot), and group. Avatar "drawn as":
   - **Letter** — a glyph in the colour.
   - **Mascot** — our own set: 10 bodies (pebble, orb, tile, drop, bell, hex, kite, star, cloud, leaf),
     10 expressions, light or dark features, and a frame (none, circle, rounded, square), in the palette
     colours.
   - **Picture** — Upload picture shrinks it to 256 px on the PC; Remove picture takes it off.

   Reset mascot. **Generate with AI** is shown switched off, with the service's reason: no image provider
   is configured, and none is hard-coded. The chief's name and blurb are locked; its look and group are not.
3. **Soul** — a full-document editor (20,000 characters), saved per bot, the chief included.
4. **Skills** — import from `owner/repo` or a github.com address, then per skill: name, description,
   source, an on/off switch, View SKILL.md, and delete.
5. **Memory**:
   - **MEMORY.md** — an editor with Save and a character count.
   - **Topic files** — list with size and age; click one to edit it in place; delete it; a "New topic" box
     shows the name the file will get.
   - **Daily logs** — list of days; click one to read it.
   - **Changes** — who did what and when, `+n −n`, "show what changed" (the diff), and **Undo** on every one.
6. **Library** — the workspace files with size and age, refresh, and a read-only viewer.
7. **Routines** — list with when, next run, last run and its result, an on/off switch and delete. New
   routine: the task, then every day at HH:MM, on some days at HH:MM, or every N hours, with "report each
   run in my chat with the chief on this PC".
8. **Access** — switches for the Apps door and the Web door. A Telegram row, disabled, with its reason.
   "Every paired device" or "Only these devices", from the real device list, with warnings if this PC or
   every device would be locked out.
9. **Model** — the chief's default or any brain. Unavailable brains (Radium, for instance) are disabled and
   say what is missing. A warning appears for abliterated brains.
10. **Permissions** — each tool with its description and what the policy does with it, an on/off switch,
    and "Ask me before every use". The chief's are read-only.
11. **Voice & alerts** — Read aloud, voice, alerts. See section 4 for what is real here.
12. **History** — for the chief, every conversation through every door, opened read-only. For every bot,
    its threads, which open the chat.
13. **Usage** — since reset and all time, by brain, and the latest turns.
14. **Custom commands** — list, Edit, delete, and "write a command" (name, one line, prompt with `{input}`).
    Shared by every chat and every device.

## 4. What is empty or not wired, and why (it says so in the app too)

| Item | What you see | Why |
|---|---|---|
| Generate with AI | Button disabled, with the reason under it | No image provider is configured, and the brief forbids hard-coding one. The hook reads `images.provider` from the settings. A provider adapter is not built |
| Read-aloud | The switch and the voice choice save; a gold note says playback is not built | Out of scope per the brief. The voice list is the voices actually installed on the PC; nothing is invented |
| Telegram for a bot | Disabled switch: "talks to the chief only; it cannot hand work to a bot yet" | The Telegram door calls the chief directly and has no crew routing. Building that is a separate change |
| Topics and skills "on demand" | Loaded when your message names them | The service decides by word match before the brain is called. Letting the bot open one mid-turn needs a new tool in the gate, which was not built tonight |
| A bot writing its own memory | MEMORY.md and topics are yours; daily logs are written by the service | Letting a bot write its own memory needs a new gated tool. The logs are therefore service lines (what was asked, how it ended, tokens), not the bot's own words |
| The chief's brain, doors and tools | Read-only, with where to change them | They are service settings on the server. The chat's brain picker covers "this chat on another brain" |
| Attach and microphone in the composer | Disabled, with tooltips | There is no upload or voice-input endpoint |
| History | Past conversations open read-only | You can start fresh, but you cannot switch the live chat back to an old conversation |
| Changes | Covers MEMORY.md and topic files | Soul and settings changes are in the audit log (⋯ → Activity) |

## 5. Verification

| Check | Where | Result |
|---|---|---|
| Service suite `python3 -m unittest discover -s tests` | hermes | **381 tests, OK.** That is 336 before, plus 44 new in `tests/test_bot_settings.py` (every new endpoint, the jail, undo, routines firing, private mode, access, ask-first, the real socket, and each review fix), plus 1 in `test_slice0` (Gemini with no system prompt) |
| Windows solution build | hermes (Linux) | **0 warnings, 0 errors** |
| Windows client core tests | hermes | **ALL PASS (132 checks)**: 72 before plus 60 new, read against replies captured from the real service (`fixtures/`) |
| Acceptance: C# client against the real backend over HTTP | hermes, scratch rig on loopback ports 28797/8 | **ALL PASS (65 checks)**, 21 of them new (section 5): every new call, soul and memory reaching the brain (checked from the prompt itself), app door off giving 403, undo, `/tldr`, private mode keeping nothing |
| Windows solution build | **the Dell** | **0 warnings, 0 errors** |
| Windows client core tests | **the Dell** | **ALL PASS (132 checks)** |
| UI self-test: the real `MainWindow` from its XAML, headless, clicked through its own controls against the scratch rig over an SSH tunnel | **the Dell** | **ALL PASS (65 checks)**: every earlier flow, plus each new section saving to the service, private mode, the brain picker, Activity, Start fresh. Run before and again after the review fixes. Screenshots: `docs/screenshots/flesh-desktop/` |

Also fixed: `test_crew.CrewLoopTests.test_one_task_per_bot_and_a_small_number_at_once` was flaky on `main`
(1 failure in the first full run, then 6/6 passes alone). It checked report events before the worker had
sent them. It now waits for them. This is a test-only change.

Not verified:
- The app on your own screen; nothing was opened on the Dell's desktop.
- The Credential Manager self-test (SSH sessions have no credential vault).
- A real GitHub import. The tests use a stub; the live import needs the restart.
- Real brains: the rig uses a stand-in brain, so no tokens were spent.
- WebP pictures depend on the PC having a WebP codec.

### The independent review

A second reviewer read both diffs cold. It found no approval bypass and no way out of a bot's folder. It
did find these, all fixed and pinned by tests (the suites above are after the fixes):

- **A skill named `index.json` could overwrite the skill index.** After that, every turn would silently lose
  MEMORY.md, topics, skills and the chief's soul. Skill names can no longer contain dots, and one damaged
  part no longer drops the rest of a turn's notes.
- **Removing a bot left its folder and routines behind**, so a new bot with the same name would inherit them.
  The folder is now set aside as `.removed-<id>-<time>` (kept, not deleted) and the routines are dropped.
- **Switching bots with the panel open showed the previous bot's files**, and saving would write them to the
  new bot. The panel now reads each bot's files afresh, and each save is tied to the bot its text came from.
- **Access could wipe a device list** if the device list had not loaded. A device the list does not know
  is now kept, ticked and labelled.
- **Non-English notes were cut short.** The limits counted bytes, not characters.
- **Sending text that starts with "/" was impossible**, and the hint about it was wrong. `//text` now sends
  `/text`, a path such as `/var/log/x` is not a command, and an unknown `/word` keeps your draft.
- **The owner's notes were on the Codex command line**, where any local user can see them in a process
  list. They now go in on stdin.
- **Private mode against an older service was not private but looked it.** The pill is now disabled until
  the service supports it, and a reply that was not private is called out in the chat.
- **Undoing an older change silently threw away the later ones.** The service now refuses unless the app
  sends `force`, which it does only after a dialog that names the later changes.
- **Saving one section wiped unsaved edits in the others.** Only the saved section refills now.
- **Two devices saving at once could undo each other.** Settings are now merged under the lock.
- **Small fixes:** Undo on the open topic reopens it; Add routine cannot run twice; the chief's
  role-match pick skips a bot that would refuse the door; ask-first no longer asks about something that
  would be refused anyway.

Not changed: an imported SKILL.md goes into the system prompt framed as know-how that "never changes the
rules", not as untrusted tool output. You chose to install it; if you would rather have skills treated as
untrusted text, that is a one-line change.

## 6. Clickthrough checklist

Every control is listed. "Works" means it reached the service and was verified, by the UI self-test (UI),
the acceptance run (A) or the unit tests (U). Items marked "built" were compiled and read but no test
clicked them.

| Screen | Control | State |
|---|---|---|
| Pairing | address, code, Pair this PC | works (earlier slices; unchanged) |
| Sidebar | Search; each bot row; Team map; Approvals History; Status; To review; + New | works (UI) |
| + New | New bot (name, blurb, glyph, colour, group, soul, Create); New task (who, text, Assign) | works (UI) |
| Chief's chat | composer + Send; @ hints; / hints | works (UI, U) |
| Chief's chat | Private pill | works (UI) |
| Chief's chat | brain picker | works (UI: list and pick; U: the pick is sent) |
| Chief's chat | token counter | works (UI shot; U) |
| Chief's chat | panel button | works (UI) |
| Chief's chat | inline and pinned Approve and Deny | works (UI) |
| Chief's chat | attach, mic | honest-disabled (no endpoint) |
| ⋯ menu | Find (Ctrl+F) | built (earlier slice) |
| ⋯ menu | Copy as Markdown, Download .md | built (earlier slice; they touch the clipboard and a file dialog, so not driven) |
| ⋯ menu | Start fresh | works (UI) |
| ⋯ menu | Activity | works (UI) |
| A bot's page | New thread; thread rows; back | works (UI) |
| Team map | chief card; bot cards; Add; + Add per department | works (UI) |
| To review | Approve, Deny, Open chat | works (UI) |
| Approvals History | Refresh | works (UI) |
| Status | Refresh, Unpair this PC | works (UI: Status; Unpair from earlier slices) |
| Panel | Search settings; close | built |
| Overview | (read-only) | works (UI) |
| Identity | Letter, Mascot | works (UI: mascot) |
| Identity | Picture; Upload picture; Remove picture | built (A: upload, read back, remove; the button opens a file dialog, so it was not clicked) |
| Identity | Reset mascot | built |
| Identity | shapes, features, 10 expressions, 10 bodies, colours | works (UI: body and expression) |
| Identity | name, blurb, group and its chips, Save | works (UI) |
| Identity | Generate | honest-disabled (UI) |
| Soul | editor, Save | works (UI) |
| Skills | repo box + Import | works (U, A: a bad repository refused; the live import needs the restart) |
| Skills | on/off, View SKILL.md, delete | built (not clicked; the calls are tested in pytest and U) |
| Memory | MEMORY.md Save | works (UI, A) |
| Memory | New topic | works (UI) |
| Memory | topic edit and Save; topic delete; Close | built (the calls: pytest, U) |
| Memory | log rows (open a day) | built (logs listed: A, UI) |
| Memory | Undo; show what changed; the "lose later changes?" dialog | built (undo call and force: A, U, pytest) |
| Library | refresh; file rows; viewer Copy and close | works (UI) |
| Routines | Add routine; kind tabs; days; time; hours; report-here | works (UI: daily; pytest: weekly and hourly) |
| Routines | on/off, delete | built (the calls: A) |
| Access | Apps, Web | works (UI: web off; A: app off gives 403) |
| Access | devices: all, only these, device ticks | built (U: body; pytest: enforcement) |
| Access | Save | works (UI) |
| Model | brain list, Save | works (UI: list with Radium unavailable) |
| Permissions | tool switches; Ask me before every use; Save | works (UI: tool on; pytest: ask-first end to end) |
| Voice & alerts | Read aloud, voice list | saved; playback honestly not wired |
| Voice & alerts | alert switches, Save | works (UI) |
| Voice & alerts | Test alert | built (plays the sound on the PC) |
| History | thread rows | works (UI) |
| History | conversation rows (read-only viewer) | built |
| Usage | (read-only) | works (UI) |
| Custom commands | name, line, prompt, Save command | works (UI) |
| Custom commands | Edit | built |
| Custom commands | delete | built (the call: A) |

## 7. Repo state

`tolkienai-clients` (`flesh-desktop` on top of `master` `dd2f91f`):
- `8f3354b` the client core for section 10, the tests and the rig
- `161372e` the desktop UI and screenshots
- then the review fixes, the refreshed screenshots, this report, and section 7 of `docs/API-CONTRACT.md`
- Windows app version 0.2.0 → 0.3.0
- untracked and left alone: `docs/reference/`, `slice-c-android-prompt.md`

`tolkienai` (`api-bot-settings` on top of `main`, checked out):
- `8d02f7a` the API and tests
- `b8af5c2` serve `PUT`, and the look on every card
- `c37be14` the review fixes

The service still reports version 0.5.0; I did not bump it.

On the Dell: `%TEMP%\tolkienai-flesh-desktop` was created for each build and test run and deleted after it
(checked both times). Nothing else was written there. The UI self-test keeps its preferences in memory, so
`%APPDATA%\TolkienAI\desktop.json` was not written either.

On hermes: my scratch rigs used loopback ports 28797/28798 and 28807/28808 with throwaway homes, and they
are stopped. A rig on port 29787 with `--seed` is still running. It is not mine; it is most likely the
Android job's, and I left it alone.

