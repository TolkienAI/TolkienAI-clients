# Versioning — one number, both apps

Rule (Errin, Nov 23 2026): the Windows desktop app and the Android app share ONE
version number. Every update bumps it. No more two builds with the same number,
and no more Windows on one number while Android is on another.

- Current version: **0.5.11** (both apps).
- Windows: `windows/TolkienAI.Windows/TolkienAI.Windows.csproj` — the `<Version>` element.
- Android: `android/app/build.gradle.kts` — `versionName`. Bump `versionCode` by 1
  with every `versionName` bump (Android refuses an update with the same or a
  lower code).
- Bump BOTH files in the same commit, every time either app ships a new build —
  even a small one. A fix is a patch bump (0.5.1 → 0.5.2); a new feature is a
  minor bump (0.5.x → 0.6.0).
- The service (the `tolkienai` repo) versions separately; this rule covers the
  two client apps.
