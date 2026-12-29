#!/usr/bin/env bash
# Merge checks (WORKFLOW "Lifecycle of a wave"): a wrapper of `python3 -I tools/test/check.py merge` (Roadmap 2 A4; 4 min, the main tests of what changed),
# run in the checkout this script lives in. The 20-30 line summary goes to <log>; exit 1 when a line fails.
# usage: bash tools/agents/merge-check.sh <log> [screenshot args...]
#   screenshot args (optional) = client arguments of one visual check, e.g. --demo --screenshot screenshots/m.png
#   --frames 120 --size 1280x720; its last lines are appended to <log>.
# env CHECK_ARGS = extra check.py arguments (e.g. "--base main --jobs 4").
[ -n "$1" ] || { echo "usage: bash tools/agents/merge-check.sh <log> [screenshot args...]"; exit 2; }
LOG="$(realpath -m "$1")"; shift  # absolute before the cd: a relative <log> is the caller's
cd "$(dirname "$0")/../.." || exit 1
# shellcheck disable=SC2086
python3 -I tools/test/check.py merge --summary-file "$LOG" $CHECK_ARGS
CODE=$?
if [ $# -gt 0 ]; then
  echo "== screenshot $(date +%T)" >> "$LOG"
  dotnet run --project src/Rts.Client -- "$@" 2>&1 | tail -2 >> "$LOG"
fi
exit $CODE
