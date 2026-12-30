#!/usr/bin/env bash
# Does the server hold the right current map, the value that makes Visual
# Tracker open a mission's tab? See docs/visual-tracker.md "Auto-tab".
#
# The value is read back from a real server by a second client on the slot,
# written here from the protocol, so the mod's own log is never the only witness.
#
#   1. MENU     empty after a login at the menu
#   2. START    a campaign mission: its specifier, once, and no more writes
#               while it is played
#   3. CHANGE   a SPAN mission, a restart, and missions the seed does not hold
#   4. RECONNECT  the server dies in a mission and comes back empty
#   5. OFFLINE  a mission starts as the server dies, and another with it gone:
#               no freeze, nothing sent, right again after the reconnect
#   6. RESUME   the game closes in a mission, comes back to the menu, and loads
#               a save
#
# No command returns to the menu, so leaving a mission is seen here only as the
# loading screen between two missions. Leave one by hand to cover the menu.
#
# Needs the mod, the debug plugin and CW4DevTools in the plugins folder.
# Usage: tools/current-map-test.sh      (game must be CLOSED)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

CMD="$AP_CMD"
CFG="$AP_CFG"
USER_DATA="$HOME/Documents/My Games/creeperworld4"
GENDIR="$REPO/.aptest/current-map"
SRV_IN="$GENDIR/srv-in"; SRV_LOG="$GENDIR/srv.log"
READER="$GENDIR/reader.py"; WRITES="$GENDIR/writes.txt"
SLOT="MapTester"
PORT=""; GAME_PID=""; RUN=0

game_pids() { tasklist //FI "IMAGENAME eq CW4.exe" //FO CSV //NH 2>/dev/null \
                | tr -d '"\r' | awk -F, '$1 == "CW4.exe" {print $2}'; }
[ -z "$(game_pids)" ] || { echo "ABORT: CW4 is running; close it first"; exit 1; }
for d in CW4Archipelago CW4ApDebug CW4DevTools; do
  [ -d "$PLUGINS/$d" ] || { echo "ABORT: $d is not in $PLUGINS"; exit 1; }
done

PASS=0; FAIL=0
verdict() { if [ "$1" = 0 ]; then PASS=$((PASS+1)); echo "  PASS  $2";
            else FAIL=$((FAIL+1)); echo "  FAIL  $2"; fi; }
equals() { [ "$1" = "$2" ]; verdict $? "$3 (want $2, got ${1:-nothing})"; }
wait_since() { local i; for i in $(seq 1 "${2:-20}"); do
                 since | grep -qF "$1" && return 0; sleep 1; done; return 1; }
send() { printf "%s\n" "$1" > "$CMD"; sleep "${2:-2}"; }
srv() { printf "%s\n" "$1" >> "$SRV_IN"; }

# --- the second client --------------------------------------------------------
write_reader() {
  cat > "$READER" <<'PYEOF'
"""reader.py get|watch <port> <slot>: print the current map the server holds, or
that and then every write to it."""
import asyncio
import json
import sys

import websockets


async def main(mode, port, slot):
    async with websockets.connect("ws://127.0.0.1:" + port, max_size=None) as ws:
        await ws.send(json.dumps([{
            "cmd": "Connect", "game": "Creeper World 4", "name": slot, "password": None,
            "uuid": "current-map-test", "items_handling": 0, "tags": [], "slot_data": False,
            "version": {"major": 0, "minor": 6, "build": 0, "class": "Version"}}]))
        async for message in ws:
            for packet in json.loads(message):
                if packet["cmd"] == "ConnectionRefused":
                    sys.exit("refused: %s" % packet.get("errors"))
                if packet["cmd"] == "Connected":
                    key = "Slot:%d:Current Map" % packet["slot"]
                    await ws.send(json.dumps([{"cmd": "SetNotify", "keys": [key]},
                                              {"cmd": "Get", "keys": [key]}]))
                if packet["cmd"] == "Retrieved":
                    print("holds %r" % packet["keys"][key], flush=True)
                    if mode == "get":
                        return
                if packet["cmd"] == "SetReply" and packet["key"] == key:
                    print("write %r" % packet["value"], flush=True)


try:
    asyncio.run(main(*sys.argv[1:4]))
except (OSError, websockets.WebSocketException) as e:
    sys.exit("server gone: %s" % type(e).__name__)
PYEOF
}
held() { python "$READER" get "$PORT" "$SLOT" 2>/dev/null | tr -d '\r' | sed -n 's/^holds //p'; }
WMARK=0
wmark() { WMARK=$(wc -l < "$WRITES"); }
writes() { tail -n +"$((WMARK+1))" "$WRITES" | tr -d '\r' | sed -n 's/^write //p' | paste -sd' ' -; }
logged() { since | grep -c "AP CURRENT MAP:"; }

