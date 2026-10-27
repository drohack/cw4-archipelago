# CW4 Archipelago Randomizer Design

**For the CURRENT logic as a table - what every mission and every check
requires, and what is placed early - read
[randomizer-logic.md](randomizer-logic.md).** It is generated from `rules.py` by
`tools/audit/logictable.py`, so it cannot drift. This document is the design
narrative behind those rules: the reasoning, the corrections, and one section
kept deliberately as the approach that was discarded.

Status: IMPLEMENTED. This top half describes what the randomizer does now; the
dated sections further down are the trail of how it got here, kept because the
reasoning behind several decisions is the only record of why they are not the
obvious thing.

Read this front matter as authoritative. It was rewritten on 2026-08-31 after an
audit found it still described the original 2026-08-25 draft - per-type locations,
a planet-graph region chain, SC2-style logic predicates - while later sections
corrected each of those a hundred lines below. A reader starting at the top was
reliably misled.

See also: [AP feature comparison + recommendations](design/2026-08-26-ap-feature-comparison.md)
- what other AP randomizers do and the designer's decisions on what to adopt.

## Scope

- Farsite Expedition campaign: story1..story20 (story0 tutorial exempt and
  hidden). The 26 SPAN Experiments SHIPPED, behind the `span_missions` yaml
  toggle and off by default - they share the SpanNetworkPlanet map system. Their
  requirements were derived rather than played, which is what the toggle's
  default is protecting; see
  [the SPAN worksheet](design/span-requirements-worksheet.md).
- **Goal: beat story19, Founders.** Its completion is the Victory event
  (`VICTORY_EVENT` in `apworld/cw4/locations.py`, `FINAL_MISSION = 19`).
- The finale is additionally gated on a COUNT of other missions completed -
  `missions_for_finale`, default 12, maximum 19, 0 to disable. Reaching Founders
  is not enough; the mission is made genuinely unwinnable until the count is met.
  The mod does that by keeping the neutron reactor from being nullified, so
  `Founders - Custom` and the reactor's own check, `Founders - Nullify 11`, need
  the same count in logic as the goal (proven: founders-reactor-is-nullify-11).
- **story20, Ever After, is an ordinary mission, not the finale.** The campaign
  parks it about 88 units off the level-select spiral with no line to it (see
  research-findings.md, "Ever After (story20) is parked off the galaxy map");
  the mod moves the twentieth slot's mission beside slot 18 (Ever After beside
  Wallis on a campaign-only seed) so it can be played like any other.

## Items

| Category | Count | Notes |
|---|---|---|
| `Mission Unlock: <Title>` | 20 minus `starter_missions` | An item exists for ALL 20 missions; the starters are simply not put in the pool. Default 2 starters, so 18 |
| Unit unlocks | 20 | Every key in `UnitRules.ItemToUnit` except the three bonus units. **Pylon is an item** - only `riftlab` and `tower` are always available. `Greenar Refinery` keeps its item id only (`items.RETIRED_ITEMS`): the Factory item unlocks the refinery too (`UnitRules.ItemAlsoUnlocks`) |
| Bonus units | 3 | Airship, Bertha, Sweeper. These are CMOD units: `GetDataName()` returns a GUID, never a name |
| `Progressive ERN` | `progressive_erns`, default 4 | Range 0-40. Never required to finish a mission, so this is purely pool budget |
| `Build Limit +1 (<Unit>)` | **not generated** | Every building starts at the "unlimited" sentinel of -1, so there is no limit to raise and the item does nothing. Ids kept, pool entry removed - see the build-limits note below |
| Energy storage / base generation | `energy_storage_copies` + `base_generation_copies`, default 20 + 20 | Useful, not filler. Two items, applied to the rift lab, generated as fixed counts. See "Energy items" below |
| `Progressive ERN Efficiency Rate/Cap: <upgrade>` | 12 names x `ern_upgrade_copies`, default 2 | Filler. Fixed counts, because a copy past ern_upgrade_copies would do nothing; see [ern-upgrade-measurements.md](ern-upgrade-measurements.md) |
| Traps | 6 | Share of the slots left after every fixed count, set by `trap_percentage`, default 50. Six are generated; a seventh, Emitter Overdrive, keeps its item id only - see the traps section |
| Boons | the rest | Ammo Resupply, Energy Cache, Field Shield, Resource Cache and six `ERN Surge: <upgrade>`. One-shot filler that pads the pool to the location count, alternating through `items.PAD_ITEMS` |

There is no "ERN Spawning" item. An earlier draft proposed one; it was never
built, and the deny-sweep idea it depended on was explicitly ruled out - see
the ERN Spawning addendum (under "Buildings the mod does not model").

## Locations

**236 locations, one per INSTANCE.** Every totem, every nullifiable structure and
every info cache is its own check - not one check per objective TYPE, which is
what the first draft did and what produced only 58.

The 236 are the FARSITE CAMPAIGN, and they are what a default seed contains. The
experimental `span_missions` option adds 309 more for the 26 SPAN Experiment
maps, for 545 in total, in one block APPENDED after these - see
`apworld/cw4/locations.py`. A seed still holds only twenty missions' worth
whichever way the option is set; what the option changes is which twenty, never
which locations exist. That distinction is forced: Archipelago computes
`location_name_to_id` once per world CLASS, so it cannot vary with a yaml
option, and `TestLocationIdsNeverMove` hashes the first 236 pairs so the
campaign's ids cannot drift when anything is added after them.

| Kind | Count | Name |
|---|---|---|
| Per-instance counted objectives | 203 | `<Title> - Cache N`, `<Title> - Totem N`, `<Title> - Nullify N` |
| Reclaim | 11 | `<Title> - Reclaim` |
| Custom | 3 | `<Title> - Custom` (missions 1, 19, 20) |
| Mission Complete | 19 | `<Title> - Mission Complete`, every mission but the finale |

Three things about this that are easy to get wrong:

- **The instance PREFIX is not the type word.** Objective slot 4 is `Collect`, but
  its locations are named `Cache N`. `MissionRules.InstanceKind` owns that
  mapping, and building the type-shaped name instead matched nothing - which
  silently disabled the map's glyph colouring once already.
- **Optional objectives count.** A mission's nullify targets are locations whether
  or not the mission requires nullifying them.
- **Instances are numbered by IDENTITY.** "Totem 3" is one particular totem,
  ranked by map cell - see "An instance is a STRUCTURE, not an ordinal" below.
  Every structure carries `UnitManager.cellX`/`cellY`.

The per-mission counts live in `INSTANCE_COUNTS` (`apworld/cw4/locations.py`), not
in this document, so they cannot drift. `REQUIRED_OBJECTIVES` does not drive the
location table - it feeds mission-completion requirements and the
`required_objectives` slot data.

Client/apworld contract (slot_data requirement groups, persistence, tracker
colors, save archiving): see design/2026-08-25-mod-wiring-design.md.

## Regions and access

**Missions are OPEN.** Every mission region connects directly from Menu and is
gated on one thing: its `Mission Unlock` item. There are no planet-graph edges -
the campaign's linear chain is display-only.

Unit logic is NOT on the region edge. It sits on the LOCATIONS inside each
mission, which is what lets a player enter a mission they cannot yet finish and
still collect the checks they can reach. That distinction is load-bearing for the
finale: Founders holds 24 checks, and gating entry would put all of them behind
the mission count. Only two wait for it, `Founders - Custom` and
`Founders - Nullify 11` (see Scope).

Spheres are emergent: Archipelago computes them from these rules during fill.

## Unit logic

The rules are explicit per-mission tables in `apworld/cw4/rules.py`, NOT semantic
predicates. An earlier draft used SC2-style `has_offense` / `has_economy` /
`has_antiair` categories derived from the vanilla unlock schedule; that was
abandoned because it disagreed with how the missions actually play. The tables are
`OFFENSE`, `GREENAR_CHAIN`, `PREREQUISITES`, `MISSION_EXTRA`, `MISSION_SOFT`,
`OBJECTIVE_OWN`, `OBJECTIVE_SOFT`, `OBJECTIVE_INSTANCE_EXTRA`,
`OBJECTIVE_INSTANCE_SOFT`, `WAIVES_MISSION_REQUIREMENTS`, `WAIVES_INSTANCE`,
`DEFENSIVE` and `EASY_DEFENSE`, and the sections below describe each. The
`_SOFT` tables hold what logic assumes but play does not strictly need: the
tracker paints those checks yellow rather than red when they are missing.

Four points the abandoned predicates got wrong, spelled out because they are the
mistakes most likely to be re-introduced:

- **Offense is Cannon OR Mortar. Sprayer is NOT offense** - it burns bluite, and
  every bluite map was judged short of the resource for a sprayer-only run.
- **Economy is not in logic as a general rule.** No ERN, no Factory-for-storage
  general rule, and no blanket Miner. The Miner is in logic only where a played
  map showed it was needed - six missions, pinned by
  `test_miner_appears_only_where_verified` - and Tower of Darkness, the mission
  first suspected, needs none; see "Cross-mission questions, answered".
- **Anti-air is not required in the standard tier, with three exceptions.**
  Missile Launcher gates nothing in standard. Sniper gates The Compound and
  Wallis mission-wide and Sequence's twelve harder nullify targets, its Reclaim
  and (soft) its buried cache - and so, in logic, its Mission Complete - and is
  one option of three for Somewhere in Spacetime's nullify and reclaim (soft).
  Under `logic_difficulty: casual` one of them - either - is required from
  mission 6 onward; under `easy` the same, and then from mission 13 both are,
  and both weapons too.
- **Logic is NOT bounded by the vanilla unlock schedule.** The draft claimed logic
  "never requires MORE than vanilla, only equivalents". That is false, and
  deliberately so: mission 11 needs Porter or Platform (vanilla gives them at 12
  and 18), mission 12 needs Shield (vanilla: 13), mission 15 needs Chronat
  (vanilla: 16). What a mission REQUIRES is a fact about the mission, not about
  the order the campaign hands out units.

## Client behavior (proven by probe)

- Locks/unlocks: per-frame whitelist enforcement + LeftPane refresh recipe.
  Unit gating is genuinely per-frame; the mission MAP is not - it is driven by
  `Span.Start` and `SpanNetworkPlanet.Refresh`, see docs/developing.md.
- Live delivery: works mid-mission (the same LeftPane refresh,
  `LeftPane.RefreshUnitBuildPanes`).
- Location sends: per-instance, from patches on `Totem.totemComplete` and
  `InfoCache.DestroyUnit` plus a once-a-second safety poll. Nullification has no
  hook and relies on the poll.
- Mission gating: OnLaunch + OnLoad prefixes; map shows native "?" for locked
  missions; LockedPlanet visual + marker recoloring for tracker states.
  **mcs.dat is NOT rewritten** - an early design did that and Steam Cloud
  restores it. The mod owns the display from AP state and leaves the file alone.
  Save isolation moves `saves/farsite` per slot instead.
