# Backlog

Reports and loose ends worth looking into later. Each entry says where it came
from, what is known, and what is only suspected. Move an entry out (to a fix, a
design doc, or a "won't fix" note) once it is resolved.

---

## Universal Tracker shows "Home - Cache 1" in logic without Home unlocked

**Source:** a player comment while starting a multiworld (reported 2026-10-04).
Their words:

> I'm starting up a multiworld to try things out, Universal Tracker is saying
> Home - Cache 1 is available, despite not having the Home mission unlocked.
> Not sure if that's UT being wrong, or a logic error.

**What we have:** only that comment. No logs, no seed, no yaml, and no list of
which missions they had unlocked.

**Generator side looks right.** Every location is created in its own mission's
region (`apworld/cw4/locations.py`, `create_all_locations`), and that region is
connected from Menu with no rule only when the mission is a starter; otherwise
it needs `Mission Unlock: <title>` (`apworld/cw4/regions.py`). So the real seed
can only have "Home - Cache 1" in logic before the Home unlock if Home is one
of that seed's starter missions, and a starter mission is unlocked in game.

**Likely cause: Universal Tracker re-rolls the starters.** UT works by
regenerating the world on the player's side. Without an `interpret_slot_data`
hook it gets no state from the real seed, so it runs `generate_early` with its
own random:

- `roster.starter_missions` draws the starters from `STARTER_ELIGIBLE` with
  `world.random` (`apworld/cw4/roster.py`). Home (mission 2) is eligible, so
  UT's copy can easily start with Home while the real seed does not.
- With `span_missions` on, `roster.mission_roster` is also random, so UT could
  be tracking a different set of 20 missions as well.
- The apworld has no `interpret_slot_data` or `ut_can_gen_without_yaml` today.
  `docs/design/2026-08-26-ap-feature-comparison.md` already recorded "no UT"
  and filed UT support under "Later".

The values UT would need are already in slot data: `starter_missions` and
`mission_roster` (as map guids). Titles are not sent - `mission_titles` was
dropped in 0.2.2 because nothing read it - but UT runs the apworld itself, so
it has the title tables. That is unverified as a diagnosis until it is
reproduced.

**To look into:**

1. Reproduce: generate a seed, connect UT, and compare what UT marks reachable
   against the seed's spoiler log. Check whether UT's starters match the
   spoiler's.
2. If they differ, add UT support: `interpret_slot_data` returning the
   starters and roster, and have `generate_early` use those instead of rolling
   when UT passes them back (`re_gen_passthrough`). Look at how other
   apworlds do it (TUNIC is noted in the comparison doc) and check the
   current UT docs for the hook names, rather than going from memory.
3. Check whether anything else in `generate_early` is random and matters to
   logic: `opening.force_early_mission` / `force_early_weapon` and the
   bootstrap path in `needs_bootstrap` only affect item placement, which UT
   reads from the server, but confirm that.
4. If the starters do match, it is a real logic bug: find which rule lets the
   Home region in without its unlock.
5. Until UT support lands, the README could say that UT is not supported yet
   and may show wrong reachability.

---

## All-CW4 multiworld: `non_local_items` on CW4 progression cannot generate

**Source:** design review of the early-items fix, 2026-10-06. Found by reading
the code; not reproduced.

When every player is Creeper World 4, `opening.place_own_progression` places all
of a player's progression into that player's own locations. Archipelago's
locality rules forbid a `non_local_items` item from its own world, so a player
who lists, say, `Cannon` under `non_local_items` in an all-CW4 multiworld would
make every one of the 8 attempts fail and generation stop with a FillError.
Excluding every location reachable at the start fails the same way.

**To look into:** reproduce with two CW4 yamls, one listing `non_local_items:
[Cannon]`. If it fails, have the own fill leave a player's non-local items in
the pool for Archipelago's fill, or stand down for that player.

---

## Audit scripts that no longer measure what they say

**Source:** exploration for `tools/audit/earlysweep.py`, 2026-10-06.

- `tools/audit/realfillrate.py` and `tools/audit/bootstrapcheck.py` set options
  AFTER `generate_early` has run, so anything `generate_early` reads
  (`logic_difficulty`, `starter_missions`, `span_missions`, `early_weapon`) is
  at its default during the early-item and bootstrap decisions. The "casual"
  variant of realfillrate makes those decisions under standard logic.
