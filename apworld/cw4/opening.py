"""How wide a seed opens, and what the world does when that is too narrow.

Everything here reasons about REACHABILITY - how many locations a player can
take holding nothing, and which item to place early when that number is too
small for Archipelago's own fill: the early-item requests, the bootstrap, and
the world's own progression fill. The measurements behind the numbers are in
docs/design/2026-09-14-fill-reliability.md and docs/randomizer-design.md.
"""
import logging
from collections import Counter

from .items import ALL_MISSION_TITLES
from .locations import location_names_for_mission
from .roster import STARTER_ELIGIBLE, weapon_breadth
from .rules import is_casual, location_requirements


# How many empty reachable locations the opening needs before Archipelago's fill
# is safe to take over. Two is not enough: one wasted placement still strands it.
#
# Read only by bootstrap_opening, which runs only when the opening is below
# bootstrap_threshold and every player is CW4: casual or easy at two starters,
# or a SPAN roster one location wide. It cannot help a standard campaign seed,
# whose two-starter opening is exactly the threshold.
#
# Six, not four: four failed 3 of 400 casual seeds (TestCasualLogic). Not
# eight: eight pre-placed enough progression to break
# test_anti_air_is_required_from_the_first_spores - the bootstrap scripting the
# opening. The residual is the fill not seeing that a two-item requirement is a
# PAIR; a pair-aware bootstrap is the real fix. At rates this low, measure with
# tools/audit/fillrate.py and N in the hundreds before changing it.
SAFE_OPENING = 6

# Below this, the opening cannot absorb a single wasted placement and the world
# steps in. At or above it, Archipelago's fill is left alone.
SAFE_OPENING_MIN = 2

# How many free locations it takes to hold BOTH early requests, the mission
# unlock and the weapon. Below this the unlock gets the one slot - see
# force_early_weapon. Numerically the same as SAFE_OPENING_MIN and deliberately
# a separate name: that one is about slack for the fill, this one is a count of
# items.
TWO_EARLY_ITEMS = 2


def every_player_is_cw4(world) -> bool:
    """True when no other game shares the multiworld - solo, or all CW4.

    Two things hang off this and they must agree: whether bootstrap_opening
    runs (World.needs_bootstrap) and whether place_own_progression runs. With
    another game present, Archipelago's own fill places everything, early items
    included.
    """
    mw = world.multiworld
    return all(mw.worlds[p].game == world.game for p in mw.player_ids)


def bootstrap_threshold(world) -> int:
    """The opening width below which the world widens it itself.

    Casual and easy get one more than standard (is_casual is truthy for both).
    rules._casual_defense ADDS a defensive requirement from
    CASUAL_DEFENSE_FROM onward, so every extra requirement raises the chance
    that the fill's next progression item opens nothing; casual failed to
    fill on a small share of seeds without it (tools/audit/casualrate.py).
    Only +1, because bootstrapping costs cross-game placements (see
    World.needs_bootstrap). Easy measured with tools/audit/earlysweep.py
    --logic easy.
    """
    return SAFE_OPENING_MIN + 1 if is_casual(world) else SAFE_OPENING_MIN
def force_early_mission(world) -> None:
    """Unlock one more mission early, so the opening widens past the starters.

    PREFERS a mission a weapon can actually open checks on, but only when no
    starter already does: most starter-eligible missions offer a weapon
    nothing beyond their waived cache, and an opening made only of those
    fails to fill more often. It changes WHICH mission is granted, nothing
    else. (Making the bootstrap unconditional instead was rejected: it
    disabled force_early_weapon and broke the pool-fills-locations invariant.)

    Defers to the bootstrap only when the bootstrap will run (needs_bootstrap),
    so a narrow opening in a mixed multiworld still gets the request.
    """

    if world.needs_bootstrap():
        return  # bootstrap_opening owns these slots
    roster = set(world.mission_roster)
    options = [n for n in STARTER_ELIGIBLE
               if n not in world.starter_missions and n in roster]
    if not options:
        # NOTHING STARTER-ELIGIBLE LEFT IN THE SEED: impossible on a campaign
        # seed (all ten are always present), possible on a SPAN roster (measured
        # in docs/design/2026-09-14-fill-reliability.md, "Two fixes, and a third
        # thing the fixes taught"). Fall back to the rest of the roster rather
        # than granting nothing: what this method is FOR is a mission a weapon
        # can open several checks on, and the filter below is what actually
        # decides that - starter-eligibility is a proxy for it, not the
        # requirement.
        options = [n for n in roster if n not in world.starter_missions]
    if not options:
        return
    casual = is_casual(world)
    # If a starter already opens up under a weapon, the opening is not fragile
    # and the choice stays free - a uniform pick keeps openings varied.
    starters_carry = any(weapon_breadth(n, casual) > 0
                         for n in world.starter_missions)
    if not starters_carry:
        broad = [n for n in options if weapon_breadth(n, casual) > 0]
        if broad:
            options = broad
    # ALL_MISSION_TITLES, not MISSION_TITLES: the fallback above can pick a SPAN
    # mission, and the campaign-only table raises KeyError on one.
    name = f"Mission Unlock: {ALL_MISSION_TITLES[world.random.choice(options)]}"
    # LOCAL early items, per the Archipelago FAQ's first remedy for a
    # restrictive start (Archipelago's docs/apworld_dev_faq.md, "My game has a
    # restrictive start that leads to fill errors"). Plain early_items may be
    # satisfied in ANOTHER player's world (Fill.distribute_early_items keeps
    # them apart from local_early_items), which does nothing for an opening
    # that needs OUR locations to chain.
    #
    # WHO HONOURS IT depends on the multiworld. With another game present,
    # Archipelago's distribute_early_items does. When every player is CW4,
    # place_own_progression places our progression before that step runs, so
    # it honours the request itself - see there.
    world.multiworld.local_early_items[world.player][name] = 1


