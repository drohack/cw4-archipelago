#!/usr/bin/env bash
# Offline play, reconnect, and what survives a connect. End to end, real server.
# Every rule asserted here is cited in
# docs/design/2026-09-04-offline-and-disconnects.md.
#
# Covers end to end, against a real server and across real reconnects: a goal
# reached offline is sent on reconnect, a reconnect does not re-fire traps and
# an offline check is queued and flushed (three that SessionReconcileTests
# checks only in memory, all three only on a SECOND connection), and a
# deliberate disconnect stays disconnected. It also kills the server under a
# check and under the goal: the game must not freeze, and both must arrive
# after the reconnect. Checks crossing between multiworlds
# are covered only by SessionReconcileTests. Every premise is asserted, not
# assumed: the ports are free, and each log-reading step has a positive control
# (the game came up) before it.
#
# Usage: tools/offline-test.sh      (game must be CLOSED; ports are chosen
#                                    automatically from 38401-38500)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

CMD="$AP_CMD"
CFG="$AP_CFG"
STORE="$HOME/Documents/My Games/creeperworld4/archipelago"
MULTIDATA="$(ls -t "$REPO/.aptest/server/"*.archipelago 2>/dev/null | head -1)"
SRV_IN="$REPO/.aptest/offline-srv-in"
SRV_LOG="$REPO/.aptest/offline-srv.log"
SLOT="DrohaCW4"
# Ports are chosen at run time (registry in tools/lib.sh).
PORT=""
DEAD_PORT=""


# --- restore the player's environment on exit ---------------------------------
# See docs/in-game-testing.md "Put the player's environment back when the
# harness exits".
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
  if [ -n "$CFG_BAK" ] && [ -f "$CFG_BAK" ]; then
    cp "$CFG_BAK" "$CFG"; rm -f "$CFG_BAK"
  fi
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

PASS=0; FAIL=0
verdict() { if [ "$1" = 0 ]; then PASS=$((PASS+1)); echo "  PASS  $2";
            else FAIL=$((FAIL+1)); echo "  FAIL  $2"; fi; }
refute() { # assert a pattern is ABSENT since the mark
  if since | grep -q "$1"; then verdict 1 "$2"; else verdict 0 "$2"; fi; }
since() { local c; c=$(wc -l < "$GAME_LOG" 2>/dev/null || echo 0); [ "$c" -lt "$MARK" ] && MARK=0;
          tail -n +"$((MARK+1))" "$GAME_LOG" 2>/dev/null; }
send() { printf "%s\n" "$1" > "$CMD"; sleep 2; }
srv() { printf "%s\n" "$1" >> "$SRV_IN"; sleep 3; }
wait_since() { local pat="$1" n="${2:-20}" i; for i in $(seq 1 "$n"); do
                 since | grep -q "$pat" && return 0; sleep 1; done; return 1; }

listening() { netstat -ano | grep "LISTENING" | grep -q ":$1 "; }
pids_on_port() { netstat -ano | grep "LISTENING" | grep ":$1 " | awk '{print $NF}' | sort -u; }
wait_port_free() { local i; for i in $(seq 1 20); do
                     listening "$1" || return 0; sleep 1; done; return 1; }
find_free_port() { local p; for p in $(seq "$1" "$2"); do
                     listening "$p" || { echo "$p"; return 0; }; done; return 1; }

