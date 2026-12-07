---
name: verify-clients
description: Run the real client test suites and the service acceptance tests before calling a change done.
---

# Verify clients

Use this before reporting any client change as finished, or before handing a
branch off for a gate. It runs the actual suites, not a type check.

## Steps

1. **Windows client core** — the test runner has no framework; every test
   class is called by hand from `windows/TolkienAI.Client.Core.Tests/Program.cs`.
   If you added a new test class/file, open that `Program.cs` and add a call
   for it near the others — a class that exists but is never called from
   `Program.cs` silently never runs. Then:
   ```
   ~/toolchain/dotnet/dotnet run --project windows/TolkienAI.Client.Core.Tests
   ```
   `ALL PASS (N checks)` on stdout means a clean run; anything else prints
   `FAIL  <name>` with the expected/actual values.

2. **Android** — from the `android/` directory:
   ```
   JAVA_HOME=$HOME/toolchain/jdk ./gradlew testDebugUnitTest
   ```
   Read `app/build/reports/tests/testDebugUnitTest/index.html` for the pass
   count; failing classes have their own report under
   `app/build/reports/tests/testDebugUnitTest/classes/`.

3. **Acceptance** — both clients against a real (scratch, throwaway) service:
   ```
   tools/run-acceptance.sh          # both apps
   tools/run-acceptance.sh android  # just the JVM app
   tools/run-acceptance.sh windows  # just the Windows client core
   ```
   This starts `tools/crew_rig.py` on loopback ports, runs the suite, and
   tears it down — no live service or tokens touched.

4. Report the exact pass/fail counts from steps 1–3, not a summary like
   "tests pass" — paste the `ALL PASS (N checks)` line and the Android
   index.html counters (tests/failures/skipped) in your report.