def opening_width(world) -> int:
    """How many locations are collectable from a standing start, holding nothing.

    This is what decides whether the seed can afford more than one early item.
    """
    casual = is_casual(world)
    return sum(
        1
        for mission in world.starter_missions
        for name in location_names_for_mission(mission)
        if not location_requirements(name, mission, casual)
    )


def force_early_weapon(world) -> None:
    """Guarantee which of the two offense weapons arrives first.

    OFFENSE is an OR group, so a seed only ever needs one of Cannon and Mortar -
    and the one it does not need becomes logically redundant and can turn up
    anywhere. Without this, which one wins is the fill's coin flip; see
    docs/randomizer-design.md "Which weapon opens the seed".

    early_items is the right tool and the only honest one. Logic CANNOT express
    this preference: a rule saying a mission needs a mortar specifically would be
    false wherever a cannon also works, and logic is not the place to record a
    taste in pacing. Placement is.

    The same mechanism already forces a second mission unlock early, so a seed can
    ask for two early items. When the opening has only one free location the
    unlock gets it and the weapon is not requested at all - see below.

    WHO PLACES IT. The request is only a request: with another game in the
    multiworld Archipelago's distribute_early_items honours it, and when every
    player is CW4 place_own_progression does. TestOwnFillHonoursEarlyItems and
    tools/audit/earlysweep.py check where the weapon LANDS, not only that the
    request was recorded.
    """
    # "random" needs no branch here: Archipelago resolves it while parsing the
    # yaml, so by now the option holds mortar or cannon either way.
    opt = world.options.early_weapon
    name = "Mortar" if opt.value == opt.option_mortar else "Cannon"

    # If the opening is one location wide, that location must hold a MISSION
    # UNLOCK, and the weapon has to wait. An unlock chains - it opens another
    # mission with its own free cache - while a weapon adds no new missions, so
    # every other unlock has to thread through one mission's locations and the
    # fill runs out of legal spots. At two or more free locations keep BOTH
    # requests: dropping the weapon there made fill failures 24x more common
    # (table below bootstrap_opening).
    world.early_weapon = name
    if world.needs_bootstrap():
        # bootstrap_opening handles this width instead, and can still honour the
        # weapon - see there. Requesting it here would only claim the single
        # sphere-0 location and leave the chain nowhere to go.
        return
    if opening_width(world) < TWO_EARLY_ITEMS:
        # One free location and the mission unlock has it, per the width-1
        # rule above. Only reachable here with another game present (a
        # SPAN roster whose second starter has no free cache); a solo seed at
        # this width bootstraps instead.
        return
    # LOCAL, for the same reason as force_early_mission above.
    world.multiworld.local_early_items[world.player][name] = 1


