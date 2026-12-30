#!/usr/bin/env bash
# Take the straight-down map pictures of the Visual Tracker pack
# (docs/visual-tracker.md "Taking the pictures").
#
# Usage:
#   tools/map-shot.sh "story2 knucracker1"   # these missions, by specifier
#   tools/map-shot.sh all                    # every mission in visual-tracker/cells.json
#
# Needs CW4DevTools in the game's plugins folder, and Pillow. Refuses to start
# while the game is running.
#
# Output: .aptest/map-shots/<specifier>.png and .jpg. Check them with
# tools/check_map_shots.py before copying a .jpg to visual-tracker/images/.
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

CMD="$DEV_CMD"
OUTDIR="$REPO/.aptest/map-shots"
MISSIONS="${1:-}"
[ -n "$MISSIONS" ] || { echo "usage: $0 \"<specifier> ...\" | all" >&2; exit 1; }
if [ "$MISSIONS" = "all" ]; then
  MISSIONS="$(py -3.13 -c 'import json, sys; print(*json.load(open(sys.argv[1]))["missions"], end="")' \
    "$REPO/visual-tracker/cells.json")" || exit 1
fi

if tasklist //FI "IMAGENAME eq CW4.exe" | grep -q CW4.exe; then
  echo "FATAL: CW4.exe is already running - close it first" >&2
  exit 1
fi
[ -f "$PLUGINS/CW4DevTools/CW4DevTools.dll" ] \
  || { echo "FATAL: CW4DevTools is not installed (docs/developing.md)" >&2; exit 1; }

send() { printf '%s\n' "$1" > "$CMD"; sleep "${2:-3}"; }

# wait_for <pattern> <seconds>: the last matching line since mark(), or fail.
wait_for() {
  local i line
  for i in $(seq 1 "$2"); do
    line="$(since | grep -E "$1" | tail -1)"
    [ -n "$line" ] && { echo "$line"; return 0; }
    sleep 1
  done
  return 1
}

GAME_PID=""
cleanup() {
  trap - EXIT INT TERM
  # The Windows pid, read now: it is only final once the game itself runs.
  if [ -n "$GAME_PID" ] && [ -r "/proc/$GAME_PID/winpid" ]; then
    taskkill //F //PID "$(cat "/proc/$GAME_PID/winpid")" >/dev/null 2>&1
    sleep 3
  fi
  rm -f "$CMD"
  # Whatever is parked, so this also repairs a run that was killed before it
  # could restore.
  local d
  for d in CW4Archipelago CW4ApDebug; do
    [ -d "$PARKED/$d" ] && [ ! -d "$PLUGINS/$d" ] && mv "$PARKED/$d" "$PLUGINS/$d" \
      && echo "  ($d restored)"
  done
}
trap cleanup EXIT
trap 'exit 1' INT TERM
for d in CW4Archipelago CW4ApDebug; do
  if [ -d "$PLUGINS/$d" ]; then
    mkdir -p "$PARKED"; rm -rf "$PARKED/$d"
    mv "$PLUGINS/$d" "$PARKED/$d" || exit 1
  fi
done

mkdir -p "$OUTDIR"
rm -f "$GAME_LOG" "$CMD"
cd "$GAME_DIR" || exit 1
./CW4.exe >/dev/null 2>&1 &
GAME_PID=$!
cd "$REPO" || exit 1
for i in $(seq 1 120); do
  grep -q "Dev Tools loaded" "$GAME_LOG" 2>/dev/null && break
  sleep 2
done
grep -q "Dev Tools loaded" "$GAME_LOG" || { echo "FATAL: the game or CW4DevTools did not start" >&2; exit 1; }
sleep 20   # the plugin loads before the main menu can boot a mission
echo "  ready"

bad=0
total=$(echo $MISSIONS | wc -w)
n=0
for m in $MISSIONS; do
  n=$((n+1))
  tag="  [$n/$total $m]"
  png="$OUTDIR/$m.png"
  rm -f "$png" "$OUTDIR/$m.jpg"
  mark
  case "$m" in
    story*) send "boot:$m" 5 ;;
    *)      send "span:boot $m" 5 ;;
  esac
  # Loaded when the game reports this mission twice with the same counts.
  last=""; live=0
  for i in $(seq 1 20); do
    mark
    send "obj:dump" 2
    now="$(since | grep -oE "DEVOBJ mission=$m totems=.* infocaches=[0-9]+" | tail -1)"
    [ -n "$now" ] && [ "$now" = "$last" ] && { live=1; break; }
    last="$now"
  done
  if [ "$live" != "1" ]; then echo "$tag NOT BOOTED"; bad=$((bad+1)); continue; fi
  send "ada:close" 2
  # Never sim:run: the picture shows the mission as it starts.
  send "sim:pause" 2
  mark
  # Windows path - Unity's file calls will not resolve a git-bash one.
  send "map:shot $(cygpath -m "$png")" 2
  line="$(wait_for "DEVMAP shot|DEVCMD map:shot" 30)"
  if ! echo "$line" | grep -q "DEVMAP shot [0-9x]* cells mission=$m " || [ ! -s "$png" ]; then
    echo "$tag NO PICTURE: ${line:-no answer from map:shot}"; bad=$((bad+1)); continue
  fi
  py -3.13 -c 'import sys; from PIL import Image; Image.open(sys.argv[1]).convert("RGB").save(sys.argv[2], quality=85)' \
    "$(cygpath -m "$png")" "$(cygpath -m "$OUTDIR/$m.jpg")" \
    || { echo "$tag NO JPG"; bad=$((bad+1)); continue; }
  echo "$tag $(echo "$line" | grep -oE 'DEVMAP shot [0-9x]+ cells')"
done

echo "Done: $((total-bad)) of $total pictures in $OUTDIR"
[ "$bad" = "0" ]
