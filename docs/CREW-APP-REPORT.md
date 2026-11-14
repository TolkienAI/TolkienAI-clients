# Slice crew-app — team view report

**Status: INCOMPLETE — work in progress on branch `slice-crew-app`.** This file is updated as the build goes;
if you are reading this line, the job has not finished.

Done so far:
- `tools/crew_rig.py`: a scratch TolkienAI 0.5.0 service (the real backend code, stand-in brain, throwaway home).
- Android: crew API calls, the team-view logic and controller, unit tests, and the four spec acceptance
  scenarios passing at controller level against the rig (`tools/run-acceptance.sh android`).

- Android screens built (team list home, sidebar, chat pane, team map, bottom bar, bot panel, sheets); debug APK builds;
  the four acceptance flows were also driven by UI taps in the real app on the emulator (`docs/screenshots/crew-android/`).

Not done yet: the whole Windows half, the contract doc, this report.

One thing to know now: my first rig start used port 18787, which belongs to the `/tmp/tolkienai-slice1` scratch
service I was told not to touch. Two stray requests reached it (a pairing POST with an empty code, and an
unauthenticated `GET /api/v1/bots`) before I noticed. Nothing was paired or changed.
