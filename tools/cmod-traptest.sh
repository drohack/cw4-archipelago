#!/usr/bin/env bash
# Verify that trap effects recognise CMOD units as the player's.
#
# Airship, Bertha and Sweeper are CMOD units - CW4's custom-unit system - whose
# GetDataName() is a GUID, not a name (docs/research-findings.md "Airship,
# bertha and sweeper are CMOD units"). GameUtil.IsPlayerUnit's CMOD branch
# (playerMenuUnitName) is what lets Spore Strike, Unit Stun and Ammo Drain act
# on them. Proving it needs real built units, so a human builds them.
#
# The control is the point. The MAP's own CMOD units have GUID data names too,
# but no playerMenuUnitName, so they must read as NOT yours. A rule that
# accepted anything GUID-shaped would pass the positive test and fail this one.
#
# This script only sets up (unlocks, boot, cheats); building, the cheat-off and
# firing the traps are by hand. Expected from `trap:status` once built:
#   P:CModUnitManager/<guid>   x3   your airship, bertha, sweeper
#   -:CModUnitManager/<guid>   xN   the map's own custom units
#   P:Tower/tower, P:Cannon/cannon  ordinary units, as a sanity check
#
# Usage: tools/cmod-traptest.sh      (game must be CLOSED)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

CMD="$AP_CMD"
DEV="$DEV_CMD"
# A send given an ack pattern waits for the mod's log acknowledgement: the debug
# channel polls every 30 frames, and during a mission load that outlasts any
# fixed sleep, so the next write would overwrite a command before it was read.
# Without a pattern it sleeps 3s.
wait_for() {  # wait_for <grep pattern> <seconds>
  local pat="$1" secs="${2:-20}" i
  for i in $(seq 1 "$secs"); do
    grep -q "$pat" "$GAME_LOG" && return 0
    sleep 1
  done
  return 1
}
send() {  # send <command> [ack pattern]
  printf "%s\n" "$1" > "$CMD"
  if [ -n "${2:-}" ]; then
    wait_for "$2" 25 || echo "  WARNING: no ack for '$1' (looked for '$2')"
  else
    sleep 3
  fi
}
dev() { printf "%s\n" "$1" > "$DEV"; sleep 3; }

echo "[setup 1/4] game closed, randomizer un-parked, known config written (needs CW4ApDebug and CW4DevTools installed)"
taskkill //IM CW4.exe //F >/dev/null 2>&1; sleep 2
rm -f "$CMD" "$DEV"
if [ -d "$GAME_DIR/BepInEx/plugins-disabled/CW4Archipelago" ] \
   && [ ! -d "$GAME_DIR/BepInEx/plugins/CW4Archipelago" ]; then
  mv "$GAME_DIR/BepInEx/plugins-disabled/CW4Archipelago" "$GAME_DIR/BepInEx/plugins/CW4Archipelago"
fi
mkdir -p "$GAME_DIR/BepInEx/config"
cat > "$GAME_DIR/BepInEx/config/com.droha.cw4archipelago.cfg" <<CFGEOF
[Connection]
Host = localhost
Port = 38281
Slot = DrohaCW4
Password =
AutoConnect = false

[Missions]
ShowSpan = false

[Debug]
DebugCommands = true
CFGEOF

echo "[setup 2/4] launching"
cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 &
# Wait for the menu rather than guessing. Sending before the mod ticks means the
# writes are simply lost.
wait_for "SCENE: 'Galaxy'" 90 || { echo "FATAL: game never reached the menu"; exit 1; }
sleep 3

echo "[setup 3/4] granting the three CMOD units plus a cannon as a control"
send "item:Mission Unlock: Founders" "DEBUG fake item: Mission Unlock: Founders"
for u in Airship Bertha Sweeper Cannon Pylon; do
  send "item:$u" "DEBUG fake item: $u"
done
send "units" "DEBUG UNITS:"
allowed=$(grep "DEBUG UNITS:" "$GAME_LOG" | tail -1 | sed 's/.*DEBUG UNITS: //')
echo "  $allowed"
case "$allowed" in
  *airship*bertha*sweeper*) ;;
  *) echo "  FATAL: the three CMOD units are not in the allowed set"; exit 1 ;;
esac

echo "[setup 4/4] booting Founders, instant build ON so this is quick"
send "boot:story19" "LocationWatcher: mission 19"
send "ada:close"
# Instant build and free resources so building three units takes seconds. This
# script leaves infinite resources ON; turn it off by hand (set:infiniteresources=off
# on the dev channel) before firing traps - it tops ammo up every frame, which
# would undo Ammo Drain as fast as it lands.
dev "set:instantbuild=on" 2
dev "set:infiniteresources=on" 2
dev "sim:run 1" 2

echo "----------------------------------------------------------------"
echo "READY. Press play if it is paused, then build one of each:"
echo ""
echo "   AIRSHIP   - the AIR tab"
echo "   BERTHA    - the SPECIAL tab"
echo "   SWEEPER   - the SPECIAL tab"
echo "   a CANNON  - the WEAPON tab (the control: an ordinary named unit)"
echo ""
echo "Instant build and free resources are on, so they place immediately."
echo "Once they are down: read trap:status on the debug channel against the"
echo "expected lines in this script's header, then turn free resources OFF"
echo "(set:infiniteresources=off on the dev channel - it refills ammo every"
echo "frame and would undo Ammo Drain) and fire the traps on the debug channel."
echo "----------------------------------------------------------------"
echo "Log: $GAME_LOG"