- `tools/audit/mixed.py` and `tools/audit/repro.py` still default to
  `starter_missions: 1`, which is below the option's range since 2026-09-03,
  so every seed fails before measuring anything. `earlysweep.py` covers what
  mixed.py was for.
- `tools/audit/funnel.py` prints `early_items`; this world only writes
  `local_early_items`.
- `realfillrate.py` calls `fulfills_accessibility()` bare, which raises a
  FillError under `__debug__` instead of returning False, so one stranded seed
  would end the run rather than be counted.
- `tools/audit/funnel.py` diagnoses a freshly generated world at the same
  options, not the seed that failed.
- `tools/audit/derive.py` builds its result dict with the key `"erns"` twice,
  so the second value silently replaces the first.
- `tools/audit/repro.py` cannot replay a casual seed: its yaml sets only
  `starter_missions`, not `logic_difficulty`, so a seed that failed under
  casual logic is regenerated under standard logic. That is why
  `tools/audit/casualrate.py` points at `tools/audit/repro_casual.py`, which
  forces casual only after `generate_early`, so its RNG stream differs from the
  test base and a seed may not reproduce there either. Letting repro.py take
  `logic_difficulty` would give a casual failure a faithful replay.

---

## Code bugs found by the comment and doc review

**Source:** the multi-agent comment/doc verification, 2026-10-22. Each was
found by reading the code against its comments and confirmed by independent
verifiers, but none has been reproduced in the game or fixed: verify before
changing anything. Grouped by where the code ships.

**The mod (ships to players):**

- `TrapEffects.Drain` and `TrapEffects.Stun` walk `gs.units` only, so the
  airship (in `gs.flyingUnits`) is never drained or stunned.
  `BoonEffects.Resupply` walks both through `BoonEffects.AllUnits`.
- `EnergyGranter.Tick` adds `perSecond * Time.deltaTime`, which probably keeps
  accruing while the game is paused. Unverified in game.
- `SaveArchiver.MoveDirContents` deletes a same-named entry already at the
  destination before moving, so a name clash overwrites an archived save.
- Founders' Nullify marker can read green while "Founders - Nullify 11" (the
  neutron reactor) is still held by the finale gate: slot_data
  `location_requirements` carries no Mission Beaten count, so `TrackerView`
  colours that marker by items alone. Only the Custom marker is forced red.
- `TrackerRules.MissionStatus` is called only by tests (`TrackerView` never
  uses it), and its comment describes a planet display that does not exist.
  Shipped code should not exist for tests alone: remove it or wire it in.
- `ApClient.OnServerChecked` calls `Persist()` only when `ReconcileChecked`
  changed the checked set, not when only the pending list changed. Low
  priority.

**Release and test tooling:**

- `tools/check_release.py` `check_dev_plugins` accepts a `[BepInPlugin]`
  version given as a reference (`Plugin.Version`) without comparing it to the
  csproj version, so the two dev plugins' versions are never checked.
- `tools/span-e2e-test.sh` step 8 reads `SAVED`, which is set only when
  CW4DevTools is installed; under `set -u` the run aborts there without it.
- `tools/apbattery.sh` asserts Not My Mars (story3) is locked, but story3 is
  starter-eligible, so the result depends on the seed.
- `tools/eventdriven-test.sh` step 3 counts logged scans only; an empty scan is
  never logged, so a per-frame poll on the menu would still pass.
- `tools/seed_battery.py`: the two "min starters" configurations set
  `starter_missions: 2`, which is the default, so they repeat the default runs.

**Debug plugin and CW4DevTools (never ship):**

- `DebugChannel.LoadSave` parses an index argument and never uses it; any number
  loads the first load row.
- `DebugChannel.MinimapDump` uses `RectTransform.GetWorldCorners`, which the
  `ScreenRect` comment says returns zeros under IL2CPP.
- `DevCommands.AllPlayerUnits` is not filtered to the player, so `energy:`
  supply/eff/ammo also touch hostile units.
- `DevCommands` `TotemWares` and `DumpUnits` probe ware slots 0 to 15 only, so
  they never see liftic (30) or arg (29).