SRV_PID=""
start_server() {
  rm -f "$SRV_IN"; : > "$SRV_IN"
  tail -n +1 -f "$SRV_IN" | ( cd "$AP" && SKIP_REQUIREMENTS_UPDATE=1 \
    python MultiServer.py "$MULTIDATA" --port "$PORT" --disable_save > "$SRV_LOG" 2>&1 ) &
  SRV_PID=$!
  local i
  for i in $(seq 1 25); do grep -q "Hosting game at" "$SRV_LOG" 2>/dev/null && return 0; sleep 1; done
  return 1
}
stop_server() {
  [ -n "$SRV_PID" ] && srv "/exit" 2>/dev/null
  sleep 2
  [ -n "$SRV_PID" ] && kill "$SRV_PID" 2>/dev/null
  # Kill ONLY what is listening on the port we chose.
  local pid
  for pid in $(pids_on_port "$PORT"); do taskkill //PID "$pid" //F >/dev/null 2>&1; done
  wait_port_free "$PORT" || echo "  WARNING: port $PORT still held"
  SRV_PID=""
}
# The server dies without a goodbye, and the game gets $1 before it can notice.
kill_server_then() {
  local pids pid; pids=$(pids_on_port "$PORT")
  for pid in $pids; do taskkill //PID "$pid" //F >/dev/null 2>&1; done
  printf "%s\n" "$1" > "$CMD"
  [ -n "$SRV_PID" ] && kill "$SRV_PID" 2>/dev/null
  SRV_PID=""
  sleep 2
}
# `dump` is answered on the game's main thread, so an answer means not frozen.
responsive() { mark; send "dump"; wait_since "DEBUG DUMP:" 20; }
# The server runs with --disable_save, so a restarted one has forgotten every
# item and check: whatever it then lists, the game sent again.
restart_server() {
  wait_port_free "$PORT"; mark
  start_server && wait_since "AP CONNECTED slot='$SLOT'" 60 || return 1
  srv "/send $SLOT Mission Unlock: Farsite"
  wait_since "AP ITEM RECEIVED: Mission Unlock: Farsite" 25
}
LOGDIR="$REPO/.aptest/offline-logs"
# BepInEx truncates LogOutput.log on EVERY launch and this harness relaunches,
# so keep a copy per phase or a later failure cannot be diagnosed.
save_log() { mkdir -p "$LOGDIR"; [ -f "$GAME_LOG" ] && cp "$GAME_LOG" "$LOGDIR/$1.log"; }
kill_game() { save_log "${1:-phase}"; taskkill //IM CW4.exe //F >/dev/null 2>&1; sleep 3; }
write_cfg() {   # $1 = port, $2 = autoconnect
  mkdir -p "$(dirname "$CFG")"
  printf '[Connection]\nHost = localhost\nPort = %s\nSlot = %s\nPassword =\nAutoConnect = %s\n\n[Missions]\nShowSpan = false\n' \
    "$1" "$SLOT" "$2" > "$CFG"
}
launch() { ( cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 & ); sleep 14; MARK=0; }

[ -n "$MULTIDATA" ] || { echo "no multidata in .aptest/server - generate a seed with Archipelago's Generate.py and copy its .archipelago into .aptest/server"; exit 1; }
echo "offline-test: multidata $MULTIDATA"

echo "step 0/6: clean slate, and the premises asserted"
kill_game
rm -f "$CMD"
rm -rf "$STORE/slots" "$STORE/last-session.json"
PORT="$(find_free_port 38401 38450)" || { echo "ABORT: no free port in 38401-38450"; exit 1; }
DEAD_PORT="$(find_free_port 38451 38500)" || { echo "ABORT: no free dead port"; exit 1; }
# Re-assert: step 1's whole premise is that DEAD_PORT stays closed.
listening "$PORT" && { echo "ABORT: $PORT became busy"; exit 1; }
listening "$DEAD_PORT" && { echo "ABORT: $DEAD_PORT became busy"; exit 1; }
echo "  serving on $PORT; using $DEAD_PORT as the unreachable one"

# ---------------------------------------------------------------- 1
echo "step 1/6: cold start, no server and no cache"
write_cfg "$DEAD_PORT" true
launch
# Positive control FIRST: every assertion below reads the log, so if the game
# never came up they would all pass by finding nothing.
wait_since "ModCore initialized" 30; verdict $? "the mod loaded (control)"
refute "AP OFFLINE: loaded cached slot" "no cached slot exists to load yet"
wait_since "cannot reach server" 40; verdict $? "an unreachable server is reported as such"
# FIRING, not scheduling. "AP RECONNECT: attempt 1 scheduled in 5s" is printed
# synchronously by ScheduleReconnect and proves only that a timer was set.
wait_since "AP RECONNECT: attempt 1 firing" 40; verdict $? "the first retry actually fires"
# The backoff is 5s then 10s, and attempt 1 must fail (a few seconds against
# a dead port) before attempt 2 is scheduled, so attempt 2 fires about 13s
# after attempt 1 - proven: dead-port-reconnect-schedule
# (docs/proven-requirements.json). 120s covers attempt 2 with a wide margin.
if wait_since "AP RECONNECT: attempt 2 firing" 120; then
  verdict 0 "the retry keeps going (attempt 2)"
else
  verdict 1 "the retry keeps going (attempt 2)"
  echo "        reconnect lines actually seen:"
  since | grep -E "AP RECONNECT|cannot reach server" | sed "s/^/          /"
fi
refute "AP LOGIN REFUSED" "an unreachable host is not mistaken for a refusal"

# ---------------------------------------------------------------- 2
echo "step 2/6: connect for real and earn state, including a fired trap"
kill_game step1-offline
start_server; verdict $? "server up on $PORT"
write_cfg "$PORT" true
launch
wait_since "ModCore initialized" 30; verdict $? "the mod loaded (control)"
wait_since "AP CONNECTED slot='$SLOT'" 60; verdict $? "connected"
srv "/send $SLOT Mission Unlock: Farsite"
wait_since "AP ITEM RECEIVED: Mission Unlock: Farsite" 25; verdict $? "received a mission unlock"
srv "/send $SLOT Spore Strike Trap"
wait_since "AP ITEM RECEIVED: Spore Strike Trap" 25; verdict $? "received a trap"
send "boot:story1"
wait_since "New GameSpace" 45 || echo "  (story1 slow to load)"
send "ada:close"
# The trap must actually fire before its mark means anything: otherwise the
# replay assertion below would pass on a mark that never moved.
wait_since "TRAP:" 40; verdict $? "the trap fired once, in a mission"

# ---------------------------------------------------------------- 3
echo "step 3/6: reconnecting must not replay the trap"
mark
send "disconnect"; sleep 3
send "connect"; sleep 10
wait_since "AP CONNECTED slot='$SLOT'" 45; verdict $? "reconnected"
sleep 6                     # plenty of TrapApplier ticks to misbehave in
N=$(since | grep -c "TRAP:")
verdict $([ "$N" = 0 ] && echo 0 || echo 1) "no trap re-fired on the reconnect (got $N)"
# The first new item after a reconnect must bring in itself and nothing else.
HELD=$(since | sed -n "s/.*AP CONNECTED .*received=\([0-9]*\).*/\1/p" | tail -1)
srv "/send $SLOT Mission Unlock: Home"
wait_since "AP ITEM RECEIVED: Mission Unlock: Home" 25; verdict $? "a new item arrives after the reconnect"
sleep 4
send "dump"
GOT=$(since | sed -n "s/.*DEBUG DUMP:.* items=\([0-9]*\) .*/\1/p" | tail -1)
[ -n "$HELD" ] && [ "$GOT" = "$((HELD+1))" ]
verdict $? "and is the only one added (held ${HELD:-?}, now ${GOT:-?})"
N=$(since | grep -c "TRAP:")
verdict $([ "$N" = 0 ] && echo 0 || echo 1) "no trap re-fired on the new item (got $N)"

# ---------------------------------------------------------------- 3b
echo "step 3b/6: a deliberate disconnect must STAY disconnected"
mark
send "disconnect"; sleep 12
refute "disconnected - will retry" "a manual disconnect is not treated as a drop"
refute "AP CONNECTED slot=" "and it does not silently reconnect"

# An offline check must be QUEUED, not dropped, and the queue must survive to
# the reconnect. Asserted here, before step 4's goal makes the server
# auto-collect every location in the slot (after that nothing is unchecked, so
# nothing can queue). The "already checked" branch reports that premise
# failure in its own words.
QLOC="Hints - Cache 1"
mark; send "check:$QLOC"; sleep 3
if since | grep -q "already checked, nothing queued"; then
  verdict 1 "HARNESS PREMISE: '$QLOC' was already checked, so nothing could queue"
elif since | grep -q "AP CHECKS QUEUED (offline)"; then
  verdict 0 "an offline check is queued, not dropped"
else
  verdict 1 "an offline check is queued, not dropped"
  since | grep "DEBUG check:" | tail -2 | sed "s/^/        /"
fi

mark
send "connect"; sleep 10
wait_since "AP CONNECTED slot='$SLOT'" 45; verdict $? "an explicit connect still works after it"
# Queued offline, so it has to leave on the reconnect under its own steam.
wait_since "AP FLUSHED" 30; verdict $? "and the queued check was flushed on reconnect"
sleep 2
grep -q "$QLOC" "$SRV_LOG"; verdict $? "the server recorded the flushed check"

# ---------------------------------------------------------------- 3c
echo "step 3c/6: a check made as the server dies must not freeze the game or be lost"
DLOC="Shattered - Totem 1"
mark; kill_server_then "check:$DLOC"
wait_since "DEBUG check: $DLOC (sent)" 10; verdict $? "the check went out before the drop was noticed (control)"
responsive; verdict $? "the game still responds"
restart_server; verdict $? "reconnected by itself"
sleep 2
grep -q "$DLOC" "$SRV_LOG"; verdict $? "the new server recorded the check"

# ---------------------------------------------------------------- 4
echo "step 4/6: a goal reached offline reaches the server on reconnect"
srv "/send $SLOT Mission Unlock: Founders"
wait_since "AP ITEM RECEIVED: Mission Unlock: Founders" 25
send "disconnect"; sleep 3
mark
# Lift the finale gate rather than faking 19 mission completions: the goal is
# gated on MissionRules.FinaleCounts, and `finale:beat` writes checked entries
# the server never had, which the next reconcile correctly discards. This is
# the sequence apbattery2 proves. Done AFTER the disconnect so nothing can
# rebuild it.
send "finale:need 0"; sleep 2
send "boot:story19"
wait_since "New GameSpace" 45 || echo "  (story19 slow to load)"
send "ada:close"
sleep 4                     # world must exist, or `win` bails with "no world"
send "win"; sleep 3
wait_since "AP GOAL QUEUED (offline)" 25; verdict $? "the goal is queued while disconnected"
mark
send "connect"; sleep 12
wait_since "AP CONNECTED slot='$SLOT'" 45; verdict $? "reconnected after the offline goal"
wait_since "AP GOAL ACHIEVED sent" 30; verdict $? "and the queued goal was sent"

echo "step 4b/6: a goal reached as the server dies must not freeze the game or be lost"
stop_server; restart_server; verdict $? "reconnected to a server without the goal"
srv "/send $SLOT Mission Unlock: Founders"
wait_since "AP ITEM RECEIVED: Mission Unlock: Founders" 25
send "finale:need 0"; sleep 2
send "boot:story19"
wait_since "New GameSpace" 45 || echo "  (story19 slow to load)"
send "ada:close"; sleep 4
mark; kill_server_then "win"
wait_since "AP GOAL ACHIEVED sent" 15; verdict $? "the goal went out before the drop was noticed (control)"
responsive; verdict $? "the game still responds"
restart_server; verdict $? "reconnected by itself"
wait_since "AP GOAL CONFIRMED" 30; verdict $? "the server confirmed the goal"
grep -q "has completed their goal" "$SRV_LOG"; verdict $? "the new server recorded the goal"

# ---------------------------------------------------------------- 5
echo "step 5/6: launch with the server down, on the cached slot"
kill_game step2-4-connected
stop_server
write_cfg "$DEAD_PORT" false
launch
wait_since "ModCore initialized" 30; verdict $? "the mod loaded (control)"
wait_since "AP OFFLINE: loaded cached slot='$SLOT'" 30; verdict $? "came up on the cached slot"
mark; send "gatecheck:story1"; sleep 2
since | grep -q "DEBUG GATECHECK: 'story1' allowed=True"
verdict $? "a mission unlocked before the drop is playable offline"
# Kept as a diagnostic, deliberately NOT a verdict. At the menu there are no
# SpanNetworkPlanet objects to enumerate, so tracker:dump prints "TRACKER: 0
# planets found" and any grep for "TRACKER: " passes whatever the state is -
# an assertion that cannot fail is worse than no assertion, because it reads
# in the output like coverage.
mark; send "tracker:dump"; sleep 2
since | grep "TRACKER:" | tail -2 | sed "s/^/        /"

# ---------------------------------------------------------------- 6
echo "step 6/6: zero plugin errors"
ERR=$(grep -cE "$MOD_ERROR_RE" "$GAME_LOG" 2>/dev/null); ERR=${ERR:-0}
[ "$ERR" -eq 0 ]; verdict $? "no plugin errors ($ERR)"

echo "---"
echo "offline-test: $PASS passed, $FAIL failed"
kill_game step5-offline
stop_server
echo "offline-test: cleaned up"
