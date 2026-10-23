#!/usr/bin/env bash
# Collects an info cache FOR REAL, without a human - the game collecting it
# because a network reached it, not cache:destroy faking the consequence - on
# every campaign mission with a required Collect objective, one boot per cache.
#
# What makes it work:
#   - build: drives the game's own UnitBuildGhost (SetPosition then Build), so
#     the units are real; spawn: units are not -
#     proven: spawned-units-not-adopted (docs/proven-requirements.json).
#   - A booted mission is paused twice over, so the loop clears both pauses
#     repeatedly - proven: booted-mission-pause-owners
#     (docs/proven-requirements.json).
#   - Tower range is 3D, so build:chain hops six by default and halves a hop
#     that does not close the gap (DevCommands.Chain) -
#     proven: tower-range-is-3d (docs/proven-requirements.json).
#
# Usage: tools/cache_autotest.sh [--instant] [storyN ...]   (game must be CLOSED)
#
#   --instant   finish every tower the moment it is placed. OFF by default,
#               because an instantly-finished tower can collect a cache in the
#               one frame before the creeper kills it - which is a pickup no
#               player gets. With it off the lab has to send packets, and a
#               tower that cannot be built in creep simply never finishes.
#               Worth running both ways when a map's verdict is surprising.
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game

# WHAT THIS HARNESS CAN AND CANNOT TELL YOU. Read this before believing a PASS.
#
# It force-places a lab on whatever cell the game will accept (and with
# --instant skips build time) - which skips part of what a real playthrough has
# to do to get there. So a PASS means "a network that reaches this cache
# collects it". It does NOT mean "a player can reach this cache", and randomizer
# logic must never be derived from it.
#
# The line falls in a specific and measurable place, and the two halves are
# constantly confused:
#
#   BURIED under terrain   The game refuses collection outright, unaided. A Terp
#                          is genuinely required. obj:dump prints `buried True` by
#                          comparing the cache's cellHeight against
#                          World.GetTerrain at its own cell.
#   COVERED in creep       A lab and a line of towers cannot take these, because
#                          you cannot hold ground in creep without fighting it
#                          back. obj:dump prints the creeper depth on the cell.
#
# The cheats are OFF (instant build only with --instant): with the creeper
# frozen and units indestructible, a cache sitting in creep reads as
# collectable with nothing but a rift lab and towers, which play does not
# allow.
#
# So the question is: "is this cache trivially reachable at tick zero, with
# nothing but a rift lab and towers?" The lab lands on the nearest cell the game
# ACCEPTS (a footprint test, not a safety one), so on a hostile map it may be
# eaten - the correct answer: that cache's logic requirements matter.
#
# Sequence is the shape to keep in mind: one cache under creep, the other under
# creep AND land, and no lab site near either. Both must fail.
#
# Every campaign mission whose REQUIRED objectives include Collect, from
# apworld/cw4/locations.py REQUIRED_OBJECTIVES. story1, story6, story8 and
# story20 have no Collect requirement and are not here.
DEFAULT_MISSIONS="story2 story3 story4 story5 story7 story9 story10 story11 \
story12 story13 story14 story15 story16 story17 story18 story19"
INSTANT=off
if [ "${1:-}" = "--instant" ]; then INSTANT=on; shift; fi
MISSIONS="${*:-$DEFAULT_MISSIONS}"

SHOTS="$REPO/.aptest/cache-autotest"
rm -rf "$SHOTS"; mkdir -p "$SHOTS"

pass=0; fail=0
# A FAIL gets a screenshot - the log cannot show the board. shot: needs a
# WINDOWS path (an MSYS one logs success and writes nothing).
check() { if [ "$2" = "0" ]; then echo "  PASS  $1"; pass=$((pass+1));
          else echo "  FAIL  $1"; fail=$((fail+1))
               apsend "shot:$(cygpath -w "$SHOTS")\\$m.png" 6
               echo "        board: $SHOTS/$m.png"; fi }
apsend()  { printf '%s\n' "$1" > "$AP_CMD";  sleep "${2:-3}"; }
devsend() { printf '%s\n' "$1" > "$DEV_CMD"; sleep "${2:-3}"; }
collected() { grep -oE "mustCollect=[0-9]+/[0-9]+" "$GAME_LOG" | tail -1; }

# One run at a time, enforced: two runs share one game and one command file
# and produce wrong data, not a crash (docs/in-game-testing.md "Two ways a run
# silently corrupts itself"). mkdir is the atomic test in POSIX sh; the trap
# releases it however this exits.
LOCK="$REPO/.aptest/cache-autotest.lock"
mkdir -p "$REPO/.aptest"
if ! mkdir "$LOCK" 2>/dev/null; then
  echo "FATAL: another cache_autotest is running (or died holding $LOCK)" >&2
  exit 1
fi
trap 'rmdir "$LOCK" 2>/dev/null; taskkill //IM CW4.exe //F >/dev/null 2>&1' EXIT

taskkill //IM CW4.exe //F >/dev/null 2>&1; sleep 2
rm -f "$AP_CMD" "$DEV_CMD"

