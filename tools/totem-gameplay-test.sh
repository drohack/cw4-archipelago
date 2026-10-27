#!/usr/bin/env bash
# Completes a totem THROUGH PLAY - the network carrying the ware the totem
# wants, and the game's own code finishing it - and checks whether that fires
# the totemComplete setter the mod's TotemCompletePatch hooks.
#
# tools/eventdriven-test.sh step 7 completes totems with the debug command
# totem:complete, which calls that setter itself, so it cannot show whether the
# game ever does. This harness never touches a totem: on Home (story2) it lands
# a rift lab and walks towers to the Pod that holds the liftic (podWare=30 in
# .aptest/maps/story2.map) and on to the totem at (35,27), then only runs the
# sim and reads state.
#
# Read from the debug plugin's counters ("perf"): totemPokes counts setter
# calls, totemSetCalls counts Totem.SetTotemComplete(true) calls. Asserted: a
# totem completes, the mod sends its check, and totemPokes rises. If the totem
# completes with totemPokes still 0, the hook never fires in play and the
# once-a-second poll is what sends the check.
#
# The Pod starts under creeper, which a player would fight off with weapons
# (docs/design/mission-requirements-worksheet.md, "2. Home"). Scripted cannons
# lose that fight, and the fight is not what this harness is about, so it
# clears the map's creeper (CW4DevTools creep:clear) and freezes it. Nothing
# touches the Pod or the totems: the Pod's packets and the totem's completion
# are the game's own.
#
# Cheats: instant build, indestructible and freeze creeper ON. Infinite
# resources OFF: it fills every consumer's wares, the totem's included, which
# would bypass the delivery this harness is about.
#
# Usage: tools/totem-gameplay-test.sh [minutes]   (game must be CLOSED; needs
#        CW4DevTools and CW4ApDebug installed beside the mod; default 6)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

MINUTES="${1:-6}"
POD="40 87"                  # the liftic Pod
TOTEM="35 27"                # the nearer totem

PASS=0; FAIL=0
verdict() { if [ "$1" = 0 ]; then PASS=$((PASS+1)); echo "[tg] PASS: $2"; else FAIL=$((FAIL+1)); echo "[tg] FAIL: $2"; fi; }
apsend()  { printf '%s\n' "$1" > "$AP_CMD";  sleep "${2:-3}"; }
devsend() { printf '%s\n' "$1" > "$DEV_CMD"; sleep "${2:-3}"; }
wait_since() { local i; for i in $(seq 1 "$2"); do since | grep -q "$1" && return 0; sleep 2; done; return 1; }
perf_field() { since | grep "DEBUG PERF:" | tail -1 | grep -o "$1=[0-9]*" | cut -d= -f2; }

trap 'taskkill //IM CW4.exe //F >/dev/null 2>&1' EXIT

echo "[tg] step 0/5: clean slate, offline config"
taskkill //IM CW4.exe //F >/dev/null 2>&1; sleep 2
rm -f "$AP_CMD" "$DEV_CMD"
rm -rf "$HOME/Documents/My Games/creeperworld4/archipelago/slots" \
       "$HOME/Documents/My Games/creeperworld4/archipelago/last-session.json"
cat > "$AP_CFG" <<CFGEOF
[Connection]
Host = localhost
Port = 38999
Slot = TotemPlay
Password =
AutoConnect = false
[Missions]
ShowSpan = false
[Debug]
DebugCommands = true
CFGEOF
( cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 & )
sleep 17
MARK=0
grep -q "Dev Tools loaded" "$GAME_LOG"; verdict $? "CW4DevTools loaded"
! grep -q "debug hook 'totem" "$GAME_LOG"; verdict $? "both debug totem hooks applied"
devsend "set:instantbuild=on" 2
devsend "set:infiniteresources=off" 2
devsend "set:indestructible=on" 2
devsend "set:freezecreeper=on" 2
devsend "set:allbuildings=off" 2

