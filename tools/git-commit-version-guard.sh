#!/bin/bash
# PreToolUse hook for Bash: only runs the version check when the command is a git commit.
input=$(cat)

parse_cmd() {
  printf '%s' "$input" | "$@" -c 'import json,sys; print(json.load(sys.stdin).get("tool_input", {}).get("command", ""))' 2>/dev/null
}

cmd=""
parsed=0
for spec in "python3" "python" "py -3"; do
  read -r -a parts <<< "$spec"
  if command -v "${parts[0]}" >/dev/null 2>&1; then
    if cmd=$(parse_cmd "${parts[@]}"); then
      parsed=1
      break
    fi
  fi
done

if [ "$parsed" -ne 1 ]; then
  echo "git-commit-version-guard: no usable JSON parser (tried python3, python, py -3); failing closed" >&2
  exit 2
fi

case "$cmd" in
  *"git commit"*) exec bash "$(dirname "$0")/check-versions.sh" ;;
  *) exit 0 ;;
esac
