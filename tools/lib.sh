# shellcheck shell=bash
#
# Shared setup for the in-game harnesses. SOURCED, never executed - no shebang,
# no execute bit.
#
# GAME_DIR is the resolved install. CW4_DIR is the documented user override
# (docs/developing.md) and stays the input.
#
# Deliberately NOT here: CMD/CFG (harnesses use both channels, so each says
# CMD="$AP_CMD" or CMD="$DEV_CMD" and a command never lands in the file the
# wrong plugin reads), send (sleeps and log acknowledgements differ per
# harness; unifying would silently retime them), verdict (its label is output a
# human reads). See the docs/developing.md paragraph "Three things are
# deliberately NOT in the library".
#
# Must stay safe to source under `set -u` (every harness) and
# `set -euo pipefail` (ci.yml's docs job), must not cd, and must print nothing
# when it works.

CW4AP_LIB_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

# The one copy of the game path. Override with CW4_DIR.
GAME_DIR="${CW4_DIR:-G:/Games/Steam/steamapps/common/Creeper World 4}"

REPO="$(cd "$CW4AP_LIB_DIR/.." && pwd)"
# A wrong REPO is silent (output goes elsewhere), so fail loudly here. ci.yml's
# docs job also asserts REPO is the checkout.
if [ ! -f "$REPO/apworld/cw4/__init__.py" ]; then
  echo "FATAL: tools/lib.sh computed REPO=$REPO, which is not the repo root." >&2
  echo "       If tools/ moved, this is the line to fix." >&2
  exit 1
fi
AP="$REPO/Archipelago"

GAME_LOG="$GAME_DIR/BepInEx/LogOutput.log"
AP_CMD="$GAME_DIR/BepInEx/cw4ap-commands.txt"
DEV_CMD="$GAME_DIR/BepInEx/cw4dev-commands.txt"
AP_CFG="$GAME_DIR/BepInEx/config/com.droha.cw4archipelago.cfg"
DEV_CFG="$GAME_DIR/BepInEx/config/com.droha.cw4devtools.cfg"
PLUGINS="$GAME_DIR/BepInEx/plugins"
PARKED="$GAME_DIR/BepInEx/plugins-disabled"

# A line the mod logged at Error level, or a tick that threw. For
# `grep -cE "$MOD_ERROR_RE" "$GAME_LOG"`.
#
# BepInEx pads the level to seven characters - "[Info   :", "[Warning:", and so
# "[Error  :CW4 Archipelago]" with TWO spaces. One copy, here; ci.yml checks it
# against real-format lines and that no harness spells it out.
MOD_ERROR_RE='\[Error +:CW4 Archipelago\]|tick failed'

# Log tailing. mark() remembers the log length; since() prints what was appended
# after it. The rewind reset is load-bearing: a relaunch gives a fresh, shorter
# LogOutput.log, and without it every later since() would print nothing.
MARK=0
mark() { MARK=$(wc -l < "$GAME_LOG" 2>/dev/null || echo 0); }
since() {
  local cur
  cur=$(wc -l < "$GAME_LOG" 2>/dev/null || echo 0)
  [ "$cur" -lt "$MARK" ] && MARK=0
  tail -n +"$((MARK+1))" "$GAME_LOG" 2>/dev/null
}

# Picking a server port, and NOT killing somebody else's server.
#
# Never start a server on, connect to, or kill whatever listens on Archipelago's
# default 38281 - that is the player's (or another project's) server. (Offline
# harnesses that write AutoConnect = false leave 38281 in the config; they never
# connect.) Pick a free port from your own range, remember the PID you started,
# and kill only that.
#
# Ranges in use: apbattery and apbattery2 38301-38380, msgbox
# 38301-38350, instance-identity 38351-38400, offline-test 38401-38500 (serves
# on 38401-38450, and takes an unused 38451-38500 port as its dead one),
# objective-backfill-test 38401-38450, retry-interval 38451-38500 (a dead port),
# span-e2e-test 38501-38550, msgfilter 38551-38600, trapboon-test 38601-38650,
# current-map-test 38651-38700.
# (msgbox, instance-identity, objective-backfill-test, offline-test,
# retry-interval and span-e2e-test still define their own copy of
# find_free_port after sourcing this file, which overrides this one.)
listening() { netstat -ano 2>/dev/null | grep "LISTENING" | grep -q ":$1 "; }
find_free_port() {
  local p
  for p in $(seq "$1" "$2"); do
    listening "$p" || { echo "$p"; return 0; }
  done
  return 1
}

# Called by the harnesses that drive the game. NOT called on sourcing, because
# span-off-parity.sh and refactor-parity.sh need the repo and the clone and no
# game at all.
require_game() {
  [ -d "$GAME_DIR" ] && return 0
  echo "FATAL: no Creeper World 4 install at $GAME_DIR" >&2
  echo "       Set CW4_DIR to your install, e.g." >&2
  echo "       CW4_DIR='D:/Steam/steamapps/common/Creeper World 4' $0" >&2
  exit 1
}