- The `energy:cap` probe reads the `energyStore` mirror back, not the capacity.
  Its log lines now say so (`DEVENERGY store probe`, `measured store=`); the
  command is still named `cap`.
- CW4DevTools: nothing reloads the .cfg (no file watcher, no `Config.Reload()`),
  so hand edits apply only after a restart; with `ShowOverlay` turned off, an
  overlay already on screen probably stays.

**Tests that do not test what they say (`apworld/cw4/test`, Core tests):**

- Access tests: `test_alternatives_do_not_inherit_prerequisites` asserts a
  retired name is absent (vacuous); `test_archon_needs_nullifier_and_shield`
  never uses its `missing` loop variable; `test_a_porter_routes_around_it_too`
  no longer has a liftic clause to route around; the Shattered third-totem test
  exists twice; retired "Greenar Refinery" still sits in several
  `collect_all_but` lists.
- Option tests: `TestBoonPadding.test_padding_does_not_override_an_explicit_option`
  sets no option; `test_traps_are_about_half_the_leftovers` subtracts 46 where
  the default is 45; two own-fill-off tests are the same test; unused `items`
  imports; `TestEarlyWeaponWithOneStarter` now configures two starters.
- Core: `FinaleTrackerTests.OtherMissions_AreUnaffectedByTheGate` never reads
  another mission's status; `SessionReconcileTests` uses "Ammo Cache", which is
  not an item name; `TrapNames_MatchTheApworld` compares hard-coded strings, not
  the apworld.

---

## Harness checks that cannot fail

**Source:** the program-text review, 2026-10-22. Each check below passes
whether or not the thing it is named for happened. Their labels were corrected
to say what they really check; what they check was left alone, because
tightening any of them can turn a passing run into a failing one and wants its
own look. Verify the proposed tightening against a real run before adopting it.

- `tools/devtools-test.sh`, the AllBuildings raw-write on/off cycle (the
  `set:allbuildings` writes after `sim:run 1`). It greps the whole
  `LogOutput.log` for `AllBuildings off - restored`, a line the earlier
  "restored on release" check already requires, so it passes even if the raw
  cycle restores nothing. Tightening: `mark` before the cycle and
  `since | grep -q "AllBuildings off - restored"`, so only that cycle counts.
- `tools/span-e2e-test.sh` step 5, "the map title is in the server log". It
  greps the server log for the bare SPAN map title, and step 4's
  `/send ... Mission Unlock: <title>` cheat has already written that title to
  the same log (`Cheat console: sending "Mission Unlock: Forgotten Fortress"`),
  so it cannot fail. Tightening: poll the server log for up to 10 seconds for
  the server's location form, `grep -qF "($SPAN_TITLE - " "$SRV_LOG"`.
- `tools/span-e2e-test.sh` step 5, "some LOCATION CHECK followed objective:0".
  It accepts ANY check. The first to match is usually `<map> - Mission
  Complete`, sent on the win; the objective's own `<map> - Nullify N` checks
  follow about a second later through the once-a-second poll, and nothing
  waits for them. Tightening: also wait for
  `LOCATION CHECK: $SPAN_TITLE - Nullify` (true only when the roster's first
  SPAN map has Nullify locations in slot 0), and assert that no
  `INFERRED '<map> - ` line appears, since a SPAN win backfills nothing.
- `tools/trapboon-test.sh` step 4, Energy Cache and Resource Cache. Each
  matches only its prefix, `BOON energy cache:` or `BOON resource cache:`, and
  the no-op lines (`BOON energy cache: no rift lab`, `BOON resource cache:
  whiffed - ...`) carry the same prefix, so a boon that did nothing passes.
  Tightening: Energy Cache to `BOON energy cache: +` (story1, where the step
  runs, has a rift lab). Resource Cache to `BOON resource cache: [a-z]* +[0-9]`,
  but only after moving the step to a mission with a channel such as story2:
  nothing has measured whether story1 channels any of bluite, redon, greenar
  or liftic. Until then this harness only shows that the boon logged a line,
  so `resource-cache-stacks-and-clamps` in `docs/proven-requirements.json`
  should be re-verified with its other method, `boon:cache` on story2.
