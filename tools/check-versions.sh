#!/bin/bash
cd "$(dirname "$0")/.." || exit 2
w=$(grep -oP '<Version>\K[^<]+' windows/TolkienAI.Windows/TolkienAI.Windows.csproj)
a=$(grep -oP 'versionName = "\K[^"]+' android/app/build.gradle.kts)
[ -n "$w" ] && [ "$w" = "$a" ] || { echo "Version mismatch: windows=$w android=$a" >&2; exit 2; }
