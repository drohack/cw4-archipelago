#!/usr/bin/env bash
# Does construction draw from the energy store, and does CW4DevTools'
# energy:build show it?
#
# Three fresh boots of Home (story2), each with a rift lab landed through
# build: and the store lowered to about 20 so it has room to rise:
#
#   control   nothing under construction: how fast the store rises on its own
#   spawned   energy:build Cannon - a Cannon spawned unfinished beside the lab
#   placed    build:Cannon - a Cannon placed through the game's own build path
#
# Each window reads the DEVENERGY watch lines (the store every ~2 s) and takes
# last minus first. A case draws from the store when it rises at least 2 less
# than the control. Asserted: the control rises, and the placed Cannon draws -
# the fact the "+storage" item's design rests on (docs/research-findings.md
# "And the energy is genuinely SPENT"). Reported, not asserted: whether the
# spawned Cannon draws, which settles whether energy:build can show it.
#
# Cheats: instant build OFF (construction must take packets) and infinite
# resources OFF; indestructible and freeze creeper ON, so the creeper cannot
# eat the lab or the Cannon mid-window. The randomizer stays installed, offline,
# for item: (the Cannon unlock) and ada:close.
#
# Usage: tools/energy-draw-test.sh      (game must be CLOSED; needs CW4DevTools
#        and CW4ApDebug installed beside the mod)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

LAB_X=145; LAB_Y=91          # Home's cache; the lab lands on the legal cell nearest it
DRAW_MIN=2                   # store units a case must lag the control by

PASS=0; FAIL=0
verdict() { if [ "$1" = 0 ]; then PASS=$((PASS+1)); echo "[ed] PASS: $2"; else FAIL=$((FAIL+1)); echo "[ed] FAIL: $2"; fi; }
apsend()  { printf '%s\n' "$1" > "$AP_CMD";  sleep "${2:-3}"; }
devsend() { printf '%s\n' "$1" > "$DEV_CMD"; sleep "${2:-3}"; }
wait_since() { local i; for i in $(seq 1 "$2"); do since | grep -q "$1" && return 0; sleep 2; done; return 1; }
# The store values the watch logged since the last mark, oldest first.
stores() { since | grep -oE "DEVENERGY watch t-[0-9]+s store=-?[0-9.]+" | grep -oE "store=-?[0-9.]+" | cut -d= -f2; }
# A booted mission is paused under two owners and ADA re-pauses it, so clear
# both repeatedly (proven: booted-mission-pause-owners,
# docs/proven-requirements.json).
run_for() { local i; for i in $(seq 1 "$1"); do apsend "ada:close" 1; devsend "sim:run" 1; done; }

trap 'taskkill //IM CW4.exe //F >/dev/null 2>&1' EXIT

echo "[ed] step 0/4: clean slate, offline config, cheats pinned"
taskkill //IM CW4.exe //F >/dev/null 2>&1; sleep 2
rm -f "$AP_CMD" "$DEV_CMD"
rm -rf "$HOME/Documents/My Games/creeperworld4/archipelago/slots" \
       "$HOME/Documents/My Games/creeperworld4/archipelago/last-session.json"
cat > "$AP_CFG" <<CFGEOF
[Connection]
Host = localhost
Port = 38999
Slot = EnergyDraw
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
devsend "set:instantbuild=off" 2
devsend "set:infiniteresources=off" 2
devsend "set:indestructible=on" 2
devsend "set:freezecreeper=on" 2
devsend "set:allbuildings=off" 2
apsend "item:Mission Unlock: Home" 2
apsend "item:Cannon" 2

