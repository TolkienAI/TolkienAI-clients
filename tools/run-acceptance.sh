#!/bin/bash
# Runs the crew acceptance tests against a scratch TolkienAI service (tools/crew_rig.py):
# the real backend code with a stand-in brain, in a throwaway home, on loopback ports.
# The live service is never touched and no tokens are spent.
# TOLKIENAI_REPO=<path> runs the rig on another copy of the service code (e.g. a branch checked out elsewhere).
# The Android settings tests (SettingsAcceptanceTest) skip themselves on a service without bot settings.
#
#   tools/run-acceptance.sh android      the Android app's code (JVM)        needs ~/toolchain (JDK, Android SDK)
#   tools/run-acceptance.sh windows      the Windows app's client core       needs ~/toolchain/dotnet
#   tools/run-acceptance.sh              both
set -u
cd "$(dirname "$0")/.." || exit 1
ROOT=$PWD
PORT=${RIG_PORT:-28797}
CONTROL=${RIG_CONTROL:-28798}
WHAT=${1:-both}
fail=0

start_rig() {
    python3 "$ROOT/tools/crew_rig.py" --port "$PORT" --control "$CONTROL" > /tmp/crew-rig-acceptance.log 2>&1 &
    RIG_PID=$!
    for _ in $(seq 1 50); do
        grep -q '"rig": "ready"' /tmp/crew-rig-acceptance.log 2>/dev/null && return 0
        sleep 0.2
    done
    echo "the rig did not start:"; cat /tmp/crew-rig-acceptance.log; return 1
}
stop_rig() { curl -s "http://127.0.0.1:$CONTROL/stop" > /dev/null 2>&1; wait "$RIG_PID" 2>/dev/null; }

export TOLKIENAI_RIG_URL="http://127.0.0.1:$PORT" TOLKIENAI_RIG_CONTROL="http://127.0.0.1:$CONTROL"

if [ "$WHAT" = android ] || [ "$WHAT" = both ]; then
    start_rig || exit 1
    echo "### Android (JVM): the app's ApiClient + CrewController against $(head -1 /tmp/crew-rig-acceptance.log)"
    (cd android && JAVA_HOME=${JAVA_HOME:-$HOME/toolchain/jdk} ./gradlew --console=plain testDebugUnitTest --rerun \
        --tests 'ai.tolkien.client.crew.CrewAcceptanceTest' --tests 'ai.tolkien.client.settings.SettingsAcceptanceTest' \
        > /tmp/crew-acceptance-android.log 2>&1)
    [ $? = 0 ] || fail=1
    grep -E "ACCEPT|(Crew|Settings)AcceptanceTest.* (PASSED|FAILED|SKIPPED)|AssertionError|BUILD (SUCCESSFUL|FAILED)" /tmp/crew-acceptance-android.log \
        | sed 's/^ACCEPT  //; s/^    ACCEPT  //'
    stop_rig
fi

if [ "$WHAT" = windows ] || [ "$WHAT" = both ]; then
    start_rig || exit 1
    echo "### Windows client core (.NET): ApiClient + CrewSession against $(head -1 /tmp/crew-rig-acceptance.log)"
    DOTNET=${DOTNET:-$HOME/toolchain/dotnet/dotnet}
    DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 "$DOTNET" run --project windows/TolkienAI.Client.Core.Tests -- --acceptance || fail=1
    stop_rig
fi
exit $fail
