# TolkienAI for iOS + macOS — layout

**Status: layout scaffold. Never compiled, never run.** It was written on a Linux machine with no Mac, no Xcode and no
Swift toolchain (`which swift` finds nothing). Nobody has seen these views render. Treat every file as a careful first
draft that has to survive its first `xcodebuild`. Anything marked **LAYOUT-ONLY** is a placeholder on purpose.

The in-app credit line is one constant,
`TolkienKit/Sources/TolkienKit/Theme/Theme.swift` → `Credit.line`, carried exactly as the build brief quotes it; its
wording belongs to a separate job.)

## 1. The structure, and why

**Choice: one `ios-macos/` directory with a shared Swift package and two thin app targets**, not separate `ios/` and
`macos/` directories. The two apps are the same product with the same API and the same screens; only the navigation
shell differs (tabs vs. split view). One package means the models, API client, state and every screen's content are
written once. A shared package also compiles on both platforms from day one, which catches iOS-only API use early.

```
ios-macos/
  LAYOUT.md                 this file
  project.yml               XcodeGen spec for the two app targets (run `xcodegen generate` on a Mac)
  TolkienKit/               the shared Swift package (iOS 17 / macOS 14)
    Package.swift
    Sources/TolkienKit/
      Models/    JSON.swift  Models.swift  SettingsModels.swift
      API/       APIClient.swift  BaseURLGuard.swift  TokenStore.swift
      Theme/     Theme.swift
      State/     AppModel.swift  ChatModel.swift  BotSettingsModel.swift  CrewLogic.swift
      Views/     Components  InboxView  ChatPane  ApprovalViews  TeamView  PairingView  StatusView  BrainPicker
        Settings/  one file per settings section + SettingsCommon (the section switch)
    Tests/TolkienKitTests/   logic tests mirroring the Android unit tests (never run)
  iOS/       app target: App entry, tab bar, inbox, chat screen, settings list
  macOS/     app target: App entry, split view, chat host, inspector, ⌘, settings
```

### How the two targets share code

- **`TolkienKit` holds everything that is not navigation.** Both targets `import TolkienKit` and nothing else is shared.
- **Models** (`Models/`) read JSON the way the Android client does — loosely typed `JSONValue` with `str/int/bool/list`
  accessors, unknown fields ignored — so a field the service adds later cannot break decoding.
- **`APIClient`** is the one client for `/api/v1/`. `BaseURLGuard` is a port of the Android tailnet-only rule.
  `KeychainTokenStore` keeps the token (this device only, never synced).
