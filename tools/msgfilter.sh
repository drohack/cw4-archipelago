#!/bin/bash
# Message relevance filter and Say. Uses a 2-player seed (.aptest/server2) so
# the "other player" path exists. Connect as DrohaCW4; an item a real second
# client (tools/ap_player2.py) sends us is relevant=1 and one it finds for
# itself is relevant=0; another player's Join is relevant=0 (filtered by
# default); showall reveals it; say: sends chat that the server receives.
#
# Usage: tools/msgfilter.sh [multidata]   (game must be CLOSED)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game
CMD="$AP_CMD"
SLOT="DrohaCW4"; OTHER="Player2CW4"
MULTIDATA="${1:-$(ls -t "$REPO"/.aptest/server2/*.archipelago 2>/dev/null | head -1)}"
SRV_LOG="${TEMP:-/tmp}/cw4-mf-srv.log"; SRV_IN="${TEMP:-/tmp}/cw4-mf-srv.in"
PASS=0; FAIL=0
verdict() { if [ "$1" = 0 ]; then PASS=$((PASS+1)); echo "[mf] PASS: $2"; else FAIL=$((FAIL+1)); echo "[mf] FAIL: $2"; fi; }
send() { printf "%s\n" "$1" > "$CMD"; sleep 2; }
srv() { printf "%s\n" "$1" >> "$SRV_IN"; sleep 3; }
wait_since() { for i in $(seq 1 "$2"); do since|grep -q "$1"&&return 0; sleep 2; done; return 1; }
# Own port range (registry in tools/lib.sh); kill only this run's server.
AP_PORT="$(find_free_port 38551 38600)"
[ -n "$AP_PORT" ] || { echo "[mf] ABORT: no free port in 38551-38600"; exit 1; }
kill_servers() { [ -n "${SRV_PIPE:-}" ] && kill "$SRV_PIPE" 2>/dev/null
                 for pid in $(netstat -ano 2>/dev/null|grep -i listening|grep ":$AP_PORT "|awk '{print $NF}'|sort -u); do
                   taskkill //PID "$pid" //F >/dev/null 2>&1; done; }

[ -z "$MULTIDATA" ] || [ ! -f "$MULTIDATA" ] && { echo "[mf] FATAL: no 2-player multidata"; exit 1; }
echo "[mf] multidata: $MULTIDATA"
echo "[mf] step 0: clean slate + config"
taskkill //IM CW4.exe //F >/dev/null 2>&1; kill_servers
rm -rf "$USERPROFILE/Documents/My Games/creeperworld4/archipelago/slots" 2>/dev/null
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

echo "[mf] step 1: server + launch + connect"
: > "$SRV_LOG"; rm -f "$SRV_IN"; : > "$SRV_IN"
tail -n +1 -f "$SRV_IN" | ( cd "$AP" && SKIP_REQUIREMENTS_UPDATE=1 python MultiServer.py "$MULTIDATA" --port "$AP_PORT" --disable_save > "$SRV_LOG" 2>&1 ) &
SRV_PIPE=$!
for i in $(seq 1 20); do grep -q "Hosting game at" "$SRV_LOG"&&break; sleep 1; done
rm -f "$CMD"; cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 &
sleep 12; MARK=0
wait_since "AP CONNECTED slot='$SLOT'" 60; verdict $? "connected"

echo "[mf] step 2: boot mission so the box exists"
send "boot:story1"; wait_since "New GameSpace" 45 || echo "[mf] WARN slow"
send "ada:close"; sleep 2

echo "[mf] step 3: a real item sent to us -> relevant=1; one between others -> 0"
# Player2CW4 checks a location holding a DrohaCW4 item, so the server broadcasts
# a typed ItemSend naming us as the receiver. Its Join and Leave are relevant=0,
# so the item send is the only thing in the window that can be relevant=1.
mark
py -3.13 "$REPO/tools/ap_player2.py" "give:$SLOT" "$AP_PORT" 2>&1 | sed 's/^/[mf]   p2: /'
sleep 2
since | grep "MSGBOX APPEND" | sed 's/^.*CW4 Archipelago\] /[mf]   /'
since | grep -q "MSGBOX APPEND relevant=1"; verdict $? "an item sent to this player is relevant=1"
# The control: an item Player2CW4 finds for itself is the same ItemSend kind,
# but it does not involve us, so nothing in this window may be relevant=1.
mark
py -3.13 "$REPO/tools/ap_player2.py" "give:$OTHER" "$AP_PORT" 2>&1 | sed 's/^/[mf]   p2: /'
sleep 2
since | grep "MSGBOX APPEND" | sed 's/^.*CW4 Archipelago\] /[mf]   /'
n1=$(since | grep -c "MSGBOX APPEND relevant=1"); n0=$(since | grep -c "MSGBOX APPEND relevant=0")
[ "$n1" = 0 ] && [ "$n0" -ge 1 ]; verdict $? "an item between other players is relevant=0 (relevant=1: $n1, relevant=0: $n0)"

echo "[mf] step 4: another player joins -> relevant=0 (filtered by default)"
# A real second client connecting produces a Join notice for the other player,
# which is a guaranteed relevant=0 event for us. (A cheat /send to an OFFLINE
# slot is only an untyped 'Cheat console' broadcast = relevant=1, so it cannot
# exercise this path - hence a real client.)
#
# py -3.13, not python3: Windows has no python3.
mark
py -3.13 "$REPO/tools/ap_player2.py" 2 "$AP_PORT" 2>&1 | sed 's/^/[mf]   p2: /'
sleep 2
since | grep "MSGBOX APPEND" | sed 's/^.*CW4 Archipelago\] /[mf]   /'
since | grep -q "MSGBOX APPEND relevant=0 shown=0"; verdict $? "other-player event relevant=0 hidden by default"

echo "[mf] step 5: showall:on -> other-player event now shown"
mark
send "showall:on"; sleep 1
since | grep -q "MSGBOX SHOWALL=1"; verdict $? "showall toggled on"
mark
py -3.13 "$REPO/tools/ap_player2.py" 0 "$AP_PORT" 2>&1 | sed 's/^/[mf]   p2: /'
sleep 2
since | grep -q "MSGBOX APPEND relevant=0 shown=1"; verdict $? "other-player event shown when showall on"

echo "[mf] step 6: say -> the server receives the chat"
send "showall:off"; sleep 1
mark
send "say:hello from cw4"; sleep 3
since | grep -q "SAY: hello from cw4"; verdict $? "Say invoked"
grep -qi "hello from cw4" "$SRV_LOG"; verdict $? "server received the chat"

echo "[mf] step 7: zero plugin errors"
ERR=$(grep -cE "$MOD_ERROR_RE" "$GAME_LOG" 2>/dev/null); ERR=${ERR:-0}
[ "$ERR" -eq 0 ]; verdict $? "no plugin errors ($ERR)"

echo "[mf] DONE: $PASS passed, $FAIL failed"
srv "/exit" 2>/dev/null; sleep 1
kill "$SRV_PIPE" 2>/dev/null
taskkill //IM CW4.exe //F >/dev/null 2>&1; kill_servers
