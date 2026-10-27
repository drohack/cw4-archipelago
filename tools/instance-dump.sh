#!/bin/bash
# Dump every counted-objective INSTANCE with its map cell, for the missions given
# as $1 (MapCells.cs needs all 20 - see tools/gen_mapcells.py), to
# .aptest/instance-dump.txt. The default list is the instance-keyed missions
# minus Founders (identified by hand -
# proven: founders-starting-island-totems-are-1-and-5), plus Wallis. That dump is
# the input tools/gen_mapcells.py turns into src/CW4Archipelago.Core/MapCells.cs,
# and the evidence for which instance rules.OBJECTIVE_INSTANCE_EXTRA and
# WAIVES_INSTANCE name. Also checks the sorted cells are stable across two
# boots.
#
# Offline: `item:` fake-receives unlocks, which is all MissionGate needs, so no
# server. The config and slot cache are snapshotted and restored.
#
# Missions that matter, and why:
#   story1  Farsite   WAIVES_INSTANCE (1,"Collect",1) - which cache is free
#   story11 Shattered per-instance totems - which totem needs the mover
#   story12 Archon    (12,"Collect") instance 1 is the far cache
#   story17 Sequence  per-instance nullify + a per-cache Terp split
#   story18 Wallis    nullify - no instance-keyed rule in rules.py
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game
CMD="$AP_CMD"
CFG="$AP_CFG"
OUT="$REPO/.aptest/instance-dump.txt"

# mission id | title (the unlock item is "Mission Unlock: <title>"). Newline
# separated and read with `read`, NOT a whitespace-split list: many titles
# contain spaces ("Not My Mars", "Tower of Darkness"), which a word-split list
# would break.
MISSION_LIST="${1:-}"
if [ -z "$MISSION_LIST" ]; then
  MISSION_LIST="story1|Farsite
story11|Shattered
story12|Archon
story17|Sequence
story18|Wallis"
fi

PASS=0; FAIL=0
verdict() { if [ "$1" = 0 ]; then PASS=$((PASS+1)); echo "  PASS  $2";
            else FAIL=$((FAIL+1)); echo "  FAIL  $2"; fi; }
send() { printf "%s\n" "$1" > "$CMD"; sleep 2; }
wait_since() { local pat="$1" n="${2:-20}" i; for i in $(seq 1 "$n"); do
                 since | grep -q "$pat" && return 0; sleep 1; done; return 1; }

STORE_DIR="$HOME/Documents/My Games/creeperworld4/archipelago"
CFG_BAK=""; STORE_BAK=""
save_env() {
  if [ -f "$CFG" ]; then CFG_BAK="$(mktemp)"; cp "$CFG" "$CFG_BAK"; fi
  if [ -d "$STORE_DIR/slots" ] || [ -f "$STORE_DIR/last-session.json" ]; then
    STORE_BAK="$(mktemp -d)"
    [ -d "$STORE_DIR/slots" ] && cp -r "$STORE_DIR/slots" "$STORE_BAK/slots"
    [ -f "$STORE_DIR/last-session.json" ] && cp "$STORE_DIR/last-session.json" "$STORE_BAK/"
  fi
}
restore_env() {
  taskkill //IM CW4.exe //F >/dev/null 2>&1
  if [ -n "$CFG_BAK" ] && [ -f "$CFG_BAK" ]; then cp "$CFG_BAK" "$CFG"; rm -f "$CFG_BAK"; fi
  rm -rf "$STORE_DIR/slots"; rm -f "$STORE_DIR/last-session.json"
  if [ -n "$STORE_BAK" ] && [ -d "$STORE_BAK" ]; then
    [ -d "$STORE_BAK/slots" ] && cp -r "$STORE_BAK/slots" "$STORE_DIR/slots"
    [ -f "$STORE_BAK/last-session.json" ] && cp "$STORE_BAK/last-session.json" "$STORE_DIR/"
    rm -rf "$STORE_BAK"
  fi
  echo "  (config and slot cache restored)"
}
save_env
trap restore_env EXIT

echo "instance-dump: offline, no server"
taskkill //IM CW4.exe //F >/dev/null 2>&1
rm -rf "$STORE_DIR/slots" 2>/dev/null
cat > "$CFG" <<CFGEOF
[Connection]
Host = localhost
Port = 38281
Slot =
Password =
AutoConnect = false