- **State** is three `ObservableObject`s: `AppModel` (pairing, crew, status, approvals), `ChatModel` (one open chat),
  `BotSettingsModel` (one bot's settings). Platform shells create them; screens never touch the token.
- **Screens** are shared views taking a model. `ChatPane`, `InboxList`, `TeamView`, `StatusView`, `ApprovalsHistoryView`,
  `ReviewSheet` and `BotSettingsSectionView(section:model:)` are used unchanged by both targets.
- **Per-platform code is only the shell:** iOS = `TabView` + `NavigationStack` pushes; macOS = `NavigationSplitView` +
  `.inspector` + a `Settings` scene + a menu-bar `Go` menu. Platform differences inside shared views are a handful of
  `#if os(iOS)` lines (keyboard/autocapitalization modifiers, Return-to-send).
- The `iOS/` and `macOS/` folders are Xcode target sources, not part of the package, so `swift build` on the package alone
  never needs UIKit/AppKit app lifecycle.

## 2. What maps to what

Android = `android/app/src/main/java/ai/tolkien/client/ui/`; Windows = `windows/TolkienAI.Windows/` (`MainWindow.xaml`,
`MainWindow.Team.cs`, `MainWindow.Panel.cs`).

| Screen | Android | Windows | iOS | macOS |
|---|---|---|---|---|
| Pairing | `PairingScreen.kt` | `PairPanel` | `PairingView` (shared) | `PairingView` (shared) |
| Inbox grouped by bot/department | `TeamScreen`, `Sidebar` (`TeamScreens.kt`) | sidebar `BotGroups` | `InboxScreen` → `InboxList` | sidebar → `InboxList` |
| Chat pane with bubbles | `ChatScreen.kt` `ChatPane` | `ChatView` | `ChatScreen` → `ChatPane` | `MacChatHost` → `ChatPane` |
| @-mention composer | `Mentions` + composer hints | `MentionHints` | `ChatPane` `Composer` + `MentionHintBar` | same |
| Approvals inline + pinned | `ApprovalCards.kt`, pinned above composer | `PinnedList` + inline | `ApprovalCard` in `ChatPane` | same |
| Approvals History (past only) | `ApprovalsHistoryScreen` | `NavHistory` | History tab | sidebar row / ⌘3 |
| Templates (Explore / Import / Share) | `TemplatesScreen.kt` | `NavTemplates` → `TemplatesView` (`MainWindow.Templates.cs`) | Templates tab → `TemplatesView` | sidebar row → `TemplatesView` |
| To review (pending, all bots) | `ReviewSheet` (pill in `BottomBar`) | `ReviewOverlay` | toolbar button → `ReviewSheet` | sidebar button → sheet |
| Team view / map | `TeamMapScreen` | `NavTeam` | Team tab → `TeamView` | sidebar row / ⌘2 |
| Status, token counter | `StatusScreen.kt` | `NavStatus`, usage in menu | Status tab → `StatusView` + header `TokenCounter` | sidebar row / ⌘4 + toolbar `TokenCounter` |
| Brain picker | `Model` section (per bot); chat brain chip | `BrainChipBox` | chat toolbar menu + Model section | toolbar picker + Model section |
| Private mode toggle | — (not in either app) | — | `PrivateModeToggle` (chat menu, Status) | toolbar + Status |
| Bot settings container | `BotPanel.kt` (accordion) | right panel (`MainWindow.Panel.cs`) | `BotSettingsScreen` (push list) | `BotInspector` (right inspector) |
| Identity + mascot builder | `Identity` (colour/glyph/group) | panel Identity | `IdentitySection`, `MascotBuilder` | same |
| Soul | `Soul` | panel Soul | `SoulSection` | same |
| Skills (list, toggle, GitHub import) | stub ("not in the service yet") | stub | `SkillsSection` | same |
| Memory (MEMORY.md, topics, logs, changes+Undo) | — (none) | — (none) | `MemorySection` | same |
| Library, Routines | — (none) | — (none) | `LibrarySection`, `RoutinesSection` | same |
| Access | `Access` (tools) | panel Access | `AccessSection` (department) | same |
| Model (brain picker) | `Model` | panel Model | `ModelSection` | same |
| Permissions | merged into `Access` (tool ticks) | merged | `PermissionsSection` (tool ticks) | same |
| Voice & alerts | — | — | `VoiceAlertsSection` (**LAYOUT-ONLY**) | same |
| History (per bot) | `History` (threads) | panel threads | `HistorySection` | same |
| Usage | `Usage` | panel Usage | `UsageSection` | same |
| Custom /commands | — | — | `CommandsSection` | same |
| App settings / unpair | sidebar bottom (`Sidebar`) | Status screen, "This PC" card | Status tab | Status screen + ⌘, `MacSettingsView` |

The settings sections follow the order and names of the reference screens (`docs/reference/mausbot-settings/`): Identity,
Soul, Skills, Memory, Library, Routines, Access, Model, Permissions, Voice & alerts, History, Usage, plus Commands.
Layout and mechanics only; no MausBot text, art or code was used. The avatar palette is the Android client's own.

## 3. Where iOS/macOS follow Apple instead of Android/Windows

| # | Android / Windows | iOS / macOS | Why |
|---|---|---|---|
| 1 | Android: slide-out drawer holds inbox + tools | iPhone: bottom **tab bar** (Inbox · Team · History · Status) | Apple's primary navigation; drawers are not an iOS idiom |
| 2 | Android/Windows: bot settings are an in-place **accordion** | iPhone: Settings-style **inset list → push** per section. Mac: **inspector** with a section menu | Apple's list-detail and Inspector patterns; accordions with 13 long sections are poor on a phone |
| 3 | Android: unpair in the drawer; Windows: on the Status screen | iPhone: Status tab. Mac: Status screen **and** a **⌘,** `Settings` scene | Mac users look for connection settings under ⌘, |
| 4 | Windows: in-window "More" menu and Ctrl-key shortcuts | Mac: menu-bar `Go` menu with ⌘1–⌘4 and ⌥⌘I | Mac convention (Find itself is not laid out yet) |
| 5 | Windows: always-visible side panel | Mac: `.inspector`, toggled from toolbar / ⌥⌘I | Native, collapsible, remembers width |
| 6 | Android: "To review" pill in a bottom bar | iPhone: toolbar button → sheet; Mac: sidebar button → sheet | Bottom bar space belongs to the tab bar. Still **not a tab**: no live Approvals tab |
| 7 | Android: dark + light themes | Dark only (`preferredColorScheme(.dark)`) | Scaffold scope; light scheme is a follow-up |
| 8 | Android: back via system back / drawer | iPhone: `NavigationStack` back button and edge-swipe | Platform default |
| 9 | Enter sends on desktop | Return sends on Mac only; iPhone Return = newline, tap Send | Messages-style on iOS |
| 10 | Android: Material components | SwiftUI native controls (Toggle, Picker, confirmationDialog, `searchable`) | Platform look; TolkienAI colours applied on top |

## 4. What is real, what is layout-only

**Wired to the API shapes (needs a real service to test):** pairing, inbox, chat (chief via `/chat`, bots via tasks),
@-mention routing, inline + pinned approvals, To review, Approvals History, team map, Status, brain picker, per-bot
Identity / Soul / Model / Permissions / Access saves, Skills, Memory, Usage, History, Commands, Library, Routines.

**LAYOUT-ONLY (marked in code and in the UI with a gold "Layout only" banner):**
- **Private mode** — the contract has no field. The toggle flips `AppModel.privateMode` and a badge; nothing reaches the service.
- **Voice & alerts** — no contract. Switches persist locally (`@AppStorage`) and do nothing else.
- **Access: per-device/door access** — no contract; only the department is real.
- **Mascot builder: body shape** — preview only. Expressions, seasonal sets, image upload and AI generation are *not built*
  (no contract field, no artwork). Only `color` + `glyph` are saved.
- **Notifications tab (macOS ⌘,)** — banner only.

**Not laid out at all (gaps vs. Android/Windows):** "+ New" bot / task sheets, a bot's thread list (Windows `ThreadsView`,
Android `BotPage`) — a bot chat here shows all its tasks in one transcript and a new message starts a new thread — Find in
conversation, Copy/Download as Markdown, task thread continuation, the app icon art, light theme.

