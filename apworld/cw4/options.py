"""Options for Creeper World 4.

Everything tunable lives here with a sensible default - no hard-coded counts.
Archipelago Range options are integers, so percentages travel as whole
percents; each docstring says which values are percents.

HOUSE RULE: AN OPTION'S DOCSTRING IS FOR THE PLAYER. Archipelago shows it as the
website tooltip and writes it into every generated template ("Options'
docstrings are used as their user-facing documentation", Archipelago's
docs/options api.md).
So it says what the option does and what values it takes, in a few sentences.
Why a default is what it is, what was measured and what was tried goes in the
comment above the class, which no player ever has to scroll past. The shipped
yaml is player.yaml, shorter still, and TestPlayerYaml holds it to these
classes.
"""
from dataclasses import dataclass

from Options import Choice, OptionGroup, PerGameCommonOptions, Range, Toggle


# Cannon and Mortar are interchangeable in logic, so which arrives first is
# otherwise the fill's coin flip; this makes it a choice. It changes placement
# (early items, see opening.force_early_weapon), never logic, and barely moves
# when the other weapon arrives. See docs/randomizer-design.md "Which weapon
# opens the seed".
#
# `random` is Archipelago's, not defined here: Options.py forbids assigning it
# ("Choice option 'random' cannot be manually assigned"), which is why the
# default is the string rather than a value.
class EarlyWeapon(Choice):
    """Which weapon you usually get first: Cannon or Mortar.

    Either can do everything the logic asks of a weapon, so this only picks
    your opening. It is usually placed in a check you can reach at the very
    start; with another game present and only one such check the mission
    unlock takes it, and when the world widens a narrow opening itself the
    weapon goes first only where it opens something (still first in over 99
    percent of those seeds). Mortar is the slower start, Cannon the brisker
    one. The other weapon still turns up later in the seed.
    """
    display_name = "Early Weapon"
    option_mortar = 0
    option_cannon = 1
    default = "random"


# Four is the top of the range (items.ERN_UPGRADE_MAX_COPIES matches it);
# whatever the count, the last copy lands exactly on the maximum. The default
# is 2 because the ERN Portal gates nothing in logic and so tends to arrive
# late; at 4 copies nearly half the upgrades arrived before the portal that
# makes them work (measured over 40 seeds, see CHANGELOG.md). The maxima do not
# move with this: the per-copy step is the rise above 100 percent divided by
# the count, which travels in slot data.
class ErnUpgradeCopies(Range):
    """How many copies of each ERN port upgrade are in the pool, 0 to 4.

    There are twelve upgrades: a Rate and a Cap for each of the six ERN port
    slots. More copies means smaller steps to the same maximum, not more
    power, and 0 leaves them out. They do nothing until you have built an ERN
    Portal and docked an ERN in the matching slot.
    """
    display_name = "ERN Upgrade Copies"
    range_start = 0
    range_end = 4
    default = 2


class ErnRateMax(Range):
    """How fast ERN upgrades fill once you hold every Efficiency Rate copy, as
    a percent of the game's own speed, 100 to 800.

    400 fills four times as fast. This shortens the wait, never the strength,
    so it is safe to be generous. 100 makes the Rate items do nothing.
    """
    display_name = "ERN Efficiency Rate Maximum"
    range_start = 100
    range_end = 800
    default = 400


# proven: ern-upgrade-effects-at-ceiling (docs/proven-requirements.json); see
# docs/ern-upgrade-measurements.md.
class ErnCapMax(Range):
    """How strong an ERN upgrade can get once you hold every Efficiency Cap
    copy, as a percent of the game's own ceiling, 100 to 400.

    At 200, compared with an undocked slot, Mine Production triples, Fire
    Rate doubles and a cannon's range goes from 9 to 13 cells (the game's own
    ceiling gives 11). Build Speed has its own setting.
    """
    display_name = "ERN Efficiency Cap Maximum"
    range_start = 100
    range_end = 400
    default = 200


