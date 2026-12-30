# Changelog

Versions follow semantic versioning. The plugin and the apworld share one number,
so a release is a matched pair - if you update one, update the other.

## v0.2.4 - Unreleased

- **Universal Tracker works with Creeper World 4.** It used to pick its own
  starter missions, and its own set of missions with `span_missions` on, so it
  could show a check such as `Home - Cache 1` in logic while Home was locked. It
  now tracks the seed you are playing:
  - Each check is shown as in logic, or as possible out of logic, by the same
    rules the in-game map uses for its green and yellow. Missions your seed does
    not contain never appear.
  - `Founders - Custom`, `Founders - Nullify 11` and "Go mode" wait until you have
    beaten enough missions, as the game does. The mod now tells the server which
    missions you have beaten, so connect the game at least once.
  - Checks you excluded in your yaml are marked as excluded.

  It needs a seed made with this version, and this version's mod and `cw4.apworld`.
  No yaml is needed on the PC that runs the tracker. Tracker support does not
  change what a seed generates. Setup: [docs/installation.md](docs/installation.md#universal-tracker).

- **A map for every mission in Visual Tracker.** The new download
  `cw4-visual-tracker.zip` has a picture of all 20 campaign missions and all 26 SPAN
  maps, with a coloured square on every check. While you play, the tracker opens the
  map of the mission you start by itself, because the mod now tells the server which
  mission you are in. Missions your seed does not use have nothing to track. It is
  optional and needs Universal Tracker. Setup:
  [docs/installation.md](docs/installation.md#visual-tracker).

- **The game no longer freezes if the server goes down as you finish a check.**
  The mod waited for a reply that could no longer come, and the game had to be
  killed. Checks and the goal now stay queued until the server confirms them, so
  one made at that moment is sent again after the reconnect.

- **Items are no longer counted twice after a reconnect.** The first new item
  after connecting to a slot that already had items added all the old ones again,
  so old traps fired a second time.

- **The lines between missions on the level select stay right.** With
  `span_missions` on, unlocking a mission removed its line to the next mission or
  drew it to the wrong one. On any seed, the line to the mission beside slot 18
  (Wallis in a campaign seed) also vanished if you unlocked slot 18 with the map open.

- **Sequence's Mission Complete now needs what its caches need.** Finishing a
  mission means finishing its required objectives, so its Mission Complete
  check now asks for everything each of those objectives' checks asks for,
  cache by cache. Before, it asked only for what an objective needed as a
  whole, so on Sequence (mission 17), whose required Collect includes the
  buried far-right cache, Mission Complete was in logic with a weapon alone.
  It now needs the Terp, and in logic a Nullifier and a Sniper as well, the
  same as that cache; counting Sequence toward the finale needs the same. No
  other campaign mission's logic changes.

- **A SPAN map is beaten by completing any one of its objectives, and the
  logic now says so.** It used to treat every objective on a SPAN map as
  required, so Mission Complete asked for a Factory on 23 of the 26 maps. It
  now asks for the map's own requirements plus what one whole objective needs:
  on most maps a Factory or a Nullifier, and nothing extra on Mark V Sample,
  Before Time and Day of Infamy, nor on Chanson, whose required Custom
  objective needs nothing more. Winning a SPAN map also no longer sends every
  objective's checks with it; each objective's checks are sent as you complete
  them. Chanson's Custom objective, which the game itself requires, is the one
  exception and is still sent with the win.

- **Founders' Custom check and the neutron reactor's Nullify check now wait for
  the finale count.** Until you have beaten `missions_for_finale` missions, the
  mod keeps Founders unwinnable by stopping your nullifiers from targeting its
  neutron reactor. That also holds back two checks: `Founders - Custom`, because
  End the Beginning needs the reactor nullified, and `Founders - Nullify 11`,
  which is the reactor itself. The logic treated both as reachable before the
  count was met, so a seed could put an item you needed to reach the count
  behind them and leave you stuck. Both now need the same number of beaten
  missions as the goal. With `missions_for_finale` at 0 nothing changes.

- **An objective marker whose remaining checks are only red and yellow now
  reads yellow.** Each marker on the map takes the best colour left among its
  checks: green if any is in logic, yellow if none is but one can be reached
  out of logic, red only when nothing left can be reached. A red-and-yellow mix
  used to read green, as if something were in logic.

- **Founders' objective row counts MISSIONS, not levels.** While the finale
  gate is shut it reads "UNBEATABLE - BEAT 3 MORE MISSIONS" ("BEAT 1 MORE
  MISSION" for the last one), the same word the option and the guides use.

- **The mod can warn about a mismatched apworld again.** A seed generated from
  the released `cw4.apworld` carried an empty `world_version`, because the
  apworld read its own manifest with a plain file open, which cannot see inside
  the zip Archipelago loads it from. The mod treats an empty version as "cannot
  compare" and stayed quiet, so a mod and apworld from different releases were
  never flagged. The version is now read through the package loader, and seeds
  carry it.

- **The guides say what the mod and the logic actually do.** Every document was
  checked against the code. The ones a player reads changed most:
  - SPAN logic is a floor: a SPAN mission may need more than its logic says.
    The guides used to promise the opposite.
  - The game's own energy production is about 1 per second at GEN 1, not 3 to
    4, so `base_generation_max` is a bigger boost than the guide implied.
  - The uninstall steps move your active slot's saves out before restoring the
    vanilla set, so the two sets no longer mix.
  - Switching slots replaces a file or folder of the same name already where
    a save is being moved to. It never deletes anything else.
  - The twentieth slot's mission sits beside slot 18 on the level select (Ever
    After beside Wallis on a campaign-only seed).

- **Code comments were cut to what and why.** Comments that contradicted the
  code are corrected, and history moved out of the source. Facts established by
  in-game testing are recorded once in `docs/proven-requirements.json` and
  cited from the code. The comment pass itself changed no code.

## v0.2.3 - The map's completion display follows the multiworld

- **The mission map's completion display follows the multiworld for every
  objective.** Nullify, Totems and Collect were answered from your local save
  instead, so a mission your save had finished showed those objectives as done
  even where the multiworld still had checks open. Reclaim and Custom were
  already right. An objective now reads done only when every one of its checks
  is.

- **The `Units` and `Economy` item groups no longer list `Greenar Refinery`.**
  It is never generated (Factory unlocks the refinery), so naming it in a group
  did nothing. Placements are unchanged.

- **The setup guides name the right save-archive folder.** Switching slots
  moves your saves into `archipelago/save-archive/<seed>-<slot>/`, not
  `<slot>/`. The installation guide also lists all 21 options correctly and
  says how `trap_percentage` and the ERN maximums really count.

## v0.2.2 - Only what a player uses

- **The mod no longer carries debug code.** When the debug channel became its
  own plugin (2026-09-03), its commands moved but the counters, readbacks and
  tuning code they drove stayed inside the mod, and later debug features
  followed the same pattern. All of it is in the debug plugin now, which ships
  in no release. That removes a Harmony patch, a per-frame check and extra reads
  on every planet repaint that ran in every player's game for nobody's benefit.
  Nothing a player sees changes.
- **Retired items do nothing.** `Build Limit +1 (Tower)`, `(Cannon)` and
  `(Mortar)`, `Emitter Overdrive Trap` and `Greenar Refinery` have not been
  generated for several releases; their names stay so item ids do not move. The
  mod no longer applies them, so one handed out by `start_inventory`, plando or
  `/send` is ignored. Factory still unlocks the greenar refinery.
- **Removed four hidden options that did nothing:**
  `trap_weight_emitter_overdrive`, `filler_energy_storage_weight`,
  `filler_base_generation_weight` and `filler_build_limit_weight`. A yaml that
  still names one generates normally, with a warning.
- **Slot data no longer sends** `mission_titles`, `span_missions`,
  `mission_requirements` or `ern_per_item`, none of which the mod read. The mod
  ignores them in an older seed. Placements are unchanged: checked old against
  new on the same seed for default, SPAN and casual logic.
- **The apworld no longer carries test-only code.** The tests and audit tools
  record what the world placed from outside it, and the hooks the world kept
  for them are gone. SPAN map notes moved from the shipped `span_data.py` to the
  tools-side `tools/span_notes.py`.
- **The game page** lists all three recommended options and describes the
  `easy` logic tier.
- **Release checks are exact.** `tools/check_release.py` holds the mod zip and
  the `.apworld` to exact file lists instead of a blocklist, and reads the
  shipped DLLs' metadata for the debug-only names removed here.
- **Corrected comments that were wrong**, among them a tracker colour that never
  existed: a mission with some checks reachable and some not is drawn green.

## v0.2.1 - Early Weapon does what it says, and a yaml you can read

- **Fixed: `early_weapon` did nothing when every player was Creeper World 4**,
  solo included, from v0.1.3 to v0.2.0. The option asks Archipelago to place
  the chosen weapon - and a second mission unlock - in the checks you can reach
  with nothing. But on those seeds the world places its own progression first,
  so it can retry where Archipelago's fill would give up, and it took both items
  out of the pool before Archipelago looked for them. Nothing warned. Measured
  over 10,000 solo seeds: the chosen weapon came first on 38 percent of them,
  the early unlock on 11. The world now places both itself, first.
- **Fixed: in a multiworld with other games, a narrow opening asked for
  nothing early.** Casual logic at 2 starters, or a SPAN draw with only one
  check open at the start, stood its requests down for a bootstrap that only
  runs when every player is Creeper World 4. 13 to 48 percent of CW4 players in
  those multiworlds got neither. They now get the requests. When only one check
  is open, the mission unlock gets it.
- **Measured, not assumed.** A new tool, `tools/audit/earlysweep.py`, generates
  through the same path a player's seed takes and checks where the items
  actually LAND. 10,000 seeds in each of seven shapes - solo, two and four CW4
  players, and CW4 beside ChecksFinder, VVVVVV, Meritous and Timespinner: 0
  generation failures, 0 unreachable or unbeatable seeds, and the weapon and
  the unlock early in every one that asked. As a side effect the world's own
  fill now has to retry about 7 to 24 times less often.
- **Placements change.** A solo or all-CW4 seed number generates a different
  layout than it did in v0.2.0, and so does a mixed multiworld whose CW4
  opening is narrow; any other mixed multiworld is unchanged.
  `tools/span-off-parity.sh` and `tools/refactor-parity.sh` report the
  difference, by design.
- **The yaml is short now.** `Creeper World 4.yaml` used to be the template
  Archipelago generates, 635 lines of its own boilerplate and of notes written
  for whoever maintains the world. It is now written by hand, 122 lines: each
  option at its default with a line or two on what it does and the values it
  takes, in the order of the options page - Archipelago's own progression
  balancing and accessibility first, as in its official template, then the
  goal and logic, traps, energy upgrades and ERNs. The descriptions on the options page are
  rewritten for players as well; the design notes moved into the code.
- **New: `logic_difficulty: easy`.** Casual asks for a Sniper OR a Missile
  Launcher from We Were Never Alone (mission 6) onward. Easy asks the same until
  The Experiment (mission 13) - the designer's "small spike in map difficulty",
  where the worksheet calls snipers, missiles and a cannon over a mortar all
  worth having - and from there all four of Sniper, Missile Launcher, Cannon
  and Mortar. Like casual it counts by story number, so every SPAN map gets all
  four, and it gates every check on those missions except the free caches. The
  in-game tracker needs no update: it reads the requirements from the seed, so
  a check missing one of the four shows yellow. Measured over 21,000 seeds in
  seven multiworld shapes - solo, two and four CW4 players, and CW4 beside one
  to four other games: 0 generation failures, and the early weapon still lands
  early.
- **Four options that do nothing are hidden** from the options page and the
  yaml: `trap_weight_emitter_overdrive` and the three `filler_*_weight`
  options. A yaml that still names them generates as before.

## v0.2.0 - The SPAN Experiments, untested but playable, off by default

**This is a full release and it is backwards compatible.** Everything a v0.1.x
seed did, it still does: `span_missions` defaults to off, and with it off the
placements are byte-identical to the previous release (asserted by
`tools/span-off-parity.sh`, 7 of 7).

**With it on, you are the first person to play those maps.** The 26 SPAN
Experiments load, register their objectives and send their checks - that much is
tested end to end - but no human has finished one inside a seed, and their item
requirements were DERIVED from the map files rather than observed in play. The
logic deliberately over-requires, so the risk is a map that is harder than it
needs to be rather than one that cannot be finished. If you play them,
`docs/design/span-requirements-worksheet.md` is how to report what they actually
needed, and there is a GitHub issue form that asks the same four questions.


### Build and release audit

An audit of the build, version and release path found sixteen defects, of which
three could reach a player. They are fixed here; the notes below are for anyone
who wonders why a release behaves differently than it used to.

- **The shipped apworld no longer carries the test suite.** Measured from the
  v0.1.10 artifact, `cw4/test/` was 96,709 of 237,705 uncompressed bytes - 41
  percent of the download, to run code that only ever runs in CI. Nothing had
  ever asserted anything about that file's contents.
- **The mod tells you when it does not match the seed.** The plugin and the
  apworld ship as a matched pair and three documents say so, but nothing checked
  it at play time, so a mismatched pair connected cleanly and desynchronised in
  silence. It warns now; it does not refuse, and it says nothing for a seed
  generated before this release.
- **Cutting a pre-release no longer leaves the repository in a broken state.**
  The automatic version bump was skipped for pre-releases while the rule it
  depends on was not, so publishing one left every subsequent push failing CI.
- Packaging can no longer produce an empty mod, ship a stale apworld, overwrite
  your installed copy of the mod, or leave a mixed set of assets behind; and the
  version can no longer be rewritten backwards onto a number that has shipped.

None of this changes how a seed generates or plays. `tools/check_release.py` is
the new gate, and every one of its rules was proved to fail on a deliberately
broken tree before being trusted.


### Documentation, comments and dead code audit

A second audit read every document and every comment against the code they
describe. Nothing in this repo validated either: `docs/randomizer-logic.md` is
the only document that cannot lie, because `tools/audit/logictable.py`
regenerates it from `rules.py`. Five findings could have made somebody do the
wrong thing.

- **`docs/installation.md` published three wrong option defaults**, and the
  arithmetic derived from them: `ern_upgrade_copies` said 4 and is 2,
  `energy_storage_copies` and `base_generation_copies` said 8 and are 20. It is
  the page you read before generating a seed. The page also said "All 24 options
  are listed below" while listing 24 of 25 - the missing one being
  `span_missions`, the flag that changes which missions the seed contains.
- **The comment on the generator's solo-only fill switch stated the opposite of
  the constant beneath it**, and had since the commit that introduced both.
- **A documented procedure for re-enabling build-limit items was inert.**
  `POOL_FILLER_KINDS` is read by the audit tooling and the tests and by no
  generation code at all; following the instructions would have generated
  nothing while turning the item-group test green.
- **The Archipelago-published player doc promised an item class that does not
  exist** (build-limit increases) and omitted the ten one-shot boons that fill
  every non-trap leftover slot. `README.md` had the same omission.
- **`TrapEffects.cs` told a reader the trap system was unwired.** Six traps ship
  in every seed.

Alongside those: five comments and docs cited a test BY NAME as their proof and
not one of those tests existed, three of them propping up a claim the real test
contradicts; sixteen C# members carried two `<summary>` elements, and since only
the first binds, every one of them was documented with text belonging to some
other member - each has been moved to the member it actually describes.
`docs/randomizer-design.md` documented four yaml options that do not exist, said
Farsite cannot start a seed when it can, and disagreed with itself about how many
missions need the greenar chain.

Retired, with every reference repaired in the same change: the eleven `ern-*.sh`
measurement harnesses (2,448 lines - one-shots whose numbers are tabulated in
`docs/ern-upgrade-measurements.md`), a frozen HTML copy of the audit report, the
SPAN phase-0 spike, the playtest repro harness and a screenshot script the
in-game `shot:` command replaced.

`tools/check_docs.py` is the new gate, with six rules, and it has its own CI job.
Two of the six did not catch their deliberate break on the first try - both
because the scan could not see Python docstrings, which is where most of this
repo's prose lives - and were fixed rather than shipped green.


### Restructuring audit

A third audit moved things rather than correcting them. **No behaviour changed**,
and that claim is measured rather than asserted: every step was checked with a
new seed-parity harness that generates the same seeds on both sides and compares
the real multidata, in a strict mode where nothing at all may differ - not even
a new slot_data key. Both of its controls were run first, because a parity
harness that has only ever passed proves nothing.

**The Archipelago world is three modules instead of one.** `items.py` was 1,294
lines and is now 480, with `roster.py` and `opening.py` beside it. Line count
was not the reason - that file is 352 lines of code carrying 834 of
measurement, and splitting it to look tidier would have fragmented the only
thing it has. It was split because half of it sat UPSTREAM of the code it
depended on, so it needed ten function-local imports to break cycles. It now
needs one, and that one is documented where it sits. Item and location ids did
not move; a new test hashes all 105 item ids the way the 236 location ids were
already hashed.

**One copy of the game path.** It was written out in 22 shell harnesses under
two different variable names, and the repo root re-derived in 16 of them from a
hard-coded directory depth. Both now live in `tools/lib.sh`, which asserts the
root it computed is really the repo root - nothing checked that before, and a
wrong one does not fail, it just writes somewhere else. The variable is
`GAME_DIR` now rather than `G`, which read like a drive letter because the
maintainer's install happens to sit on `G:`. `tools/reflect` had the same path
hard-coded twice with no override at all and ran on exactly one machine.

**Fourteen Python tools can be imported.** A hyphen makes a file unimportable
and three tools were working around it with `runpy`. 66 references moved in one
commit, including the seven generated artifacts, whose generator headers now all
say the same thing.

Three defects fell out of the checking rather than the moving:

- **A generator could silently shrink a compiled file.** `gen_mapcells.py`
  rewrote `MapCells.cs` with five missions where it had seventeen, printed
  "wrote", and exited 0 - because the dump on disk was a partial re-run. It
  refuses now, and names what it would have dropped.
- **A test had been failing one run in ten since it was written**, so CI had
  been failing spuriously at that rate. It forced one half of its premise and
  left the other to the seed's draw.
- **`funnel.py` had not been runnable for a fortnight**, defaulting to a
  `starter_missions` value that stopped being selectable on 2026-09-03.

The first and third were found only by RUNNING the tools. The documentation
audit had read all of them and each was internally consistent.

`tools/check_docs.py` gains two rules covering 283 path claims that nothing
checked before, and CI reads shell for the first time - it had never parsed a
harness. There is also a solution file, so `dotnet build` at the repo root
works.


The feature below is off unless you turn it on, and a seed that leaves it off
plays exactly as v0.1.10 did: the campaign's 236 location ids did not move, a
test now fails if they ever do, and the roster of a campaign-only seed is still
story1 to story20 in order, so the level-select retarget is a no-op there.

One thing DOES change for every seed: the world's own progression fill retries up
to 8 times rather than 5 (see the mixed-roster entry below). That can only turn a
failure into a success, and no released seed ever hit the old limit.

- **`span_missions`: the game's 26 SPAN Experiment maps can be mixed into a
  seed.** The level select still holds 20 planets, the goal is still Founders,
  and the other 19 are now drawn from the 19 remaining campaign missions and the
  26 SPAN maps together. Locked slots still show the native "?" and still cannot
  be clicked into a dead popup.

  The planets themselves are retargeted rather than added: each of the twenty
  authored positions in the spiral is pointed at whichever mission the seed drew
  for that slot, which keeps the map people already know, keeps the lines
  between the planets, and keeps every tracker and gate working by title exactly
  as they did.

  Founders keeps the nineteenth position it has in the untouched campaign, and
  everything else fills the spiral in mission order. That is cosmetic - missions
  are open, so any unlocked one is playable in any order - but a plain sort put
  the goal in the middle with ten maps drawn after it, because the SPAN maps
  number 21 to 46 and all sort past Founders at 19.

  **The logic for those 26 maps was DERIVED, not played,** and that is the whole
  reason this ships off by default. Every campaign requirement in this
  randomizer traces to somebody finishing the mission and writing down what they
  needed. For SPAN, three detectors were built instead - one for whether an
  objective needs a mover, one for whether a cache is buried, one for what a
  totem is authored to want - and each was validated against the campaign first,
  28 assertions with 0 failures. That found 23 of the 26 maps need the Factory
  for their totems, 3 need a mover, and exactly one map in the whole set has an
  item cache at all.

  What no measurement can see: creeper advancing over a route that was open at
  tick zero, reach problems that are not about terrain (Archon is 100 percent
  land and its far cache still needs a Shield or a Pylon), and environmental
  hazards (Archon again - it rains). So the logic over-requires rather than
  under-requires, and a seed should be harder than it needs to be rather than
  impossible.

  If you play these maps, `docs/design/span-requirements-worksheet.md` lists
  every measurement and links a four-question form for reporting what a map
  really needed.
- **The finale now counts SPAN completions**, and locked SPAN maps really are
  locked. `MissionGate` used to let anything that was not a `storyN` specifier
  through untouched, so a SPAN map in a seed would have been launchable whatever
  Archipelago said; a map the seed does NOT contain stays freely playable,
  because it is the game's own content rather than part of the randomizer.
- **Checks send from SPAN maps.** The watcher resolved a running mission by
  parsing `storyN` out of the live specifier and returned 0 for anything else,
  and a mission of 0 makes it return immediately - the map would have played
  perfectly and sent nothing.
- **A mixed roster never opens narrower than the campaign does.** Found by
  measurement rather than by reasoning, and it was a real defect: with the retry
  cap raised to 25 so the true tail was visible, 1 seed in 10,000 needed SEVEN
  attempts at the world's own progression fill, against a shipped cap of 5 and a
  campaign worst case of 4 in 20,000.

  Correlating retry depth against seed shape over 4,000 more seeds found exactly
  one driver, and it was not the one expected: not the opening width, but
  WEAPON BREADTH - how many of the whole roster's checks the first weapon opens.

  Mean breadth falls monotonically with depth (10.5 at depth 1 down to 5.0 at
  depth 4) while opening width does not move at all. The campaign's breadth is 9
  and a campaign seed always contains all five missions that carry it, so the
  problem is variance rather than a worse average: drawing 19 missions from 45
  can miss nearly all of them, and 6 of those 4,000 seeds had zero breadth. The
  per-depth table and the reasoning are in
  [docs/design/2026-09-14-fill-reliability.md](docs/design/2026-09-14-fill-reliability.md),
  and the constant they justify is `roster.MIN_ROSTER_BREADTH`.

  Two fixes. The roster now swaps breadth in until it reaches the campaign's own
  9, stated as "never narrower than the campaign" rather than as an invented
  constant. And the early mission grant, which used to draw only from the
  starter-eligible set and silently granted nothing on 1.1 percent of mixed
  seeds when that set was empty inside the roster, now falls back to the rest of
  the roster.

  Re-measured over 50,000 seeds with the cap at 25: 0 failures, the outlier
  gone, and SPAN sitting exactly where the campaign sits. The worst
  configuration still reaches depth 5, so **the retry cap goes from 5 to 8** -
  a cap equal to the deepest thing observed is no margin at all, and the extra
  attempts cost nothing because an attempt only happens when the last one
  failed. Full numbers in
  [docs/design/2026-09-14-fill-reliability.md](docs/design/2026-09-14-fill-reliability.md).
- **Known gap: the shipped cache-cell table does not cover SPAN.** One map in
  the 26 has a cache at all (Far York Farm), and the watcher falls back to
  counting for it, which is exactly right when there is only one cache to tell
  apart. A SPAN map with two would need its cells added to `MapCells`; none has
  two.
- **The opening always keeps a campaign mission.** One map in the whole SPAN
  roster has a cache, so SPAN cannot reliably supply an opening at all, and
  whether creep covers that one cache is unverified. The first starter is
  therefore always drawn from the campaign.

## v0.1.10 - Founders opens up, and ERN upgrades stop arriving dead

- **Founders: a Terp crosses the chasm, not just a Platform.** The enemy builds
  a land bridge to the starting island; the only thing wrong with it is that it
  is too bumpy to place weapons on, and a Terp fixes that. Every Founders rule
  that meant "you have to leave the starting island" now accepts either route -
  the nullify targets, the three totems across the chasm, and the custom
  objective.

  The item cache dropped its Platform requirement entirely. It already needs a
  Terp to dig the item up, so once a Terp does the crossing the Platform clause
  can never fail: anyone who can dig it out can get to it.

  A Terp route does not pay for the greenar chain a Platform needs, which the
  generated logic table now shows as `Factory or Terp`.
- **ERN upgrades: half as many, and no weaker.** 45 percent of ERN upgrade
  items were arriving before the ERN Portal that makes them work - the portal
  gates nothing in logic, so it is placed at random and landed at median sphere
  11 of about 18. Measured over 40 seeds that was 21.6 dead-on-arrival items per
  seed out of 48, and a worst seed of 47.

  `ern_upgrade_copies` drops from 4 to 2, so 48 items become 24, and the freed
  slots go to the energy upgrades - `energy_storage_copies` and
  `base_generation_copies` rise from 8 to 20 each, turning 16 items into 40.
  The pool is the same size; 24 items that might do nothing for half the run
  became 24 that pay out the moment they arrive. Dead-on-arrival falls to 10.3
  per seed, worst case 23.

  **The ERN maxima did not move.** The copy count now behaves like the energy
  one: the per-copy step is the rise above 100 percent divided by the count, so
  two copies is two bigger steps rather than half the power - 200 percent
  efficiency in steps of 50, 400 percent rate in steps of 150.

  This is a fix, not just a rebalance. The plugin used to divide by a hardcoded
  4 because the pool's copy count was never sent to it, so lowering this option
  silently lowered the CEILING instead of coarsening the steps: two copies
  capped efficiency at 150 percent and rate at 250. The count now travels in
  slot data. **A seed generated before this release is unaffected** - it sends
  no such key and the plugin falls back to 4, which is what those seeds were
  built with.
- **The ERN Portal itself is, and always was, in every seed.** Confirmed after a
  report of never seeing one: it is an ordinary unit unlock, one copy per seed,
  never retired and never precollected. Two playthroughs that did not reach it
  had it behind a check that was not done.
- **Fixed: generation errors in CI.** The test suite could fail with
  `FillError: No more spots to place 25 items` on roughly 1 seed in 1,000. No
  seed was ever unfillable, and no released seed was affected - the tests were
  generating down a path no player uses.

  The world places its own progression during `pre_fill` and retries, because
  Archipelago's fill is greedy and caps backtracking at two swaps per item, so
  it can give up on an arrangement that exists. The test base switches that off
  so access assertions keep working against an untouched pool, and it was doing
  so for the inherited `test_fill` as well - the one test that is about
  generating rather than about the rules.

  Measured over the same seeds: 0 failures in 16,000 with the world's own fill
  on, 3 in 3,000 with it off. All three of those failures had the same shape, a
  two-location opening that did not chain, and all three were recovered on the
  first attempt when re-run with the fill on. A mixed multiworld, which takes
  neither defence, was clean over 1,000 seeds - our progression can live in the
  other world's locations, which is slack a solo seed does not have.

  `test_fill` now generates the way a real seed generates, and a new test fails
  if that is ever switched back.

## v0.1.9 - the log reaches the bottom, and two missions read true

- **Fixed: the message log opened part-way up.** Third time asked, first time
  actually fixed. Scrolling the log switched off its own auto-scroll: the
  scrollbar treats any movement as you dragging it, and it moves by itself
  whenever the log grows - so on a full log the mod concluded you had scrolled
  away and stopped following, leaving the view in the middle. It now keeps up
  with the layout for as long as the layout is moving, however long that takes.

  The two previous attempts both guessed how many frames the text takes to lay
  out, and both guesses were far too short once the log is full. The test that
  passed them was running against a log with eight lines in it; it now fills it
  to 150 first.
- **Not My Mars is re-graded.** v0.1.8 demanded a Pylon, Porter or Platform and
  nothing could satisfy it, so the whole planet went red the moment it unlocked.
  It now reads:

  | held | colour |
  |---|---|
  | weapon only | red |
  | weapon + Miner | yellow |
  | weapon + Miner + Platform | yellow |
  | weapon + Miner + Pylon or Porter | green |

  The Miner is required outright - without one there is no power on the far
  island. Crossing the gap is not: the rift-lab hover gets you over, and so does
  a Platform, but both are hard enough that logic will not assume them, so they
  show yellow rather than green. Its cache is still free, so the mission can
  still open a seed.
- **Fixed: Founders showed green with no way to cross the chasm.** Only the two
  totems on the right-hand starting island can be reached with the factory
  alone; the other three need a platform, and the totems were the one objective
  on that map not asking for one - so the planet read green while holding no
  Platform, Porter or Pylon at all. The platform is now required on those three
  and not on the other two.

The message-log fix is in the mod, so updating the mod is enough. The **Not My
Mars and Founders** fixes are apworld logic and take effect in **newly generated
seeds** only - an existing seed carries its requirements in its slot data and
will keep showing the old colours.

## v0.1.8 - checks that belong to the right structure

**Checks now belong to the structure you completed, not to how many you have
completed.** Nullify the hard enemy first and you used to get `Nullify 1`; the
Nth thing finished simply sent the Nth check. That covered 203 of the 236
locations. Each structure is now identified by its position on the map, so
`Nullify 3` is always the same enemy, `Totem 2` always the same totem, and
`Cache 1` always the same cache.

This matters beyond tidiness, because different instances carry different
requirements - and those requirements had been attached to whichever structure
happened to be finished in that slot. Re-derived from the map with the designer:

- **Sequence**'s 14 nullify targets split four ways: the two top-left creep
  emitters need only a weapon, the five under the dark tower need the beacon, the
  four bottom-right ones are tower-reachable, and the three top-right ones take
  the beacon or a mover. The two easy ones turn out to be instances **6 and 11** -
  in the middle - which is exactly what the old "the first N are easy" table could
  never express.
- **Sequence**'s two caches are no longer both treated as buried: only the
  right-hand one needs the Terp, and the top-left-middle one needs just a weapon.
- **Shattered**'s mover requirement is pinned to the actual top-left totem beside
  the nullify targets.
- **Farsite**'s free cache is pinned to the one nearest the rift lab.
- **Wallis** needs a **Cannon** specifically - Mortar-and-Sniper is not a
  beatable seed there any more - and its Miner is now "reachable but not
  promised" rather than required. Its old "the first 2, maybe 4, are easier"
  tier is withdrawn; all nine targets share one rule.

Caches needed one extra step. Collecting one destroys it, and units carry no id,
so the game cannot be asked afterwards which cache you took. But a cache's
position is fixed map data, so the mod now simply knows where all 20 of them are
and works out which is missing - meaning even a save from before this update
identifies its caches correctly.

If you are mid-mission on an existing seed nothing breaks: location names and ids
are unchanged, and a check you already banked stays banked.

**The traps are renamed, and old seeds will not fire them.** Every trap now ends
in `Trap` - the convention 26 of the 36 trap-using worlds follow - and `Creeper
Surge` is now **Rift Breach Trap**, because a surge sounds like emitters ramping
up and what it actually does is drop a slab of creeper next to the rift lab.
There are no aliases: a seed generated before this sends the old name, the mod
does not recognise it, and its traps quietly do nothing. Regenerate to keep
traps working. Item ids did not move, and the yaml keys did not change either -
`trap_weight_creeper_surge` still sets the Rift Breach weight, so existing yamls
stay valid.

- **Fixed: an unreachable server stopped being retried after about four
  attempts, silently.** Measured against a dead port: the backoff fired four
  times and then went quiet for good, so a player who started the game before
  their server was up would sit disconnected forever with nothing in the log to
  explain it. Three things were wrong - each failed attempt leaked its
  connection, the retry competed with itself for thread-pool threads, and a
  single hung connect could end the chain. It now runs indefinitely (verified to
  nine attempts over seven minutes) and abandons any attempt that hangs rather
  than waiting on it.
- **Fixed: a second cause of the same thing.** The retry had two pieces of state
  and a connect re-armed only one, so a connect landing while a retry was still
  waiting - which the menu-entry auto-connect does on its own - left the client
  failed with nothing scheduled. Reintroduced in v0.1.7 by the guard that fixed
  the swallowed CONNECT click.
- The log now says when a retry actually FIRES, and why it did not. It only ever
  recorded what had been scheduled, which is why a chain that had stopped looked
  exactly like one still waiting.
- **Fixed: a location checked by someone else did not repaint the map.** An admin
  `/send_location`, a `!collect`, or another client on your slot only showed up
  after a reconnect. Reported from play on v0.1.7.
- **Fixed: the message log opened part-way up** instead of on the newest line
  when you entered a mission with history behind you.
- Two missions showed checks as reachable that were not: **Not My Mars** needs a
  Pylon, Porter or Platform to move liftic to the totems and reach the enemies,
  and **Shattered**'s third totem needs a Porter or Platform to cross space.
  Platforms and beacons also run on liftic, so both now require the refinery and
  factory before they count towards anything.

## v0.1.7 - checks that actually arrive

Six fixes, all found by playing. Two of them were losing checks silently, which
is the worst way for a randomizer to be wrong: nothing errors, you just quietly
do not get your items.

- **Nullify checks never worked.** Not on a fresh mission, not on a loaded save,
  not in any version. Every nullify target you destroyed should have been a
  check and none of them were. The mod watched the game's list of nullifiable
  structures and waited for it to shrink; that list never shrinks, and a
  nullified structure is not destroyed - it is marked SUPPRESSED and stays
  exactly where it was. Progress is counted from that mark now. If you have
  nullified targets in an existing save, loading it sends the checks you are
  owed.
- **Fixed: completing a mission did not send its counted checks.** If the live
  count missed something, a safety net was meant to send every required
  objective on completion - but it looked up the wrong name for nullify, totems
  and caches ("Home - Nullify" instead of "Home - Nullify 1"), so it silently
  skipped all three and only ever worked for Reclaim and Custom.
- **Fixed: granted ERNs spawned inside the terrain.** They were placed beside
  the rift lab at the LAB's height rather than the ground's, so anywhere the
  ground rises they ended up buried.
- **Fixed: the connect button said DISCONNECT while it was failing to connect**,
  offering to end something that had never started. It now reads CONNECT, CANCEL
  while connecting or retrying, and DISCONNECT only when actually connected -
  and CANCEL stops the retries, which previously you could only escape by
  quitting the game.
- **Fixed: pressing CONNECT could do nothing at all.** A retry attempt already
  in flight made the button ignore the click for up to 40 seconds. It never
  ignores it now, and a slow attempt can no longer reconnect you after you
  pressed DISCONNECT.
- The objective dump in the log reported no locations for every counted
  objective, which was the same wrong-name bug making the diagnostic lie in the
  exact case it exists to explain.

Nothing about generation changed, and no item or location names changed, so a
v0.1.6 seed keeps working.

## v0.1.6 - offline play, and disconnects that behave

Disconnects, offline play, and what survives reconnecting. Four bugs, all of
which lost or duplicated progress silently, and none of which any test could
see - the decision they lived in sat in the plugin where nothing could reach it.
It is now `SessionReconcile` in Core with nine tests, and `tools/offline-test.sh`
covers the whole area in game (25 assertions).

Written up with the Archipelago citations behind each rule in
[docs/design/2026-09-04-offline-and-disconnects.md](docs/design/2026-09-04-offline-and-disconnects.md).

- **Fixed: checks could cross from one multiworld into another.** The guard on
  replaying queued checks compared the slot NAME only, with no seed. Location
  names are identical across seeds, so a check earned in one multiworld was
  accepted by the next one you joined under the same name as a genuine check
  there. Archipelago's reference client keys a session on (seed, slot) for
  exactly this reason.
- **Fixed: beating the finale while disconnected never counted.** The goal was
  queued and saved correctly, then discarded on the next connect and never
  sent. It is now replayed, and it says so in the log when it queues.
- **Fixed: every trap and boon fired again on every connect and every launch.**
  Connecting re-delivers your whole received-items list, and the high-water
  mark that stops it replaying was missing from the save file entirely. At the
  default 50 percent trap share, one reconnect could mean dozens of traps.
- **Fixed: DISCONNECT did not stay disconnected.** The mod reconnected a few
  seconds later, because the socket-close event arrives more than once and only
  the first was recognised as intentional.
- **The game is playable with the server down.** It comes up on the last slot
  you played, using its cache, and the missions you have unlocked are playable.
  Checks queue and are sent when you next connect. Previously an unreachable
  server meant every mission locked and nothing playable at all, with a
  complete cache sitting on disk.
- **Reconnect keeps trying.** It backs off 5, 10, 20, 40 then 60 seconds and
  stops only when you disconnect deliberately, matching the reference client
  (which is unbounded; the 60-second cap is ours). It used to give up after
  three tries in 30 seconds, so a host restart left you offline until you
  noticed.
- **A wrong slot name or password is reported instead of retried.** Retrying
  cannot fix an answer the server has already given.

## v0.1.5 - a smaller mod to install

No gameplay changes. This is a structural release: the mod players install got
30 percent smaller, and the yaml documentation now matches the options that
actually exist.

- **The debug and measurement channel is no longer part of the mod.** It was
  2,651 of 8,792 lines - a file-command channel and two measurement probes,
  used only by the test harnesses in `tools/`. It was gated at runtime, so it
  never did anything in a normal game, but it was still compiled into what
  players downloaded. It now lives in a separate plugin that ships in no
  release, and the `DebugCommands` config key is gone with it.
- **Fixed: the yaml options documentation.** `docs/installation.md` described 7
  of the 24 options and named four that do not exist - `energy_storage_step`,
  `energy_storage_decay`, `base_generation_start` and `base_generation_ramp`,
  all replaced by max/copies pairs some releases ago. Anyone copying that table
  got options the generator silently ignores. All 24 are now documented, with
  ranges and defaults read from the options themselves, and the four that are
  accepted but do nothing say so.
- Dead code removed: the throwaway research probe (1,897 lines), fourteen
  one-off measurement harnesses, and four unused symbols.

## v0.1.4 - release plumbing

Gameplay is identical to v0.1.3 - every logic, tracker and generation fix
shipped there. This release exists so the published artifacts match main
exactly.

- CI fails any push where the version has already shipped, so drift is caught on
  the push that causes it rather than at the next release. v0.1.1 and v0.1.2
  both drifted for days without anything noticing.
- Publishing a release now bumps the version automatically.
- The plugin logs the commit it was built from, so a released build and a local
  one that share a version number can be told apart from the log.

## v0.1.3 - honest map, tighter logic, seeds that always build

- **Generation.** Solo seeds used to fail to build about once in 18,000 -
  loudly, writing no seed at all. The world now places its own progression and
  retries on failure, the way oot and pokemon_emerald do. Measured 0 failures in
  16,000 seeds, with no unreachable or unbeatable seeds. Multiworld is
  untouched. v0.1.2's `bootstrap_opening` still runs first when the opening is
  too narrow (one starter mission, or casual logic) and every player is Creeper
  World 4.
- **The map tells the truth.** Red now means a check cannot be reached, yellow
  means reachable but out of logic, grey means done. Farsite's free first cache
  reads green as it always should have, and its skull is drawn as a totem,
  because lighting the totems is what the mission actually asks.
- **Logic, from playing the campaign.** Totems on Shattered, Wallis and Founders
  need the greenar chain. Reclaim needs a Nullifier everywhere. Not My Mars and
  Ruins Repurposed need a Miner. Serious, Sequence, Wallis and Ever After have
  real requirements they did not have before, some of which escalate across a
  mission's objectives. Two seeds were soft-locked before these corrections.
- Greenar Refinery is retired - the Factory now unlocks it too. There was never
  a reason to have one without the other.
- `starter_missions` now starts at 2. One starter could not be made to generate
  reliably.
- A mission's own grant of a locked unit is refused at source, rather than the
  build strip being rebuilt to remove a button that should never have existed.
- The CONNECT button becomes DISCONNECT once connected.

## v0.1.2 - matching mod and apworld

Use the mod and the apworld from this release together. v0.1.1's assets were
built before twelve commits that renamed every progressive item, so a v0.1.1
seed and a v0.1.2 mod disagree about what the items are called and those items
silently do nothing.

- ERN port upgrades: all six measured, the efficiency cap and the ramp fixed,
  and their magnitudes are yaml options.
- Every progressive item is named "Progressive ...", so trackers group them.
- Ten filler items (ammo, energy, resource caches, field shield, six ERN
  surges), each proven in game; five that did nothing are fixed.
- The login panel picks its canvas deterministically and logs which one it got.
- The release build refuses to package if the version disagrees across files.
- **New option: `early_weapon`.** Cannon and Mortar are interchangeable in logic,
  so which one opens a seed was decided by the fill - a genuine coin flip,
  measured 10-10 over 20 seeds. This makes it a choice: `mortar` for a slower
  opening, `cannon` for a brisk one, or `random` (the default) to decide per seed.
  Whichever is chosen is guaranteed to arrive in the very first sphere - unless
  the opening is a single location, where the slot goes to a mission unlock
  instead. See the fix below; that is not a nicety, it is what stops the seed
  failing to generate.
- **Fixed: `starter_missions: 1` often failed to generate.** About 12 percent of
  one-starter seeds died with `FillError: No more spots to place 1 items`. Every
  one of them was winnable, so this was the fill giving up rather than a logic
  error. The world was asking for two early items - a mission unlock and a weapon
  - when a one-location opening can only hold one, and Archipelago was picking
  between them arbitrarily. An unlock chains to the next mission; a weapon does
  not, leaving nineteen unlocks to thread through a single mission. Requesting
  only the unlock at that width removed that failure shape, but left a rarer one
  at 1.3 percent where the fill spent a scarce slot on an item that opens nothing -
  a lone Factory, which is half of the Greenar pair.
  Both are fixed by `bootstrap_opening`: while the opening is too narrow to
  survive a wasted placement, the world places items itself, drawn at random from
  those that actually open something. **0 failures in 300 one-starter seeds**, and
  0 in 100 at the default. The opening stays random - only items that open nothing
  are excluded, and only while it is dangerous - and `early_weapon` is honoured
  here too, going first in 31 of 40 seeds.
  It runs only where it is needed: solo, or a multiworld where every player is
  playing Creeper World 4. With another game in the multiworld the funnel is not a
  single point of failure - the fill can park CW4 unlocks in that world and put
  that game's items in CW4's opening - so the bootstrap stands down and leaves the
  cross-game shuffle alone.
  What it changes is smaller than it first looks. The SECOND weapon lands about
  two thirds of the way into a seed whatever you pick - that is a property of an
  OR pair, and was already true before this option. Forcing buys an opening weapon
  in the first sphere instead of somewhere in the first four; the only real cost is
  the second weapon reaching the final sphere in 2 or 3 seeds of 20 rather than 0.
  `unforced` reproduces the old distribution exactly.

- **Build limit items are no longer generated.** Every building in CW4 starts at
  the game's "unlimited" sentinel, so there was no limit for a "+1" to raise and
  the item did nothing - on any unit, on any mission. At the default weights that
  was 24 items in a 256-item seed, roughly one check in ten paying out nothing.
  The three names keep their ids, so existing seeds and clients are unaffected,
  and `filler_build_limit_weight` is still accepted in a yaml; it just has no
  effect. The "Build Limits" item group is gone, because a group that matches
  nothing is worse than a name that does not exist - a yaml naming it would
  appear to work.
  Setting a limit does work and is enforced; only raising an unlimited one does
  not. If limits are ever introduced deliberately, the item comes straight back.
- **Farsite can open a seed again.** Mission 1 had been excluded from the starter
  set because its two caches have different requirements - the first is free, the
  second needs a weapon - and requirements were per objective TYPE, which could
  not express that. They are now per instance where needed, so Farsite is
  eligible without claiming its second cache is free.
- The mod logs the seed's shape on connect (`AP SEED SHAPE: starters=[...]`).
  Which missions start unlocked is decided per seed and was previously invisible,
  so "why can I only play these two?" had no answer anywhere.

## v0.1.1 - Archipelago conventions

No gameplay changes; the mod DLL is functionally identical to v0.1.0. This adds
the "encouraged features" from Archipelago's own `adding games.md` that the world
was missing, all of which are things a PLAYER touches:

- **Item and location name groups.** A group name works anywhere an item or
  location name does, so `!hint Traps` now works, and a yaml can say
  `non_local_items: [Units]` or `exclude_locations: [Tower of Darkness]` instead
  of listing two dozen names. Groups: Mission Unlocks, Units, Weapons, Economy,
  Traps, Build Limits, Upgrades; and per mission, plus Caches, Totems, Nullify
  Targets, Reclaim, Custom Objectives and Mission Completions.
- **Option groups.** Nineteen options in one flat list is a wall. The webhost now
  shows Goal and Logic first, with Traps, Item Pool and Energy Upgrades collapsed.
- **Option presets**: No traps, Relaxed, Short campaign. Each is a complete
  answer you can generate from, not a hint.
- **A bug report link** on the webhost page.

Versions stay matched: use the v0.1.1 apworld with the v0.1.1 mod.

## v0.1.0 - first public release

The first release of the Creeper World 4 Archipelago randomizer. Everything below
is new, so rather than a change list this is what the release actually does.

### The randomizer

- The 20-mission Farsite Expedition campaign, opened up. Any mission whose unlock
  you hold is playable in any order, and you can enter a mission you cannot yet
  finish and still collect the checks you can reach.
- **236 locations.** Every info cache, totem and nullifiable structure is its own
  check - 203 of those - plus reclaim objectives, custom objectives and mission
  completions. Optional objectives count.
- **Goal: beat Founders.** Reaching it is not enough: the finale is unwinnable
  until you have completed a number of other missions, 12 of 19 by default. Its
  objective panel says so on screen and the planet reads as locked.
- **Ever After is playable.** The campaign hides its twentieth mission behind a
  cutscene and never puts it on the map; the mod places it beside Wallis.
- Per-mission logic derived from a manual playthrough of the campaign, with a
  `casual` tier that brings snipers and missile launchers forward.
- Starter missions are random, drawn from the missions whose cache can be
  collected with no weapon.

### Items

Mission unlocks, unit unlocks (including Airship, Bertha and Sweeper, which the
campaign never grants), progressive ERNs, build-limit increases, energy storage
and base generation upgrades, and six traps.

Traps are 50 percent of the filler pool by default, which is a lot in a solo
game - set `trap_percentage` lower if they grate. Every trap is temporary and
recoverable by design; none can make a mission unwinnable.

### In game

- Connect from the main menu, with auto-connect and reconnect. Checks made while
  disconnected are re-sent when the server comes back.
- Items apply live: unit unlocks appear mid-mission, ERNs spawn, missions unlock.
- The mission map is coloured with the Archipelago tracker convention - red not
  reachable, yellow reachable but out of logic, green in logic, grey done - and
  locked planets keep the game's own "?" instead of opening a dead popup.
- Server messages and chat appear in a scrollable box during a mission, filtered
  to what concerns you by default, with an input row for chat and `!commands`.
- Saves are isolated per slot, so a save from one seed never appears in another.

### Known limitations

- **No full playthrough of a generated seed has been done yet.** Everything is
  verified in slices - 104 unit tests, 114 world tests, in-game batteries and
  hands-on checks - but trap frequency, energy-item pacing and how early the
  casual tier lands are unproven in practice. Feedback on those is the most
  useful thing you can send.
- Emitter Overdrive exists as an effect but is not generated: it does nothing on
  missions without emitters, and a trap that silently does nothing is worse than
  no trap.
- SPAN Experiments (26 missions) are not included.
- Windows only, and tested against the current Steam build.

### Installing

See the README, or `docs/installation.md` for the long version. In short: BepInEx
6.0.0-pre.2 into the game folder, run the game once, unzip the mod, and put
`cw4.apworld` wherever your Archipelago install keeps its custom worlds.