**No data is bundled.** No sample bots, skills, usage numbers or messages exist in the app code. Empty lists show an honest
empty state. The only literal names are inside `TolkienKitTests` as test inputs and say so.

## 5. Contract questions (unresolved — nothing here has been checked against the live service)

The brief fixes paths and verbs but not every request/response body. I did not read `/home/errin/tolkienai` (off limits),
so the following are **assumptions to reconcile on the first Mac day**:

1. **PUT vs PATCH for editing a bot.** The brief says `PUT /api/v1/bots/{id}`; `docs/API-CONTRACT.md` §6 and both shipped
   clients use `PATCH`. `APIClient.updateBot` uses PUT per the brief — if the service only accepts PATCH, change one verb.
2. **Reply field names for the new endpoints** (skills `enabled/source/description`, memory `text/topics`,
   files `name/size_bytes/modified`, changes `id/summary/added/removed/diff`, usage, history, commands, library, routines).
   Guessed in the same snake_case style; every reader tolerates missing fields, so a mismatch shows empty rows, not a crash.
3. **Request bodies:** `PUT …/skills/{name}` `{"enabled": bool}`, `PUT …/memory` `{"text": …}`, topics likewise,
   `POST /commands` `{name, description, prompt}`, `POST /routines` `{name, schedule, prompt}`.
4. **Undo path:** the brief says "`POST …/changes/{id}/undo`"; I used `…/memory/changes/{id}/undo`.
5. **`GET /bots/{id}`** is read as the existing `{bot, tasks, threads}`; the five sections the brief names (identity, soul,
   model, permissions, access) map onto the bot card's fields exactly as the Android panel does.
6. **`platform` at pairing** is sent as `ios` / `macos`; the contract lists only `android` / `windows`.
7. **Commands / library / routines are global** in the brief's contract (not under `/bots/{id}`), so those sections show
   the same list for every bot.
8. There is no endpoint to read a daily log's text or to delete one, so the logs list is read-only.

## 6. Needs a Mac with Xcode to finish

Do these in order; the first two are the verification.

1. **Build the package:** `cd TolkienKit && swift build` (macOS), then fix whatever the compiler finds — expect some.
   This code has never seen a compiler. Likeliest trouble spots: `@ViewBuilder` closure stored properties
   (`SectionBody`), the `@MainActor` closure captures in `BotSettingsModel.guarded`, `Binding<String?>` in `BrainPicker`,
   `List(selection:)` with the Mac sidebar rows, `UIDevice.current.name` in an `App` initializer.
