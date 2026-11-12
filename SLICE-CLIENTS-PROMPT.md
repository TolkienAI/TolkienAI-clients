# Slice C — Clients: Android app integration + Windows app (first session)

## Why you are here
Errin ordered a new Fable agent onto the client apps while Slice B finishes. You are that agent. This is the FIRST session on the clients — scaffold and start, do not try to finish everything. The 5-hour window resets at 7:30 PM today, so you have roughly 20 minutes: front-load the report and the scaffold, commit early, and stop cleanly on the limit.

## The two clients
1. **Android app integration** (Phase 3 of BUILD-CHECKLIST.md): a MausBot-style Android client for TolkienAI. Pairing flow (one-time code → token in Android Keystore), three screens: chat, approvals inbox, status. It talks to TolkienAI's live API over the tailnet; the phone is later the relay for the watch door (Phase 4 — NOT this session).
2. **Windows app** (NEW direction from Errin, Nov 11, 2026 — it OVERRIDES the old PLAN.md line "no desktop app"): a Windows desktop client for TolkienAI — chat with and control TolkienAI from the Dell. Default stack, chosen for you: C# / .NET, a small native-feel Windows client talking to the SAME TolkienAI API as the Android app. If a stack choice genuinely blocks you, scaffold the project so it builds on the Dell (Windows) and say so in the report — do not burn the window fighting toolchains.

## Where this runs — SEPARATION IS THE WHOLE POINT
- **Your home is `/home/errin/tolkienai-clients/` — a SEPARATE directory and its own git repo.** Create it, `git init`, work there. Nothing you do goes in `/home/errin/tolkienai`.
- **DO NOT touch `/home/errin/tolkienai`** (the live repo) except to READ its API code so your clients speak the real API. Do not write there, do not commit there, do not restart `tolkienai.service`.
- **DO NOT touch the Slice B proving run**: it is live right now in `/home/errin/tolkienai/.build/` with a nested Fable session inside TolkienAI's builder jail. Do not kill it, do not read its staging files as a shortcut, do not launch anything into its directories. You are a parallel agent, not its supervisor.
- Your logs: `/home/errin/tolkienai-clients/logs/clients-run.json` and `.err` (this session's stdout/stderr).

## Your job, in order
1. **Report first.** Read the live TolkienAI API (in `/home/errin/tolkienai`, read-only): the HTTP API surface, pairing-token auth, approvals queue, chat/test-chat path, token counter. Write `docs/CLIENTS-REPORT.md` in YOUR repo NOW with the API contract as you found it, the two clients' planned shape, and everything below marked PENDING. Do this first so a limit stop still leaves a report.
2. **Shared API contract.** Define ONE client API contract both apps use: pairing (one-time code → token), chat (send/receive), approvals (list/approve/deny), status (service health, brains, token counters). Document it in `docs/API-CONTRACT.md`. No client invents its own endpoints.
3. **Android scaffold.** Kotlin Android project under `android/`: project structure + Gradle setup, pairing screen (one-time code entry → token into Android Keystore), chat screen skeleton, approvals inbox skeleton, status screen skeleton. It does not need to compile fully on this Linux box (no Android SDK here) — but the code must be real, structured, and ready to build where the SDK lives. Say exactly what is scaffold vs working in the report.
4. **Windows scaffold.** C# / .NET project under `windows/`: solution + project, same API client (same contract, same pairing flow, token stored in Windows Credential Manager / DPAPI), chat + approvals + status UI skeleton. Scaffold it to build on the Dell (Windows). Same rule: real code, honest report on what is scaffold vs working.
5. **Update the report** with what was actually built, per-client status, every dependency + its license, deviations and why, and the exact resume command for the next session.
6. **Commit** everything in YOUR repo with the message: `Slice C (1): clients scaffold — Android + Windows, shared API contract`
7. **STOP.** Do not start Slice 1, 3, 4, or 5. Do not touch the live agent.

## If the limit hits
Stop immediately. If the report exists, mark it INCOMPLETE with what is not yet done and commit it as-is (message: `Slice C (1): clients scaffold (incomplete — limit stop)`). Never leave the repo without a report.

## Standing rules (no exceptions)
- $0 budget: no paid APIs, no new subscriptions, no purchases.
- License discipline: MIT / BSD / Apache-2.0 only. Copyleft/unclear = stop on that dependency and flag it. All code you write is original — never copy code from MausBot, Hermes, or any other app. Reading the MIT Hermes Agent source to understand protocols is allowed.
- Secrets never pass through chat and never get committed. Never read `~/.tolkienai`, `~/.ssh`, `~/.gnupg`, or `~/.hermes` from this run. Never print a secret value. Pairing tokens in the clients live in Android Keystore / Windows Credential Manager — never in plain files, never in the repo.
- Tailnet-only: the clients talk to TolkienAI over the tailnet only. No port is ever exposed to the open internet.
- Verify with direct shell/file checks, never by trusting narration. If a check contradicts what you assumed, the check wins; say so in the report.
