"""Item tables for Creeper World 4.

Names, positional ids, classification and the pool. The pool is padded to the
location count with traps and one-shot boons - see PAD_ITEMS.
"""
from BaseClasses import Item, ItemClassification

BASE_ID = 4_040_000

MISSION_TITLES = {
    1: "Farsite", 2: "Home", 3: "Not My Mars", 4: "Ruins Repurposed",
    5: "We Know Nothing", 6: "We Were Never Alone", 7: "Hints", 8: "Serious",
    9: "More and More", 10: "War and Peace", 11: "Shattered", 12: "Archon",
    13: "The Experiment", 14: "Somewhere in Spacetime", 15: "Tower of Darkness",
    16: "The Compound", 17: "Sequence", 18: "Wallis", 19: "Founders",
    20: "Ever After",
}


from .span_data import SPAN_MISSIONS  # noqa: E402  (after MISSION_TITLES)

# EVERY mission's unlock exists as an item name, including the ones that end up
# starting unlocked. Item ids must not depend on which missions a seed happens to
# start with - excluding starters here would shift every later id whenever a
# player changed the option.
MISSION_UNLOCK_ITEMS = [f"Mission Unlock: {MISSION_TITLES[n]}" for n in range(1, 21)]

# SPAN unlocks, missions 21..46: a separate list appended at the tail of
# _all_names, so no existing id moves. The names exist whether or not
# span_missions is on - item ids must not depend on a yaml option.
SPAN_MISSION_TITLES = {n: title for n, (_guid, title) in SPAN_MISSIONS.items()}
SPAN_MISSION_UNLOCK_ITEMS = [f"Mission Unlock: {SPAN_MISSION_TITLES[n]}"
                             for n in sorted(SPAN_MISSION_TITLES)]

# Every mission, Farsite and SPAN, for naming. Location names are built from
# titles, so this is what locations.py keys on.
ALL_MISSION_TITLES = dict(MISSION_TITLES)
ALL_MISSION_TITLES.update(SPAN_MISSION_TITLES)

# A title is an ID KEY - two missions sharing one would collide their locations
# and silently merge two missions' checks. Checked here rather than trusted,
# because the SPAN titles come from the game and could change under a patch.
_dupes = sorted(set(MISSION_TITLES.values()) & set(SPAN_MISSION_TITLES.values()))
if _dupes:
    raise AssertionError(f"SPAN titles collide with Farsite titles: {_dupes}")


# Vanilla-schedule units that become items. Only riftlab and tower are always
# available - without a base and energy a mission cannot be started at all.
# Pylon is an unlockable (towers relay on their own).
UNIT_ITEMS = [
    "Cannon", "Mortar", "Nullifier", "Miner", "Factory", "Greenar Refinery",
    "Missile Launcher", "Sprayer", "Terp", "ERN Portal", "Sniper", "Porter",
    "Pylon", "Bomber Pad", "Runway", "Shield", "AC Bomber Pad", "Chronat",
    "Microrift", "Platform", "Rocket Pad",
]

# Never unlocked in vanilla - pure bonus items.
BONUS_UNIT_ITEMS = ["Airship", "Bertha", "Sweeper"]

# Names kept only to hold their positional ids; never generated. The Factory
# item also unlocks the refinery (UnitRules.ItemAlsoUnlocks in the plugin):
# a lone half of that pair opened nothing and could strand the fill.
RETIRED_ITEMS = {"Greenar Refinery"}

PROGRESSIVE_ERN = "Progressive ERN"

# Every name that HAS an id. Like Emitter Overdrive these are deliberately still
# here and deliberately not generated - see the note below FILLER_ITEMS. Dropping
# the names outright would renumber every id after them, and ids must not move.
BUILD_LIMIT_ITEMS = [
    "Build Limit +1 (Tower)",
    "Build Limit +1 (Cannon)",
    "Build Limit +1 (Mortar)",
]

# Energy upgrades, both applied to the rift lab - measured as the only real
# levers the game exposes (docs/research-findings.md, "Energy: the store is the
# rift lab's ammo"). Storage raises its MAX_AMMO, generation adds to its ammo
# every frame, scaled by frame time (EnergyGranter).
#
# The names carry NO amounts. The amounts are yaml options and travel in
# slot_data, because ITEM_NAME_TO_ID has to be identical across every yaml - a
# name like "Energy Storage +50" would change ids whenever a player retuned an
# option and break the client.
ENERGY_STORAGE_ITEM = "Progressive Energy Storage"
BASE_GENERATION_ITEM = "Progressive Base Generation"

