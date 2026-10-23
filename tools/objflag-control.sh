#!/usr/bin/env bash
# Control for MissionObjectiveData.required: dumps it on campaign missions whose
# required slots are known (locations.REQUIRED_OBJECTIVES: story2, story6,
# story20) beside two SPAN maps. If `required` means "required to win", the
# known slots read True and the rest False.
#
# Result: proven: objective-required-flag-matches-campaign
# (docs/proven-requirements.json), written up in docs/design/span-survey.md
# "Almost nothing is a required objective".
#
# Usage: tools/objflag-control.sh          (game must be CLOSED)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

CMD="$DEV_CMD"
OUT="$REPO/.aptest/objflag-control.txt"

send() { printf '%s\n' "$1" > "$CMD"; sleep "${2:-3}"; }

RANDOMIZER_DIRS="CW4Archipelago CW4ApDebug"
RESTORE=0
restore() {
  [ "$RESTORE" = "1" ] || return 0
  mkdir -p "$PLUGINS"
  for d in $RANDOMIZER_DIRS; do
    [ -d "$PARKED/$d" ] && mv "$PARKED/$d" "$PLUGINS/$d" 2>/dev/null
  done
  echo "  (randomizer restored)"
}
trap restore EXIT
for d in $RANDOMIZER_DIRS; do
  if [ -d "$PLUGINS/$d" ]; then
    mkdir -p "$PARKED"; rm -rf "$PARKED/$d"
    mv "$PLUGINS/$d" "$PARKED/$d" && RESTORE=1
  fi
done

taskkill //F //IM CW4.exe >/dev/null 2>&1; sleep 3
mkdir -p "$(dirname "$OUT")"
rm -f "$GAME_LOG" "$CMD" "$OUT"
( cd "$GAME_DIR" && ./CW4.exe >/dev/null 2>&1 & )
for i in $(seq 1 120); do
  grep -q "Dev Tools loaded" "$GAME_LOG" 2>/dev/null && break
  sleep 2
done
echo "  ready"

probe() { # probe <bootcmd> <label>
  mark
  send "$1" 10
  for i in $(seq 1 12); do
    send "obj:dump" 3
    since | grep -q "DEVOBJ mission=" && break
    sleep 2
  done
  send "ada:close" 2
  send "obj:dump" 3
  {
    echo "===== $2"
    since | grep -E "DEVOBJ" | tail -8
  } >> "$OUT"
  echo "  $2"
  since | grep -E "DEVOBJSLOT" | tail -6 | sed 's/.*DEVOBJSLOT/    slot/'
}

# Farsite, where the required set is already known from play.
probe "boot:story2"  "story2 (expect required slots 0,1,4)"
probe "boot:story6"  "story6 (expect required slot 2)"
probe "boot:story20" "story20 (expect required slots 0,1,2,5)"

# SPAN, for the same reading side by side.
probe "span:boot knucracker1"  "knucracker1 Forgotten Fortress"
probe "span:boot knucracker19" "knucracker19 Chanson (the one with required=True)"

taskkill //F //IM CW4.exe >/dev/null 2>&1
echo ""
echo "  wrote $OUT"