def bootstrap_opening(world) -> list:
    """Widen a too-narrow opening before the general fill runs.

    Each starter-eligible campaign mission has exactly one location reachable
    holding nothing. Archipelago's fill places progression one item at a time
    without looking ahead, which is fine with slack and fatal without: at a
    narrow opening, one item that opens nothing ends the seed - for example
    one half of a requirement that names two items. See
    docs/randomizer-design.md "The narrow opening, and the bootstrap that fixes
    it (2026-09-01)".

    WHAT THIS DOES NOT DO is script the opening. The item is drawn at random from
    everything that would actually open something, and the location from every
    reachable empty one, so two seeds with the same starter still differ. It only
    refuses to pick an item that opens nothing while the opening is too narrow to
    survive a dud, and it stops as soon as there is slack - after that the fill
    is on its own, exactly as everywhere else.

    The chosen early weapon gets first refusal, so `early_weapon` still means
    something at this width whenever the weapon is one of the productive choices.
    Among the campaign starters a weapon opens checks only on Farsite (three)
    and Home (two); where it opens none it is not picked, because picking it
    would end the seed.
    """
    from BaseClasses import CollectionState

    mw = world.multiworld
    player = world.player

    def open_empty(state):
        return [loc for loc in mw.get_locations(player)
                if loc.item is None and loc.address is not None and loc.can_reach(state)]

    state = CollectionState(mw)
    placed = []
    for _ in range(SAFE_OPENING + 2):
        empty = open_empty(state)
        if len(empty) >= SAFE_OPENING:
            break
        # One candidate per NAME - the pool holds duplicates and they are
        # interchangeable here.
        seen = {}
        for item in mw.itempool:
            if item.player == player and item.advancement:
                seen.setdefault(item.name, item)
        productive = []
        for item in seen.values():
            trial = state.copy()
            trial.collect(item, prevent_sweep=False)
            if len(open_empty(trial)) > len(empty):
                productive.append(item)
        if not productive or not empty:
            break
        # The weapon the player asked for goes first when it is a real choice.
        wanted = [i for i in productive if i.name == getattr(world, "early_weapon", "")]
        item = wanted[0] if wanted else world.random.choice(productive)
        location = world.random.choice(empty)
        location.place_locked_item(item)
        mw.itempool.remove(item)
        state.collect(item, prevent_sweep=False)
        placed.append((location.name, item.name))
    return placed


# WHAT FAILS, AND WHAT DID NOT HELP. The fill's residual failures are not about
# the opening's shape: bucketed by how many starters a weapon can open, they
# spread evenly. They come from the solver: fill_restrictive allows each item at
# most two swaps behind a three-entry state cache, so a solvable instance can
# still defeat it. Only changing the PROBLEM has helped - merging the greenar
# pair (4x better) and a starter_missions floor of 2.
#
# DO NOT TRY TO HELP ARCHIPELAGO'S FILL. Measured before place_own_progression
# existed:
#
#     engage bootstrap_opening for standard       7x worse
#     pre-place one guaranteed broad unlock       8x worse
#     drop the early weapon request              24x worse
#     a second/third early mission unlock             worse
#     fill_hook: order locations deepest first    3.4x worse
#     fill_hook: order locations shallowest first   3x worse
#
# Its shuffle is load-bearing: any order or pre-placement we impose creates
# structure its swap heuristics handle worse. The configuration that won holds
# the early WEAPON and the early mission UNLOCK in the two free slots, which is
# what place_own_progression places. A wider opening (three starters) measured
# 0/4800 failures against 8/4800; the designer kept the default at 2 (see
# StarterMissions). Summary: docs/randomizer-design.md "Generation reliability:
# we place our own progression (2026-09-03)".


# How many times to re-attempt our own progression fill before the error is
# allowed out. Each attempt reshuffles, and attempts are near-independent (the
# retry-depth histogram decays geometrically), so the cap is set from the
# measured tail rather than a round number: deepest observed 5 with the SPAN
# Experiments before early items were honoured, 3 after. See
# docs/design/2026-09-14-fill-reliability.md (tools/seed_battery.py) and
# docs/randomizer-audit.md "Results log" (tools/audit/earlysweep.py).
OWN_FILL_ATTEMPTS = 8

