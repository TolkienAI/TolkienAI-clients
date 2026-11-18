# Templates slice — client half: report

Branch **`slice-templates`** (from master `e2a9087`), local only, nothing pushed. Worktree:
`/home/errin/tolkienai-clients/.claude/worktrees/slice-templates`. The service repo was not touched; no starter
template files were created; the credit line was not touched.

## What was built

One Templates page per client, three tabs — **Explore / Import / Share**.

| | Explore | Add / Load | Import | Share |
|---|---|---|---|---|
| **Android** | ready-made bots + team templates, category chips, search | confirm dialog (reads the full template first, lists members/playbooks) | GitHub `owner/repo`, or a folder (system folder picker → `.json/.yaml/.yml` files) | export one bot or the whole team to a file (system save dialog) |
| **Windows (WPF)** | same | inline confirm card | GitHub, or a folder (`OpenFolderDialog`) | `SaveFileDialog` |
| **iOS/macOS** | same (layout) | confirm sheet | `.fileImporter` | `.fileExporter` |

- **After a load**, the team list is re-read straight away, so the new bot(s) are in the inbox/sidebar immediately.
  Android also goes back to the team list and shows a notice; Windows stays on the page with a note (the sidebar is
  already updated); macOS selects the team map; iOS stays on the tab (the Inbox tab refreshes).
- **Older service** (no templates endpoint): each client says so and shows nothing — no placeholder content.
- **Design**: TolkienAI's own (existing theme: #15171a / #1e2126, sage #6fb39f); sage tab pills; reused the apps' own icons.
- **Where**: Android `ui/TemplatesScreen.kt`, `templates/Templates.kt`, `api/TemplatesApi.kt` (+ drawer entry, `Screen.Templates`);
  Windows `Client.Core/Templates.cs`, `MainWindow.Templates.cs`, `TemplateRows.cs` + XAML (`TemplatesView`, `NavTemplates`, `TabPill` style);
  Apple `Models/TemplateModels.swift`, `State/TemplatesModel.swift`, `Views/TemplatesView.swift`, iOS tab, macOS sidebar row, `LAYOUT.md` §6a.
- `docs/TEMPLATES-API-ASSUMED.md` — the exact JSON shapes the clients assume (see "Decisions").

## Build / test results

| Check | Result |
|---|---|
| Android `compileDebugKotlin` / `assembleDebug` | **pass** (toolchain was present: `~/toolchain` JDK + SDK; `JAVA_HOME=~/toolchain/jdk ANDROID_HOME=~/toolchain/android-sdk ./gradlew --offline …`) |
| Android unit tests (`testDebugUnitTest`) | **pass** — 122 run, 9 skipped. The 9 skipped are the pre-existing live-service acceptance tests (need the rig); 13 new templates tests (rules, filtering, API shapes, review-then-confirm creates nothing until confirmed, older-service honesty, refusals keep the service's words) |
| Windows Client.Core tests (`dotnet run` in `TolkienAI.Client.Core.Tests`, .NET from `~/toolchain/dotnet`, Linux) | **ALL PASS (159 checks)**, of which the templates group is new |
| Windows WPF app | **not built** (Windows-only, as instructed). XAML files checked for XML well-formedness only |
| iOS/macOS | **not compiled** (no Swift toolchain). Tests written, never run |

Mock data: only in the unit tests (`TemplatesTests.kt`, `TemplatesTests.cs`, `TemplatesTests.swift`), marked MOCK, never
in app sources. No fake templates ship; the page shows only what the service returns.

## Needs the service API to verify live (pending)

None of this has run against a real service — the API did not exist. When the service half lands:
1. Compare the real JSON to `docs/TEMPLATES-API-ASSUMED.md`; adjust only `TemplatesApi.kt` / `Templates.cs` / `TemplateModels.swift` (+ `APIClient.swift`).
2. Explore lists both kinds; categories and search behave; Add/Load shows the confirm, then the bot(s) appear in the inbox without a manual refresh ("first bot ever" included).
3. Import by GitHub repo and by folder; the imported template shows under Explore marked "imported".
4. Share: the file saved from a bot and from the team can be imported again (round trip).
5. The older-service message when the endpoints are absent.
Android's live acceptance rig (`tools/crew_rig.py` + emulator) can then get a templates test; none was added since the rig's service has no templates.

## Needs the Dell (Windows desktop build) — pending

- `dotnet build` of `windows/TolkienAI.Windows` — **XAML and `MainWindow.Templates.cs` have never been compiled**. Most likely
  trouble spots, if any: the `TemplatesView` XAML block (DataTemplates binding `TemplateRow`/`ShareRow`), the `TabPill` style in `App.xaml`,
  `Microsoft.Win32.OpenFolderDialog` (needs .NET 8, which the project targets).
- Run the app: open Templates in the sidebar; check layout at normal and narrow widths; chips, cards wrap, confirm card, Import/Share dialogs.
- The Windows SelfTest (`TolkienAI.Windows.SelfTest`) was not extended.

## Needs a Mac — pending
`swift build`, `swift test`, and a look at the page; see `ios-macos/LAYOUT.md` §6a.

## Decisions I made myself

1. **The wire shapes.** The spec names five endpoints but no JSON. I defined the shapes (kind/name/blurb/category/counts/`try`/notes/avatar/connectors/source; `members` + `playbooks` list on the full read; load answers `bots` or `created`; import takes `repo` or `files[{path,text}]`) in `docs/TEMPLATES-API-ASSUMED.md`. Readers are tolerant, so the service can differ and add fields. **Please give this doc to the service half or reconcile it.**
2. **Sharing something *built here*.** The spec's `GET /templates/{id}/export` takes a template id, but Share exports a bot or team that isn't a template yet. I ask `GET /templates/{bot id}/export?from=bot` and `GET /templates/team/export?from=team`. **This `?from=` convention is mine — it needs the service half's agreement** (or a different endpoint).
3. **Confirm step** shows the full template (a second read, `GET /templates/{id}`); if that read fails the list card alone is confirmed.
4. **Import from a folder** sends the files' text to the service (top level + one level down, ≤40 files, ≤256 KB each) — nothing is parsed on the client. Imported templates are only loaded on the owner's explicit Add/Load.
5. **Android entry point**: a "Templates" row in the drawer's Tools list (next to Library/Routines), not a bottom-bar item. iOS got a 5th tab; macOS a Tools row.
6. **Windows stays on the Templates page after a load** (with a note) rather than navigating away, because the chat-bound notice bar is hidden outside chat views.
7. **Categories** are built from whatever the list holds; the spec's six are shown first, in order, when present, others after.
8. **Branch name**: the worktree tool created `worktree-slice-templates`; I renamed it to `slice-templates` as asked.
9. `android/local.properties` (gitignored) was copied into the worktree to build; nothing else outside the worktree was changed (the main checkout was not modified).
