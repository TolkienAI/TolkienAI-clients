# Slice C — Android (resume) report

Date: November 13, 2026. Branch `slice-c-android` (from `70a37c1`). Android only; `windows/` and the live repo untouched.
*Dreamed by Tolkien · Coded by Muse.*

## 1. What was built

- **Toolchain** (user-local, no sudo, all free): Temurin JDK 17, Gradle 8.10.2, Android SDK cmdline-tools, platform 35,
  build-tools 35.0.0, emulator + `android-34 default x86_64` image. Licences accepted. Lives in `~/toolchain/`, not in the repo.
  Gradle wrapper generated and committed (`android/gradlew`, `gradle/wrapper/`).
- **First build:** the untouched scaffold compiled on the first try, zero errors; every pinned version resolved. All
  later fixes were found by running the app, not by the compiler (see section 5).
- **Reconciled to the served contract** (`/home/errin/tolkienai/docs/API-CONTRACT.md`, v0.4.0, section 8's nine points):
  1 `name` in the pair reply · 2 `decided_by` as `node:<id>` · 3 `model`/`status`/`tool` fields on chat ·
  4 `409`/`429` on chat shown with the server's words · 5 abliterated-brain handshake (`needs_confirmation` / `warning`,
  confirm dialog, resend with JSON `confirm_warning: true`) · 6 `build_merge` approvals: the `merge` note is shown, `409` handled ·
  7 `/api/v1/me` and chat **history** (loaded on start; a `404` just means an empty chat) · 8 `internal_error`, non-JSON error bodies
  tolerated · 9 status always sends the token. Also: a `401` on a normal call means "unpaired" and returns the app to the pairing screen.
- **Core is now pure JVM:** `org.json` replaced by kotlinx-serialization's JSON tree (see section 3) so the API client runs and is tested off-device.
- **Look:** Material 3 theme from the web face's own palette (dark: `#15171a` / `#1e2126` / sage `#6fb39f`; light variant too, follows the system).
  Adaptive launcher icon + monochrome (themed) layer, drawn as vector drawables (ring, T, gold spark). Everything else is Compose
  `Canvas`: brand mark, animated pairing hero, three empty-state illustrations, constellation header. Nav icons are hand-written vector drawables.
  No downloaded assets, no icon library. Screenshots: `docs/screenshots/`.
- **Behaviour:** Chat (history, typing indicator, "waiting on your yes" shortcut, tools/tokens footer, suggestion chips);
  Approvals (exact action in full, why-asked, effects, the brain's claim labelled *unverified*, live 10-minute countdown, Deny / Approve once,
  tab badge, polled every 5 s while the app is on screen); Status (version, brains with verbatim state/detail/owner_action, doors,
  guard rails, token counters); unpair from the menu (calls `DELETE /api/v1/pair`, then wipes local state and Keystore key).

## 2. Acceptance tests