# ASSERT THE DEPLOYED PLUGIN IS CURRENT. dotnet cannot overwrite the DLL while
# the game holds it, and the copy failure is a build error that scrolls past -
# so a run can silently exercise the previous build and blame the change under
# test.
built="$REPO/src/CW4DevTools/bin/Debug/CW4DevTools.dll"
live="$GAME_DIR/BepInEx/plugins/CW4DevTools/CW4DevTools.dll"
if [ -f "$built" ] && ! cmp -s "$built" "$live"; then
  echo "FATAL: $live is not the plugin you just built - rebuild with the game closed" >&2
  exit 1
fi
cat > "$AP_CFG" <<CFGEOF
[Connection]
Host = localhost
Port = 38999
Slot = CacheAuto
Password =
AutoConnect = false
[Missions]
ShowSpan = false
[Debug]
DebugCommands = true
CFGEOF

( cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 & )
sleep 17

# Set every cheat EXPLICITLY. set: writes the DevTools config, which persists
# across runs, so an unset cheat is whatever the last session happened to
# leave.
devsend "set:instantbuild=$INSTANT" 2
devsend "set:infiniteresources=off" 2
devsend "set:indestructible=off" 2
devsend "set:freezecreeper=off" 2

# One run per cache, not per mission: two caches on one map routinely differ
# (rules.py keys requirements per cache), and build:chain lands at most one rift
# lab per mission, so each cache gets a fresh boot and a chain aimed at its own
# cell.
for m in $MISSIONS; do
  echo "== $m =="
  devsend "boot:$m" 22
  apsend "ada:close" 2
  devsend "sim:pause" 3

  mark
  devsend "obj:dump" 5

  # DID THE BOOT ACTUALLY TAKE? Asserting this is what turns "two harnesses are
  # fighting over one game" from a day of wrong numbers into one loud line. The
  # mission name comes from the same obj:dump the caches do, so the cells below
  # cannot belong to a different map than the one named here.
  on="$(since | grep -oE "DEVOBJ mission=[a-z0-9]+" | tail -1 | cut -d= -f2)"
  if [ "$on" != "$m" ]; then
    echo "  FAIL  $m: booted but the game is on '${on:-nothing}' - aborting the sweep" >&2
    fail=$((fail+1))
    break
  fi

  caches="$(since | grep -oE "DEVOBJ infocache .* creeper [0-9]+ retrieved False" | sed -E 's/.*cell \(([0-9]+),([0-9]+)\).*buried (True|False) creeper ([0-9]+).*/\1 \2 \3 \4/')"
  if [ -z "$caches" ]; then
    echo "  ----  $m has no cache to collect"
    continue
  fi

  n=0
  while read -r cxx cyy bur crp; do
    [ -z "${cxx:-}" ] && continue
    n=$((n+1))
    tag="$m cache $n at ($cxx,$cyy)"

    # Fresh boot per cache: the lab is already down from the previous one.
    if [ "$n" -gt 1 ]; then
      devsend "boot:$m" 22
      apsend "ada:close" 2
      devsend "sim:pause" 3
    fi

    mark
    apsend "counts:dump" 4
    before="$(collected)"

    mark
    devsend "build:chain $cxx $cyy" 8
    chain="$(since | grep -oE "DEVCMD build chain: lab .*" | tail -1)"
    # Measure how close the chain got: a clear cache cell can sit behind
    # drowned ground, so the route is part of the question.
    reach="$(printf '%s' "$chain" | grep -oE "[0-9]+ from" | grep -oE "[0-9]+")"
    [ -z "$reach" ] && reach=999
    if [ -z "$chain" ]; then
      echo "  $tag: build:chain said nothing - no lab site reachable?"
    else
      echo "  $tag: $chain"
    fi

    apsend "ada:close" 2
    devsend "sim:run 4" 3
    after="$before"
    for _ in 1 2 3 4 5 6; do
      sleep 8
      apsend "ada:close" 2
      devsend "sim:run 4" 2
      apsend "counts:dump" 3
      after="$(collected)"
      [ "$after" != "$before" ] && break
    done

    echo "  $tag: $before -> $after  (buried=$bur, creeper $crp, chain got within $reach)"
    if [ "$bur" = "True" ]; then
      [ "$after" = "$before" ]
      check "$tag: buried under land, correctly NOT collected without a Terp" $?
    elif [ "$crp" -gt 0 ]; then
      [ "$after" = "$before" ]
      check "$tag: sitting in creeper, correctly NOT collected by towers alone" $?
    elif [ "$reach" -gt 11 ]; then
      # Out of tower range means the chain never got there, so the cache was
      # never offered to the network. Not collecting is the only correct
      # outcome, and the interesting part is the number: the route is blocked.
      [ "$after" = "$before" ]
      check "$tag: route blocked, chain stalled $reach cells out, correctly NOT collected" $?
    else
      [ "$after" != "$before" ]
      check "$tag: clear ground and in reach, the network collected it" $?
    fi
  done <<CACHEEOF
$caches
CACHEEOF
done

echo
echo "cache_autotest: $pass passed, $fail failed (instantbuild=$INSTANT)"
[ "$fail" -eq 0 ]
