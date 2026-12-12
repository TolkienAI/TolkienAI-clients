# TolkienAI Clients

The client apps for the TolkienAI service. Three clients, one service:

- **Windows desktop** — WPF, .NET (`windows/`).
- **Android** — Kotlin, Gradle (`android/`).
- **iOS / macOS** — Swift (`ios-macos/`).

The clients hold no model backends. The brains run server-side; the clients talk to the
service over HTTP. The interface between clients and service is
`docs/API-CONTRACT.md`.

## Pairing

A client pairs with a one-time code from the server:

- Server: `tolkienai pair --name "<device>"` prints a code (10 minutes, one device).
- The client sends the code once; the service stores only a hash of the device token.
- Server: `tolkienai nodes` lists paired devices; `tolkienai unpair <id>` removes one.
  An unpaired device's token stops working at once.

## Versioning

Windows and Android share one version number, bumped on every update. Android
`versionCode` goes up by 1 with every bump.

- Current version: **0.5.11**, Android `versionCode` **15**.
- Windows: `windows/TolkienAI.Windows/TolkienAI.Windows.csproj` — the `<Version>` element.
- Android: `android/app/build.gradle.kts` — `versionName` / `versionCode`.
- The service versions separately; this rule covers the two client apps.

## What each client does

- **Windows desktop:** chat with the chief, the token counter, approval buttons, the
  audit log, and the Dispatch tab — live job queues and one-click Deploy of a Kindred
  Circle. Avatars offered: Murmur, Robot, Hollow, Facet.
- **Android:** the same chat, approvals, and token counter on the phone. 0.5.9 plays
  only the splash video on launch.
- **iOS / macOS:** the same service API surface, Swift client (`TolkienKit`).

## Building the Windows desktop app

No signed installer is published yet — build from source:

1. Install the **.NET 8 SDK** (not just the runtime) and, on Windows, the
   **.NET desktop development** workload (needed for WPF).
2. From `windows/`, run:
   ```
   dotnet build TolkienAI.Clients.sln -c Release
   ```
3. Run the built app: `windows/TolkienAI.Windows/bin/Release/net8.0-windows/TolkienAI.exe`.
4. Pair it with your server as described under Pairing above.

## Layout

    windows/                .NET solution (TolkienAI.Clients.sln)
      TolkienAI.Windows/    the desktop app (WPF)
      TolkienAI.Client.Core/  shared client logic
      TolkienAI.Client.Core.Tests/  unit tests
      TolkienAI.Windows.SelfTest/   self-test harness
    android/                Gradle project (Kotlin)
      app/                  the Android app
    ios-macos/              Swift clients
      iOS/  macOS/  TolkienKit/  project.yml
    docs/                   API contract, versioning, slice reports
    tools/                  client tooling