# --- server and game, stopped only by the pids started here -------------------
server_pids() { netstat -ano | grep LISTENING | grep ":$PORT " | awk '{print $NF}' | sort -u; }
start_server() {
  : > "$SRV_IN"; : > "$SRV_LOG"
  # --disable_save: a restarted server has forgotten the key, so whatever it
  # then holds the mod wrote again.
  tail -n +1 -f --pid=$$ "$SRV_IN" | ( cd "$AP" && SKIP_REQUIREMENTS_UPDATE=1 \
    python MultiServer.py "$MULTIDATA" --port "$PORT" --disable_save > "$SRV_LOG" 2>&1 ) &
  local i; for i in $(seq 1 25); do
    listening "$PORT" && break; sleep 1; done
  listening "$PORT" || return 1
  python "$READER" watch "$PORT" "$SLOT" > "$WRITES" 2>/dev/null &
  for i in $(seq 1 15); do grep -q holds "$WRITES" 2>/dev/null && return 0; sleep 1; done
  return 1
}
kill_server() { local p; for p in $(server_pids); do taskkill //PID "$p" //F >/dev/null 2>&1; done; }
start_game() {
  rm -f "$GAME_LOG" "$CMD"; MARK=0
  ( cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 & )
  local i; for i in $(seq 1 60); do
    GAME_PID="$(game_pids | head -1)"
    grep -q "SCENE: 'Galaxy'" "$GAME_LOG" 2>/dev/null && { sleep 12; return 0; }
    sleep 2
  done
  return 1
}
stop_game() {
  [ -n "$GAME_PID" ] || return 0
  taskkill //PID "$GAME_PID" //F >/dev/null 2>&1; sleep 3; GAME_PID=""
  RUN=$((RUN+1)); cp "$GAME_LOG" "$GENDIR/game-$RUN.log" 2>/dev/null
}

# --- the player's files, put back on every exit ------------------------------
# A login moves saves/farsite into the slot archive under archipelago/
# (SaveArchiver), so both folders and the config are copied and put back.
BAK="$REPO/.aptest/current-map-backup.$$"
cleanup() {
  trap - EXIT INT TERM
  stop_game
  [ -n "$PORT" ] && kill_server
  rm -f "$CMD" "$DEV_CMD"
  local d bad=0
  mkdir "$BAK/after"
  for d in saves archipelago; do
    [ -e "$USER_DATA/$d" ] && mv "$USER_DATA/$d" "$BAK/after/"
    if [ -e "$BAK/$d" ]; then
      cp -rp "$BAK/$d" "$USER_DATA/" && diff -r "$BAK/$d" "$USER_DATA/$d" >/dev/null || bad=1
    fi
  done
  if [ -f "$BAK/config.cfg" ]; then cp -p "$BAK/config.cfg" "$CFG" || bad=1; else rm -f "$CFG"; fi
  if [ "$bad" = 0 ]; then rm -rf "$BAK"; echo "  (saves, slot cache and config restored)"
  else echo "  WARNING: NOT fully restored; the originals are in $BAK"; fi
}

echo "step 0/6: a seed from the current apworld, and a clean start"
rm -rf "$GENDIR"; mkdir -p "$GENDIR/players" "$GENDIR/out"
write_reader
printf 'name: %s\ngame: Creeper World 4\nCreeper World 4:\n  span_missions: 1\n' "$SLOT" \
  > "$GENDIR/players/cw4.yaml"
( cd "$AP" && SKIP_REQUIREMENTS_UPDATE=1 python Generate.py --player_files_path "$GENDIR/players" \
    --outputpath "$GENDIR/out" --seed 20260916 > "$GENDIR/generate.log" 2>&1 )
( cd "$GENDIR/out" && unzip -o -q ./*.zip )
MULTIDATA="$(ls "$GENDIR/out/"*.archipelago 2>/dev/null | head -1)"
[ -n "$MULTIDATA" ] || { echo "ABORT: no seed"; tail -20 "$GENDIR/generate.log"; exit 1; }
( cd "$AP" && SKIP_REQUIREMENTS_UPDATE=1 python "$REPO/tools/span_roster.py" "$MULTIDATA" ) \
  2>/dev/null | tr -d '\r' > "$GENDIR/roster.txt"

in_seed() { cut -f1 "$GENDIR/roster.txt" | grep -qx "$1"; }
title() { awk -F'\t' -v k="$1" '$1 == k {print $2}' "$GENDIR/roster.txt"; }
first_outside() { local m; for m in "$@"; do in_seed "$m" || { echo "$m"; return; }; done; }
CAMPAIGN="$(cut -f1 "$GENDIR/roster.txt" | grep '^story' | head -1)"
SPAN="$(cut -f1 "$GENDIR/roster.txt" | grep -v '^story' | head -1)"
SPAN_OUT="$(first_outside $(seq -f 'knucracker%g' 1 16))"
STORY_OUT="$(first_outside $(seq -f 'story%g' 1 20))"
echo "  campaign $CAMPAIGN, SPAN $SPAN, outside the seed $SPAN_OUT and $STORY_OUT"
[ -n "$CAMPAIGN" ] && [ -n "$SPAN" ] && [ -n "$SPAN_OUT" ] && [ -n "$STORY_OUT" ] \
  || { echo "ABORT: this roster lacks one of the four"; exit 1; }

PORT="$(find_free_port 38651 38700)" || { echo "ABORT: no free port"; exit 1; }
mkdir "$BAK" || exit 1
for d in saves archipelago; do
  [ -e "$USER_DATA/$d" ] || continue
  cp -rp "$USER_DATA/$d" "$BAK/" && diff -r "$USER_DATA/$d" "$BAK/$d" >/dev/null \
    || { echo "ABORT: the backup of $d is not equal"; rm -rf "$BAK"; exit 1; }
done
if [ -f "$CFG" ]; then cp -p "$CFG" "$BAK/config.cfg" || exit 1; fi
trap cleanup EXIT; trap 'exit 1' INT TERM

rm -rf "$USER_DATA/archipelago/slots" "$USER_DATA/archipelago/last-session.json"
mkdir -p "$(dirname "$CFG")"
printf '[Connection]\nHost = localhost\nPort = %s\nSlot = %s\nPassword =\nAutoConnect = true\n' \
  "$PORT" "$SLOT" > "$CFG"

# Unlock both missions. Needed after every server start: it has forgotten them.
unlock() {
  mark; srv "/send $SLOT Mission Unlock: $(title "$CAMPAIGN")"; srv "/send $SLOT Mission Unlock: $(title "$SPAN")"
  wait_since "AP ITEM RECEIVED: Mission Unlock: $(title "$CAMPAIGN")" 25 \
    && wait_since "AP ITEM RECEIVED: Mission Unlock: $(title "$SPAN")" 25
}
# Start a mission and wait until the watcher has named it.
boot() {
  mark; wmark; printf "boot:%s\n" "$1" > "$CMD"
  wait_since "('$1')" 60; local r=$?; sleep 3; return $r
}
# dump is answered on the game's main thread, so an answer means not frozen.
responsive() {
  local at; at=$(wc -l < "$GAME_LOG"); printf "dump\n" > "$CMD"
  local i; for i in $(seq 1 5); do
    tail -n +"$((at+1))" "$GAME_LOG" | grep -q "DEBUG DUMP:" && return 0; sleep 1; done
  return 1
}

# ------------------------------------------------------------------- 1
echo "step 1/6: login at the menu"
start_server; verdict $? "server up on $PORT, second client on the slot"
equals "$(held)" "None" "a new server holds nothing (control)"
start_game; verdict $? "the game reached the menu (control)"
wait_since "AP CONNECTED slot='$SLOT'" 60; verdict $? "connected"
sleep 2
equals "$(held)" "''" "empty at the menu"
equals "$(writes)" "''" "written once"

# ------------------------------------------------------------------- 2
echo "step 2/6: a campaign mission"
unlock; verdict $? "both unlocks arrived (control)"
boot "$CAMPAIGN"; verdict $? "$CAMPAIGN started (control)"
equals "$(writes)" "'$CAMPAIGN'" "its specifier, written once"
equals "$(logged)" 1 "and logged once"
send "ada:close"; send "sim:hold on"
mark; wmark; sleep 60
equals "$(writes)" "" "no write in a minute of play"
equals "$(logged)" 0 "and no line in the log"
printf "save:auto\n" > "$DEV_CMD"; sleep 8
[ -d "$USER_DATA/saves/farsite/$CAMPAIGN" ]; verdict $? "a save of $CAMPAIGN for step 6 (control)"
send "sim:hold off"

# ------------------------------------------------------------------- 3
echo "step 3/6: other missions, straight from inside one"
boot "$SPAN"; verdict $? "$SPAN started (control)"
equals "$(writes)" "'' '$SPAN'" "empty while loading, then the SPAN guid"
boot "$SPAN"; verdict $? "$SPAN restarted (control)"
equals "$(writes)" "'' '$SPAN'" "a restart does the same"
boot "$SPAN_OUT"; verdict $? "$SPAN_OUT, outside the seed, started (control)"
equals "$(writes)" "''" "only the empty value of the mission left"
boot "$STORY_OUT"; verdict $? "$STORY_OUT, outside the seed, started (control)"
equals "$(writes)" "" "nothing to write, still empty"
equals "$(held)" "''" "and the server holds it empty"

# ------------------------------------------------------------------- 4
echo "step 4/6: the server dies in a mission and comes back"
boot "$CAMPAIGN"; verdict $? "$CAMPAIGN started (control)"
mark; kill_server
wait_since "AP RECONNECT: attempt 1 scheduled" 30; verdict $? "the drop was noticed (control)"
start_server; verdict $? "a server that has forgotten everything is up"
wait_since "AP CONNECTED slot='$SLOT'" 90; verdict $? "reconnected by itself"
sleep 2
equals "$(held)" "'$CAMPAIGN'" "the mission is written again"
equals "$(logged)" 1 "once"

# ------------------------------------------------------------------- 5
echo "step 5/6: missions start without a server"
unlock; verdict $? "both unlocks arrived (control)"
mark; kill_server; printf "boot:%s\n" "$SPAN" > "$CMD"
wait_since "('$SPAN')" 60; verdict $? "$SPAN started as the server died"
[ "$(logged)" != 0 ] \
  || echo "  SKIP  a report into the dying connection: the drop was noticed first"
responsive; verdict $? "the game still responds"
wait_since "AP RECONNECT: attempt 1 scheduled" 30; verdict $? "the drop was noticed (control)"
boot "$CAMPAIGN"; verdict $? "$CAMPAIGN started with the server gone"
equals "$(logged)" 0 "nothing was reported"
responsive; verdict $? "the game still responds"
mark
start_server; verdict $? "a server that has forgotten everything is up"
wait_since "AP CONNECTED slot='$SLOT'" 120; verdict $? "reconnected by itself"
sleep 2
equals "$(held)" "'$CAMPAIGN'" "the server holds the mission being played"

# ------------------------------------------------------------------- 6
echo "step 6/6: close the game in a mission, come back, load the save"
unlock; verdict $? "both unlocks arrived (control)"
stop_game
equals "$(held)" "'$CAMPAIGN'" "closing the game leaves the value (control)"
start_game; verdict $? "the game came back to the menu (control)"
wait_since "AP CONNECTED slot='$SLOT'" 60; verdict $? "connected"
sleep 2
equals "$(held)" "''" "the login at the menu empties it"
send "story:open" 8
send "clickplanet:$CAMPAIGN" 6
mark; wmark; printf "loadsave:%s\n" "$CAMPAIGN" > "$CMD"
wait_since "('$CAMPAIGN')" 60; verdict $? "the save loaded (control)"
sleep 3
equals "$(writes)" "'$CAMPAIGN'" "its specifier, written once"
stop_game

ERR=$(cat "$GENDIR"/game-*.log | grep -cE "$MOD_ERROR_RE|current map report failed")
equals "$ERR" 0 "no plugin errors"
echo "current-map: $PASS passed, $FAIL failed. Logs in $GENDIR"
[ "$FAIL" = 0 ]