# ERN port upgrade items. Two per upgrade, six upgrades, twelve names.
#
# Names must match CW4Archipelago.Core.ErnUpgradeRules exactly - the mod counts
# received items by these strings. test_names_match_the_client pins them and
# tools/audit/audit.py checks the C# side.
#
#     Progressive ERN Efficiency Rate: <upgrade>   fills faster, up to ern_rate_max
#     Progressive ERN Efficiency Cap:  <upgrade>   reaches higher, up to ern_cap_max
#                                                  (Build Speed: ern_cap_max_build_speed)
#
# The full stack is ern_upgrade_copies copies. The two axes are separate on
# purpose; what each upgrade does at the ceiling: docs/ern-upgrade-measurements.md.
# proven: ern-upgrade-effects-at-ceiling (docs/proven-requirements.json)
ERN_UPGRADE_NAMES_ORDER = [
    "Energy Production", "Mine Production", "Build Speed",
    "Move Speed", "Fire Range", "Fire Rate",
]
ERN_RATE_PREFIX = "Progressive ERN Efficiency Rate: "
ERN_CAP_PREFIX = "Progressive ERN Efficiency Cap: "

ERN_RATE_ITEMS = [ERN_RATE_PREFIX + u for u in ERN_UPGRADE_NAMES_ORDER]
ERN_CAP_ITEMS = [ERN_CAP_PREFIX + u for u in ERN_UPGRADE_NAMES_ORDER]
ERN_UPGRADE_ITEMS = ERN_RATE_ITEMS + ERN_CAP_ITEMS

# The top of ErnUpgradeCopies' range; a copy past the configured count does
# nothing.
ERN_UPGRADE_MAX_COPIES = 4

# One-shot BENEFICIAL items - the mirror of the traps, and the pool's padding
# (see PAD_ITEMS). Names must match CW4Archipelago.Core.BoonRules;
# tools/audit/audit.py checks both sides.
ERN_SURGE_PREFIX = "ERN Surge: "
ERN_SURGE_ITEMS = [ERN_SURGE_PREFIX + u for u in ERN_UPGRADE_NAMES_ORDER]

# Ten names, so no single one dominates the padding.
#
#   Ammo Resupply / Energy Cache / Field Shield   one-shot, no infrastructure
#   Resource Cache                                needs a factory, else whiffs
#   ERN Surge: <upgrade>  x6                      that upgrade at the game's own
#                                                 100 percent for a while, with
#                                                 no portal and no docked ERN
#                                                 (proven: ern-surge-needs-no-portal)
#
# The surges are capped at 100 percent on purpose, so the permanent
# "Progressive ERN Efficiency Cap" items stay strictly better - a surge is a
# taste of an upgrade, not a substitute for owning it.
BOON_ITEMS = (["Ammo Resupply", "Energy Cache", "Field Shield", "Resource Cache"]
              + ERN_SURGE_ITEMS)

FILLER_ITEMS = BUILD_LIMIT_ITEMS + [ENERGY_STORAGE_ITEM, BASE_GENERATION_ITEM]

# Build limits are not generated: every building starts at the game's
# "unlimited" sentinel of -1, so a +1 has nothing to raise. The names only hold
# their ids; the mod does not apply them, so one that arrives via
# start_inventory, plando or /send does nothing. See docs/randomizer-design.md
# "Build limits are not generated (2026-09-01)".

# Every trap name that has an id. Effects are temporary and recoverable by
# design - none may make a mission unwinnable. test_trap_names_match_the_client
# pins this list; the GENERATED ones (POOL_TRAP_ITEMS) must match
# CW4Archipelago.Core.TrapRules exactly, which tools/audit/audit.py checks.
TRAP_ITEMS = [
    "Spore Strike Trap",
    "Spore Scatter Trap",
    "Rift Breach Trap",
    "Energy Drain Trap",
    "Emitter Overdrive Trap",
    "Unit Stun Trap",
    "Ammo Drain Trap",
]