# Its own value because the game shortens build time steeply and non-linearly:
# 150 is about 1.88x the game's ceiling, while at the shared 200 this one item
# would dwarf every other upgrade. proven: ern-build-speed-ceiling
# (docs/proven-requirements.json)
class ErnCapMaxBuildSpeed(Range):
    """The same ceiling for Build Speed only, 100 to 400.

    The game's build-time curve is steep: 150 already builds almost twice as
    fast as the game's own ceiling, and 200 about eleven times the base speed.
    """
    display_name = "ERN Efficiency Cap Maximum (Build Speed)"
    range_start = 100
    range_end = 400
    default = 150


class ProgressiveErns(Range):
    """How many Progressive ERN items are in the pool, 0 to 40.

    ERNs make a mission easier but are never required, so this only decides
    how much of the pool they take.
    """
    display_name = "Progressive ERNs"
    range_start = 0
    range_end = 40
    default = 4


# Without this the finale is gated only by its own unlock and its own building
# requirements, and a seed could be won having played as few as two of the
# twenty missions, typically 7 to 15 (missions with a check in the spoiler
# playthrough, 5000 seeds at the defaults with this option at 0). Requiring a
# count spreads progression across the campaign by construction. Counts missions
# other than Founders, so the maximum is 19.
class MissionsForFinale(Range):
    """How many other missions you must beat before the finale, Founders,
    can be won, 0 to 19.

    This spreads a seed across the campaign rather than letting it be won in
    a handful of missions. 0 turns the requirement off.
    """
    display_name = "Missions Required For Finale"
    range_start = 0
    range_end = 19
    default = 12


# Standard is lean on purpose: snipers and missile launchers are survival aids
# the worksheet repeatedly calls nice-to-have, so they gate only where play
# showed they must (Snipers on The Compound, Wallis and Sequence). A standard
# seed may legally hand you anti-air in the finale. Casual's anti-air is real
# logic, so Archipelago guarantees one is obtainable BEFORE those missions are
# in logic, which pulls it into an earlier sphere.
#
# Easy asks what casual asks until The Experiment (rules.EASY_FULL_FROM), then
# all four of Sniper, Missile Launcher, Cannon and Mortar, on every check except
# the free caches. Mission numbers are STORY numbers, so every SPAN map gets all
# four. The values run in the order they assume more, so no existing yaml
# changes meaning.
class LogicDifficulty(Choice):
    """How much the logic assumes you have before it expects a mission.

    standard: only what you need to win it.
    casual: also a Sniper or Missile Launcher from We Were Never Alone
    (mission 6), the first mission with spores, onward - so anti-air arrives
    earlier.
    easy: as casual, and from The Experiment (mission 13) onward both a
    Sniper and a Missile Launcher, and both a Cannon and a Mortar.
    """
    display_name = "Logic Difficulty"
    option_standard = 0
    option_casual = 1
    option_easy = 2
    default = 0


# OFF BY DEFAULT, AND THE REASON MATTERS. Every campaign requirement came from
# playing the mission. The SPAN requirements were DERIVED - objective counts and
# totem resources read out of the game, movers computed from terrain - and the
# detectors were validated against the campaign before being trusted here, but
# derived is not played. Three things no measurement can see:
#
#   - creep advance, so a route that exists on an empty map may be gone by the
#     time you need it
#   - reach requirements that are not about terrain at all (Archon is 100
#     percent land, yet its far cache needs a Shield or a Pylon to get there)
#   - environmental hazards (Archon: it rains, so one of its caches sits
#     inside the starting shield and the other does not)
#
# SPAN logic is experimental: it models a map as a weapon, a Nullifier for the
# nullify and reclaim checks, a Factory where totems need one and a mover on
# three maps (rules.py, SPAN section) - a floor, not the truth. A SPAN map is
# beaten by completing any one of its objectives in full, so its Mission
# Complete asks for the map's own requirements plus what one objective needs.
# Hold objectives get no location.
# docs/design/span-requirements-worksheet.md is how a player reports back.
class SpanMissions(Toggle):
    """Mix the game's 26 SPAN Experiment maps in with the campaign.
    Experimental: untested, but playable.

    The level select still holds 20 missions and the goal is still Founders;
    the other 19 are drawn from the campaign and the SPAN maps together. No
    one has finished a seed with these yet, and their logic is derived from
    map data rather than play, so a SPAN mission may need more than its logic
    says.
    """
    display_name = "SPAN Experiments"


