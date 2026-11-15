# iOS + macOS layout — report

Date: November 15, 2026. Branch `layout-ios-macos` (cut from `master`), repo `/home/errin/tolkienai-clients`.

## Bottom line

A SwiftUI layout scaffold for the iPhone/iPad and Mac apps exists under `ios-macos/` (46 Swift files, about 3,100 lines),
with `ios-macos/LAYOUT.md` explaining the structure and the mapping to the Android and Windows apps.

**Nothing was compiled, built, run or tested.** This machine has no Mac, no Xcode and no Swift toolchain (`which swift` and
`which swiftc` return nothing). No compile check, syntax check or test run of any kind was possible, and none is claimed.
Expect compiler errors on first build.

## What was done, in the order it was done

1. **Inventory.** Read the Android app (`ui/*.kt`, `api/*.kt`, `crew/*.kt`, `MainActivity.kt`), the Windows app
   (`MainWindow.xaml`, `.Team.cs`, `.Panel.cs`, `Client.Core`), `docs/API-CONTRACT.md` and `docs/CREW-APP-MERGE-REPORT.md`,
   and looked at all 9 reference photos in `docs/reference/mausbot-settings/`.
   - Both apps share one design: team inbox grouped by department, a chat pane, a bot panel (Identity, Soul, Skills, Model,
     Access, History, Usage), a "To review" pill, Approvals History, team map, Status. Their Skills section is a "not in the
     service yet" stub, and neither has Memory, Library, Routines, Voice & alerts or custom commands.
   - The reference photos supplied the settings section list and its order, the memory screen (MEMORY.md editor, topic files,
     daily logs, changes with Undo), the skills screen (toggle, delete, GitHub import), the command writer and the avatar
     builder. Used as a feature/layout model only.
2. **Structure choice:** one `ios-macos/` with a shared Swift package (`TolkienKit`) plus two thin app targets, documented
   with reasons in LAYOUT.md §1.
3. **Wrote** the package (models, API client, state, theme, all shared views), the iOS shell, the macOS shell, `project.yml`
   (XcodeGen), entitlements, and a logic test target.
4. **Structure review** and the only mechanical checks available (below).

## Screen by screen

| Screen | Where | State |
|---|---|---|
| Pairing flow | `Views/PairingView.swift` | laid out; calls `POST /pair`, token to Keychain |
| Inbox grouped by bot/department | `Views/InboxView.swift`, `iOS/InboxScreen.swift`, `macOS/MainView.swift` | laid out |
| Chat pane, bubbles | `Views/ChatPane.swift` | laid out |
| @-mention composer | `Views/ChatPane.swift`, `State/CrewLogic.swift` | laid out; routing rules ported from Android |
| Approvals inline, pinned while pending | `Views/ApprovalViews.swift`, `ChatPane` | laid out |
| Approvals History (past decisions only) | `Views/ApprovalViews.swift` | laid out. No live Approvals tab exists |
| To review | `Views/ApprovalViews.swift` `ReviewSheet` | laid out as a sheet from a badge button, not a tab |
| Team view | `Views/TeamView.swift` | laid out |
| Brain picker, token counter | `Views/BrainPicker.swift`, `Views/Components.swift` | laid out |
| Private mode toggle | `Views/Components.swift` | **layout-only** |
| Status | `Views/StatusView.swift` | laid out |
| Identity + mascot builder | `Settings/IdentitySection.swift`, `MascotBuilder.swift` | colour + glyph + group + name/blurb real; shape is preview-only (**layout-only** part) |
| Soul | `Settings/SoulSection.swift` | laid out |
| Skills (list, toggle, GitHub import, delete) | `Settings/SkillsSection.swift` | laid out |
| Memory (MEMORY.md, topics, daily logs, changes + Undo) | `Settings/MemorySection.swift` | laid out; logs are read-only (no endpoint to read or delete one) |
| Library | `Settings/LibrarySection.swift` | laid out, read-only |
| Routines | `Settings/RoutinesSection.swift` | laid out |
| Access | `Settings/AccessSection.swift` | department real; per-device access **layout-only** banner |
| Model (brain picker) | `Settings/ModelSection.swift` | laid out |
| Permissions | `Settings/PermissionsSection.swift` | laid out (tool ticks) |
| Voice & alerts | `Settings/VoiceAlertsSection.swift` | **layout-only** (whole section) |
| History | `Settings/HistorySection.swift` | laid out; rows do not open the thread |
| Usage | `Settings/UsageSection.swift` | laid out |
| Custom /commands | `Settings/CommandsSection.swift` | laid out |
| iPhone shell | `iOS/*` | tab bar: Inbox, Team, History, Status; push navigation; settings as a section list |
| Mac shell | `macOS/*` | split view, right inspector, ⌘, settings scene, `Go` menu |