[Missions]
ShowSpan = false

[Debug]
DebugCommands = true
CFGEOF
mkdir -p "$(dirname "$OUT")"; : > "$OUT"
sleep 2

rm -f "$CMD"; cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 &
sleep 14; MARK=0
wait_since "ModCore initialized" 40; verdict $? "the mod loaded (control)"

dump_one() {   # $1 = storyN, $2 = Title, $3 = label for the output file
  local spec="$1" title="$2" label="$3"
  echo "-- $spec ($title) --"
  mark
  send "item:Mission Unlock: $title"
  send "boot:$spec"
  if since | grep -q "boot BLOCKED"; then
    verdict 1 "$spec booted (gate blocked it even with the unlock)"
    return 1
  fi
  if ! wait_since "New GameSpace" 60; then
    verdict 1 "$spec booted"
    return 1
  fi
  send "ada:close"; sleep 3
  mark
  send "inst:dump"; sleep 3
  local got
  got=$(since | grep -E "INST (DUMP|NULLIFY|TOTEM|CACHE|INFOCACHE)")
  if [ -z "$got" ]; then
    verdict 1 "$spec dumped its instances"
    return 1
  fi
  verdict 0 "$spec dumped its instances"
  { echo "===== $label $spec ($title)"; echo "$got" | sed 's/^\[[^]]*\] *//'; echo; } >> "$OUT"
  # The cells have to be real. (-1,-1) is the "could not read it" marker in the
  # dump, so a run full of them means the member lookup was wrong and every
  # index derived from it would be garbage.
  local bad
  bad=$(echo "$got" | grep -c "cell=(-1,-1)")
  [ "${bad:-0}" -eq 0 ]; verdict $? "$spec cells all read ($bad unreadable)"
  return 0
}

while IFS='|' read -r spec title; do
  # Strip CR: a CRLF list leaves a CR on the last field, which would land in
  # this script's block headers and make a blank CRLF line read as a mission
  # (spec "\r" is not empty).
  spec=$(printf "%s" "$spec" | tr -d "\r")
  title=$(printf "%s" "$title" | tr -d "\r")
  [ -z "$spec" ] && continue
  dump_one "$spec" "$title" "first"
done <<MLEOF
$MISSION_LIST
MLEOF

# Determinism control. The sets are HashSets, so raw iteration order proves
# nothing - but the SORTED cell list must be identical on a second boot, or no
# index derived from it can be stable and the whole approach is unusable.
echo "-- determinism: boot Shattered again and compare sorted cells --"
dump_one story11 Shattered "second" >/dev/null 2>&1
A=$(awk '/^===== first story11/,/^$/' "$OUT" | grep -oE "cell=\([0-9-]+,[0-9-]+\)" | sort)
B=$(awk '/^===== second story11/,/^$/' "$OUT" | grep -oE "cell=\([0-9-]+,[0-9-]+\)" | sort)
# Assert the premise separately, so a missing story11 dump reads as a harness
# failure, not a determinism failure.
if [ -z "$A" ] || [ -z "$B" ]; then
  verdict 1 "HARNESS PREMISE: both story11 dumps present, so there is something to compare"
  echo "        (run with no mission-list argument, or include story11 in it)"
elif [ "$A" = "$B" ]; then
  verdict 0 "the sorted cell list is identical across two boots"
else
  verdict 1 "the sorted cell list is identical across two boots"
  echo "        first:  $(echo "$A" | tr '\n' ' ')"
  echo "        second: $(echo "$B" | tr '\n' ' ')"
fi