2. **Run the logic tests:** `swift test` (or ⌘U). They mirror the Android unit tests.
3. `brew install xcodegen && xcodegen generate` → `TolkienAI.xcodeproj` from `project.yml`; open it, build both schemes.
4. **Signing:** Apple Developer account, team ID in both targets, bundle IDs (`ai.tolkien.client`, `ai.tolkien.client.mac`
   are placeholders — pick and register the real ones), provisioning profiles, macOS hardened runtime + notarization.
5. **App Store Connect:** app records, privacy "nutrition labels", export-compliance answers (HTTPS-only), screenshots,
   review notes. The app only talks to the owner's own tailnet — App Review will want a way to test it (demo mode or a
   reachable test service); decide that before submitting.
6. **App Transport Security / local networking:** `http://100.x.x.x` (allowed by `BaseURLGuard` for tailnet IPs) is blocked
   by ATS unless an exception is added to Info.plist; `https://*.ts.net` works as is. iOS also needs
   `NSLocalNetworkUsageDescription` if tailnet routes are treated as local network. Test with Tailscale on a real device.
7. **Push notifications (alerts when a bot needs a yes):** APNs key/cert, the Push Notifications capability and
   `aps-environment` entitlement, device-token registration, and a **service-side sender** that does not exist yet.
   Today the apps poll every 5 s (`pollWhileVisible`), which stops when the app is backgrounded.
8. **Keychain:** verify `KeychainTokenStore` on device and Mac (add Keychain Sharing only if iPhone↔Mac sharing is wanted;
   the current items are this-device-only on purpose). Add a Face ID/Touch ID gate if desired.
9. **App icon + accent colour asset catalog:** the mark is currently drawn in code (`BrandMark`). Produce the real icon
   set (all sizes, macOS squircle variants) and a launch screen.
10. **Replace `project.yml`-generated Info.plist stubs** if you move off XcodeGen; add display name, scene manifest,
    iPad multitasking orientations, and the macOS `LSMinimumSystemVersion`.
11. **Visual pass on real hardware:** Dynamic Type, VoiceOver (labels are in but unverified), landscape/iPad split,
    Mac window resizing, dark-mode contrast of `Tolkien.textDim` on `surface`, keyboard shortcuts, menu-bar behaviour.
12. **Resolve section 5** against the served contract, then finish the gaps in section 4 (New sheets, thread list, Find,
    Markdown export, light theme) and decide what private mode means to the service.
13. Optional: CI (`xcodebuild test` on a macOS runner) and a UI-test target; neither exists.

## 6a. Templates (added by the templates slice — client half)

Ready-made bots and team templates, in one page with three tabs. **Layout scaffold, same standing as everything above:
never compiled, never run.** Written against `docs/TEMPLATES-API-ASSUMED.md` (the service's contract section for
`/api/v1/templates` did not exist yet), so the first live run on the Mac also checks those shapes.

- `Models/TemplateModels.swift` — `TemplateCard`, `TemplateLoaded`, `ImportedTemplate`, `TemplateFile`, and `TemplateRules`
  (categories, search, the folder's files; the same rules as Android `Templates` and Windows `TemplateRules`).
- `API/APIClient.swift` — `templates`, `template`, `loadTemplate`, `importTemplates`, `exportTemplate` (the five endpoints).
- `State/TemplatesModel.swift` — the list, the template being confirmed, one status line. A 404 on the list says "not on
  this service yet" and shows nothing.
- `Views/TemplatesView.swift` — **Explore** (search, category chips, ready-made bot cards, team rows, a confirm sheet before
  Add/Load), **Import** (GitHub `owner/repo`, or a folder via `.fileImporter`), **Share** (`.fileExporter` of one bot or the team).
- Shells: iOS gets a **Templates** tab (`iOS/MainTabs.swift`, 5 tabs); macOS gets a **Templates** row under Tools
  (`MacNav.Selection.templates`) and goes to the team map after a load.
- Tests: `Tests/TolkienKitTests/TemplatesTests.swift` (mock data, never run).

Mac day: `swift build`, then `swift test`, then run the page against a service that has the templates API and check
Explore → Add → the bot shows in the Inbox without a manual refresh.

## 7. Where things are (quick index)

- Change the palette → `Theme/Theme.swift` (`Tolkien`).
- Add an API call → `API/APIClient.swift`, a model in `Models/`.
- Add a settings section → a case in `BotSettingsSection` (`State/BotSettingsModel.swift`), a view in `Views/Settings/`,
  and a line in `BotSettingsSectionView` (`SettingsCommon.swift`). Both platforms pick it up automatically.
- Change tab order / sidebar → `iOS/MainTabs.swift` / `macOS/MainView.swift`.
