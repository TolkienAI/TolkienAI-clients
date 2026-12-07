#!/bin/bash
# PreToolUse hook for Bash: only runs the version check when the command is a git commit.
input=$(cat)
cmd=$(printf '%s' "$input" | python3 -c 'import json,sys; print(json.load(sys.stdin).get("tool_input", {}).get("command", ""))' 2>/dev/null)
case "$cmd" in
  *"git commit"*) exec bash "$(dirname "$0")/check-versions.sh" ;;
  *) exit 0 ;;
esac