## Sharing strategy

Everything except navigation lives in the `TolkienKit` package and is used unchanged by both targets. The targets contain
only their shell: iOS 5 files, macOS 5 files. Details and the Android/Windows mapping table are in LAYOUT.md §1–2; the
ten places where Apple conventions replaced the Android/Windows layout are in LAYOUT.md §3.

## What is layout-only

- Private mode (no field in the contract), Voice & alerts (no contract), per-device access, avatar body shape / expressions,
  the macOS Notifications tab. Each shows a gold "Layout only" banner in the UI and is marked in code.
- **No fake data anywhere.** No sample bots, skills, usage numbers or messages are in the app code; empty lists show an honest
  empty state. The few literal bot names in `TolkienKitTests` are test inputs and are labelled as such.
- Not laid out at all: "+ New" bot/task sheets, a bot's thread list, Find in conversation, Markdown export, light theme,
  real app icon.

## Things you should know (the unresolved ones)

1. **The brief says `PUT /bots/{id}`; the shipped clients and `docs/API-CONTRACT.md` §6 use `PATCH`.** I built PUT per the
   brief. One of the two is wrong.
2. **The brief gives endpoint paths and verbs but not JSON bodies for the new endpoints.** I did not read the service repo
   (off limits), so the field names and request bodies for skills, memory, usage, history, commands, library and routines
   are **my assumptions** (listed in LAYOUT.md §5). Readers are tolerant, so a mismatch shows empty rows rather than
   crashing, but they will need reconciling against the served contract.
3. `platform` at pairing is sent as `ios`/`macos`; the contract lists only `android`/`windows`.
4. Commands, library and routines are global in that contract, not per bot, so those sections show the same list for any bot.
5. The credit line is one constant (`Theme/Theme.swift`, `Credit.line`) with the brief's exact wording. I did not touch the
   Android or Windows credit lines.
6. `docs/reference/` (the photos) and `slice-c-android-prompt.md` were already untracked when I started and are not part of
   this commit. The reference photos are not used by any code.

## Verification actually done

- **Compile / syntax check: not possible, not done.** No `swift` on this machine. `pip` is also absent (and no sudo), so a
  third-party Swift parser could not be installed either.
- **Bracket-balance lint** on all 46 Swift files (a script I wrote that ignores comments and string literals, handling `\( )`
  interpolation): `{}`, `()`, `[]` balance in every file. This catches gross typos only; it says nothing about types,
  generics or SwiftUI API use. My first version of this lint reported false failures (it stripped `//` before strings);
  I fixed the lint, not the code.
- **Structure review (scripted + by reading):**
  - all 13 settings sections have a view file and a switch arm;
  - every endpoint the brief lists has an `APIClient` call and a model; the models for bots, skills, memory, topics/logs,
    changes, usage, history, commands, routines, library, approvals, chat and status exist;
  - every item in the screen list has a view; no live Approvals tab exists (iPhone tabs: Inbox, Team, History, Status);
  - navigation: Inbox → Chat → Bot settings → section → back; Team → Chat; To review sheet dismisses; Mac sidebar → detail,
    inspector toggle, Go menu, ⌘, window. While reviewing I found and fixed one dead end (a Team tab that swallowed taps),
    one invalid `List(selection:)` binding, one nested type named `Body` that would clash with `View.Body`, and a `.badge` that
    does not render in a toolbar. One known remaining dead end by design: History rows in bot settings do not open a thread.
- **Plist/entitlement files** parse as valid XML plists, and `project.yml` parses as YAML. Neither proves Xcode accepts them.
- **No tests were run.** `TolkienKitTests` (BaseURLGuard, departments, mentions, bot-field JSON, tolerant decoding) mirrors the
  Android unit tests but has never executed. No Apple-target test run is possible on Linux.

## First Mac-side verification

1. `cd ios-macos/TolkienKit && swift build`, fix compiler findings (LAYOUT.md §6 lists the likeliest spots).
2. `swift test` — the five logic tests.
3. `xcodegen generate`, build both schemes, run in Simulator and on the Mac.
4. Pair against the real service over Tailscale; compare the new endpoints' real replies with LAYOUT.md §5.
5. Remaining Mac-only work (signing, App Store setup, push notifications, ATS, icon, visual pass) is the checklist in
   LAYOUT.md §6.

## Guardrails kept

Local only: nothing pushed, no remote added. `/home/errin/tolkienai` was not read or touched. No Android or Windows code was
changed (the diff is confined to `ios-macos/` and this report). `tolkienai.service` was not restarted or called. Nothing was
copied from MausBot; the photos were used as a feature and layout reference only.
