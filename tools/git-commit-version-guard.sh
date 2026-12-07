#!/bin/bash
# PreToolUse hook for Bash: only runs the version check when the command is a git commit.
input=$(cat)
cmd=$(printf '%s' "$input" | grep -oP '"command"\s*:\s*"[^"]*' | sed 's/^"command"[^"]*"//' || true)
case "$cmd" in
  *"git commit"*) exec bash "$(dirname "$0")/check-versions.sh" ;;
  *) exit 0 ;;
esac