# Emitter Overdrive is not generated: it does nothing on a mission with no
# emitters, and a trap that silently does nothing is a bad item. Only its id
# remains; the mod does not apply it. proven: emitters-absent-on-some-missions
# (docs/proven-requirements.json). Decision and what would reopen it:
# docs/design/2026-08-26-traps-spike.md "What actually shipped (added 2026-08-31)".
POOL_TRAP_ITEMS = [t for t in TRAP_ITEMS if t != "Emitter Overdrive Trap"]

# APPENDED, never inserted. Item ids are positional, and the client's
# ITEM_NAME_TO_ID has to match across every yaml - inserting a name anywhere but
# the end renumbers everything after it.
_all_names = (
    MISSION_UNLOCK_ITEMS + UNIT_ITEMS + BONUS_UNIT_ITEMS
    + [PROGRESSIVE_ERN] + FILLER_ITEMS + TRAP_ITEMS
    + ERN_UPGRADE_ITEMS + BOON_ITEMS
    # SPAN last, so ids +0..+78 are untouched.
    + SPAN_MISSION_UNLOCK_ITEMS
)
ITEM_NAME_TO_ID = {name: BASE_ID + i for i, name in enumerate(_all_names)}


# Universal Tracker collects this to ask what is reachable out of logic (see
# universal_tracker.or_glitched). It has no id, so it can never be in a seed.
GLITCH_ITEM = "Out of Logic"


class CW4Item(Item):
    game = "Creeper World 4"


def classification(name: str) -> ItemClassification:
    # Mission unlocks gate their region (see regions.py), so they are always
    # progression even though they never appear in an access RULE.
    if name in MISSION_UNLOCK_ITEMS or name in SPAN_MISSION_UNLOCK_ITEMS:
        return ItemClassification.progression

    if name in UNIT_ITEMS:
        # Only buildings that actually gate something are progression. The rest
        # are real benefits nobody is blocked on - marking them progression would
        # have the fill prioritise them and progression balancing drag them into
        # early spheres, crowding out the items that genuinely open the game.
        #
        # Imported late: locations.py imports this module, so a top-level import
        # of rules would be a cycle.
        from .rules import logic_item_names
        return (ItemClassification.progression if name in logic_item_names()
                else ItemClassification.useful)
    if name in BONUS_UNIT_ITEMS or name == PROGRESSIVE_ERN:
        return ItemClassification.useful
    # Energy upgrades are a real, measurable benefit - more building before you
    # stall - so they are useful rather than filler.
    if name in (ENERGY_STORAGE_ITEM, BASE_GENERATION_ITEM):
        return ItemClassification.useful
    if name in TRAP_ITEMS:
        return ItemClassification.trap
    # ERN upgrades are filler, unlike the energy upgrades: they do nothing until
    # an ERN Portal is built and an ERN docked in the matching slot. Boons are
    # filler too - never something anyone is blocked on. Both fall through to
    # here.
    return ItemClassification.filler


def create_item(world, name: str) -> CW4Item:
    if name == GLITCH_ITEM:
        return CW4Item(name, ItemClassification.progression, None, world.player)
    return CW4Item(name, classification(name), ITEM_NAME_TO_ID[name], world.player)


def energy_useful_copies(world) -> tuple:
    """How many of each energy upgrade to generate.

    The copy count IS the setting: the per-copy value is the maximum divided by
    it, so the last copy lands exactly on the maximum and there is no such thing
    as a spare. Generating more would put dead items in the pool.

    The mod reads the same count from slot data (energy_storage_copies,
    base_generation_copies) and divides the maximum by it, so the two sides
    cannot disagree about what one copy is worth.
    """
    o = world.options
    return o.energy_storage_copies.value, o.base_generation_copies.value


