#!/usr/bin/env bash
# Puts the mission map into a KNOWN state and screenshots it, so the map can be
# checked with an eye rather than only from log lines.
#
# The log cannot show the map: a planet flashing between its sphere and its
# locked "?", or a green icon for an objective that is not a check in this slot,
# is only visible in a picture.
#
# EXPECTED RESULT (assert this against the screenshot):
#   Farsite       sphere, 2 icons, both GREEN: collect then TOTEMS
#                 (vanilla draws one TOTEMS icon on a mission with no totems;
#                  the mod reconciles icons to the checks and draws
#                  "Farsite - Custom" with the totems icon on purpose - see
#                  ObjectiveIcons.IconAlias. No stray quad may sit at the
#                  container origin, and the two must be spaced like every other
#                  planet's.)
#   Home          sphere, 3 icons: nullify GREEN, totems GREEN, collect GREY
#                 (its Cache 1 is checked, the rest are open)
#   Not My Mars   sphere, 3 icons, ALL GREY (everything checked)
#   every other planet   the locked "?" and no icons
#
# Yellow (reachable, out of logic) cannot be produced here: it needs logic hints
# from slot data, which only a real generated seed provides.
#
# Usage: tools/map-visual-check.sh      (game must be CLOSED)
#        The screenshot path is printed at the end. Delete it after reading.
set -u

. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game
CMD="$AP_CMD"
SHOT="$GAME_DIR/ap_map.png"
send() { printf "%s\n" "$1" > "$CMD"; sleep 2; }
taskkill //IM CW4.exe //F >/dev/null 2>&1; sleep 2
rm -f "$CMD" "$SHOT"
cd "$GAME_DIR" && ./CW4.exe > /dev/null 2>&1 &
sleep 15

# The intended state, so the screenshot has a right answer.
# Unlocked: Farsite, Home, Not My Mars. Everything else locked - but this
# harness neither clears the slot cache nor writes a config, so it runs on
# whatever config is installed and, with no server reachable, starts from the
# last slot played - other planets may be unlocked
# (docs/in-game-testing.md "A harness that reaches no server inherits the last
# slot played").
send "item:Mission Unlock: Farsite"
send "item:Mission Unlock: Home"
send "item:Mission Unlock: Not My Mars"
# Farsite: two caches and a custom objective, untouched -> both GREEN.
# This is the mission whose authored icon set is WRONG (the map draws a totems
# icon and the mission has no totems), so registering both kinds is what
# exercises the icon reconcile: one marker retextured, one added.
send "loc:add Farsite - Cache 1"
send "loc:add Farsite - Cache 2"
send "loc:add Farsite - Custom"
# Home: cache done, totems and nullify open     -> Cache GREY, others GREEN
for l in "Home - Cache 1" "Home - Totem 1" "Home - Totem 2" "Home - Nullify 1"; do send "loc:add $l"; done
send "check:Home - Cache 1"
# Not My Mars: everything done                  -> all GREY
for l in "Not My Mars - Cache 1" "Not My Mars - Totem 1" "Not My Mars - Totem 2" \
         "Not My Mars - Totem 3" "Not My Mars - Totem 4" "Not My Mars - Nullify 1" \
         "Not My Mars - Nullify 2"; do send "loc:add $l"; send "check:$l"; done

send "story:open"
sleep 6
send "diag:watch 15"
sleep 4
send "glyphs:dump"
sleep 3
send "shot:$SHOT"
sleep 5
echo "--- glyph colours"
grep "DEBUG GLYPHS:" "$GAME_LOG" | tail -25
echo "--- flashes during the still frame"
grep -c "DIAG FLASH" "$GAME_LOG"
echo "--- shot"
ls -l "$SHOT" 2>/dev/null || echo "NO SHOT"
taskkill //IM CW4.exe //F >/dev/null 2>&1