- Palette: FOUR colours - red not accessible, yellow reachable but not in logic,
  green reachable and in logic, grey finished. Each objective marker on an
  unlocked planet takes the best colour of the checks left in it
  (`TrackerRules.Aggregate`): green if any is in logic (`TrackerStatus.Partial`
  when mixed), else yellow if any is out of logic, else red. Planets themselves
  are not tinted; a locked planet shows the game's "?".
- Menu: chronom/markV/colonies/editor hidden; AP login panel functional.

## Survey data (probe v0.54, automated, 2026-08-25)

### Mission graph

Linear chain: story0 (09 Leo, 266 - tutorial) -> story1 -> ... -> story20.
Each planet's connectedPlanetGUIDS points to exactly the next mission;
story20 terminates. Titles:
Farsite, Home, Not My Mars, Ruins Repurposed, We Know Nothing, We Were
Never Alone, Hints, Serious, More and More, War and Peace, Shattered,
Archon, The Experiment, Somewhere in Spacetime, Tower of Darkness, The
Compound, Sequence, Wallis, Founders, Ever After.

### Vanilla unlock schedule + enemies (NEW units per mission, cumulative)

| # | Title | NEW units | Req obj | Enemies at start |
|---|---|---|---|---|
| 1 | Farsite | riftlab, tower | 1/6 | - |
| 2 | Home | cannon | 3/6 | Emitter x1 |
| 3 | Not My Mars | mortar, nullifier | 2/6 | Emitter x2 |
| 4 | Ruins Repurposed | miner, pylon | 2/6 | Emitter x4 |
| 5 | We Know Nothing | factory, greenarrefinery | 2/6 | - |
| 6 | We Were Never Alone | missilelauncher | 1/6 | Emitter x3, Spore x6 |
| 7 | Hints | sprayer | 2/6 | Emitter x2, Spore x2 |
| 8 | Serious | terp | 1/6 | Spore x1 |
| 9 | More and More | - | 2/6 | BlobNest x3, Emitter, Spore x2 |
| 10 | War and Peace | ernportal | 2/6 | BlobNest, Emitter, Spore x3 |
| 11 | Shattered | sniper | 2/6 | BlobNest, Emitter, Spore x2 |
| 12 | Archon | porter | 2/6 | Spore x2 |
| 13 | The Experiment | bomberpad, runway, shield | 2/6 | BlobNest, Emitter x5, Spore x2 |
| 14 | Somewhere in Spacetime | - | 2/6 | +SkimmerFactory x3 |
| 15 | Tower of Darkness | - | 3/6 | BlobNest x4, Skimmer x2, Spore x2 |
| 16 | The Compound | acbomberpad, chronat, microrift | 2/6 | BlobNest x2, Emitter x5, Skimmer x2, Spore |
| 17 | Sequence | - | 1/6 | BlobNest x2, Emitter x7, Skimmer x2, Spore x2 |
| 18 | Wallis | platform | 1/6 | AirSacBubble x22 + full mix |
| 19 | Founders | - | 2/6 | AirSacCauldron x2 + full mix |
| 20 | Ever After | rocketpad | 4/6 | BlobNest, Spore |

Notes:
- airship, bertha, sweeper NEVER unlock in the campaign (SPAN/bonus units) -
  free extra AP items, already proven grantable.
- Anti-air need begins exactly at story6 (first spores) = vanilla grants
  missilelauncher there. Skimmers from 14, AirSacs from 18.
- nullifier arrives at story3 - the nullify-objective win condition unit.
- Objective slots are always 6; required counts 1-4 (story20 requires 4).

### Derived logic categories - SUPERSEDED, kept as the discarded approach

These were the first attempt: semantic categories inferred from the vanilla unlock
schedule. **None of it is in the code.** It is kept because knowing what was tried
and why it failed is worth more than a clean page - the failure being that a
category derived from unlock ORDER says nothing about what a mission needs, and
the designer's playthrough disagreed with it mission after mission.

    has_offense = cannon OR mortar OR sprayer   (sprayer is NOT offense)
    has_nullify = nullifier                      (now type-wide, all 20)
    has_antiair = missilelauncher OR sniper      (casual tier only)
    has_economy = miner                          (not a general rule; six missions)
    has_terraform = terp                         (per-objective, not per-mission)
    Baseline: never stricter than vanilla        (false - see Unit logic above)

Every line above is wrong in the way noted beside it. The real rules are the
explicit tables in `apworld/cw4/rules.py`.


## Logic corrections from the designer (user, 2026-08-25) - the original brief, SUPERSEDED where marked

Kept as the brief the tables were built from. Where it differs from
`apworld/cw4/rules.py`, the code and the sections above and below win.

Mission order: **open missions** - any mission whose Unlock item is held is
playable (unit logic permitting). The linear chain affects map display only.

Real unit requirements (looser than vanilla schedule):
- **Cannons can do most anything.** Mortars: same but a little harder.
  Sprayers additionally require blueite (resource availability per mission).
  -> has_offense = cannon OR mortar (sprayer only counts where blueite
  is obtainable).
  (SUPERSEDED: Sprayer is in no rule - see "Unit logic".)
- **Snipers / missile launchers are nice-to-have**, defensive/survival aids,
  NOT win requirements. May soften difficulty on spore-heavy missions but
  logic must not require them... except possibly survival-objective cases.
  (SUPERSEDED: Snipers are required on The Compound, Wallis and Sequence.)
- **Nullifier is ONLY needed for "nullify enemies" objectives** - not for
  general mission completion. Nullify-objective locations require it;
  missions themselves usually don't.
  (SUPERSEDED: every Reclaim check needs it too, and Archon needs it
  mission-wide - see the addendum below and "Per-objective requirements".)
- **Air units** (runway/bomber/acbomber) need enough energy + space;
  **rockets are their own thing** (rocketpad).
- **Refinery (greenarrefinery) is required for: rocket, platform, and
  beacon (chronat)** - prerequisite chain in item logic.
  (SUPERSEDED: now the Factory alone; the refinery was merged into it.)
- **Factory may be needed to hold greenar/blueite/redon** before use
  (verify in-game which resources need factory storage).
  (ANSWERED: not in logic - see "Still not in logic, deliberately".)
- **Miners can mine blueite only on missions that allow it / have ground
  for it** - per-mission resource table needed (future survey pass:
  resource deposits per map).