# Minimum 2: one starter gives a one-location opening, where a single item that
# opens nothing ends the seed; it still failed to generate on about 0.25 percent
# of seeds, against 0.014 percent at two. See docs/randomizer-design.md "Fixing
# the fill, measured (2026-09-03)".
class StarterMissions(Range):
    """How many missions start unlocked, 2 to 6.

    They are drawn at random from missions with a cache you can take holding
    nothing (the rift lab and one tower), so there is always something to do
    from the first minute. With SPAN Experiments on, one of them may instead
    be Far York Farm. More starters means a wider opening and fewer unlock
    items in the pool.
    """
    display_name = "Starter Missions"
    range_start = 2
    range_end = 6
    default = 2


class TrapPercentage(Range):
    """Percent of the filler slots that hold a trap, 0 to 100.

    Every trap is temporary and none can make a mission unwinnable, but 50 is
    a lot of them in a solo game; lower it if they grate. 0 means no traps.
    """
    display_name = "Trap Percentage"
    range_start = 0
    range_end = 100
    default = 50


class TrapWeightSporeStrike(Range):
    """Relative weight of Spore Strike Trap, which aims spores at your
    buildings. 0 to 100; 0 means never."""
    display_name = "Trap Weight: Spore Strike"
    range_start = 0
    range_end = 100
    default = 100


class TrapWeightSporeScatter(Range):
    """Relative weight of Spore Scatter Trap, which drops spores at random.
    0 to 100; 0 means never."""
    display_name = "Trap Weight: Spore Scatter"
    range_start = 0
    range_end = 100
    default = 100


# The yaml key is trap_weight_creeper_surge while the item is Rift Breach Trap:
# yamls that use the key stay valid, and the item is not called a "surge"
# because that reads as emitters ramping up, which is not what it does.
class TrapWeightCreeperSurge(Range):
    """Relative weight of Rift Breach Trap, a slab of creeper that lands a
    short way from your rift lab. 0 to 100; 0 means never."""
    display_name = "Trap Weight: Rift Breach"
    range_start = 0
    range_end = 100
    default = 100


class TrapWeightEnergyDrain(Range):
    """Relative weight of Energy Drain Trap, which empties your energy store.
    0 to 100; 0 means never."""
    display_name = "Trap Weight: Energy Drain"
    range_start = 0
    range_end = 100
    default = 100


class TrapWeightUnitStun(Range):
    """Relative weight of Unit Stun Trap, which briefly disables your units.
    0 to 100; 0 means never."""
    display_name = "Trap Weight: Unit Stun"
    range_start = 0
    range_end = 100
    default = 100


class TrapWeightAmmoDrain(Range):
    """Relative weight of Ammo Drain Trap, which empties your weapons' ammo.
    0 to 100; 0 means never."""
    display_name = "Trap Weight: Ammo Drain"
    range_start = 0
    range_end = 100
    default = 100


# The rift lab's own store is 100, so the 900 ceiling is about 1000 total.
# proven: energy-store-is-riftlab-ammo (docs/proven-requirements.json)
class EnergyStorageMax(Range):
    """How much more energy the rift lab can store once you hold every
    Progressive Energy Storage, 0 to 900.

    This is how much you can bank, not how fast it arrives. The rift lab
    stores about 100 on its own.
    """
    display_name = "Energy Storage Maximum"
    range_start = 0
    range_end = 900
    default = 200


# More copies cost nothing and create no dead items: the per-copy value is the
# maximum divided by this count, so the same total arrives in smaller pieces
# that each pay out at once.
class EnergyStorageCopies(Range):
    """How many Progressive Energy Storage items are in the pool, 0 to 36.

    The maximum above is split evenly between them, so more copies means
    smaller, more frequent steps to the same total.
    """
    display_name = "Energy Storage Copies"
    range_start = 0
    range_end = 36
    default = 20