def place_own_progression(world) -> list:
    """Place OUR progression into OUR locations, retrying on failure.

    WHY. Archipelago's main fill is greedy and its backtracking is hard-capped -
    each item may be swapped at most twice (Fill.py: "if swap_count > 1:
    continue") behind a three-entry state cache - so a SOLVABLE arrangement can
    still defeat it. Ours failed when the first few placements did not chain.

    A world cannot catch or retry the MAIN fill. It can place its own items and
    retry, which is exactly what oot does for songs (10 attempts) and
    pokemon_emerald for badges and HMs. This is that idiom.

    Three things distribute_items_restrictive does around fill_restrictive that
    we must therefore do ourselves:
      - EXCLUDED locations must never take progression, or a player's
        exclude_locations option is silently ignored.
      - PRIORITY locations should be used first. fill_restrictive takes the
        first VALID location in list order, so putting them at the front is
        enough to honour priority_locations.
      - EARLY ITEMS go first, into the locations reachable holding nothing.
        Archipelago does this in distribute_early_items, which runs AFTER
        pre_fill and looks for the requested items in the pool by name - and
        by then this function has taken them out.
    """
    from BaseClasses import LocationProgressType
    from Fill import FillError, fill_restrictive, sweep_from_pool

    mw = world.multiworld
    # ONLY WHEN EVERY PLAYER IS CW4: returns immediately in any multiworld that
    # contains another game, where our progression should be free to live in
    # that game's world (see World.needs_bootstrap).
    if not every_player_is_cw4(world):
        return []

    ours = [item for item in mw.itempool
            if item.player == world.player and item.advancement]
    if not ours:
        return []

    priority, default = [], []
    for loc in mw.get_unfilled_locations(world.player):
        if loc.address is None:
            continue                     # event locations already hold their item
        if loc.progress_type == LocationProgressType.EXCLUDED:
            continue                     # the player asked for no progression here
        (priority if loc.progress_type == LocationProgressType.PRIORITY
         else default).append(loc)

    # WHAT "EARLY" MEANS is exactly what distribute_early_items means: reachable
    # from the starting state swept through EVENT locations only. Sweeping every
    # filled location instead would count spots opened by items placed earlier
    # in this same fill, and would stop agreeing with the measurement in
    # tools/audit/earlysweep.py, which uses this definition. The early phase
    # below is restricted to these locations by LIST, not by fill_restrictive's
    # own access check: that check assumes every still-unplaced item is held,
    # so while placing the weapon it would count what the unlock opens as early.
    early_state = mw.state.copy()
    early_state.sweep_for_advancements(
        locations=(loc for loc in mw.get_filled_locations() if loc.address is None))
    early_spots = {loc for loc in priority + default if loc.can_reach(early_state)}
    # Both dicts, as distribute_early_items reads both. Only local_early_items
    # is written by this world; early_items costs nothing to honour as well.
    wanted = Counter(mw.local_early_items[world.player])
    wanted.update(mw.early_items[world.player])

    placed = []
    for attempt in range(1, OWN_FILL_ATTEMPTS + 1):
        world.random.shuffle(priority)
        world.random.shuffle(default)
        locations = priority + default
        pool = list(ours)
        world.random.shuffle(pool)
        counts = Counter(wanted)
        early = []
        for item in pool:
            if counts[item.name] > 0:
                counts[item.name] -= 1
                early.append(item)
        # fill_restrictive places from the END of its list, so sorting the
        # mission unlock last places it first: if a player's excluded locations
        # leave only one early slot, the unlock gets it, as at width one.
        early.sort(key=lambda item: item.name.startswith("Mission Unlock:"))
        filled = []
        try:
            if early:
                # swap=False: every candidate is reachable from the start, so a
                # swap could only come from an item rule, and would record the
                # same location twice.
                fill_restrictive(mw, early_state,
                                 [loc for loc in locations if loc in early_spots],
                                 early, single_player_placement=True, lock=False,
                                 swap=False, allow_partial=True,
                                 on_place=filled.append, name="CW4 early items")
                if early:
                    # Whatever is left is placed by the fill below with the rest
                    # of this world's progression, without the early restriction.
                    logging.warning(
                        f"CW4: could not place early items {[i.name for i in early]} "
                        f"for {world.player_name}; placing them with the rest of its "
                        f"progression, without the early restriction.")
            # The pool in its shuffled order minus what was just placed, and only
            # EMPTY locations: Location.can_fill never checks occupancy, so a
            # filled early location left in the list would be overwritten.
            rest = [item for item in pool if item.location is None]
            fill_restrictive(mw, sweep_from_pool(mw.state),
                             [loc for loc in locations if loc.item is None], rest,
                             single_player_placement=True, lock=False,
                             on_place=filled.append, name="CW4 own progression")
            # dict.fromkeys: a swap can record the same location twice.
            placed = [loc for loc in dict.fromkeys(filled) if loc.item is not None]
            break
        except FillError:
            # Undo the attempt completely before reshuffling, the way
            # pokemon_emerald does, or the next attempt inherits half a fill.
            # The early placements are in `filled` too, so they are undone with
            # the rest.
            for loc in filled:
                if loc.item is not None:
                    loc.item.location = None
                    loc.item = None
                loc.locked = False
            if attempt == OWN_FILL_ATTEMPTS:
                raise

    # By identity, not by name: an item is out of the pool because THAT object
    # was placed.
    taken = {id(loc.item) for loc in placed}
    mw.itempool[:] = [item for item in mw.itempool if id(item) not in taken]
    placed = [(loc.name, loc.item.name) for loc in placed]
    return placed