def create_all_items(world) -> None:
    pool = []
    # No weapon is granted. Every weapon is a real check, so cannon, mortar and
    # sprayer each arrive when the multiworld decides rather than all at once.
    #
    # A starter mission's unlock is not in the pool - the player already has it -
    # but the ITEM still exists, so ids are unaffected.
    # Only the missions this seed CONTAINS get an unlock in the pool. A mission
    # that is not in the roster has no region, no locations and nothing to
    # unlock, so its item would be pure dead weight.
    roster = set(world.mission_roster)
    starters = {f"Mission Unlock: {ALL_MISSION_TITLES[n]}" for n in world.starter_missions}
    in_roster = {f"Mission Unlock: {ALL_MISSION_TITLES[n]}" for n in roster}
    for name in MISSION_UNLOCK_ITEMS + SPAN_MISSION_UNLOCK_ITEMS:
        if name in starters or name not in in_roster:
            continue
        pool.append(create_item(world, name))
    for name in UNIT_ITEMS + BONUS_UNIT_ITEMS:
        if name in RETIRED_ITEMS:
            continue
        pool.append(create_item(world, name))
    for _ in range(world.options.progressive_erns.value):
        pool.append(create_item(world, PROGRESSIVE_ERN))

    # ERN port upgrades, as FIXED counts before any padding. Not through
    # filler_sequence: that pads however many slots are left, so it could hand
    # out more copies of one name than ern_upgrade_copies, and the extras
    # would do nothing. Clamped to the unfilled count, because a SPAN roster
    # of small maps can have few locations.
    unfilled = len(world.multiworld.get_unfilled_locations(world.player))
    ern_copies = world.options.ern_upgrade_copies.value
    for name in ERN_UPGRADE_ITEMS:
        for _ in range(min(ern_copies, ERN_UPGRADE_MAX_COPIES)):
            if len(pool) >= unfilled:
                break
            pool.append(create_item(world, name))

    # Energy upgrades, as FIXED counts for the same reason as the ERN block:
    # both curves are capped, so only maximum/step copies of each do anything.
    storage_copies, generation_copies = energy_useful_copies(world)
    for name, count in ((ENERGY_STORAGE_ITEM, storage_copies),
                        (BASE_GENERATION_ITEM, generation_copies)):
        for _ in range(count):
            if len(pool) >= unfilled:
                break
            pool.append(create_item(world, name))

    # Pad the rest: trap_percentage of it as traps by the player's weights,
    # the remainder from PAD_ITEMS in turn.
    remaining = max(0, unfilled - len(pool))

    traps = remaining * world.options.trap_percentage.value // 100
    for name in trap_sequence(world, traps):
        pool.append(create_item(world, name))
    for name in filler_sequence(remaining - traps):
        pool.append(create_item(world, name))
    world.multiworld.itempool += pool


def trap_weights(world) -> dict:
    o = world.options
    return {
        "Spore Strike Trap": o.trap_weight_spore_strike.value,
        "Spore Scatter Trap": o.trap_weight_spore_scatter.value,
        "Rift Breach Trap": o.trap_weight_creeper_surge.value,
        "Energy Drain Trap": o.trap_weight_energy_drain.value,
        "Unit Stun Trap": o.trap_weight_unit_stun.value,
        "Ammo Drain Trap": o.trap_weight_ammo_drain.value,
    }


def trap_sequence(world, count: int) -> list:
    """`count` trap names drawn by the configured weights.

    If a player zeroes every trap weight while still asking for traps, the slots
    become boons rather than failing generation - an unfillable preference
    should degrade, not break the seed.
    """
    if count <= 0:
        return []
    weights = {k: v for k, v in trap_weights(world).items()
               if v > 0 and k in POOL_TRAP_ITEMS}
    if not weights:
        return filler_sequence(count)
    kinds = list(weights)
    return world.random.choices(kinds, weights=[weights[k] for k in kinds], k=count)


# What pads the pool once every capped item is placed (a copy past a cap would
# do nothing). The boons, because a one-shot effect is the only kind that can
# absorb an arbitrary count - the tenth copy is worth what the first was. Ten
# names share the load evenly. Not a padder anyone can ask for less of: padding
# with Progressive ERN would override progressive_erns. Not a finished design -
# more item kinds would spread the leftover further.
PAD_ITEMS = BOON_ITEMS


def filler_sequence(count: int) -> list:
    """`count` filler item names, for the slots left after every fixed count.

    The energy and ERN upgrades are placed as fixed counts in create_all_items,
    so this only fills the leftover slots, from PAD_ITEMS.
    """
    if count <= 0:
        return []
    # Alternating rather than a weighted draw: the counts should be even and
    # deterministic, not a sample that happens to favour one name.
    return [PAD_ITEMS[i % len(PAD_ITEMS)] for i in range(count)]


def get_filler_item_name(world) -> str:
    return filler_sequence(1)[0]
