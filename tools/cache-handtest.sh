#!/usr/bin/env bash
# The HAND route to a real cache pickup in Home. Sets up Home with every unit
# unlocked and its locations registered, waits for a human to collect the
# cache, and reports whether 'Home - Cache 1' was sent exactly once, logging
# both cache signals (mustCollect and objective 4's DONE/open state) so a
# disagreement is visible.
#
# tools/cache_autotest.sh is the unattended regression (CW4DevTools build:
# drives the game's own UnitBuildGhost; spawn: units are not adopted -
# proven: spawned-units-not-adopted (docs/proven-requirements.json)). This is
# the human cross-check that it measures the same thing. A pickup destroys the
# cache and InfoCache.Retrieved is not on that path -
# proven: cache-pickup-is-destroyunit (docs/proven-requirements.json).
#
# Usage: tools/cache-handtest.sh          (game must be CLOSED)
#        Then play, connect your network to the info cache, and read the result.
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

CMD="$AP_CMD"
DEADLINE=1800    # 30 minutes is far longer than the mission needs

send() { printf "%s\n" "$1" > "$CMD"; sleep 2; }

echo "[setup 1/5] game closed, randomizer un-parked, known config written (the debug channel needs CW4ApDebug installed)"
taskkill //IM CW4.exe //F >/dev/null 2>&1; sleep 2
rm -f "$CMD"
# The build target deploys here; if the mod was parked, bring it back.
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

echo "[setup 2/5] launching"
cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 &
sleep 16

echo "[setup 3/5] unlocking Home and every unit (no server: local fake items)"
send "item:Mission Unlock: Home"
# Every buildable, so the mission plays normally and the test is about the cache
# and nothing else. Build LIMITS are untouched - those are the game's defaults.
for u in Cannon Mortar Nullifier Miner Factory "Greenar Refinery" "Missile Launcher" \
         Sprayer Terp "ERN Portal" Sniper Porter Pylon "Bomber Pad" Runway Shield \
         "AC Bomber Pad" Chronat Microrift Platform "Rocket Pad" Airship Bertha Sweeper; do
  send "item:$u"
done

echo "[setup 4/5] registering Home's locations"
for loc in "Home - Cache 1" "Home - Totem 1" "Home - Totem 2" "Home - Nullify 1" \
           "Home - Mission Complete"; do
  send "loc:add $loc"
done

echo "[setup 5/5] booting story2 (Home)"
send "boot:story2"
for i in $(seq 1 30); do grep -q "LocationWatcher: mission 2" "$GAME_LOG" && break; sleep 2; done
send "ada:close"

echo "----------------------------------------------------------------"
echo "READY. Press play and collect the info cache in Home."
echo "Nothing else is needed - leave this running and it will report."
echo "----------------------------------------------------------------"

start=$SECONDS
last_counts=""
while :; do
  el=$((SECONDS - start))
  if grep -q "LOCATION CHECK: Home - Cache 1" "$GAME_LOG"; then
    send "counts:dump"; sleep 2
    last_counts=$(grep "COUNTS:" "$GAME_LOG" | tail -1)
    echo "[watch ${el}s] PASS: 'Home - Cache 1' was sent"
    echo "  $last_counts"
    n=$(grep -c "LOCATION CHECK: Home - Cache 1" "$GAME_LOG")
    if [ "$n" = 1 ]; then echo "  PASS  sent exactly once"
    else echo "  FAIL  sent $n times - the patch and the safety poll are double-sending"; fi
    break
  fi
  if [ "$el" -ge "$DEADLINE" ]; then
    send "counts:dump"; sleep 2
    echo "[watch ${el}s] TIMEOUT: no cache check in $((DEADLINE / 60)) minutes"
    echo "  $(grep "COUNTS:" "$GAME_LOG" | tail -1)"
    break
  fi
  # Both cache signals, every 30s: mustCollect/max is what LocationWatcher
  # counts, and objective 4's DONE/open is the game's own verdict. Its count is
  # unreliable and does not move on a pickup - proven:
  # farsite-collect-slot-reads-disabled (docs/proven-requirements.json). The two
  # should agree, and a disagreement is the interesting failure.
  send "counts:dump"; sleep 2
  c=$(grep "COUNTS:" "$GAME_LOG" | tail -1 | grep -o "mustCollect=[0-9]*/[0-9]*")
  o=$(grep "COUNTS:" "$GAME_LOG" | tail -1 | grep -o "4:[a-z]*/count=[0-9]*/[A-Za-z]*")
  echo "[watch ${el}s/${DEADLINE}s] waiting for a cache pickup in Home: $c objective$o"
  sleep 26
done

echo "Done. Log: $GAME_LOG"
