#!/usr/bin/env bash
# Re-derive span_data.py from the live game, for all 26 SPAN maps.
#
# Every SPAN requirement is computed from per-map counts in
# apworld/cw4/span_data.py - totems, nullify targets, caches (measured by
# tools/map-dump.sh) and enabled objective slots (tools/span-survey.sh). This
# boots every map, asks the game again and compares with
# tools/span_data_compare.py: a game patch or a generator slip would otherwise
# change what a seed contains with no test failing.
#
# It needs no Archipelago server and makes no checks: it drives CW4DevTools
# directly and compares the log against the table. The randomizer stays installed
# but is configured not to connect, so it sits idle rather than being uninstalled
# and put back.
#
# Usage: tools/span-data-check.sh      (game must be CLOSED)
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

DEVCMD="$DEV_CMD"
CFG="$AP_CFG"
OUT="$REPO/.aptest/span-data-check"

GUIDS="knucracker1 knucracker2 knucracker3 knucracker4 knucracker5 knucracker6
knucracker7 knucracker8 knucracker9 knucracker10 knucracker11 knucracker12
knucracker13 knucracker14 knucracker15 knucracker16 knucracker17 knucracker18
knucracker19 knucracker20 knucrackerbonus0 knucrackerbonus1 demobonus demobonus2
demobonus3 demobonus4"

send() { printf '%s\n' "$1" > "$DEVCMD"; sleep "${2:-3}"; }

# Abort if another run is writing to the command file: write a sentinel, wait,
# check it survived. A stray run clobbers ours silently. See
# docs/in-game-testing.md "Two ways a run silently corrupts itself".
guard_command_file() {
  local target="$1" sentinel="guard-$$-$RANDOM"
  printf '%s\n' "$sentinel" > "$target"
  sleep 4
  if [ "$(cat "$target" 2>/dev/null)" != "$sentinel" ]; then
    echo "FATAL: another harness is writing to $target"
    echo "       it now contains: $(cat "$target" 2>/dev/null)"
    echo "       find the straggler and kill it, then rerun:"
    echo "       Get-CimInstance Win32_Process -Filter \"Name='bash.exe'\" | Select ProcessId,CommandLine"
    exit 1
  fi
  : > "$target"
}

# --- the player's config belongs to whoever plays this install next ----------
CFG_BAK=""
save_env() { [ -f "$CFG" ] && { CFG_BAK="$(mktemp)"; cp "$CFG" "$CFG_BAK"; }; }
cleanup() {
  taskkill //IM CW4.exe //F >/dev/null 2>&1
  [ -n "$CFG_BAK" ] && [ -f "$CFG_BAK" ] && { cp "$CFG_BAK" "$CFG"; rm -f "$CFG_BAK"; }
  echo "  (config restored)"
}
save_env
trap cleanup EXIT

echo "span-data-check: booting 26 SPAN maps and dumping their objectives"
taskkill //IM CW4.exe //F >/dev/null 2>&1; sleep 3
mkdir -p "$OUT"
rm -f "$GAME_LOG" "$DEVCMD"
guard_command_file "$DEVCMD"
# AutoConnect OFF. This measures the GAME, and a randomizer trying to reach a
# server it has not been given would only add noise to the log being read.
mkdir -p "$(dirname "$CFG")"
printf '[Connection]\nHost = localhost\nPort = 38999\nSlot = DataCheck\nPassword =\nAutoConnect = false\n\n[Missions]\nShowSpan = true\n' > "$CFG"

( cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 & )
sleep 16

n=0
total=$(printf '%s\n' $GUIDS | wc -w)
for guid in $GUIDS; do
  n=$((n + 1))
  echo "[span-data-check] map $n/$total: $guid"
  send "span:boot $guid" 11
  send "ada:close" 2
  send "obj:dump" 4
done

cp "$GAME_LOG" "$OUT/log.txt"
taskkill //IM CW4.exe //F >/dev/null 2>&1; sleep 2

echo "span-data-check: comparing against apworld/cw4/span_data.py"
py -3.13 "$REPO/tools/span_data_compare.py" "$OUT/log.txt"
