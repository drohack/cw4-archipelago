#!/bin/bash
# Extended integration battery against a local AP server: save-load gate, live
# tracker update while the page is open, retired build-limit items left
# unapplied, ERN item, goal on the finale, save archiving, menu-entry
# auto-connect, the server-message receive path.
#
# Usage: tools/apbattery2.sh [multidata]   (game must be CLOSED)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

# --- pick our own port, and never kill anyone else's server -------------------
# Own port range (registry in tools/lib.sh); kill only what this run started.
AP_PORT="$(find_free_port 38301 38380)"
if [ -z "$AP_PORT" ]; then echo "[ab2] ABORT: no free port in 38301-38380"; exit 1; fi
CMD="$AP_CMD"
SLOT="DrohaCW4"
MULTIDATA="${1:-$(ls -t "$REPO"/.aptest/server/*.archipelago 2>/dev/null | head -1)}"
SRV_LOG="${TEMP:-/tmp}/cw4-apserver2.log"
SRV_IN="${TEMP:-/tmp}/cw4-apserver2.in"

PASS=0; FAIL=0
verdict() { if [ "$1" = 0 ]; then PASS=$((PASS+1)); echo "[ab2] PASS: $2"; else FAIL=$((FAIL+1)); echo "[ab2] FAIL: $2"; fi; }
send() { printf "%s\n" "$1" > "$CMD"; sleep 2; }
srv() { printf "%s\n" "$1" >> "$SRV_IN"; sleep 3; }
wait_since() { for i in $(seq 1 "$2"); do since | grep -q "$1" && return 0; sleep 2; done; return 1; }
kill_servers() { [ -n "${SRV_PID:-}" ] && kill "$SRV_PID" 2>/dev/null
                 for pid in $(netstat -ano 2>/dev/null | grep "LISTENING" \
                   | grep ":$AP_PORT " | awk '{print $NF}' | sort -u); do
                   taskkill //PID "$pid" //F >/dev/null 2>&1; done; }

[ -z "$MULTIDATA" ] || [ ! -f "$MULTIDATA" ] && { echo "[ab2] FATAL: no multidata"; exit 1; }
echo "[ab2] multidata: $MULTIDATA"

echo "[ab2] step 0: clean slate + test config"
taskkill //IM CW4.exe //F >/dev/null 2>&1; kill_servers
rm -rf "$USERPROFILE/Documents/My Games/creeperworld4/archipelago/slots" 2>/dev/null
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

echo "[ab2] step 1: start server"
rm -f "$SRV_IN"; : > "$SRV_IN"
tail -n +1 -f "$SRV_IN" | ( cd "$AP" && SKIP_REQUIREMENTS_UPDATE=1 python MultiServer.py "$MULTIDATA" --port "$AP_PORT" --disable_save > "$SRV_LOG" 2>&1 ) &
SRV_PIPE=$!
sleep 8
grep -q "Hosting game at" "$SRV_LOG"; verdict $? "server up"

echo "[ab2] step 2: launch + connect"
rm -f "$CMD"
cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 &
sleep 12
MARK=0   # BepInEx truncates LogOutput.log on launch; index from its start
wait_since "AP CONNECTED slot='$SLOT'" 60; verdict $? "connected"
# save archiving: active.txt must name this slot (whether it switched this run
# or was already active from a prior run - the invariant is per-slot isolation).
sleep 2
ACTIVE=$(cat "$USERPROFILE/Documents/My Games/creeperworld4/archipelago/save-archive/active.txt" 2>/dev/null)
echo "[ab2]   save-archive active='$ACTIVE'"
echo "$ACTIVE" | grep -q "$SLOT"; verdict $? "saves isolated to this slot (active=$ACTIVE)"

# --- (A) save-load gate DECISION (same check the OnLoad patch uses) ---
# Missions that can never start unlocked (not in apworld/cw4/roster.py
# STARTER_ELIGIBLE), so they are locked at the start of any seed.
LOCKED_A=story16      # The Compound
LOCKED_B=story17      # Sequence
echo "[ab2] step 3: save-load gate decision"
echo "[ab2]   seed shape: $(grep 'AP SEED SHAPE:' "$GAME_LOG" | tail -1 | sed 's/.*AP SEED SHAPE: //')"
mark
send "gatecheck:$LOCKED_A"; sleep 1
since | grep -q "GATECHECK: '$LOCKED_A' allowed=False"; verdict $? "locked mission load denied"
# Then prove the gate OPENS, by sending the unlock rather than assuming a starter.
mark
srv "/send $SLOT Mission Unlock: The Compound"
wait_since "AP ITEM RECEIVED: Mission Unlock: The Compound" 20
send "gatecheck:$LOCKED_A"; sleep 1
since | grep -q "GATECHECK: '$LOCKED_A' allowed=True"; verdict $? "unlocked mission load allowed"

# --- (B) live tracker update while the level-select page is open ---
echo "[ab2] step 4: live tracker update while viewing"
mark
send "story:open"; sleep 6
send "tracker:dump"; sleep 2
since | grep -q "TRACKER: $LOCKED_B 'Sequence' status=Locked"; verdict $? "$LOCKED_B locked before item"
mark
srv "/send $SLOT Mission Unlock: Sequence"
wait_since "AP ITEM RECEIVED: Mission Unlock: Sequence" 20
srv "/send $SLOT Cannon"
sleep 4
send "tracker:dump"; sleep 2
# Assert the UNLOCK and the REPAINT, not the colour: Sequence's colour depends
# on which items this seed has already delivered, so it varies run to run.
since | grep -q "TRACKER: reconciled $LOCKED_B icons"; verdict $? "the tracker repainted $LOCKED_B while the page was open"
mark
send "gatecheck:$LOCKED_B"; sleep 2
since | grep -q "DEBUG GATECHECK: '$LOCKED_B' allowed=True"; verdict $? "$LOCKED_B is unlocked live, without leaving the page"

# --- (C) server messages (receive path) ---
echo "[ab2] step 5: server message received (message box path)"
mark
srv "/send $SLOT Terp"
wait_since "AP MESSAGE:" 20; verdict $? "server message received for the message box"

# --- (D) build-limit item: never generated, applied by nothing ----------------
# The mod has no build-limit applier, so a received Build Limit item changes no
# limit at all - unlimited or capped, the limit must not move.
echo "[ab2] step 6: build-limit item"
mark
# Boot a mission this run has definitely unlocked - step 3 sent The Compound's
# unlock - rather than one the seed may or may not have opened.
send "boot:$LOCKED_A"
if ! wait_since "New GameSpace" 45; then echo "[ab2] ERROR: $LOCKED_A did not load - the run continues, so the build-limit results below are not meaningful"; fi
sleep 4
send "ada:close"; sleep 1
# cannon is unlimited (base -1); a retired item must not move it.
mark
send "limit:cannon"; sleep 2
CB=$(since | grep -oE "DEBUG LIMIT: cannon=-?[0-9]+" | tail -1 | grep -oE "\-?[0-9]+$")
srv "/send $SLOT Build Limit +1 (Cannon)"
wait_since "AP ITEM RECEIVED: Build Limit" 20
mark
send "limit:cannon"; sleep 2
CN=$(since | grep -oE "DEBUG LIMIT: cannon=-?[0-9]+" | tail -1 | grep -oE "\-?[0-9]+$")
echo "[ab2]   cannon limit $CB -> $CN (unlimited must be unchanged)"
[ "${CN:-0}" -eq "${CB:--1}" ]; verdict $? "unlimited cannon unchanged by a retired item ($CB -> $CN)"
# tower: the same, whatever its base.
mark
send "limit:tower"; sleep 2
TB=$(since | grep -oE "DEBUG LIMIT: tower=-?[0-9]+" | tail -1 | grep -oE "\-?[0-9]+$")
echo "[ab2]   tower base limit=$TB"
srv "/send $SLOT Build Limit +1 (Tower)"
wait_since "AP ITEM RECEIVED: Build Limit +1 (Tower)" 20
mark
send "limit:tower"; sleep 2
TN=$(since | grep -oE "DEBUG LIMIT: tower=-?[0-9]+" | tail -1 | grep -oE "\-?[0-9]+$")
echo "[ab2]   tower limit $TB -> $TN"
# The names still have ids, so /send still delivers the item; the mod applies
# no retired item, so the limit must not move whether or not the tower has a
# real cap.
[ "${TN:-0}" -eq "${TB:--1}" ]
verdict $? "tower limit unchanged by a retired item ($TB -> $TN)"

# --- (E) ERN item drives the granter. The automated boot has no rift lab
#         placed, so it correctly waits; the spawn itself is
#         proven: ern-spawned-beside-rift-lab-is-dockable
#         (docs/proven-requirements.json) ---
echo "[ab2] step 7: progressive ERN item"
mark
srv "/send $SLOT Progressive ERN"
wait_since "AP ITEM RECEIVED: Progressive ERN" 20
sleep 3
since | grep -qE "ERN: target [1-9] this mission"; verdict $? "ERN item registered with granter"

# --- (F) goal: beat the finale ---
echo "[ab2] step 8: goal on finale"
# Founders (story19) is the finale, and the goal is also gated on missions
# beaten (missions_for_finale), so lift that gate with finale:need 0.
srv "/send $SLOT Mission Unlock: Founders"
sleep 2
mark
send "finale:need 0"
send "boot:story19"
if ! wait_since "New GameSpace" 45; then echo "[ab2] ERROR: story19 did not load - the run continues, so the goal results below are not meaningful"; fi
sleep 4
send "win"; sleep 3
since | grep -q "AP GOAL ACHIEVED sent"; verdict $? "goal sent on finale completion"
sleep 3
grep -qiE "completed (their|its) goal|has completed|goal" "$SRV_LOG"; verdict $? "server recorded goal"

# --- (G) the menu-entry auto-connect path fires. Flush-on-reconnect is
#         asserted by tools/offline-test.sh step 3b ---
echo "[ab2] step 9: menu-entry auto-connect path"
# Auto-connect fires on every Galaxy (menu) entry; confirm the startup
# connection went through it.
grep -q "AUTOCONNECT: attempting (menu entry)" "$GAME_LOG"; verdict $? "menu-entry auto-connect path fires"

echo "[ab2] DONE: $PASS passed, $FAIL failed"
srv "/exit" 2>/dev/null; sleep 1
kill "$SRV_PIPE" 2>/dev/null
taskkill //IM CW4.exe //F >/dev/null 2>&1
kill_servers
echo "[ab2] cleaned up"