# One case: fresh boot, land the lab, lower the store, run the action, then
# watch. Prints the rise and leaves it in RISE.
RISE=""
measure() {
  local tag="$1" action="$2"
  echo "[ed] case $tag: boot story2"
  mark
  devsend "boot:story2" 22
  wait_since "DEVCMD boot: story2" 10 || { echo "[ed]   boot did not log"; RISE=""; return; }
  run_for 2
  mark
  # A lab needs a footprint, and the nearest one on Home is 20 cells from the
  # cache (proven: home-riftlab-nearest-legal-cell), so ask the scan for it.
  devsend "build:scan riftlab $LAB_X $LAB_Y" 5
  local at; at="$(since | grep -oE "DEVCMD build scan riftlab: nearest legal to \([0-9]+,[0-9]+\) is \([0-9]+,[0-9]+\)" | tail -1 | grep -oE "is \([0-9]+,[0-9]+\)" | grep -oE "[0-9]+,[0-9]+")"
  local lx="${at%,*}" ly="${at#*,}"
  [ -n "$at" ] || { echo "[ed]   no legal rift lab cell found"; RISE=""; return; }
  devsend "build:riftlab $lx $ly" 5
  since | grep -E "DEVCMD build riftlab" | tail -1 | sed 's/^.*DEVCMD/[ed]   DEVCMD/'
  since | grep -q "DEVCMD build riftlab at ($lx,$ly): legal=True built=True" \
    || { echo "[ed]   the rift lab did not land"; RISE=""; return; }
  run_for 4
  # Lower the store to about 20 so a rise is not cut off by the ceiling.
  mark
  devsend "energy:gen 0" 1
  run_for 3
  local s; s="$(stores | tail -1)"
  if [ -n "$s" ]; then
    local cut; cut="$(py -3.13 -c "import sys; s=float(sys.argv[1]); print('%.1f' % (20 - s) if s > 25 else '0')" "$s")"
    [ "$cut" != "0" ] && devsend "energy:give $cut" 1
    echo "[ed]   store was $s, lowered by ${cut#-}"
  fi
  mark
  case "$action" in
    none) ;;
    spawned)
      devsend "energy:build Cannon" 2
      since | grep -E "DEVENERGY build Cannon" | tail -1 | sed 's/^.*DEVENERGY/[ed]   DEVENERGY/'
      ;;
    placed)
      local cx=$((lx + 5)) cy=$((ly + 3))
      devsend "build:Cannon $cx $cy" 4
      if since | grep -q "DEVCMD build Cannon at ($cx,$cy): legal=False"; then
        local alt2; alt2="$(since | grep -oE "DEVCMD build nearest legal cell: \(([0-9]+),([0-9]+)\)" | tail -1 | grep -oE "[0-9]+,[0-9]+" | tr ',' ' ')"
        [ -n "$alt2" ] && devsend "build:Cannon $alt2" 4
      fi
      since | grep -E "DEVCMD build Cannon" | tail -1 | sed 's/^.*DEVCMD/[ed]   DEVCMD/'
      ;;
  esac
  devsend "energy:gen 0" 1
  run_for 10
  local vals; vals="$(stores | tr '\n' ' ')"
  echo "[ed]   $tag store over the window: ${vals:-none}"
  RISE="$(stores | py -3.13 -c "import sys; v=[float(x) for x in sys.stdin.read().split()]; print('%.1f' % (v[-1]-v[0]) if len(v) >= 3 else '')")"
  echo "[ed]   $tag rise: ${RISE:-not measured}"
}

echo "[ed] step 1/4: control - nothing under construction"
measure control none; R_CONTROL="$RISE"
[ -n "$R_CONTROL" ] && py -3.13 -c "import sys; sys.exit(0 if float(sys.argv[1]) > 0 else 1)" "$R_CONTROL"
verdict $? "control: the store rises on its own (rise ${R_CONTROL:-none})"

echo "[ed] step 2/4: spawned - energy:build Cannon"
measure spawned spawned; R_SPAWNED="$RISE"
since | grep -q "DEVENERGY build Cannon: placed=True isBuilding=True"
verdict $? "spawned: energy:build placed an unfinished Cannon"

echo "[ed] step 3/4: placed - build:Cannon through the game's build path"
measure placed placed; R_PLACED="$RISE"
since | grep -qE "DEVCMD build Cannon at \([0-9]+,[0-9]+\): legal=True built=True"
verdict $? "placed: build: placed a Cannon"

echo "[ed] step 4/4: compare against the control"
draws() { py -3.13 -c "import sys; c,x,m=map(float,sys.argv[1:4]); sys.exit(0 if c - x >= m else 1)" "$1" "$2" "$DRAW_MIN"; }
if [ -n "$R_CONTROL" ] && [ -n "$R_PLACED" ]; then draws "$R_CONTROL" "$R_PLACED"; r=$?; else r=1; fi
verdict $r "construction through build: draws from the store (control +${R_CONTROL:-?}, placed +${R_PLACED:-?})"
if [ -n "$R_CONTROL" ] && [ -n "$R_SPAWNED" ]; then
  if draws "$R_CONTROL" "$R_SPAWNED"; then
    echo "[ed] MEASURED: energy:build's Cannon DOES draw from the store (control +$R_CONTROL, spawned +$R_SPAWNED)"
  else
    echo "[ed] MEASURED: energy:build's Cannon does NOT draw from the store (control +$R_CONTROL, spawned +$R_SPAWNED)"
  fi
else
  echo "[ed] MEASURED: energy:build not measured (control ${R_CONTROL:-none}, spawned ${R_SPAWNED:-none})"
fi
ERR=$(grep -cE "$MOD_ERROR_RE" "$GAME_LOG" 2>/dev/null); ERR=${ERR:-0}
[ "$ERR" -eq 0 ]; verdict $? "no mod errors ($ERR)"

echo "[ed] DONE: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
