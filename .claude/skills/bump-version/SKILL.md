---
name: bump-version
description: Bump the shared client version number across both apps and their docs.
disable-model-invocation: true
---

# Bump version

Windows and Android share ONE version number (docs/VERSIONING.md). Every
update to either app bumps it, even a small one. A fix is a patch bump
(0.5.9 → 0.5.10); a new feature is a minor bump (0.5.x → 0.6.0).

Run this skill instead of hand-editing the version in just one file — it is
easy to update the code but forget a doc, which is how `docs/VERSIONING.md`
drifted to 0.5.1 while the code and README moved on to 0.5.9.

## Steps

1. Read the current version from `windows/TolkienAI.Windows/TolkienAI.Windows.csproj`
   (the `<Version>` element) and `android/app/build.gradle.kts` (`versionName`).
   If they already disagree, stop and run `tools/check-versions.sh` first — fix
   that before bumping further.
2. Decide the new version number (ask the user if it is a patch or minor bump
   when it is not obvious from the change being shipped).
3. Update, in the same commit:
   - `windows/TolkienAI.Windows/TolkienAI.Windows.csproj` — the `<Version>` element.
   - `android/app/build.gradle.kts` — `versionName`, AND bump `versionCode` by
     exactly 1 (Android refuses an update with the same or a lower code).
   - `README.md` — the "Current version" line under "## Versioning".
   - `docs/VERSIONING.md` — the "Current version" line.
4. Run `bash tools/check-versions.sh` to confirm Windows and Android agree.
5. Commit all four files together with a message naming the new version.