echo "[tg] step 1/5: Home, with its totems as locations"
apsend "item:Mission Unlock: Home" 2
apsend "loc:add Home - Totem 1" 2
apsend "loc:add Home - Totem 2" 2
mark
devsend "boot:story2" 22
wait_since "LocationWatcher: mission 2" 20; verdict $? "mission 2 loaded"
apsend "ada:close" 2
devsend "sim:run" 2
mark
devsend "totems:dump" 3
devsend "totems:state" 3
since | grep -E "DEVTOTEM |DEVTOTEMSTATE" | sed 's/^.*\] /[tg]   /'
since | grep -q "DEVTOTEMSTATE total=2 complete=0"; verdict $? "two totems, none complete at the start"
mark
apsend "perf" 2
p0=$(perf_field totemPokes); s0=$(perf_field totemSetCalls)
echo "[tg]   counters at the start: totemPokes=${p0:-none} totemSetCalls=${s0:-none}"

echo "[tg] step 2/5: a network from a rift lab to the liftic Pod and the totem"
mark
devsend "build:chain $POD" 10
devsend "build:chain $TOTEM" 10
since | grep -E "DEVCMD build chain" | sed 's/^.*DEVCMD/[tg]   DEVCMD/'
# Clear the creeper off the Pod; freeze creeper keeps it from flowing back.
mark
devsend "creep:clear" 3
since | grep -q "DEVCREEP cleared all creeper"; verdict $? "the map's creeper was cleared"
mark
devsend "totems:state" 3
since | grep "DEVTOTEMSTATE pod" | sed 's/^.*DEVTOTEMSTATE /[tg]   /'

echo "[tg] step 3/5: run the sim for up to $MINUTES minute(s), touching nothing"
WSTART=$(wc -l < "$GAME_LOG" 2>/dev/null || echo 0)
DONE=1
for i in $(seq 1 $((MINUTES * 6))); do
  apsend "ada:close" 1
  devsend "sim:run 4" 1
  mark
  devsend "totems:state" 4
  st="$(since | grep "DEVTOTEMSTATE cell=$(echo "$TOTEM" | tr ' ' ',')" | tail -1 | sed 's/^.*DEVTOTEMSTATE //')"
  pod="$(since | grep "DEVTOTEMSTATE pod" | tail -1 | grep -oE "ammo=[-0-9.]+ enemy=[a-zA-Z]+ building=[a-zA-Z]+ creeper=[-0-9]+")"
  echo "[tg]   $((i * 10))s: ${st:-no state line} | pod ${pod:-?}"
  if since | grep -qE "DEVTOTEMSTATE total=2 complete=[12]"; then DONE=0; break; fi
done
verdict $DONE "a totem completed through play"

echo "[tg] step 4/5: what fired"
sleep 3   # past the once-a-second poll
CHECKS="$(tail -n +"$((WSTART+1))" "$GAME_LOG" | grep -oE "LOCATION CHECK: Home - Totem [0-9]+" | sort -u)"
[ -n "$CHECKS" ]; verdict $? "the mod sent the totem's check (${CHECKS:-none})"
mark
apsend "perf" 2
p1=$(perf_field totemPokes); s1=$(perf_field totemSetCalls)
echo "[tg]   counters now: totemPokes=${p1:-none} totemSetCalls=${s1:-none}"
[ -n "${p1:-}" ] && [ "${p1:-0}" -gt "${p0:-0}" ]
verdict $? "the game's own completion called the totemComplete setter (totemPokes ${p0:-?} -> ${p1:-?})"
if [ -n "${s1:-}" ] && [ "${s1:-0}" -gt "${s0:-0}" ]; then
  echo "[tg] MEASURED: the game also called Totem.SetTotemComplete(true) (${s0:-?} -> $s1)"
else
  echo "[tg] MEASURED: the game did not call Totem.SetTotemComplete(true) (${s0:-?} -> ${s1:-?})"
fi

echo "[tg] step 5/5: errors"
ERR=$(grep -cE "$MOD_ERROR_RE" "$GAME_LOG" 2>/dev/null); ERR=${ERR:-0}
[ "$ERR" -eq 0 ]; verdict $? "no mod errors ($ERR)"

echo "[tg] DONE: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
