#!/usr/bin/env bash
# Resolve the game's real unit names. Build-pane keys (porterAvailable ->
# "porter"), unit names (the keys of UnitData.unitConstants) and data names
# (GetDataName(), lowercased) are different name spaces, and code comparing a
# build-pane key against GetDataName() silently skips that building.
#
# Logs the build ghosts (every build button owns a UnitBuildGhost, found with
# FindObjectsOfTypeAll, so nothing has to be built or unlocked; their prefabs
# carry no UnitManager, so they give no data name - docs/research-findings.md
# "Two oracles that do NOT work"), dumps the UnitData.unitConstants registry
# and the CMOD GUIDs, and checks candidate names with spawn:. Results:
# docs/research-findings.md, "A fourth name space" and "The 88-name registry,
# dumped".
#
# Usage: tools/names-probe.sh          (game must be CLOSED)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

CMD="$GAME_DIR/BepInEx/cw4dev-commands.txt"      # dev tools channel, not the randomizer's
OUT="${TEMP:-/tmp}/cw4-names-probe.txt"

# Restore the dev-tools config on exit: AllBuildings is turned on below (to
# load every build ghost) and would otherwise force every later harness's
# availability flags.
DEV_CFG_BAK="${TEMP:-/tmp}/cw4-names-probe-devcfg.bak"
[ -f "$DEV_CFG" ] && cp "$DEV_CFG" "$DEV_CFG_BAK"
restore_dev_cfg() {
  if [ -f "$DEV_CFG_BAK" ]; then
    cp "$DEV_CFG_BAK" "$DEV_CFG"
    rm -f "$DEV_CFG_BAK"
    echo "  (dev tools config restored)"
  fi
}
trap restore_dev_cfg EXIT
send() { printf "%s\n" "$1" > "$CMD"; sleep "${2:-2}"; }

echo "[setup 1/3] game closed, dev tools channel"
taskkill //IM CW4.exe //F >/dev/null 2>&1; sleep 2
rm -f "$CMD"

echo "[setup 2/3] launching"
cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 &
for i in $(seq 1 60); do grep -q "Dev Tools loaded" "$GAME_LOG" 2>/dev/null && break; sleep 2; done

# story12 is where Farsite grants the Porter, so its button and ghost are the
# most likely to exist. AllBuildings on so every ghost is loaded regardless.
echo "[setup 3/3] booting story12 (Archon - the mission that grants Porter)"
send "boot:story12" 26
send "ada:close" 3
send "set:allbuildings=on" 3
send "dump" 5

: > "$OUT"
echo "== build ghost names (registry names; the prefabs carry no UnitManager, so no data name) =="
grep "DEVTOOLS build ghosts" "$GAME_LOG" | tail -1 | tr '  ' '\n' | grep -- "->" | sort | tee -a "$OUT"

echo
echo "== the UnitData.unitConstants registry (docs/research-findings.md \"The 88-name registry, dumped\") =="
grep "DEVTOOLS ENEMY=false" "$GAME_LOG" | tail -1 | tee -a "$OUT"

echo
echo "== CMOD units (airship/bertha/sweeper report GUIDs, not names) =="
grep "DEVTOOLS cmods" "$GAME_LOG" | tail -2 | tee -a "$OUT"

# Independent confirmation: spawn takes the REAL name and says so when it is not.
echo
echo "== spawn oracle: does each candidate name actually exist? =="
for n in DeliveryPad DeliveryDrone StoragePad Stash Reactor Collector Porter Strider Workall Transformer Max; do
  send "spawn:$n 1" 3
  line=$(grep "DEVCMD spawn $n:" "$GAME_LOG" | tail -1)
  echo "  ${line#*DEVCMD }" | tee -a "$OUT"
done

echo
echo "== units actually on the map (data name + whether the cheats own it) =="
send "dump" 4
grep "DEVTOOLS units on map" "$GAME_LOG" | tail -1 | tee -a "$OUT"

echo
echo "== anything building that the player filter rejects (names the gap) =="
grep -c "is building but is not in the player list" "$GAME_LOG"

taskkill //IM CW4.exe //F >/dev/null 2>&1
echo "Saved: $OUT"
