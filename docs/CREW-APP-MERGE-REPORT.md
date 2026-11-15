# Crew app half → master — merge report

Date: November 14, 2026, ~18:07–18:20 PST. Repo `/home/errin/tolkienai-clients` on the server (hermes).
**Status: merged and verified. Every check the crew-app report documents passes on the merged master.**
*Dreamed by Tolkien · Coded by Muse & Claude.*

Local only: there is no remote, none was added, nothing was pushed. `/home/errin/tolkienai` was not touched
(not even read: the rig-based acceptance run, which imports the backend from there, was not re-run; see section 4).
The live tolkienai service was not called or restarted.

## 1. What merged

`slice-crew-app` (`22526f3`) into `master` (`896cc98`), as a two-parent merge commit:

```
*   f5e3f83 Merge slice-crew-app: team view in the Android and Windows apps
|\
| * 22526f3 Slice crew-app: team view in the Android and Windows apps — report, contract section 6
| * 5b1808e Slice crew-app: approvals settle on their final state; Windows notice bar and polish; UI self-test passes on the Dell; screenshots
| * 907113e Slice crew-app: Windows team view — inbox by group, threads, team map, bot panel, To review + New; headless UI self-test (in progress)
| * c150b9d Slice crew-app: Windows client core — crew API, team logic, session; unit + acceptance tests run on Linux (in progress)
| * 79b1b87 Slice crew-app: Android team view — team list home, sidebar, chat pane, team map, bot panel, To review + New (in progress)
| * 15b4fc9 Slice crew-app: scratch rig, Android crew API + team logic, acceptance at controller level (in progress)
|/
*   896cc98 Merge Slice C (Windows): WPF client — chief panel, header menu, find in conversation
```

The 6 commits change 72 files (+7861 / −748): the team view in both apps (team list, bot threads, chat, team map,
bot panel, task assignment, approvals), the scratch rig `tools/crew_rig.py` + `tools/run-acceptance.sh`, section 6 of
`docs/API-CONTRACT.md`, the crew-app report and its screenshots. Full detail is in `docs/CREW-APP-REPORT.md`.

## 2. Conflicts

**None, and none were possible.** master `896cc98` is the merge base: the branch was cut from it and master has not
moved since, so slice-crew-app is master plus 6 commits. Checked before merging:

- `git merge-tree --write-tree master slice-crew-app` → exit 0, tree `bbe5630`, which is slice-crew-app's own tree.
- Trial `git merge --no-ff --no-commit slice-crew-app` → "Automatic merge went well", 72 files staged, index tree `bbe5630`.

The merged master's tree is `bbe5630`, identical to slice-crew-app's tip. Nothing was dropped from either side, and no file
was hand-edited. A `--no-ff` merge was used so master keeps a merge commit marking where the slice came in, the same way
Slice C (Windows) was merged.

## 3. Tests on the merged tree

The suites were run on the uncommitted merge (index and worktree = `bbe5630`), and the merge was committed only after
all of them passed. Same commands as `docs/CREW-APP-REPORT.md` section 2e, same toolchain (`~/toolchain/jdk` 17.0.21,
`~/toolchain/android-sdk`, `~/toolchain/dotnet` 8.0.428). No `TOLKIENAI_RIG_*` / `TOLKIENAI_LIVE_*` variables were set,
so the opt-in tests skipped and nothing contacted any service.

| Check | Command | Result | Burn report said |
|---|---|---|---|
| Android unit tests | `cd android && JAVA_HOME=~/toolchain/jdk ./gradlew clean testDebugUnitTest assembleDebug` | **67 passed, 0 failed**, 5 skipped (opt-in) | 67 passed, 0 failed, 5 opt-in |
| Android debug build | (same run) | **BUILD SUCCESSFUL** in 1m 57s, `app-debug.apk` built | BUILD SUCCESSFUL |
| Windows solution build | `~/toolchain/dotnet/dotnet build windows/TolkienAI.Clients.sln` | **Build succeeded, 0 warnings, 0 errors** | 0 warnings, 0 errors |
| Windows client core | `~/toolchain/dotnet/dotnet run --project windows/TolkienAI.Client.Core.Tests` | **ALL PASS (72 checks)**, 0 FAIL | 72 checks, all passed |