- **Some missions might need porter to complete** - identify which
  (per-mission review needed).
  (ANSWERED: Porter is never the only way - see "Cross-mission questions,
  answered".)

Revised baseline rule sketch per mission:
  in_logic(storyN) = MissionUnlock(N)
                     AND has_offense (cannon|mortar) [story2+]
                     AND has_economy(miner) [storyN where energy demands]
                     AND porter [only the porter-required missions]
                     (ANSWERED: Porter is never the only way; see above)
  objective-level rules:
    nullify objective -> nullifier
    collect/custom objectives -> per-mission review
  difficulty options can add sniper/missile "recommended" tiers (like SC2
  logic levels: casual requires defenses, hard does not).

Addendum (user, 2026-08-26) - objective requirements:
- **Totems objective requires the greenar chain**: totems are fed liftic, which
  these maps supply only as greenar for the refinery and factory to convert, so
  the chain is required wherever a Totems objective is a location. **14** of
  the twenty carry it - 5, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 18, 19, 20 -
  written per mission in `rules.OBJECTIVE_OWN`. Missions 2, 3 and 4 require
  NOTHING of their own for their totems: they run off loose liftic caches, so
  there is deliberately no type-wide Totems rule. The chain is the Factory alone
  (`rules.GREENAR_CHAIN`): the Factory item unlocks the refinery too, since
  2026-09-03.
- **Nullify objective requires the Nullifier**, **type-wide on all 20
  missions**. Encoding it only on the four missions that require nullifying
  left every OPTIONAL nullify target reachable bare-handed once those targets
  became checks - 104 of the 120 nullify locations. Every Reclaim check needs it
  too (type-wide since 2026-09-03). A mission needs it only through a required
  objective or a mission-wide rule: Archon requires it mission-wide
  (`MISSION_EXTRA[12]`, hedged), so its Mission Complete carries it; the
  Mission Complete checks of 2, 6, 11, 15 and 20, and Founders' Victory event,
  carry it because a required objective there needs it; and Sequence's (17)
  carries it in logic only, because its required Collect includes the buried
  cache, which logic approaches with a Nullifier and a Sniper.
Caveat: Totem.ammoWares is authored PER MAP (ware type -> amount), so a map
could in principle demand a different ware. GetAmmoWareWanted reads 0 for all
wares at mission start, so the live requirement was not readable - the blanket
greenar rule is the designer's, not measured.

## Per-mission logic, derived from the playthrough (2026-08-30) - IMPLEMENTED

The worksheet (design/mission-requirements-worksheet.md) is filled in, and
`apworld/cw4/rules.py` is built from it, mission by mission.

**Written as an explicit per-mission table, not derived from objective type.**
The type is not what decides: missions 2, 3 and 4 power their totems from liftic
lying on the ground while mission 8 needs the whole greenar chain. A first
version derived rules from the type and was wrong in both directions - it also
missed that most missions let the player take their cache with nothing but a rift
lab and one tower.

Reading rules: only what is genuinely REQUIRED becomes logic ("helped but not
needed" is difficulty-tier material, so snipers and missiles are out, except
Snipers on The Compound, Wallis and Sequence, where play showed they are
needed); and where the worksheet hedges, require rather than not, since
too-tight logic only makes seeds linear while too-loose can make them unwinnable.
Hedged calls are marked HEDGED in the code with the note they came from.

### Completing a mission

Offense (Cannon OR Mortar) on all 20. Sprayers are excluded: they burn bluite and
every bluite map was judged short of the resource for a sprayer-only run. Five
missions add to it (`MISSION_EXTRA`):

| Mission | Extra | Source |
|---|---|---|
| 3 Not My Mars | Miner | "weapon only is red" (2026-09-13): towers cannot carry energy across to the objectives' islands |
| 12 Archon | Nullifier | HEDGED: an enemy shuts off energy production, "super hard to do anything without a nullifier" |
| 12 Archon | Shield | HEDGED: the map rains creeper, "doable/not super hard mode if you get SHIELDS as it creates a safe space" |
| 16 The Compound | Sniper | saw blades die only to snipers, "no way to do any objectives without" |
| 18 Wallis | Sniper, and Cannon specifically | "You need snipers to actually do this level as a hard requirement"; "Mortars and Snipers only is not possible (red)" (2026-09-08) |
| 20 Ever After | Miner, Cannon AND Mortar | "you need Miners, morters and cannons. hard requirement" - the only mission needing both weapons |

Three more add a requirement that logic assumes and the tracker paints yellow
rather than red when it is missing (`MISSION_SOFT`): Pylon or Porter on 3 Not My
Mars, Miner on 4 Ruins Repurposed, Miner on 18 Wallis.

The Compound and Wallis are the only missions where a sniper is required
mission-wide **in the standard tier**; Sequence's harder nullify targets need
one per instance. Under `logic_difficulty: casual`, a Sniper OR Missile Launcher is
required from mission 6 onward. Under `easy` (added 2026-10-06) that holds
until The Experiment, mission 13, and from there every one of Sniper, Missile
Launcher, Cannon and Mortar is required - by story number, so every SPAN map
too, and every check except the free caches.

The boundary moved once. The first version asked for all four from mission 6,
as requested ("an easy difficulty that adds both of them, and the other
starting weapon from the same mission onward"); the designer then judged that
too early for the second weapon and asked for it "wherever i said in level
order where it starts to get harder". The worksheet says it twice. Its note on
mission 10, War and Peace, reads "the map difficulty starts to ramp here"; its
note on mission 13, The Experiment, reads "This is a tougher map ... Sniper and
Missle (factory) nice to have to make easier. might be able to do with only
moarter, but cannon will make this easier ... another small spike in map
difficulty." The boundary is mission 13, the designer's choice. See
`rules.EASY_FULL_FROM`.

The generated logic table names the three missions where easy reaches further
than casual: Sequence, The Compound and Wallis each have a check that already
needs a Sniper in standard, so casual's either-or adds nothing there and easy's
four do. Measured over 21,000 seeds in all seven earlysweep shapes - solo,
two and four CW4 players, and CW4 beside one to four other games: 0
generation failures.

### Caches that need no weapon

Ten Collect checks need NOTHING - not a weapon, not the mission's extras. Each is
the cache a player takes with the rift lab and a single tower before the creeper
arrives, stated mission by mission in the worksheet ("You can get the item
immediately with rift lab and single tower"): missions 2, 3, 4, 5, 7, 10, 11, 13,
14, and Farsite's first cache (`WAIVES_INSTANCE`). Archon also waives the weapon,
for a different reason - its caches are buried - and so needs only a Terp for
its near-centre cache: "you can get with just a terp" (designer, 2026-09-16). Its
far cache re-states a weapon, plus Pylon or Shield to get there, and logic wants
Shield and Factory, because it sits outside the starting shield in the rain. See
the comment on WAIVES_MISSION_REQUIREMENTS in rules.py.

This is what makes a starting weapon unnecessary, and it is why cannon, mortar and
sprayer can all stay real checks rather than one being handed over up front.

Not waived, because the worksheet says the opposite: More and More ("No easy way
to get the item at the start ... it starts under creep"), Tower of Darkness ("No
easy way to get item. need to fight back creep"), The Compound, Sequence, Wallis,
Founders. (We Were Never Alone, Serious and Ever After have no cache.)

### Per-objective requirements

WHAT each check needs is in [randomizer-logic.md](randomizer-logic.md), which
`tools/audit/logictable.py` regenerates from `rules.py` and which is therefore
the only document here that cannot drift. This table carries only the WHY, which
the generated table has no room for.

| Objective | Why it is written the way it is |
|---|---|
| Nullify, every mission | TYPE-WIDE rather than per-mission. Encoding it only where nullifying is required left every OPTIONAL nullify target - 104 of the 120 nullify locations - reachable bare-handed. |
| Nullify on 11 Shattered | The targets are across open space, so a mover earns its place here. |
| Nullify on 15 Tower of Darkness | A Chronat beacon is the only way to reach the centre. |
| Totems on 2, 3, 4 | No Factory: these three run off loose liftic caches, which is why the Factory is written per mission in `OBJECTIVE_OWN` rather than as a type-wide Totems rule. They still need whatever the mission needs. |
| Totems, the other fourteen | Totems are fed liftic made from greenar, and the refinery-and-factory chain is ONE item (they were merged), so the rule names the Factory alone. |
| Reclaim on 6 We Were Never Alone | HEDGED. The requirement is the designer's "probably nessesary", not a measurement, and is flagged so it can be revisited. |
| Collect on 12 Archon | Buried, so a Terp. The far cache also needs a weapon and a Pylon or Shield, and logic wants Shield and Factory - see above. |
| Collect on 16, 18, and cache 1 on 17 | Buried - Terp. Sequence's cache 2 needs only a weapon. |
| Collect on 19 Founders | Buried (Terp) AND in darkness, so a Chronat as well. |
| Custom on 19 Founders | The obelisk reactors and then the neutron reactor, behind enemy lines, which is why it needs a Platform or Terp to leave the starting island on top of the Nullifier. It also needs the finale count, because the mod keeps the neutron reactor from being nullified until the count is met. |

### Structural rules

**Mission Complete inherits its objectives.** A mission cannot end until its
required objectives are done, so its completion check carries the mission's own
requirements plus every requirement group of every check of each required
objective (`rules.mission_complete_requirements`) - per-instance rules
(`OBJECTIVE_INSTANCE_EXTRA` / `_SOFT`) and the type-wide Nullifier included. On
the campaign that matters in two places. Sequence's only required objective is
Collect, and its buried cache needs a Terp (hard) and, in logic, a Nullifier and
a Sniper, so its Mission Complete - and with it the Beaten event the finale
count reads - needs them too. Archon's far cache adds "Pylon or Shield" to its
Mission Complete's strict (physical) layer. Folding in only the objective-wide
rules, as an earlier version did, left Sequence's Mission Complete asking for a
weapon alone once its Terp moved from the objective to the buried cache. A
waived cache waives the weapon for ITS check only.

**A SPAN map is won by completing ANY ONE of its objectives in full**
(designer's rule). So no SPAN objective is individually required, except
Chanson's Custom, which the game itself flags required: `required_objectives`
in slot data is empty for every SPAN map but Chanson's. A SPAN map's Mission
Complete carries the map's own requirements plus one OR group of whatever
completes some objective: on most maps "Factory or Nullifier" (every totem, or
every nullify target, or the reclaim), and nothing extra on Mark V Sample,
Before Time and Day of Infamy, whose totems need nothing beyond a weapon, nor
on Chanson, whose required Custom needs nothing beyond a weapon either. The mod's
win safety net (`LocationWatcher.SendRequiredObjectives`) sends only required
objectives' checks, so a SPAN win sends none but Chanson's Custom; each
objective's checks are sent as the player completes them. Treating every
enabled objective as required, as the first SPAN version did, made Mission
Complete ask for a Factory on 23 maps and made a SPAN win send every
objective's checks.

**Prerequisite expansion.** Platform, Chronat and Rocket Pad need the greenar
chain to build, so any rule requiring one also requires the Factory (the chain is
one item now). Done in one place (`rules._expand`) so it cannot be forgotten. For
an any-of group like "Porter or Platform", where only one branch needs it, it
adds a clause rather than the bare prerequisite - "Porter or Factory" beside the
original group - so the Porter route never pays for a factory and a lone
Platform still does.

**slot_data contract.** Each `location_requirements` entry is COMPLETE. A
consumer must not AND it with the mission's entry - a mission's cache is often
collectable long before the mission is winnable, and combining them would hide
that.

**An instance is a STRUCTURE, not an ordinal (2026-09-08).** `Nullify 3` is one
particular enemy, identified by its map cell and numbered by sorting
`(cellY, cellX)` ascending. It used to be "the third one you finished" - a
high-water mark, `_sentUpTo[index] + 1` - which covered 203 of the 236 locations
and was wrong in a way that mattered: the apworld hangs different requirements
off different instances, and those requirements were landing on whichever
structure the player happened to finish in that slot.

Shattered is the clean demonstration, and it is the bug the designer reported
from play ("Shattered says it can do the final totem (top left corner), but you
need porter or platform"). Its three totems sit at cells (54,48), (201,141) and
(18,185); the mover requirement belongs to (18,185), the top-left one beside the
nullify targets, which sorts to instance 3. In the recorded run the game's own
iteration order (which is undefined) presented (18,185) FIRST, so under the
high-water mark finishing it credited `Totem 1` - an instance carrying no mover
requirement at all. Measured end to end by `tools/instance-identity.sh`, which
now requires the check sent to match the completed cell's rank and forbids
`Totem 1` when the completed totem is not rank 1 (that half SKIPs on a run where
the game completes rank 1).

**Two questions, and only one of them involves position.** Conflating them is
the natural misreading, so to be explicit:

| | "is it done?" - read off the structure | "which one is it?" |
|---|---|---|
| Nullify | `u.IsSuppressed()` | cell rank |
| Totems | `tm.totemComplete` | cell rank |
| Caches | absent from `gs.mustCollect` | cell rank, by elimination |

Running liftic into a totem is **not** detected positionally. The watcher walks
the game's own list, points at each totem and asks *that object* whether it is
complete; the same for enemies. The cell is a NAMING rule - it turns "this
object is done" into "Totem 3" - not a detector. Caches are the sole exception,
and there it genuinely is positional, because a destroyed cache leaves nothing
to ask.

That split is also why nullify and totems needed no extra machinery to survive a
save and reload, while caches did: a suppressed enemy and a finished totem are
still standing there wearing their flags, so the whole picture can be rebuilt at
any moment. It is the same fact behind the original nullify bug - the old code
watched the SIZE of `nullifiableUnits`, and that list never shrinks, because the
units are marked rather than destroyed.

**There are no ids.** `UnitManager` has no `guid`, `uid` or `unitId`; the only
GUIDs in the game belong to mods, packs, maps and planets. The cell is the
identity for all three kinds, and it is literally the same pair of properties in
every case - `InfoCache : UnitManager`, and although `Totem` is a component with
no cell of its own, the unit on the same object has one. Measured across all 20
missions: **all 63 totems resolved through that unit** (`cellFrom=unit`), so the
`transform.position` fallback never ran. All three kinds therefore share one
coordinate space, spanning roughly x 5-244, y 6-197 - which is what makes
comparing a totem's position to a nullify target's meaningful, and that
comparison is how Shattered's mover-gated totem was identified (21 cells from
the nearest enemy, where the other two are 96 and 86 away).

Campaign-wide, from `tools/instance-dump.sh` over all 20 missions: 203
structures (120 nullify, 63 totems, 20 caches), **zero unreadable cells, and no
two structures of the same kind sharing a cell.** So no instance numbers are
interchangeable in practice. `InstanceIndex.HasSharedCell` still guards the case
and the mod logs a warning if it ever appears, but nothing in the campaign trips
it.

Three consequences worth keeping in view:

- **Difficulty is not monotonic in the index**, so the old cumulative tier table
  (`(9, [...])` meaning "instances up to 9") had to become an explicit
  per-instance map. Sequence proves it: its two easy targets sort to 6 and 11,
  in the middle of the hard ones.
- **The ordering must be an explicit sort.** The game keeps these in HashSets, so
  the order structures arrive in is not an identity. Two structures sharing a
  cell make their numbers interchangeable; `InstanceIndex.HasSharedCell` reports
  it and the mod logs a warning, which matters only on a mission with
  per-instance requirements.
- **Caches cannot be identified from live state, so their cells are KNOWN
  instead.** A nullified structure keeps standing wearing `IsSuppressed()` and a
  finished totem keeps `totemComplete`, but a collected cache is DESTROYED -
  measured on Farsite, `mustCollect` 2 to 1 and the InfoCache objects in the
  scene 2 to 1, none flagged `retrieved`. There is no id to fall back on either:
  `UnitManager` has no `guid`, `uid` or `unitId` (checked), and the only GUIDs in
  the game belong to mods, packs, maps and planets.

  The cell itself is a perfectly good identity, though, and cache positions are
  **map** data - they do not vary with a save, a seed or a playthrough. So the
  set is not discovered, it is known: `MapCells.cs`, generated by
  `tools/gen_mapcells.py` from a full 20-mission dump, and collected = known
  minus remaining. 17 missions have caches, 20 cells in all, cross-checked
  against the apworld's `INSTANCE_COUNTS` by `audit.py` in both directions and
  per row length, since a row of the wrong length would shift every index after
  the gap.

  Under it sits plain counting, which loses which cache was taken without ever
  mislabelling one. The table is only trusted when its row length matches what
  the game reports AND every cache still standing appears in it, so a cache
  moved by a game update drops to counting with a logged warning rather than
  confidently naming the wrong one.

  Knowing the set, rather than observing it, is what serves a save whose
  caches were taken before the mod was installed. A mission the table does not
  cover falls through to counting and loses nothing by it: every mission with
  two or more caches (1, 12 and 17) has a row, and every SPAN mission has at
  most one cache, where there is no ordering to lose.

### Starter missions are RANDOM, and there is no starting weapon

The only real constraint on the opening is that something must be reachable with
an empty inventory, or the generator has nowhere to place a first item. That
means a mission whose cache can be taken with the rift lab and a single tower.
Nothing requires the campaign to start at its beginning - missions are open - so
the starters are drawn at random from the ten that qualify (1, 2, 3, 4, 5, 7,
10, 11, 13, 14 - `roster.STARTER_ELIGIBLE`) and every seed opens somewhere
different. `starter_missions` sets how many, default 2. With SPAN on, the first
starter is always one of those ten and any other may be Far York Farm
(`roster.SPAN_STARTER_ELIGIBLE`).

Farsite IS eligible, and getting there took a rule change. Its first cache is
free and its second is not, and while a waiver was keyed by (mission, kind) the
two shared one rule - so mission 1 was excluded entirely, making it the only
mission that could never open a seed. Waivers are now keyed by INSTANCE
(`rules.WAIVES_INSTANCE`), an instance being a specific structure ordered by map
cell, so Farsite waives cache 1 alone. Archon stays excluded: it waives the
weapon, but its caches are buried behind a Terp.

`opening.force_early_mission` additionally forces one more unlock that is not
already a starter - a free-cache mission when one is left in the roster,
otherwise any roster mission - unless the bootstrap runs, which widens the
opening instead. Without something like it, generation failed on 1 of the first
20 seeds tested.

**Every mission's unlock has an item id, including ones that start unlocked.**
Ids must not shift with the starter set - building them from the non-starters
was harmless while the set was a constant and would have silently broken the
client the moment it became an option. Starters simply are not added to the pool.

### Founders is the finale, Ever After is a side branch

From the worksheet's mission 20 notes: "It's a hard map, but not good for a
finale. I would say currently lock Founders (19) as the finale, and have this as
an additional level ... have it connected to level 18 as a new branch and it can
be to the right of Wallis."

Implemented: `FINAL_MISSION = 19` in the apworld and `MissionRules.FinalMission`
in the mod, so finishing Founders sends the goal and Ever After is an
ordinary mission with its own Mission Complete check. FinalePlacement hangs
the twentieth slot's mission off slot 18, to its right (Ever After off Wallis on
a campaign-only seed).

### Cross-mission questions, answered

- **Greenar for totems**: missions 2, 3, 4 run off loose liftic, no refinery.
- **Porter**: never the only way; every group it appears in also offers a
  Platform or a Pylon (Not My Mars, Shattered, Sequence).
- **Terp**: buried caches on 12, 16, 17, 18, 19.
- **Sprayer / bluite**: never sufficient alone.
- **Air units**: never the only way to reach anything.
- **Miner / economy**: ANSWERED 2026-08-31 for Tower of Darkness, where it stays
  out of logic. Tower of
  Darkness was the one mission where mining "might" be needed, so it was played
  with exactly its logic requirements granted and no Miner, no Pylon, no Platform,
  no Terp and no energy items - the worst case a seed can hand a player.
  Designer's verdict: *"Yes very doable with no miners on Tower of Darkness. not a
  requirement. the snipers are a little more important."* Followed by the
  clarification that settles it: *"snipers are not needed, but nice to haves. you
  can beat the level without them."* That is difficulty-tier material and the
  casual tier already covers it from mission 6 onward. It is explicitly NOT a
  hedge - unlike Archon's two entries, which were hedges and were promoted on
  purpose - so it must not be promoted into `MISSION_EXTRA` later.
  `test_sniper_on_tower_of_darkness_is_casual_only` pins the sniper half.
  The miner half is pinned by `test_miner_appears_only_where_verified`, which
  lists the six missions where the Miner IS in logic, Tower of Darkness not
  among them.

### Still not in logic, deliberately

Factory-for-storage as a general rule, Miner as a general rule, and anything
about ERNs. The worksheet does not establish them as required, and guessing
would risk unwinnable seeds in the one direction that matters.

The Miner is in logic only where play put it: six missions (Not My Mars, Ruins
Repurposed, Serious, Sequence, Wallis, Ever After), pinned by
`test_miner_appears_only_where_verified`. Tower of Darkness, the mission it
could have got wrong, is played and reported above.

## Traps, energy items and the option set (2026-08-30) - IMPLEMENTED

### Traps

The seven effects from the feasibility spike became items:
`Spore Strike Trap`, `Spore Scatter Trap`, `Rift Breach Trap`,
`Energy Drain Trap`, `Emitter Overdrive Trap`, `Unit Stun Trap`,
`Ammo Drain Trap`. Six are generated, each with a weight option, and
`trap_percentage` (default 50) sets what share of the slots left after every
fixed count they take. Emitter Overdrive was pulled from the pool on 2026-08-31, and on 2026-10-20
its weight option and the mod's effect were removed too; only its item id
remains, because ids are positional. Every effect is temporary and recoverable - permanent terrain deformation
was dropped during the spike precisely because it could strand a mission.

**Traps must fire exactly once, and only in a mission.** Two hazards, both
handled in `Appliers/TrapApplier.cs`:

- Reconnecting re-delivers the WHOLE received-items list. Firing on the receive
  event would replay every trap the player had ever been sent. Progress is a
  persisted high-water mark (`SlotState.TrapsApplied`) over that list instead,
  saved through `SlotStore` and carried across the connect path, so it survives
  a reconnect and a restart - tested in `SessionReconcileTests`. See
  [design/2026-09-04-offline-and-disconnects.md](design/2026-09-04-offline-and-disconnects.md).
- A trap received at the menu has nothing to act on. Those queue until the next
  mission has a placed rift lab, then fire one per frame.

Trap names are pinned by tests on both sides. The mod dispatches on the exact
strings, so a rename would otherwise stop traps firing silently rather than fail.

**RENAMED 2026-09-07, with no aliases.** Every trap gained a ` Trap` suffix and
`Creeper Surge` became `Rift Breach Trap`.

- The suffix is the real convention, measured rather than assumed: of the 36
  worlds in a 0.6.7 checkout that classify anything as a trap, 26 put " Trap" in
  the NAME (109 distinct names). NONE use parentheses - "(Trap)" appears in no
  world. `docs/world api.md` defines only the `trap` CLASSIFICATION, which is
  what trackers read, and says nothing about names.
- "Creeper Surge" described the wrong thing. A surge implies emitters ramping
  up; the effect drops a 49-cell slab of depth-2 creeper 12 cells from the rift
  lab. "Rift Breach" says something got through nearby and sits beside the rift
  lab and Microrift in CW4's own language.
- **Item ids did not move.** They are positional and this was a rename in place,
  so the trap block still occupies 4040050-4040056. The name count was 79 at the
  time; the 26 SPAN unlocks were APPENDED after it, so it is 105 today and the
  trap block is where it always was.
   A seed generated before the rename therefore sends the OLD name, which the
  mod no longer recognises, so its traps silently stop firing - accepted
  deliberately ("new is always better") rather than carrying an alias table.
- The yaml option keys did NOT change. `trap_weight_creeper_surge` still names
  the Rift Breach weight, because renaming an option would invalidate every
  existing yaml for no benefit. Only its display name and docstring moved.

The unit suites do pin the two sides SEPARATELY - `test_options.py` hard-codes
the Python list, `TrapRulesTests` hard-codes the C# strings - and neither can
see the other, so a rename applied to one side only passes both. What closes
that is not a unit test but `tools/audit/audit.py`, which reads `TrapRules.cs`
as text and compares it against `items.POOL_TRAP_ITEMS` (the generated traps;
`items.TRAP_ITEMS` until Emitter Overdrive's effect left the mod). It caught this rename, and
in doing so caught itself:

    FAIL every apworld trap name exists in the mod's TrapRules: ['Rift Breach Trap']

was reported when the mod's side HAD been renamed correctly. The check matched
the C# names by PREFIX (`Spore|Creeper|Energy|Emitter|Unit|Ammo`), and "Rift
Breach Trap" begins with none of them - so a correct rename and a half-done one
were indistinguishable to it, and the one rename it most needed to verify was
the one it could not see. It now reads the `const string` declarations, and
asserts the count plus both directions, so a name present on only one side fails
whichever side is missing it.

**OPEN, from play (2026-09-07): Unit Stun is far harsher than the other five.**
The designer's words: "Stun traps are by far way worse than any other trap. It's
fine for now, but just note that down." Not a bug and not scheduled - recorded
so whoever tunes trap weights next has the observation instead of rediscovering
it, and so the imbalance is a known state rather than an oversight.

Why it plausibly lands harder than the rest: the other five take something away
for a while and let you play around the loss - ammo, energy, a wave of spores you
can shoot down. Stun removes your ability to ACT, across "204 player unit(s)
stunned for each unit's own STUN_TIME (avg 300 ticks ~10s)" in one measured
firing, so nothing responds while the creeper keeps flowing. That is closer to a
pause with the enemy still moving than to a setback.

If it needs addressing, the cheapest lever is `trap_weight_unit_stun`, which
already exists and needs no code - it is 100 like the others, so lowering it
weights the pool away from stuns without removing them. A behavioural change
(stunning a fraction of units, or capping the duration) would be a code change
in `TrapEffects` and would want its own measurement.

### Energy items

`Progressive Energy Storage` and `Progressive Base Generation`, both applied to the rift
lab - the only real levers CW4 exposes (see research-findings.md, "Energy: the
store is the rift lab's ammo"). The designer first asked for storage with
diminishing returns and generation that ramps; both curves were replaced, and
each copy is now worth the maximum divided by the copy count
(`EnergyRules.StorageBonus` / `GenerationBonus`), so the last copy lands exactly
on the maximum and no copy is dead.

The yaml exposes a CEILING and a COPY COUNT for each, and the per-copy amounts
are derived from the pair rather than configured directly - so a player tunes
where the item line ends up, not how each step is sized. The live defaults are in
`options.py` and are tabulated for players in
[installation.md](installation.md); they are not repeated here, because a table
that has to be kept in step by hand is exactly what drifted before.

| Option | What it sets |
|---|---|
| `energy_storage_max` | total capacity added once every copy has landed |
| `energy_storage_copies` | how many copies that total is divided across |
| `base_generation_max` | total generation added once every copy has landed |
| `base_generation_copies` | how many copies that total is divided across |

**Item names carry no amounts.** Ids must be identical across every yaml, so
`Energy Storage +50` would break the client whenever a player retuned an option.
The amounts travel in slot_data.

### The narrow opening, and the bootstrap that fixes it (2026-09-01)

Every starter-eligible mission has exactly ONE cache collectable with no items -
Farsite has two caches but only the first is free - so `starter_missions: 1`, which
was selectable when this was written (the minimum is now 2), gave a one-location
opening. That shape was intended: the single free cache hands you an unlock, that
mission's free cache hands you the next thing, and the seed chains until a weapon
turns up.

It also failed to generate about **12 percent** of the time, and with the fix
below failed **0 times in 300 seeds**. Two separate causes, worth keeping apart.

**Cause one: two early items, one slot.** Archipelago's "early" means a location
reachable holding nothing, and there was exactly one. The world asked for both a
mission unlock and the `early_weapon`, so Archipelago dropped one arbitrarily and
logged that it had. Measured at 60 seeds per setting:

| early items requested | failed to generate |
|---|---|
| mission unlock only | 0 of 60 |
| nothing | 2 of 60 |
| both, as shipped | 7 of 60 |
| weapon only | 13 of 60 |

**Cause two: the fill spending a scarce slot on an item that opens nothing.** With
cause one fixed the rate was still 1.3 percent (4 in 300), all of them the funnel
collapsing at the start. Seed 20100:

    We Know Nothing - Cache 1         -> Mission Unlock: Somewhere in Spacetime
    Somewhere in Spacetime - Cache 1  -> Cannon
    Somewhere in Spacetime - Reclaim  -> Factory      <- opens nothing

Totems wanted Greenar Refinery AND Factory, so a lone Factory was half a pair
(the pair was merged into the Factory on 2026-09-03 - see "Fixing the fill");
nullify targets want a Nullifier. Twenty-nine items were left with nowhere to go.
Archipelago's fill places one item at a time without looking ahead and cannot know
the two are a pair - which is fine when there is slack, and fatal when there is
none.

**It only matters when this world is the only home for its own progression.**
Put another game in the multiworld and the funnel stops being a funnel: the fill
can park Creeper World 4's unlocks in that game's world and fill Creeper World 4's
opening with that game's items. Measured over 40 seeds of CW4 at one starter plus
ChecksFinder, with the bootstrap disabled: **zero** generation failures, 7 opening
checks holding a foreign item, 4 CW4 progression items per seed living abroad.

So the bootstrap stands down whenever another game is present, and that is not
just tidiness - running it there costs the thing a multiworld is for. The same 40
seeds WITH it forced on had **0** foreign items in the opening: it takes the
cross-game placements out of the only checks a narrow opening has. Gated, the
mixed case measures 0 failures in 60 seeds and 8 foreign items back in the
opening.

It DOES run for a Creeper World 4 only multiworld, because every player there has
the same narrow opening and there is no roomier world to lean on: two CW4 players
at one starter each, 40 seeds, 0 failures, the bootstrap running for all 80
player-worlds at an average of 2.6 placements.

KNOWN EDGE: a player who forces their own items local (`local_items`) inside a
mixed multiworld recreates the funnel and is not covered. Rare, and visible in the
yaml, so it is a re-roll rather than a heuristic guessing at intent.

**The fix is `bootstrap_opening`, in `pre_fill`.** While the opening is narrower
than `SAFE_OPENING`, the world places items itself, drawn at RANDOM from those
that actually open something, into a location drawn at random from those reachable
and empty. It stops as soon as there is slack, and the general fill takes over.
It runs only when the opening is narrower than `opening.bootstrap_threshold` -
casual or easy logic at two starters, or a SPAN roster one location wide - and
only when every player is Creeper World 4 (`World.needs_bootstrap`). A standard
campaign seed at two starters never reaches it.

It is not a script. The item and the location are both random draws - the only
thing forbidden is picking something that opens nothing while a dud would be
fatal. Bootstrap length across 40 seeds was 1 to 6 placements, most often 2 or 3,
and the first item varied across eight different items.

**`early_weapon` still works at this width**, which the previous attempt gave up
on. The requested weapon gets first refusal whenever it is one of the productive
choices, and it went first in **31 of 40** seeds at one starter. It is skipped
only where a weapon genuinely opens nothing. Under the rules of the time that
was **We Know Nothing and The Experiment**, exactly the 2-in-10 that made
"weapon only" fail 13 times in 60. Under today's rules a weapon alone opens
checks on only two starters, Farsite (3) and Home (2) - every other starter's
checks also want a Miner, a Factory, a Nullifier or a mover
(`roster.weapon_breadth`).

### Which weapon opens the seed

`OFFENSE = ["Cannon", "Mortar"]` is one OR group, so logic needs either and never
both. Whichever lands early IS the opening weapon and the other is redundant for
the rest of that seed.

Measured over 20 default seeds: the opener is a genuine coin flip, **Cannon 10,
Mortar 10**. An earlier 13-7 sample looked like a bias and was not - reversing the
pair to `["Mortar", "Cannon"]` and regenerating the same seeds produced identical
results, seed for seed, so list order does not choose the winner.

`early_weapon` lets a player choose instead. It is placement, not logic: a rule
saying a mission needs a mortar specifically would be false wherever a cannon also
works, so the option uses Archipelago's `local_early_items`, the same mechanism
that already forces a second mission unlock early; when every player is Creeper
World 4, `opening.place_own_progression` honours the request itself.

**What it costs, measured by ROLE.** The first version of this section compared
Cannon against Cannon and reported a large regression. That was an artefact:
under `unforced` Cannon opens half the seeds, so its median is dragged early,
while under `early_weapon: mortar` it never opens one. Comparing opening weapon
against opening weapon, and second against second, over 20 seeds each:

| | opening weapon | second weapon |
|---|---|---|
| no forcing (before the option) | median 2, range 1 to 4 | median 9, 67 percent in, final sphere 0 of 20 |
| `random` | median 1, always | median 10, 75 percent in, final sphere 3 of 20 |
| `mortar` | median 1, always | median 8, 67 percent in, final sphere 2 of 20 |

The second weapon arrives about two thirds of the way in regardless. That is a
property of an OR pair - the loser is redundant for the whole seed and nothing
pulls a redundant item forward - and it was true before this option existed. The
option does not cause it and cannot fix it.

What forcing buys is an opening weapon in the first sphere rather than somewhere
in the first four. The only real cost is the extreme tail: the second weapon
landing in the FINAL sphere goes from 0 seeds in 20 to 2 or 3.

**It stopped working two days after it shipped, and nobody noticed for a
month.** The table above was measured on 2026-09-01. On 2026-09-03 our own
progression fill arrived (see "Generation reliability" below): on any seed where
every player is Creeper World 4 it places all of our progression in `pre_fill`,
and Archipelago's early-items step runs after that and looks for the requested
items in the pool by name - where they no longer were. The request was dropped
without a warning. Measured on 2026-10-06 over 10,000 solo seeds, the requested
weapon reached sphere 0 on **38 percent** and the early unlock on **11
percent**. Every test checked that the request was RECORDED; none checked where
the weapon LANDED.

A second hole sat beside it. `force_early_*` stood their requests down whenever
the opening was narrower than `bootstrap_threshold`, deferring to
`bootstrap_opening` - which only runs when every player is Creeper World 4. With
another game present, a narrow opening (casual logic at two starters, or a SPAN
roster one location wide) got neither, and 13 to 48 percent of CW4 players in
those multiworlds never had a weapon requested at all.

Both are fixed in v0.2.1: `place_own_progression` places the requested early
items into the locations reachable holding nothing before the rest, inside its
retry loop, and `force_early_*` defer to the bootstrap only when
`World.needs_bootstrap` is true; the weapon also gives way to the unlock when
the opening is fewer than two locations wide (`opening.TWO_EARLY_ITEMS`).
`tools/audit/earlysweep.py` generated 10,000 seeds in each of seven
multiworld shapes - solo, two and four CW4 players, and CW4 beside ChecksFinder,
VVVVVV, Meritous and Timespinner - with 0 failures and every request early. The
same run shows the fill retrying about 7 to 24 times less often than with the
requests dropped. `TestOwnFillHonoursEarlyItems` and four sibling classes pin
it; run against the old code they fail 64 times.

The first row is history rather than a setting. An `unforced` value existed
briefly and was removed: it reproduced the old distribution exactly, but once the
by-role numbers showed the difference was a weapon in sphere 1 versus sphere 1 to
4 and nothing else, a fourth value earning its place in every yaml could not be
justified. Three values that a player can read at a glance beat four that need
this table to tell apart.

`random` is not defined by the world. Archipelago accepts it for any Choice and
resolves it per seed while parsing the yaml, and defining it would actually raise:
Options.py asserts "Choice option 'random' cannot be manually assigned". That is
why the default is the string `"random"` rather than a value - the same pattern
cv64, ffmq and alttp use.

There is no Archipelago primitive for "place this by sphere N". A world can force
an item into sphere 1 (`early_items`) or place it at a chosen location
(`place_locked_item`); nothing in between. Bounding the second weapon to mid-game
would therefore mean pinning it to a specific location, which takes it out of the
shuffle entirely and stops it ever travelling to another player in a multiworld.
That trade has not been made.

Sprayer is a third case and the latest-arriving of the three: it appears in NO
rule (sprayers burn bluite, and every bluite map was judged short of the resource
for a sprayer-only run), so it is never progression and never pulled forward.
Measured median sphere 9 of 13.6, in the last 40 percent of the seed in 14 of 20
seeds. Making it "early in logic" is not available without asserting something the
worksheet says is false; nudging it early as a non-logic item would be.

### Degradation over failure

An unfillable preference must not fail generation: zeroing every trap weight
turns those slots into boons, tested by `TestAllWeightsZero`. The filler weights
that once had the same fallback (to energy storage) were removed on 2026-10-20;
the padding is now the boons, in a fixed alternation with nothing to zero.

The filler fallback used to be build limits, which stopped being a safe default
the moment build limits left the pool - the degradation would have degraded to an
item that does nothing. Worth noting as a shape: a fallback names a specific item,
so removing any item means checking whether something falls back to it.

### Build limits are not generated (2026-09-01)

`SetBuildCountLimit` works, and the cap it writes is enforced - that was verified
in real play, where `limit:tower:3` produced a badge and the game refused a fourth
tower. What does not work is the item, because of the gap between setting a limit
and raising one.

Every building starts at -1, the game's "unlimited" sentinel. `UnitGate.ApplyLimits`
(removed 2026-10-20) deliberately skipped those, and had to: writing base+1 over an unlimited unit would
CAP a unit that had no cap, so a bonus item would arrive as a penalty. With every
base unlimited, every increment is skipped, and a `Build Limit +1` item does
nothing on any unit on any mission.

At the default weights that was 24 items in a 256-item seed - about one check in
ten paying out nothing, with no in-game signal that anything was missing. Same
rule that removed Emitter Overdrive, applied to a worse case: that trap is dead on
roughly a quarter to a third of the campaign, this item was dead on all of it.

Only the ids remain (2026-10-20). The mod no longer applies a build limit and the
`filler_build_limit_weight` option is gone; the names stay because item ids are
positional. A revival would mean restoring the mod's handling first, then adding
the name to `PAD_ITEMS`, which is what fills the non-trap leftovers. The likely
route back is limits being introduced deliberately rather than a mission being
found that ships one.

### Verified

132 world tests and 104 C# tests as of 2026-09-01. The 80-generated-seed sweep
below predates the per-instance rework and is NOT recorded in the repo, so treat
it as history rather than a current guarantee; it covered
defaults, ERNs at 0 and 40, generation-only filler, traps at 0 and 100 percent, a
single starter mission, and 4-player multiworlds.

### Open design options for more locations/items (user, 2026-08-27)

**Two of the three shipped.** Options 1 and 2 (caches and nullify targets as
individual locations) are the per-instance model now in use - that is where the
236 locations come from. Only option 3, the Rift Lab as an item, is still open.

Raised while sizing the pool (59 locations vs 47 real items = 12 filler slots):

1. **Caches as individual locations.** The "blocks you connect the network to"
   are InfoCaches, and they ARE the Collect objective - `GameSpace.mustCollect`
   equals the InfoCache count on every mission measured. When this was raised
   all of a mission's caches collapsed into ONE "Collect" check; each could be
   its own location instead. **SHIPPED** - see the Locations section at the top. The
   per-mission counts live in `INSTANCE_COUNTS` (`apworld/cw4/locations.py`);
   there is no table in this document (an earlier draft promised one).
2. **First-nullify as a location.** `GameSpace.nullifiableUnits` is the set the
   Nullify objective completes on, so per-structure or first-per-mission
   nullify checks are capturable.
3. **Rift Lab as an unlockable item.** A few missions ship with the rift lab
   already placed; most make the player place it. If the Rift Lab becomes an
   item, only the pre-placed missions are playable without it - a natural
   starter set and a strong early gate. Logic would read:
       playable(N) = MissionUnlock(N) AND (riftlab_held OR base_preplaced(N))
   Requires care: with no Rift Lab item and no pre-placed base, a mission is
   unstartable, which is the intended gate but must never be the ONLY reachable
   state (at least one pre-placed mission must be in the starter set).
   `riftLabPreplaced` is measured from `GameSpace.commandBase` by
   `counts:dump`. There is no table for it in this document; run the command at
   mission load.

Counts below are measured at MISSION START. For the COUNTED objectives that is
exact, because they define the location set: the survey (2026-08-31) confirmed
every required counting objective has a non-zero target at load, so nothing is
hidden behind mid-mission spawning - story2, with both a Nullify and a Totems
objective, reports 2 totems and 1 nullifiable. The location set is complete.

### Per-mission resources (survey, 2026-08-26)

Map deposits at mission start. Feeds the sprayer/bluite and miner questions.

| Resource | Missions |
|---|---|
| bluite deposits | 5 (1), 14 (2), 16 (1), 18 (3), 19 (4) |
| redon | 6 (4), 12 (6), 13 (2), 15 (3), 17 (3), 18 (7), 19 (4), 20 (3), and 1 each on 7,8,9,10,11,16 |
| greenar (GreenarMother) | 1 each on 5,7,8,9,10,11,12,13,14,16,18,20; 2 on 15; 3 on 17,19 |
| none at all | 1, 2, 3, 4 |

KNOWN GAP in this survey, do not treat it as complete:
- **greenar is undercounted**: only GreenarMother units are counted, but the
  game also has greenar CRYSTALS (`greenarCrystal`, `greenarLocations`,
  `CreateGreenar`). Missions 2,3,4 have Totems objectives with zero counted
  greenar, which is no contradiction: their totems run off loose liftic caches
  (see "Playthrough findings").

Not a gap:
- **powerZoneCells read 0 on all 20 missions, and the zeros are real**
  (verified 2026-08-31). See "Power zones: verified absent"
  in [research-findings.md](research-findings.md). Three checks: a second
  independent reader (the raw `World.powerZone` int array) agrees with
  `GetPowerZone`, `rawLen == width*height` on every map tried, and a positive
  control - writing three cells with `SetPowerZone` makes both readers report
  three, then restores. So the campaign genuinely has no power zones, and the
  "second bluite source" concern does not apply to it. `resources:zonetest`
  re-runs the whole check.

### Unit names: build-pane keys are NOT unit names (2026-08-28)

`UnitRules.ItemToUnit` holds build-pane keys, not the game's unit names: the
registry has no `pylon`, `miner`, `porter` or `riftlab`. Comparing those keys
against `GetDataName()` silently skipped exactly those buildings, which is why
trap stun, weapon drain and spore targeting passed over pylons and miners.

    riftlab -> CommandBase      pylon      -> TowerBridge
    miner   -> Collector        ernportal  -> ERNInterface
    porter  -> DeliveryPad (+ DeliveryDrone)

A FOURTH name space explains why porter took so long: build-BUTTON object names
match neither the key nor the unit. PYLON's button is `SuperTowerButton`, MINER's
is `ReactorButton`, PORTER's is `DeliveryPadButton`.

Full write-up - the three name spaces, the mapping table, the two player/enemy
discriminators that do NOT work, and how to re-derive it all with CW4DevTools -
is the canonical reference in
[research-findings.md](research-findings.md) under "Unit naming". Kept in one
place on purpose so the two copies cannot drift.

### Buildings the mod does not model (2026-08-26) - RESOLVED, it models all three

The build panes contain `ReactorButton`, `SuperTowerButton` and
`DeliveryPadButton`. They are not unmodelled buildings - they are the BUTTON
OBJECT NAMES of the miner, the pylon and the porter, all three of which the mod
drives through `minerAvailable`, `pylonAvailable` and `porterAvailable`. See "A
fourth name space" in [research-findings.md](research-findings.md).

Addendum (user, 2026-08-25): add an **ERN Spawning** unlock - whether ERNs
can be spawned at all (for the ERN portal / supercharging units). Late-game
or filler; never required by logic.

PROVEN (probe v0.55, erntest 7/8 pass on story10, 2026-08-25). User
simplified the requirement to "just be able to spawn in an ERN". Verified
mechanics, all working even while the game is paused:
- ERN is a UnitManager subclass; campaign ERNs are map data (story10 has
  7: 6 buried, 1 free). ERNInterface (upgrade building) is separate.
- SPAWN: UnitManager.CreateUnitAtPosition("ern", pos) creates a live ERN;
  UnitManager.GetAvailableERNCount() rises immediately. This is the item
  delivery mechanism: a received ERN item = spawn an ERN near the rift lab.
- GRANT QUEUE (v0.56, user-verified live on story2): ern:grant:N queues
  ERNs even before the mission loads; they wait for the rift lab
  (GameSpace.commandBase is null until placed) and then spawn beside it,
  one per 30 frames. User docked them and supercharged units - fully
  functional. Docked ERNs leave the available pool as expected.
- Probe commands at the time: ern:status / ern:make / ern:grant:N / ern:deny /
  ern:allow. Of these only `ern:status` remains in the debug channel.
- Not needed: the ERN portal production path (portal prefab name unknown -
  "ernportal" etc. all null in CreateUnitAtPosition; irrelevant now).
FINAL DESIGN (user-approved 2026-08-25): Progressive ERN items are purely
additive - spawn N beside the rift lab at mission start for N items held,
plus live spawn on receipt, waiting for the rift lab if needed. Map-native
ERNs stay untouched; the deny sweep was a probe command only and was never
part of the randomizer (user: "i don't think i care about ern deny").
Implemented in `Appliers/ErnGranter.cs`.

## Playthrough findings (user, 2026-09-03) - AUTHORITATIVE

Found by playing seeds with the map colours working, which is the first time
"logic says this is reachable" could be compared against a real attempt. Three
of these were discovered by being SOFT-LOCKED, so they are corrections to logic
that was too loose, not tuning.

### Implemented

- **Totems need the greenar chain everywhere except three missions.** Shattered,
  Wallis and Founders were added.
  - Founders was found by soft-lock: "the totems on founders are the only green
    icon on my map, but i can't get them as they need greenar
    (refinery/factory) to get, there's no liftic cache on that mission."
  - Shattered and Wallis were then checked by playing them with rift lab, tower
    and Mortar only: "No both Shattered and Wallis need refinery/factory to
    collect greenar and convert to liftic."
  - So Home, Not My Mars and Ruins Repurposed are the ONLY free-totem missions.
    `test_early_totems_run_on_loose_liftic` pins those three as free and two
    others as needing the Factory; it does not enumerate every totem mission, so
    a new one has to be classified by hand.

- **Reclaim needs a Nullifier on every mission.** It is "clear the map", which
  cannot finish while anything still produces creeper: "that's typically the
  last thing you do in a level as you need to lock down all the enemies".
  Encoded per-mission it had covered only We Were Never Alone, leaving nine of
  eleven Reclaim checks asking for a weapon alone.

- **Miner gates Not My Mars and Ruins Repurposed.** Both are energy problems
  caused by map geography, not income appetite.
  - Ruins Repurposed is SOFT (`MISSION_SOFT[4]`): "doable, but it's hard
    mode/out of logic". Logic requires the Miner so the generator never counts
    on a hard-mode run; the tracker shows yellow because the player CAN do it.
  - Not My Mars is HARD (`MISSION_EXTRA[3]`, 2026-09-13): "weapon only is red",
    because towers cannot carry energy across to the objectives' islands.
    Hovering the rift lab between islands, which the designer rejected as
    logic, is why its MOVER requirement (Pylon or Porter) is soft instead.

### The mortar + nullifier baseline

What a lone Mortar plus a Nullifier already clears, in the designer's words:

  "Anything Somewhere in Spacetime and above will also need more firepower than
   just the morter + nullifier to nullify stuff, and reclaim (including Ever
   After). below that it's doable (as long as there isn't another requirement,
   i.e. Archon, Shattered)."

  "Serious will need more than just morter and nullifier to do the
   nullify/reclaim. That's hard mode in that state, and i don't even know if its
   possible."

So, for Nullify and Reclaim specifically:

| missions | mortar + nullifier | notes |
|---|---|---|
| 1 to 7, 9, 10, 13 | ENOUGH | subject to each mission's own requirements |
| 8 Serious | NOT enough | "hard mode ... don't even know if its possible" |
| 11 Shattered, 12 Archon | blocked by their own rules | a crossing (Porter or Platform) / nullifier+shield |
| 14 to 20 | NOT enough | includes Ever After |

"Below that it's doable" is about Nullify and Reclaim only. Totems on those
missions still need the greenar chain, and a mission's own MISSION_EXTRA still
applies - the baseline is not a claim that missions 1 to 13 are winnable with a
mortar.

### Open: what clears the wall

Encoded from the runs below: Serious' Nullify and Reclaim need Cannon, Terp or
Miner (`OBJECTIVE_OWN`, hard); Somewhere in Spacetime's need Cannon, Sniper or
Terp (`OBJECTIVE_SOFT`); Wallis needs a Cannon and Ever After both weapons
(`MISSION_EXTRA`). Still open: on 15, 16, 17 and 19 nothing was added for this
wall beyond Cannon OR Mortar, so the baseline's "NOT enough" there is not
encoded.

The designer's account of why it is hard to state:

  "Miners help get resources, which does help, only on some missions does just
   miner + factory help if there's unique buildings on the map that are weapons.
   Terp can also help build natual pushing barracades, i kind of like that as an
   option. Another weapon helps as well, but Sprayers need Factory and Bluite to
   actually be weapons. Getting ERNs and bonus energy (not cap, and not ERN
   bonus unless you also have the ERN Port and ERNs to use). It's a delecate
   balance."

And a single ERN was observed to matter, without being decisive:

  "in this specific test I did get an early ERN (jsut one) and that did make
   doing the Morter + nullifier only a little easier to do, not trivial by any
   means, but it does show that those kinds of things can swing it possibly."

The requirement format is AND-of-OR-groups, so "any ONE of these clears the
wall" is directly expressible and "any TWO of these five" is not. The plan is
therefore to find items that each INDEPENDENTLY clear it, and put them in one
OR-group beside the Nullifier.

Test protocol agreed 2026-09-03: one benchmark mission (Serious), one run per
candidate, the harness granting the exact item set so only the play is manual.
Candidates: Cannon (the designer's prime suspect - "Cannons can do most
anything" from 2026-08-25 was then untested against this wall), Terp, Miner,
Miner + Factory, and 2 ERNs / bonus energy.

**Price of the ERN answer:** ERN and energy items are deliberately
non-progression items that gate nothing. If an ERN count clears the wall it must become progression, which
changes item classification, the pool and the sphere structure. That cost is
worth naming before the test rather than discovering it after.

### Wall test results (Serious, benchmark mission)

Run 1, the CONTROL - rift lab, tower, Mortar, Nullifier:

  "Only Morters (i don't have enough power to use get to the single spore to use
   the nullifier, the single spore isn't really the issue, it's the generation
   ground). I can get just over 20 gen. but my static defence is using over
   that. meaning i don't have enough gen to have a group of units to push out.
   even erns wouldn't help here as it just make the morters shoot
   faster/farther, not more efficiently (as far as I know)."

VERDICT: not possible. And the reason is more useful than the verdict.

The wall is an ENERGY BUDGET, not firepower. Serious offers just over 20
generation because of how much ground can hold towers, and static defence spends
more than that, so there is never a surplus to field a push. The objective
itself - one spore - is not the obstacle.

That reframes what can clear it. A candidate has to either RAISE GENERATION or
LOWER THE COST OF HOLDING GROUND:

- **Terp** makes buildable ground, which is the constrained resource named here.
  On this diagnosis it looked like the strongest candidate, ahead of a second
  weapon - see run 2, which settled the question before Terp was reached.
- **Base generation items** add income directly. Their full set is +10 against a
  budget of ~20, so roughly a 50 percent increase - large enough to matter, and
  the reason the "is +5 energy good?" question cannot be answered without a
  mission's budget in hand.
- **Cannon** only helps if it holds the same line for less energy than a mortar.
  That is a per-unit constant and IS measurable, unlike map-level energy.
- **Miner** helps if it adds income independent of tower ground.
- **ERNs are ruled out by mechanism**, not by feel: they change rate and range,
  not efficiency, so they cannot create a surplus that does not exist. Run 6 was
  dropped for this reason.

Run 2 - the control set plus CANNON:

  "yes with cannons i could nullify and eventually reclaim. they can defend the
   slittle areas with less energy and do more consiste attacks to take over more
   space. there's a possiblity that you can do it only with morters, but in
   general i would say it outside of even possible logic (it's very hard mode)."

VERDICT: cleared. And it clears the wall for exactly the reason the wall exists -
a cannon holds the small chokes for LESS energy, which is what creates the
surplus that mortars never leave. The extra pressure to take ground is a bonus
on top, not the mechanism.

This confirms the designer's standing position from 2026-08-25 ("Cannons can do
most anything. Mortars: same but a little harder") and sharpens it: on a
generation-starved map the difference is not "a little harder", it is the
difference between having a surplus and not.

CONSEQUENCE FOR LOGIC. OFFENSE is an OR-group, Cannon or Mortar, and that is
wrong for this class of check: mortar-only here is "outside of even possible
logic (it's very hard mode)". So Serious' Nullify and Reclaim need CANNON
specifically, not either weapon. Whether Terp or Miner ALSO clears it decides
whether the encoded group is ["Cannon"] alone or ["Cannon", "Terp", ...] - and
that matters, because a group that is too narrow paints reachable checks red.
Runs 3 to 5 exist to answer exactly that and must not be skipped now that run 2
has a positive.

Run 3 - the control set plus TERP, no cannon:

  "Yes with terp it's doable, slow, but doable. you can close up the holes in
   the base, and start building out safe spots and walls to conserve energy and
   carve out more spots."

VERDICT: cleared, slowly.

Two independent clears now, and BOTH act on the energy budget rather than on
damage: the cannon spends less to hold a choke, the terp both conserves (walls
and sealed holes mean less line to defend) and produces (carved spots hold more
towers). Nothing so far clears this wall by shooting harder, which is why
"firepower" was the wrong name for it.

So the group has at least two members, ["Cannon", "Terp"], and the earlier worry
about a too-narrow group was justified: encoding run 2 alone would have painted
every Terp-only route red.

Run 4 - the control set plus MINER, no cannon and no terp:

  "Yes with miners it's doable with morters, it's slower than with cannons, but
   you get up to like 30, a little more generation which is enough overhea to
   build a hit squad to push out. (cannons are just that strong in comparison)."

VERDICT: cleared, slower than the cannon.

This is the run that put a NUMBER on the wall. Serious yields just over 20
generation from tower ground alone and static defence spends all of it; miners
take it to about 30, and that ~+10 of headroom is what pays for a push squad.

Two things follow.

RUN 5 WAS DROPPED. Miner + Factory is a superset of a set that already clears,
so it can only clear too - it cannot change the OR-group. The distinction the
designer drew between them ("only on some missions does just miner + factory
help if there's unique buildings on the map that are weapons") is about OTHER
missions, and would need those missions to test.

THE +10 IS THIS MAP'S NUMBER, NOT THE MINER'S. Corrected by the designer
immediately after the run:

  "remember that's just on this map, since you get that much RESO field
   available to you right away. it won't always be +10 on other maps"

So a miner is worth as much RESO field as the map hands you, early. It is not a
flat +10, and Serious happens to be generous. That kills the tempting shortcut
of treating "Miner" and "+10 generation" as interchangeable in logic: they are
equivalent HERE and need not be anywhere else.

What survives as a yardstick is narrower but still useful: on a mission whose
budget is ~20 and whose defence eats all of it, about +10 of headroom bought a
push squad. It says "+5 alone was probably not enough on Serious". It does not
say what +5 does on any other map, and the Progressive Base Generation set's +10
cap only matches Serious by coincidence.

Testing the energy items at all is therefore only worth it if the designer would
accept the price: they are deliberately non-progression items that gate nothing,
and any of them entering logic makes them progression and reshapes the pool.

The OR-group after four runs: ["Cannon", "Terp", "Miner"]. Every member acts on
the energy economy - spend less holding ground, or produce more of it. None of
them clears the wall by shooting harder, so the requirement should be NAMED for
the economy rather than for firepower when it is encoded.

### Spot-check: Somewhere in Spacetime (m14), the late-mission wall

  "with morters and nullifiers it is doable. i'd say medium/hard, so out of
   logic, but not by much (yellow). There's no RESO so miners won't help here.
   because the map already has natual choke points TERPs only help a little, but
   probably not enough to move the needle. with only morters you definitly need
   nullifiers to help, if you don't then it's not possible (completely out of
   logic). Factories and sprayers would help (on top of morters and nullifiers).
   just cannons and nullifiers would be doable (in logic), morters and
   nullifiers, with snipers would move the needle to doable (the eggs, and blobs
   and skimmers are annoying enough that killing ahead of time makes it a bit
   easier, you don't need to build tower walls as defence). Some erns with
   morters and nullifiers might work. I think 2-3. Actually there's 6 burried
   ERNS on the map so TERPS would help with that and I would say that's doable
   as well."

This is a DIFFERENT wall from Serious, and the difference is the whole point of
having two layers:

- Serious with mortars only is "outside of even possible logic" -> HARD, red.
- m14 with mortars and nullifiers is "doable ... medium/hard, so out of logic,
  but not by much" -> SOFT, yellow. Possible; just not promised.

And the members that clear it are NOT the same set:

| item | Serious (m8) | Somewhere in Spacetime (m14) |
|---|---|---|
| Cannon | clears | clears ("in logic") |
| Terp | clears | clears, but for a MAP-SPECIFIC reason - 6 buried ERNs to dig up. Its usual value is low here because the map already has natural chokes |
| Miner | clears (+10 from RESO) | USELESS - "There's no RESO so miners won't help here" |
| Sniper | not tested | clears - eggs, blobs and skimmers killed early mean no tower walls needed for defence |

That is the predicted failure mode caught in the act: a shared
["Cannon", "Terp", "Miner"] group would have told a m14 player holding a Miner
that these checks were reachable. There is no RESO on that map. That is a
soft-lock, and it is exactly why the group has to be per-mission.

Nullifier is confirmed HARD here independently: without one "it's not possible
(completely out of logic)", which the type-wide Reclaim/Nullify rule already
covers.

TWO CANDIDATES DELIBERATELY LEFT OUT of m14's group:

- **Sprayer** ("Factories and sprayers would help"). Cannot be expressed
  soundly. An OR-group is satisfied by any ONE member, so listing "Sprayer"
  would claim a bare Sprayer suffices - and a sprayer needs a Factory and
  bluite to be a weapon at all. `_expand` handles a mixed group by adding a
  clause (the other members OR the prerequisite), so the Factory half would be
  expressible; the bluite half is a map resource no item provides, so Sprayer
  is in no rule.
- **ERNs** ("might work. I think 2-3"). Hedged, and it carries the price of
  turning a useful item into progression. Left for a deliberate decision rather than
  smuggled in on a maybe.

### The wall is a per-map generation THRESHOLD, and that changes the encoding

  "and 30 gen is also what looks to be what we need to only work with morters on
   that map as well. it'll be a different level on different maps"

So Serious' wall is not "you need a cannon" or "you need a miner". It is "reach
about 30 generation", and every clear so far is just a different route to it:

    Cannon   lowers the DEMAND  - holds the same choke for less
    Terp     both               - walls cut the line to defend, carving adds spots
    Miner    raises the SUPPLY  - worth as much RESO field as the map offers early

Logic cannot say "30 generation": it can only name items. So each mission's group
is the set of items that reach THAT map's threshold, and the threshold moves.

WHICH WAY TO ERR, AND WHY IT IS NOT SYMMETRIC. An OR-group is satisfied by any
one member, so:

- A group that is too NARROW understates: checks read red that a player could
  actually take, and the generator places items later than it needs to. Safe,
  merely conservative.
- A group that is too BROAD is dangerous: a Miner in the group for a map with no
  early RESO field makes logic call that check reachable when it is not, and
  that is a SOFT-LOCK - exactly the failure the 2026-09-03 playthrough kept
  hitting from the other direction.

Tonight's evidence is from ONE map, so a single shared group across missions 8
and 14 to 20 would be the broad, dangerous kind of guess.

PROPOSED SHAPE (the mission 14 spot-check has since run; what was actually
encoded is in "Open: what clears the wall"):

- **Cannon is the safest shared member**, because it works on the demand side.
  It needs no RESO field and no terpable terrain, so it travels between maps in
  a way the supply-side items do not.
- **Terp and Miner get added per mission**, only where a run has verified them,
  since each depends on a map feature that may be absent.

That keeps the failure mode on the conservative side, at the price of some
checks reading red that a resourceful player could take.

### Energy cannot be answered by measurement alone

An earlier plan to settle the energy questions with sim probes was wrong, and
the reason is worth keeping:

  "each mission can require different energy demands. there's different usable
   land for Towers to occupy and produce energy for you. different weapons
   require different energy demands, enemies produce different amount of creep."

Global constants are measurable (a weapon's draw, a tower's output, what an ERN
does to reload). Whether the ceiling beats the pressure on a given map is not.

### Fixing the fill, measured (2026-09-03)

The late-mission logic review made the pool harder to fill: a 32-configuration
sweep found failures in about 0.17 percent of seeds on the configurations that
fail at all. The failure is structural, and worth stating precisely because two
plausible fixes made it WORSE.

WHY IT HAPPENS. Archipelago's fill places progression one item at a time into
currently-reachable locations, greedily. Two starter missions give exactly two
locations reachable with no items. And most of this world's progression items
open nothing on their own - totems needed Refinery AND Factory on 14 missions,
Chronat and Platform and Rocket Pad need that same chain, Sequence needs Sniper
AND Miner AND a mover. Mission unlocks are the only reliable openers. So the
fill has two slots and a pool of mostly duds: place two duds and the seed
strands.

MEASURED, six failure-prone configurations, hundreds of seeds each, always with
a positive control:

| change | 1 starter | 2 starters (default) |
|---|---|---|
| before | - | 0.167 percent |
| engage bootstrap_opening for standard | - | 1.208 percent (SEVEN TIMES WORSE) |
| a second/third early mission unlock | - | worse: 17 and 11 failures vs 0 |
| starter_missions default 3 | - | 0.000 percent |
| MERGE THE GREENAR PAIR | 0.25 percent | 0.014 percent (1 in 7200) |
| merge + force one broad starter | 0.056 percent | 0.000 percent |

WHAT WAS ADOPTED, and what was not:

- **The merge.** Factory unlocks the greenar refinery too, so the biggest dud
  class is gone. The designer's reason came first and the fill benefit second:
  "there's litterlay no reason to have a refinery without the factory". The
  refinery's NAME is retired rather than deleted, because item ids are
  positional.
- **starter_missions floor raised to 2.** One starter could not be made to
  generate reliably even with the merge and a forced broad starter.
- **NOT the default of 3.** It measured perfect and was declined: "I don't like
  widening to 3 levels at the start."
- **NOT the forced broad starter.** It bought nothing at two starters, and would
  have cost the varied openings that random starters exist for.
- **NOT the bootstrap for standard.** Actively harmful, and it had been written
  up in items.py as "the known remedy" on the strength of helping casual - an
  inference that was never measured on standard and turned out backwards.

### Generation reliability: we place our own progression (2026-09-03)

**The problem was never the rules.** Archipelago verifies every seed it writes -
it computes a playthrough and refuses to output one it cannot prove beatable -
so a `FillError` never ships a broken seed. It writes NO seed, and the human
re-runs generation.

But it happened - 1 in 4,000 solo seeds on the real pipeline (the table below),
and 3 in 3,000 when re-measured on 2026-09-14 with our fill switched off
([fill-reliability](design/2026-09-14-fill-reliability.md)) - and a randomizer
whose seeds sometimes fail to build is bad design.

WHY IT HAPPENED. `Fill.fill_restrictive` is greedy and its backtracking is
hard-capped - each item may be swapped at most twice ("if swap_count > 1:
continue") behind a three-entry state cache. It is not an exhaustive solver, so
a SOLVABLE arrangement can defeat it. Every captured failure had the same shape:
the opening failed to chain in the first few placements and it stopped with the
world still empty (one had 231 of 236 locations unfilled, holding 15 mission
unlocks).

WHAT DID NOT WORK, all measured; the first five are tabled in the "WHAT FAILS,
AND WHAT DID NOT HELP" comment in `apworld/cw4/opening.py`: bootstrapping
standard seeds (7x worse), pre-placing a guaranteed opener (8x), dropping the
early weapon request (24x), extra early unlocks (worse), and ordering the fill's
location list in
EITHER direction (3x shallowest first, 3.4x deepest first). Constraining the
starter draw to include a mission a weapon can open did not help either:
bucketing 9,000 seeds by starter category showed failures spread evenly, and
two of four failing pairs contained a broad mission.

WHAT WORKED. Two things, both about the problem rather than the search:

1. **Merging the greenar pair** into one item, so the campaign's biggest
   "opens nothing alone" class disappeared. 4x better, and a simplification the
   designer wanted anyway.
2. **Placing our own progression, with retries** - `opening.place_own_progression`,
   called from `World.pre_fill`. A world cannot catch or retry the MAIN fill, but
   it can place its own items and retry, which is exactly what `oot` does for
   songs (up to 10 attempts in Archipelago 0.6.7) and `pokemon_emerald` for
   badges and HMs.

MEASURED, on the real pipeline rather than through the unit tests:

| | result |
|---|---|
| attempts needed, 8,000 seeds | 7611 x1, 364 x2, 24 x3, 1 x4, **0 exhausted 5** |
| generation failures, with the fill | **0 in 16,000** |
| generation failures, without | 1 in 4,000 (0.025 percent) |
| unreachable locations / unbeatable | 0 and 0 in 1,500 |
| multiworld, CW4 + ChecksFinder | 0 failures in 200, our fill correctly never ran |
| CW4 progression in the other world | 4.0 items per seed - unchanged |

Our single attempt is far WORSE than Archipelago's orchestrated fill (about 5
percent against 0.025) because it skips the priority pass and
`accessibility_corrections`. It wins only by being allowed to roll again. That
is fine - and checked: 0 unreachable and 0 unbeatable seeds in 1,500.

WHAT IT BROKE, found 2026-10-06: Archipelago's early items. They are placed
inside `distribute_items_restrictive`, after `pre_fill`, by looking for the
requested items in the pool - and this fill had already taken them. So
`early_weapon` and the early mission unlock did nothing on any seed this fill ran
on, from the day it landed. It now places them first itself; see "Which weapon
opens the seed" above for the measurements.

ONLY WHEN EVERY PLAYER IS CREEPER WORLD 4 - solo, or a multiworld of CW4
players only (`opening.place_own_progression` returns at once in any multiworld
that contains another game). A mixed multiworld does not need it - measured
0 failures in 200 - and applying it there would place all our progression
locally, costing the cross-game placements the design values. The designer
initially asked for it everywhere, then chose this restriction once it was clear
the retry LOOP is free but the fill itself runs every time.

TESTING NOTE. `CW4TestBase` switches this fill OFF by default; it stays on for
`test_fill` (`CW4TestBase.FILL_TESTS`) and for subclasses that set
`own_fill = True`, such as `TestOwnProgressionFill` and
`TestOwnFillHonoursEarlyItems`. It is off because access tests assert
reachability by removing items from the POOL and a pre-placed item is not in the
pool - 27 of them broke the moment it was added, and they would have kept
passing while testing nothing. The fill is covered directly by
`TestOwnProgressionFill`, and generation is measured by
`tools/audit/realfillrate.py`, which runs the real pipeline.
`tools/audit/fillrate.py` drives the unit tests' `test_fill`, which has run
with this fill on since 2026-09-14 (see
[fill-reliability](design/2026-09-14-fill-reliability.md), "The test path is not
the shipped path"); before that it did not exercise this, which is why a
20,000-seed sweep with it looked unchanged.
