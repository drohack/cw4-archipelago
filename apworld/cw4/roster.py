"""Which twenty missions this seed contains, and how wide they open it.

Downstream of rules.py; see docs/developing.md "Repository layout" for the
module order.
"""
import functools

from .items import SPAN_MISSION_TITLES
from .locations import FINAL_MISSION, location_names_for_mission
from .rules import OFFENSE, is_casual, location_requirements


# Missions eligible to START unlocked.
#
# The only real constraint is that SOMETHING must be reachable with an empty
# inventory, or the generator has nowhere to put a first item. That means a
# mission whose cache can be taken with the rift lab and a single tower, with no
# weapon and no other building.
#
# Farsite is eligible via its per-instance waiver (rules.WAIVES_INSTANCE).
# Missions are open, so picking at random varies the opening between seeds.
#
# Archon is excluded despite its waiver: both caches are buried and need a
# Terp, so they are not free.
#
# Written out rather than derived, so the set reads at a glance.
# test_starter_eligibility_matches_the_logic derives it from
# rules.WAIVES_MISSION_REQUIREMENTS and rules.WAIVES_INSTANCE - a waived cache
# with no requirement of its own - and fails on any difference.
STARTER_ELIGIBLE = (1, 2, 3, 4, 5, 7, 10, 11, 13, 14)
# The one SPAN map allowed as a starter, and only as the SECOND one
# (starter_missions always keeps a campaign starter). Far York Farm is the only
# SPAN map with a cache, exposed and in its map's single connected component.
# SPAN: experimental - its cache is not waived in rules.py (creep cover is
# unverified), so in logic it needs a weapon and adds nothing to the opening.
SPAN_STARTER_ELIGIBLE = (38,)   # Far York Farm


def span_enabled(world) -> bool:
    return bool(world.options.span_missions)


def starter_missions(world) -> list:
    """The missions this seed starts with, chosen at random from the eligible
    set. Deterministic for a seed because it draws from the world's random.

    WITH SPAN ON, AT LEAST ONE STARTER IS ALWAYS A CAMPAIGN MISSION. The whole
    SPAN roster holds one cache, so it cannot reliably supply an opening, and a
    seed whose only starter turns out to have a creep-covered cache has nothing
    reachable and fails to generate. Drawing the first from the campaign set
    makes that impossible rather than unlikely.
    """
    count = min(world.options.starter_missions.value, len(STARTER_ELIGIBLE))
    if not span_enabled(world):
        return sorted(world.random.sample(list(STARTER_ELIGIBLE), count))

    first = world.random.choice(list(STARTER_ELIGIBLE))
    rest_pool = [n for n in list(STARTER_ELIGIBLE) + list(SPAN_STARTER_ELIGIBLE)
                 if n != first]
    rest = world.random.sample(rest_pool, max(0, count - 1))
    return sorted([first] + rest)


# The least WEAPON BREADTH a roster may have - how many of its checks the first
# weapon opens, summed over the whole seed.
#
# Eight is the campaign's own breadth under standard logic, so the rule reads "a
# mixed seed never opens narrower than the campaign does". Under casual and easy
# only Farsite and Home carry breadth (5 in all), so there the floor is never
# met and _widen_roster always runs. A mixed roster averages more breadth than
# the campaign but varies, and retry depth tracks it. See
# docs/design/2026-09-14-fill-reliability.md "Once the ROSTER varies, weapon
# breadth is the driver instead (2026-09-16)".
MIN_ROSTER_BREADTH = 8