Android breakdown from the JUnit XML: `ApiClientTest` 25, `BaseUrlGuardTest` 6, `ApiClientCrewTest` 16,
`CrewLogicTest` 20 (all pass); `CrewAcceptanceTest` 4 + `LiveServiceTest` 1 skipped (they need a rig or live service).

## 4. What was not re-run, and why

- **`tools/run-acceptance.sh`** (the 4 acceptance tests against the scratch rig). The rig imports the backend code from
  `/home/errin/tolkienai`, and this job says not to touch that repo, so I left it out. The job asked for the unit tests
  and the Windows checks, and those all pass. The merged tree is byte-identical to the branch tip, where the crew-app
  report recorded 4/4 acceptance in both apps. To run it yourself: `tools/run-acceptance.sh`.
- **The Windows UI self-test (`SelfTest --ui`, 50 checks) and the emulator run.** Those need the Dell and the emulator.
  The tree is unchanged from the one they ran on this morning.

## 5. Still unmerged

- **slice-c-android: nothing left to merge.** Its tip `ebc6edb` is already an ancestor of both master and
  slice-crew-app (`git merge-base --is-ancestor` true for both; `git log master..slice-c-android` is empty). It is
  master's first-parent history just below the Slice C (Windows) merge. The branch label `slice-c-android` still exists
  and can be deleted whenever you like (`git branch -d slice-c-android`, which is safe because it is fully merged). I left it.
- **slice-c-windows lives in the Dell clone** (`C:\Users\suckd\tolkienai-clients`), not in this repo. There is no such
  branch here, and nothing from it was looked at or merged.
- **`slice-crew-app`** is still there as a branch label. It is now fully merged, and I left it alone.

## 6. Things you should know

1. **The job ran twice at once.** The launcher started `claude -p … < merge-crew-app-prompt.md` two times, 4 s apart
   (PIDs 519136 = this run, 519199 = the copy). Both `tee` into `/home/errin/merge-crew-app.log` without `-a`, so that log
   has the two runs' output mixed or overwritten. Don't rely on it.
   - At 18:08:41 this run started the trial merge. At 18:08:44 the copy ran `git checkout master` (master was already
     checked out), and git deleted `MERGE_HEAD` / `MERGE_MODE` / `MERGE_MSG` as a side effect. The reflog shows it as
     `checkout: moving from master to master`. Nothing else changed.
   - The copy noticed, put the three files back (`MERGE_HEAD` = `22526f3…`, `MERGE_MODE` = `no-ff`, mtime 18:10:44),
     messaged this run and stood down without committing or running anything. Its account:
     `/home/errin/merge-crew-app-DUPLICATE-RUN.md`.
   - I did not take its word for it. Before committing I checked that HEAD was still `896cc98`, the index and worktree
     were still `bbe5630` with no diff, no tracked file had been modified since 18:08:41 (so the tests ran on the real
     merged tree), MERGE_HEAD and MERGE_MODE held the right values, and the copy's process had exited. The commit has
     both parents (`896cc98`, `22526f3`). Without the restore it would have been a single-parent commit.
   - Worth fixing in the launcher so a job can only start once.
2. **The old credit wording is still in the Android app.** `android/app/src/main/java/ai/tolkien/client/ui/PairingScreen.kt:55`
   reads `"Dreamed by Tolkien · Coded by Muse"`. It was like that on master before this merge, and slice-crew-app does not
   touch the file, so the merge neither caused nor fixed it. I did not change it: that would be an edit outside the merge
   and would change the tree I had just tested. It is a one-line fix whenever you want it. The Windows app
   (`MainWindow.xaml:102`) and the crew-app report already say "Muse & Claude". `docs/SLICE-C-ANDROID-REPORT.md:4` also has
   the old wording, but it is a dated report, so I left it.
3. **Untracked `slice-c-android-prompt.md`** (an old job prompt, Nov 13) is in the repo root. Untracked and untouched.
4. Build outputs (`android/**/build`, `windows/**/bin|obj`) were regenerated by the test runs. They are gitignored.
   The APK is at `android/app/build/outputs/apk/debug/app-debug.apk` (Android 0.3.0).

## 7. Repo state at the end

```
branch:   master = merge commit f5e3f83 (tree bbe5630, parents 896cc98 + 22526f3) + one commit adding this report
branches: master, slice-crew-app @ 22526f3, slice-c-android @ ebc6edb   (both fully merged)
remotes:  none
status:   clean apart from this report (committed separately) and the untracked slice-c-android-prompt.md
```
