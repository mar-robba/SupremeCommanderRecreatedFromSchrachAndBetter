#!/bin/bash
# AiConfig sweep over one named matrix of `Rts.Bench aimatrix` (see docs/AI_TUNING.md "Tools").
#   bash tools/ai-lab/sweep.sh <matrix> <tagprefix> "-" "Field=value,Field=value" ...
#   DIFF=Hard bash tools/ai-lab/sweep.sh hvn H7 - "ArtilleryShare=0.6"
# cfg "-" = no override (the baseline). Without DIFF the cfg goes to every AI (AI_CFG); with DIFF=<Difficulty> only to
# that difficulty (AI_CFG_<Difficulty>). Prints the summary lines finished / wins / lopsided per cfg; the game logs
# stay in <worktree>/.claude/ai-lab/runs/<prefix>_<cfg>/ (for stats.py / cmp.py).
# Env: BIN (default: this worktree's Release build; copy it + data/ elsewhere if you keep building), MIN (cap override).
ROOT=$(git -C "$(dirname "$0")" rev-parse --show-toplevel); cd "$ROOT" || exit 2
M=$1; P=$2; shift 2
BIN=${BIN:-tools/Rts.Bench/bin/Release/net10.0/Rts.Bench}
for c in "$@"; do
  tag="${P}_$(echo "$c" | tr -c 'A-Za-z0-9.\n' '_')"; cc=$c; [ "$cc" = "-" ] && cc=""
  [ ${#tag} -gt 100 ] && tag="${P}_$(echo -n "$c" | md5sum | cut -c1-10)" && echo "$tag = $c"   # long cfgs: hashed dir name
  extra=(); [ -n "$MIN" ] && extra=(--minutes "$MIN")
  if [ -n "$DIFF" ]; then
    out=$(env "AI_CFG_$DIFF=$cc" "$BIN" aimatrix "$M" --log ".claude/ai-lab/runs/$tag" "${extra[@]}")
  else
    out=$(AI_CFG="$cc" "$BIN" aimatrix "$M" --log ".claude/ai-lab/runs/$tag" "${extra[@]}")
  fi
  echo "$tag: $(echo "$out" | grep -E "^(finished|wins|lopsided)" | paste -sd'|')"
done