def mission_roster(world) -> list:
    """The missions this seed actually contains - always exactly 20.

    The finale is always Founders, so 19 slots are drawn. With SPAN off that is
    simply the campaign. With it on, the starters are already fixed (see above)
    and the remaining slots come from the campaign and SPAN together.

    THE DRAW IS THEN REPAIRED RATHER THAN REJECTED. A roster short of
    MIN_ROSTER_BREADTH swaps its least useful missions for breadth-carrying ones
    until it clears, instead of being re-rolled: re-rolling would quietly bias
    the whole roster toward maps that happen to sit near breadth-carrying ones in
    the draw, while a swap changes only the missions it has to.
    """
    if not span_enabled(world):
        return list(range(1, 21))

    starters = list(world.starter_missions)
    fixed = set(starters) | {FINAL_MISSION}
    chosen = set(fixed)
    pool = [n for n in list(range(1, 21)) + sorted(SPAN_MISSION_TITLES)
            if n not in chosen]
    need = max(0, 20 - len(chosen))
    chosen |= set(world.random.sample(pool, min(need, len(pool))))

    casual = is_casual(world)
    if roster_breadth(chosen, casual) < MIN_ROSTER_BREADTH:
        chosen = _widen_roster(world, chosen, fixed, casual)
    return _slot_order(chosen)


# Which slot of the level-select spiral the GOAL occupies, 1-based.
#
# Nineteen, which is where Founders sits in the untouched campaign. The twentieth
# position is the one vanilla parks off the map for Ever After, and
# FinalePlacement moves whatever lands there onto the map as a side branch - so
# putting the goal in it would hang the goal off the branch instead of the
# chain.
#
# Missions are OPEN, so this changes nothing about what is playable. It is about
# whether the spiral still reads as building toward the finale, which a plain
# ascending sort loses: with the SPAN Experiments on, mission numbers 21..46 all
# sort after Founders, so the goal would land mid-spiral with every drawn SPAN
# map, typically about ten, after it.
GOAL_SLOT = 19


def _slot_order(chosen: set) -> list:
    """The roster in LEVEL-SELECT SLOT ORDER, goal in its usual place.

    Everything else is ascending by mission number, so the campaign keeps its
    familiar order and the SPAN maps follow it in a stable one.
    """
    rest = sorted(n for n in chosen if n != FINAL_MISSION)
    if FINAL_MISSION not in chosen:
        return rest
    index = min(GOAL_SLOT - 1, len(rest))
    return rest[:index] + [FINAL_MISSION] + rest[index:]


def roster_breadth(roster, casual: bool = False) -> int:
    """How many checks the first weapon opens across a whole roster."""
    return sum(weapon_breadth(n, casual) for n in roster)


def _widen_roster(world, chosen: set, fixed: set, casual: bool) -> set:
    """Swap breadth INTO a roster that has too little of it.

    Takes out the missions that contribute nothing a weapon can open, richest
    candidate first, and never touches a starter or the finale - those are
    already committed and swapping one out would leave the seed starting on a
    mission it does not contain.
    """
    chosen = set(chosen)
    candidates = sorted(
        (n for n in list(range(1, 21)) + sorted(SPAN_MISSION_TITLES)
         if n not in chosen and weapon_breadth(n, casual) > 0),
        key=lambda n: (-weapon_breadth(n, casual), n),
    )
    removable = sorted(n for n in chosen
                       if n not in fixed and weapon_breadth(n, casual) == 0)
    world.random.shuffle(removable)

    for candidate in candidates:
        if roster_breadth(chosen, casual) >= MIN_ROSTER_BREADTH:
            break
        if not removable:
            break            # nothing left to trade; take what breadth we have
        chosen.discard(removable.pop())
        chosen.add(candidate)
    return chosen
@functools.lru_cache(maxsize=None)
def weapon_breadth(mission: int, casual: bool = False) -> int:
    """How many of a mission's checks a WEAPON alone opens, beyond the free ones.

    CACHED because it is a pure function of the module-level rules, and
    mission_roster and _widen_roster call it across every candidate mission on
    every SPAN seed.

    The opening's real capacity is not how many checks are free - it is how many
    the fill's first progression item can unlock. A mission whose only early
    check is its waived cache contributes one location and then nothing, however
    many objectives it has. Computed from the rules, not listed, so it tracks
    them.
    """
    held = {OFFENSE[0]}
    n = 0
    for name in location_names_for_mission(mission):
        reqs = location_requirements(name, mission, casual)
        if not reqs:
            continue                       # free already, not weapon-opened
        if all(any(item in held for item in group) for group in reqs):
            n += 1
    return n