# The "about 1 per second" below: docs/research-findings.md "Energy: the store
# is the rift lab's ammo (2026-08-30)". The 100 ceiling is a cheat setting.
class BaseGenerationMax(Range):
    """How much extra energy per second the rift lab makes once you hold every
    Progressive Base Generation, 0 to 100.

    The game's own production measured about 1 per second at GEN 1, so the
    default of 10 is a large boost at full stack.
    """
    display_name = "Base Generation Maximum"
    range_start = 0
    range_end = 100
    default = 10


# Same trade as EnergyStorageCopies.
class BaseGenerationCopies(Range):
    """How many Progressive Base Generation items are in the pool, 0 to 36.

    The maximum above is split evenly between them: 10 over 20 copies is 0.5
    per second each.
    """
    display_name = "Base Generation Copies"
    range_start = 0
    range_end = 36
    default = 20


# The declaration order is NOT the display order - option_groups below is. Keep
# this order as it is: Generate rolls weighted yaml options in this order, so
# moving a line would change which value a weighted yaml gets for a given seed.
@dataclass
class CW4Options(PerGameCommonOptions):
    missions_for_finale: MissionsForFinale
    logic_difficulty: LogicDifficulty
    span_missions: SpanMissions
    starter_missions: StarterMissions
    early_weapon: EarlyWeapon
    progressive_erns: ProgressiveErns
    ern_upgrade_copies: ErnUpgradeCopies
    ern_rate_max: ErnRateMax
    ern_cap_max: ErnCapMax
    ern_cap_max_build_speed: ErnCapMaxBuildSpeed
    trap_percentage: TrapPercentage
    trap_weight_spore_strike: TrapWeightSporeStrike
    trap_weight_spore_scatter: TrapWeightSporeScatter
    trap_weight_creeper_surge: TrapWeightCreeperSurge
    trap_weight_energy_drain: TrapWeightEnergyDrain
    trap_weight_unit_stun: TrapWeightUnitStun
    trap_weight_ammo_drain: TrapWeightAmmoDrain
    energy_storage_max: EnergyStorageMax
    energy_storage_copies: EnergyStorageCopies
    base_generation_max: BaseGenerationMax
    base_generation_copies: BaseGenerationCopies


# The order a player reads them in, on the website and in player.yaml alike:
# the run first, then what the pool holds, most noticeable first. Archipelago
# puts its own progression_balancing and accessibility above all of these, in a
# "Game Options" group of everything no group claims. Declared here
# rather than in the world class, matching how the worlds in the Archipelago
# tree do it (messenger, blasphemous, ahit).
option_groups = [
    OptionGroup("Goal and Logic", [
        MissionsForFinale,
        LogicDifficulty,
        StarterMissions,
        EarlyWeapon,
        SpanMissions,
    ]),
    OptionGroup("Traps", [
        TrapPercentage,
        TrapWeightSporeStrike,
        TrapWeightSporeScatter,
        TrapWeightCreeperSurge,
        TrapWeightEnergyDrain,
        TrapWeightUnitStun,
        TrapWeightAmmoDrain,
    ], start_collapsed=True),
    OptionGroup("Energy Upgrades", [
        EnergyStorageMax,
        EnergyStorageCopies,
        BaseGenerationMax,
        BaseGenerationCopies,
    ], start_collapsed=True),
    OptionGroup("ERNs", [
        ProgressiveErns,
        ErnUpgradeCopies,
        ErnRateMax,
        ErnCapMax,
        ErnCapMaxBuildSpeed,
    ], start_collapsed=True),
]


# The three things people ask for before they have played a seed. Each is a
# complete answer rather than a hint, so a player can pick one and generate.
options_presets = {
    "No traps": {
        "trap_percentage": 0,
    },
    "Relaxed": {
        "logic_difficulty": "casual",
        "trap_percentage": 15,
        "starter_missions": 4,
    },
    "Short campaign": {
        "missions_for_finale": 6,
        "starter_missions": 4,
        "trap_percentage": 25,
    },
}
