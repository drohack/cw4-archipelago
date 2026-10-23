#!/bin/bash
# Integration battery against a local AP server: connect, live items, unit gate,
# location checks, tracker colours, mission gating - asserted from
# LogOutput.log. CW4ApDebug must be installed (installing it is what enables the
# debug channel; the DebugCommands key written below is inert).
#
# Usage: tools/apbattery.sh [multidata]   (default: newest
#        .aptest/server/*.archipelago; game must be CLOSED)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

# --- pick our own port, and never kill anyone else's server -------------------
# Own port range (registry in tools/lib.sh); kill only what this run started.
AP_PORT="$(find_free_port 38301 38380)"
if [ -z "$AP_PORT" ]; then echo "[apbattery] ABORT: no free port in 38301-38380"; exit 1; fi
CMD="$AP_CMD"
SLOT="DrohaCW4"
MULTIDATA="${1:-$(ls -t "$REPO"/.aptest/server/*.archipelago 2>/dev/null | head -1)}"
SRV_LOG="${TEMP:-/tmp}/cw4-apserver.log"
SRV_IN="${TEMP:-/tmp}/cw4-apserver.in"

PASS=0; FAIL=0
verdict() { if [ "$1" = 0 ]; then PASS=$((PASS+1)); echo "[apbattery] PASS: $2"; else FAIL=$((FAIL+1)); echo "[apbattery] FAIL: $2"; fi; }
send() { printf "%s\n" "$1" > "$CMD"; sleep 2; }
srv() { printf "%s\n" "$1" >> "$SRV_IN"; sleep 3; }
wait_since() { for i in $(seq 1 "$2"); do since | grep -q "$1" && return 0; sleep 2; done; return 1; }

if [ -z "$MULTIDATA" ] || [ ! -f "$MULTIDATA" ]; then echo "[apbattery] FATAL: no multidata"; exit 1; fi
echo "[apbattery] multidata: $MULTIDATA"