| # | Test | Result |
|---|---|---|
| 1 | `./gradlew assembleDebug` succeeds, produces a debug APK | **PASS**. `BUILD SUCCESSFUL`; `android/app/build/outputs/apk/debug/app-debug.apk`, 9.1 MB, `ai.tolkien.client` v0.2.0 |
| 2 | Unit tests | **PASS**, 32/32 (26 `ApiClientTest`, 6 `BaseUrlGuardTest`); the 33rd (`LiveServiceTest`) is opt-in and skips without a code |
| 3a | Pairing against the live service | **PASS**, twice: JVM test and the real app on the emulator (UI typing, `POST /api/v1/pair`). A wrong code also showed the server's message correctly. Never printed. |
| 3b | Status shows real data | **PASS**. App screen: v0.4.0, gemini + chatgpt `ready`, STRICT, doors, 63.5k tokens (`docs/screenshots/status.png`) |
| 3c | Chat round-trip returns a brain answer | **PASS**. In-app reply from `gemini` (`docs/screenshots/chat.png`); JVM test too (`pong`, 958 tokens) |
| 3d | An approval request appears in the app | **PASS**. `a-76c44aa8` showed on the Approvals tab with a badge (`approval-request.png`); tapping Deny was recorded by the server as `approval_decided … denied … by node:n-28d05117` (audit #123). JVM test also approved `echo tolkienai-android-test` and the turn returned its output. |
| 3e | Unpair from the app | **PASS**. `tolkienai nodes` afterwards lists only the owner's pre-existing `dell browser`. |

Live JVM test output (code and token never printed):

```
LIVE health: 0.4.0
LIVE pair OK: node=n-5fa5ffcb capabilities=[chat, approvals, status]
LIVE me: n-5fa5ffcb android
LIVE status: v0.4.0 default=gemini brains=gemini:ready, chatgpt:ready policy=STRICT paired=2
LIVE chat: brain=gemini status=complete tokens=958 text='pong'
LIVE history: 2 messages
LIVE approval appeared: a-b46ab8e5 kind=command action='echo tolkienai-android-test' door=app
LIVE approval decided: approved by node:n-5fa5ffcb
LIVE chat after approval: tools=[ok] text='tolkienai-android-test'
LIVE unpaired the test node
```

Run it yourself: `TOLKIENAI_LIVE_URL=http://127.0.0.1:8787 TOLKIENAI_LIVE_CODE=<code from tolkienai pair> ./gradlew testDebugUnitTest`.

**Not tested:** the tailnet URL `https://example-server.tailnet.ts.net:8443` (the emulator reaches the service through `adb reverse` to loopback, not the tailnet; the same URL answers `/api/health` from this box, and the HTTPS + `.ts.net` code path is covered only by the guard's unit tests); a physical phone; release build / signing; the abliterated-brain dialog against a real server (unit-tested against a fake only); light theme on a device beyond the pairing screen.

## 3. Dependencies added and licences

Licences below were read from the resolved POMs in the Gradle cache, not from memory.

| Dependency | Scope | Licence |
|---|---|---|
| AGP 8.7.2, Kotlin 2.0.21 + Compose compiler plugin | build | Apache-2.0 (unchanged) |
| Compose BOM 2024.10.01 (`ui` 1.7.5, `material3` 1.3.1), `activity-compose` 1.9.3, `lifecycle-viewmodel-compose` 2.8.7, `kotlinx-coroutines-android` 1.9.0 | app | Apache-2.0 (unchanged) |
| **`kotlinx-serialization-json` 1.7.3** (+ `-core`) | app, **new** | Apache-2.0 |
| **`org.testng:testng` 7.10.2** | test only, **new** | Apache-2.0 |
| ↳ `com.beust:jcommander` 1.82 | test only | Apache-2.0 |
| ↳ `org.slf4j:slf4j-api` 1.7.36 | test only | MIT (its own POM has no licence; the parent POM `slf4j-parent` declares MIT) |
| ↳ `org.webjars:jquery` 3.7.1 | test only | MIT |
| **`kotlin-test` / `kotlin-test-testng` 2.0.21** | test only, **new** | Apache-2.0 |
| Gradle wrapper jar (committed) | build | Apache-2.0 |

Deliberately **not** used: JUnit 4/5 (EPL), and `org.json:json` (the "JSON License", used for Android-side JSON in JVM tests; non-OSI and carries a "good, not evil" clause). Dev tools on this box (JDK 17 Temurin: GPLv2+Classpath Exception; Android SDK/emulator: Google SDK terms) are build tools, not shipped or linked into the app. Nothing copyleft, unclear or unlicensed was added. All code is original.

## 4. Deviations from the contract, and why

1. **Debug builds accept loopback** (`http://127.0.0.1:8787`), so the emulator can reach the server via `adb reverse`. `BuildConfig.ALLOW_LOOPBACK` is `false` in release, where only `https://*.ts.net` or `100.64.0.0/10` pass (as the clients' contract required). The debug build also pre-fills that address in the pairing screen.
2. **Address must be a bare origin** (no path/query/user-info); looks like `https://evil.com/.ts.net` or `user@` tricks are refused. Stricter than the contract, not looser.
3. **Chat session id** is `android-<node_id>` (valid under the served rule: letters, digits, `.-_`, ≤ 64).
4. **Cleartext traffic** is still enabled in the manifest (report §6.4); `BaseUrlGuard` is the restriction. Set `usesCleartextTraffic="false"` if you will only ever use the `https://…ts.net` name.
5. Device name sent at pairing is `<manufacturer> <model>`; on the emulator that appears as `unknown Android SDK built for x86_64`. On a phone it will read e.g. `Google Pixel 9`.
6. No streaming, no push (as in the contract); approvals are polled while the app is on screen, so a pending approval does not notify you when the app is closed.

## 5. Bugs found by running it (all fixed)

Title text drawn black on charcoal (no root Surface); keyboard autocorrect appended a letter to the pairing code (autocorrect now off on both fields); the first design used JUnit (EPL) and `com.sun.net.httpserver` isn't on the Android test classpath, so the fake server is plain `ServerSocket`.

## 6. What you need to do next

- **Install on a phone:** copy `android/app/build/outputs/apk/debug/app-debug.apk` over, allow unknown sources, open it, enter `https://example-server.tailnet.ts.net:8443` and a code from `tolkienai pair --name "Pixel"` (the phone needs Tailscale on). This is the one real-device check I could not do.
- Decide whether you want a notification when an approval arrives while the app is closed. That needs a foreground service or push, which this slice does not add.
- If you want a signed release APK, you need to create a signing key (not generated here; keystores are git-ignored).
- The emulator, AVD and SDK are in `~/toolchain/` (~6 GB); delete it if you don't want it. I stopped the emulator. `~/toolchain/dl/` holds the downloaded archives.
- Pre-existing and unchanged: your `dell browser` node. The test nodes I paired are unpaired. A few unused one-time codes I minted during UI retries expire on their own within ten minutes.