# Cache identity. A collected cache leaves GameSpace.mustCollect and the unit is
# destroyed (proven: cache-pickup-is-destroyunit, docs/proven-requirements.json),
# so the remaining set cannot name what was taken - and Farsite's free-cache
# waiver and Sequence's Terp split are keyed to a SPECIFIC cache. This checks
# that live state keeps no trace of a collected cache, and the surviving cache
# against MapCells.cs.
echo "-- cache identity: does a COLLECTED cache stay identifiable? --"
mark
send "item:Mission Unlock: Farsite"
send "boot:story1"
if wait_since "New GameSpace" 60; then
  send "ada:close"; sleep 3
  mark; send "inst:dump"; sleep 3
  BEFORE_MC=$(since | grep -oE "INST CACHE: [0-9]+ still" | grep -oE "[0-9]+" | head -1)
  BEFORE_IC=$(since | grep -oE "INST INFOCACHE: [0-9]+ InfoCache" | grep -oE "[0-9]+" | head -1)
  mark; send "cache:destroy"; sleep 4
  since | grep -q "cache:destroy: one cache destroyed"; verdict $? "a cache was collected (control)"
  mark; send "inst:dump"; sleep 3
  AFTER_MC=$(since | grep -oE "INST CACHE: [0-9]+ still" | grep -oE "[0-9]+" | head -1)
  AFTER_IC=$(since | grep -oE "INST INFOCACHE: [0-9]+ InfoCache" | grep -oE "[0-9]+" | head -1)
  RETR=$(since | grep -c "INST INFOCACHE .*retrieved=True")
  { echo "===== cache identity (Farsite)";
    echo "mustCollect  $BEFORE_MC -> $AFTER_MC";
    echo "InfoCache    $BEFORE_IC -> $AFTER_IC (retrieved=True: ${RETR:-0})";
    since | grep -E "INST (CACHE|INFOCACHE)" | sed 's/^\[[^]]*\] *//'; echo; } >> "$OUT"
  echo "        mustCollect $BEFORE_MC -> $AFTER_MC; InfoCache $BEFORE_IC -> $AFTER_IC; retrieved=True x${RETR:-0}"
  # The premise: collecting must actually have moved mustCollect, or nothing
  # below is measuring what it claims to.
  [ "${AFTER_MC:-9}" -lt "${BEFORE_MC:-0}" ]; verdict $? "collecting removed it from mustCollect (premise)"
  # Collecting destroys the unit (proven: cache-pickup-is-destroyunit,
  # docs/proven-requirements.json), which is why cache identity comes from
  # MapCells.cs (generated by tools/gen_mapcells.py), with counting as the
  # fallback when the table does not fit (LocationWatcher.SendCaches). Asserted
  # here, so a game update that changes it fails this run: the InfoCache count
  # must have dropped and no cache may read retrieved=True. An unread count
  # fails too, since it shows nothing either way.
  if [ -z "${BEFORE_IC:-}" ] || [ -z "${AFTER_IC:-}" ]; then
    verdict 1 "the collected cache left no trace in live state (InfoCache count not read)"
  elif [ "$AFTER_IC" -lt "$BEFORE_IC" ] && [ "${RETR:-0}" = 0 ]; then
    verdict 0 "the collected cache left no trace in live state (InfoCache $BEFORE_IC -> $AFTER_IC)"
  else
    verdict 1 "the collected cache left no trace in live state (InfoCache $BEFORE_IC -> $AFTER_IC, retrieved=True x${RETR:-0})"
    echo "        This contradicts proven: cache-pickup-is-destroyunit"
    echo "        (docs/proven-requirements.json): re-check it, and whether"
    echo "        MapCells is still needed. tools/instance-identity.sh is the"
    echo "        end-to-end check that the right instance is sent."
  fi
  # What CAN be asserted: the remaining cache's cell is one the known table
  # lists. If that ever fails, the table is stale and the mod will (correctly)
  # fall back rather than mislabel - but somebody needs to regenerate it.
  LEFTCELL=$(since | grep -oE "INST CACHE raw=[0-9]+ cell=\([0-9]+,[0-9]+\)" | grep -oE "[0-9]+,[0-9]+" | head -1)
  if [ -n "$LEFTCELL" ]; then
    grep -q "\"$LEFTCELL\"" "$(cd "$(dirname "$0")/.." && pwd)/src/CW4Archipelago.Core/MapCells.cs"
    verdict $? "the surviving cache's cell ($LEFTCELL) is in the known table"
  else
    verdict 1 "the surviving cache's cell is in the known table (no cell read)"
  fi
else
  verdict 1 "a cache was collected (control)"
  verdict 1 "collecting removed it from mustCollect (premise)"
  verdict 1 "the surviving cache's cell is in the known table (Farsite did not load)"
fi

echo "---"
echo "instance-dump: $PASS passed, $FAIL failed"
echo "dump written to $OUT"