# Kill only this run's server, on this run's port.
kill_servers() { [ -n "${SRV_PID:-}" ] && kill "$SRV_PID" 2>/dev/null
                 for pid in $(netstat -ano 2>/dev/null | grep "LISTENING" \
                   | grep ":$AP_PORT " | awk '{print $NF}' | sort -u); do
                   taskkill //PID "$pid" //F >/dev/null 2>&1; done; }

# Hermetic setup: no leftover game/server, no stale slot cache, own config.
echo "[apbattery] step 0: clean slate (kill game/servers, clear cache, write config)"
taskkill //IM CW4.exe //F >/dev/null 2>&1
kill_servers
rm -rf "$(cygpath -u "$USERPROFILE" 2>/dev/null || echo "$HOME")/Documents/My Games/creeperworld4/archipelago/slots" 2>/dev/null
mkdir -p "$GAME_DIR/BepInEx/config"
cat > "$GAME_DIR/BepInEx/config/com.droha.cw4archipelago.cfg" <<CFGEOF
[Connection]
Host = localhost
Port = $AP_PORT
Slot = $SLOT
Password =
AutoConnect = true

[Missions]
ShowSpan = false

[Debug]
DebugCommands = true
CFGEOF
sleep 2

echo "[apbattery] step 1/10: starting local AP server on :$AP_PORT"
rm -f "$SRV_IN"; : > "$SRV_IN"
tail -n +1 -f "$SRV_IN" | ( cd "$AP" && SKIP_REQUIREMENTS_UPDATE=1 python MultiServer.py "$MULTIDATA" --port "$AP_PORT" --disable_save > "$SRV_LOG" 2>&1 ) &
SRV_PIPE=$!
# Poll: MultiServer validates the whole multidata before hosting, so startup
# time varies.
for i in $(seq 1 25); do grep -q "Hosting game at" "$SRV_LOG" 2>/dev/null && break; sleep 1; done
grep -q "Hosting game at" "$SRV_LOG"; verdict $? "server up"

echo "[apbattery] step 2/10: launching game (autoconnect)"
rm -f "$CMD"
cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 &
sleep 12
MARK=0   # BepInEx truncates LogOutput.log on launch; index from its start
wait_since "ModCore initialized" 30; verdict $? "plugin loaded"
wait_since "SCENE: 'Galaxy'" 40 || echo "[apbattery] WARN: menu slow"
wait_since "MENU: AP panel created" 20; verdict $? "AP panel built"
wait_since "AP CONNECTED slot='$SLOT'" 40; verdict $? "auto-connected"

echo "[apbattery] step 3/10: server grants Cannon + Home and Farsite unlocks"
mark
srv "/send $SLOT Cannon"
wait_since "AP ITEM RECEIVED: Cannon" 20; verdict $? "received Cannon"
srv "/send $SLOT Mission Unlock: Home"
wait_since "AP ITEM RECEIVED: Mission Unlock: Home" 20; verdict $? "received Home unlock"
# Starters are random per seed, so grant Farsite (used by steps 4, 6 and 7)
# rather than assume it.
srv "/send $SLOT Mission Unlock: Farsite"
wait_since "AP ITEM RECEIVED: Mission Unlock: Farsite" 20; verdict $? "received Farsite unlock"

echo "[apbattery] step 4/10: tracker colors at story select"
mark
send "story:open"; sleep 6
send "tracker:dump"; sleep 3
since | grep "TRACKER:" | sed 's/^.*TRACKER:/[apbattery]   TRACKER:/'
since | grep -q "TRACKER: story1 'Farsite' status=InLogic"; verdict $? "story1 in logic (green)"
# story2 has a Nullify objective needing Nullifier (not held), other objectives
# doable with Cannon -> Partial, which the map draws green. Correct nuanced tracker behavior.
since | grep -q "TRACKER: story2 'Home' status=Partial"; verdict $? "story2 partial (drawn green; Nullify needs Nullifier)"
since | grep -q "TRACKER: story3 .* status=Locked"; verdict $? "story3 locked (red)"

# A check made by someone else (admin /send_location, !collect, another client
# on the slot) must repaint the map without a reconnect. This step checks that
# the check arrives and the planet is re-evaluated, not the repaint itself.
# Needs a real server.
# Runs while the map is open: tracker:dump enumerates SpanNetworkPlanet objects,
# which do not exist inside a mission, and story:open cannot leave one.
echo "[apbattery] step 4b/10: a check made SERVER-side reaches the client"
mark
# Assumes Not My Mars is still locked, so its checks are untouched (the same
# premise as the "story3 locked" verdict above). That holds only on seeds that
# did not draw it as a starter: story3 is in apworld/cw4/roster.py
# STARTER_ELIGIBLE.
srv "/send_location $SLOT Not My Mars - Cache 1"
if wait_since "AP SERVER CHECKED: Not My Mars - Cache 1" 25; then
  verdict 0 "the server-side check reached the client"
  # tracker:dump re-evaluates every planet on demand; this proves the planet is
  # still enumerated after the server-side check, not that its status changed
  # (the grep does not read the status).
  mark
  send "tracker:dump"; sleep 3
  since | grep -q "TRACKER: story3 'Not My Mars'"; verdict $? "the tracker re-evaluated the planet"
else
  verdict 1 "the server-side check reached the client"
  verdict 1 "the tracker re-evaluated the planet"
  since | grep -E "AP SERVER CHECKED|Locations" | tail -3 | sed 's/^/        /'
fi

echo "[apbattery] step 5/10: mission gating blocks a locked mission"
mark
send "boot:story3"; sleep 2
since | grep -q "DEBUG boot BLOCKED: 'story3'"; verdict $? "locked mission boot blocked"

echo "[apbattery] step 6/10: boot story1 and check the unit gate"
mark
send "boot:story1"
if ! wait_since "New GameSpace" 45; then echo "[apbattery] ERROR: story1 did not load - the run continues, so the in-mission results below are not meaningful"; fi
wait_since "REVEAL OK" 40; verdict $? "unit pane revealed"
send "ada:close"; sleep 1
send "units"; sleep 2
since | grep "DEBUG UNITS" | sed 's/^.*DEBUG UNITS/[apbattery]   UNITS/'
since | grep -q "allowed=\[.*cannon.*\]"; verdict $? "cannon in allowed set"

echo "[apbattery] step 7/10: complete story1 objective -> location check"
mark
send "objective:5"; sleep 3
since | grep -q "LOCATION CHECK: Farsite - Custom"; verdict $? "objective check triggered"
sleep 2
grep -q "Farsite - Custom" "$SRV_LOG"; verdict $? "server recorded the check"

echo "[apbattery] step 8/10: live item mid-mission (Mortar) rebuilds pane"
mark
srv "/send $SLOT Mortar"
wait_since "AP ITEM RECEIVED: Mortar" 20; verdict $? "received Mortar in mission"
send "units"; sleep 2
since | grep -q "allowed=\[.*mortar.*\]"; verdict $? "mortar now allowed live"

echo "[apbattery] step 9/10: check made while disconnected reaches the server"
mark
# Use a real, still-unchecked location from another unlocked mission (Home),
# so the flush is not deduped by an already-checked story1 location.
send "disconnect"; sleep 3
send "check:Home - Totem 1"; sleep 3
send "connect"; sleep 8
# End-to-end property: a check made after a deliberate disconnect is queued and
# flushed by the explicit connect, and must arrive at the server. Precise queue
# mechanics are covered by the Core unit tests.
grep -q "Home - Totem 1" "$SRV_LOG"; verdict $? "disconnected check reached the server"

echo "[apbattery] step 10/10: zero plugin errors"
mark; send "dump"; sleep 1
ERR=$(grep -cE "$MOD_ERROR_RE" "$GAME_LOG" 2>/dev/null); ERR=${ERR:-0}
[ "$ERR" -eq 0 ]; verdict $? "no plugin errors ($ERR)"

echo "[apbattery] DONE: $PASS passed, $FAIL failed"
srv "/exit" 2>/dev/null; sleep 1
kill "$SRV_PIPE" 2>/dev/null
taskkill //IM CW4.exe //F >/dev/null 2>&1
kill_servers
echo "[apbattery] cleaned up"
