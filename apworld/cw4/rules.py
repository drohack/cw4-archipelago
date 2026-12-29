"""Access rules for Creeper World 4 - the SINGLE source of logic.

The tables below drive both the generator's access rules (set_all_rules) and the
hints shipped to the game client in slot_data (requirement_groups), so the
in-game tracker cannot disagree with the generator. One exception: the finale
count on FINALE_LOCKED_LOCATIONS is added in set_all_rules, not in the tables.

A requirement is a list of any-of groups of item names: satisfied when every
group has at least one held item.

SOURCE OF TRUTH is the manual playthrough in
docs/design/mission-requirements-worksheet.md. Nothing here comes from the
vanilla unlock schedule, which is a teaching order rather than a requirements
order and would flatten every seed if used as logic.

The tables are written out mission by mission rather than derived from the
objective TYPE, because the type is not what decides. Two missions with a Totems
objective can differ completely: missions 2, 3 and 4 power theirs from liftic
lying on the ground, while mission 8 needs the whole greenar chain. Most
missions also let you take their cache with nothing but a rift lab and one
tower.

Reading rules applied to the worksheet:

1. Only what is genuinely REQUIRED becomes logic. "Helped but not needed" is
   difficulty-tier material. Snipers and missile launchers are survival aids on
   nearly every map and are NOT in logic, except Snipers where play showed they
   are needed: The Compound, Wallis and Sequence.
2. Where the worksheet hedges, require rather than not. Too-tight logic only
   makes seeds more linear; too-loose logic can make a seed unwinnable. Hedged
   calls are marked HEDGED with the note they came from.

SLOT_DATA CONTRACT: each entry of location_requirements is the COMPLETE
requirement for that location. A consumer must NOT combine it with the mission's
requirements (mission_requirements, which stays in generation) - a
mission's cache is often collectable long before the mission itself is winnable,
and ANDing the two would hide that.
"""
from worlds.generic.Rules import add_rule, set_rule

from . import universal_tracker
from .locations import (
    ALL_MISSION_NUMBERS,
    ALL_REQUIRED_OBJECTIVES,
    BEATEN_ITEM,
    FINAL_MISSION,
    beaten_event_name,
    LOCATIONS_PER_MISSION,
    OBJECTIVE_TYPES,
    SPAN_WIN_OBJECTIVES,
    VICTORY_EVENT,
    VICTORY_ITEM,
    instance_location_name,
    location_kind,
    mission_complete_location_name,
    mission_specifier,
    single_location_name,
)
from .span_data import SPAN_NEEDS_MOVER, SPAN_TOTEMS_NEED_FACTORY

# Weapons that run on energy alone. Consistent across all 20 missions: cannons
# handle nearly anything, mortars the same with more effort. Sprayers are
# excluded - they burn bluite, and every bluite map was judged short of the
# resource for a sprayer-only run.
OFFENSE = ["Cannon", "Mortar"]

# Buildings that need the greenar chain before they can be built. Any rule that
# requires one also requires the chain; expansion happens in _expand so it can
# never be forgotten at a call site.
# The Factory item unlocks the greenar refinery too, so the "chain" is one item -
# see items.RETIRED_ITEMS for why the refinery's NAME still exists.
GREENAR_CHAIN = ["Factory"]
PREREQUISITES = {
    "Platform": GREENAR_CHAIN,
    "Chronat": GREENAR_CHAIN,
    "Rocket Pad": GREENAR_CHAIN,
}

# What COMPLETING a mission needs, beyond offense.
MISSION_EXTRA = {
    # Not My Mars. "weapon only is red" (designer): the objectives
    # are on separate islands, towers cannot carry energy across, and without a
    # Miner there is no way to power anything over there -
    #   "we should set Not My Mars to require Miners to be unlocked. you can't
    #    get energy from towers so this is basically impossible to beat."
    # The rift-lab hover is why a MOVER is soft here (see MISSION_SOFT); it is
    # not taken as a way around the Miner.
    3: [["Miner"]],
    # Archon, two entries. An enemy shuts off energy production, and the map
    # rains creeper constantly:
    #   "So I think super hard to do anything without a nullifier."
    #   "This level gets doable/not super hard mode if you get SHIELDS as it
    #    creates a safe space from the rain."
    # Both HEDGED, both treated as required (designer) - the same call, made
    # the same way, on the same mission. Shields need redon through
    # the factory, but the factory is not added here: the Totems objective
    # already requires it, and a rule should not assert a dependency it has not
    # measured.
    12: [["Nullifier"], ["Shield"]],
    # Not hedged. The Compound's saw blades delete buildings and die only to
    # snipers: "You need snipers to get past them. no way to do any objectives
    # without."
    16: [["Sniper"]],
    # Wallis: Snipers, and a CANNON specifically - Mortar and Snipers only is
    # red, so OFFENSE's "Cannon or Mortar" is not enough for the whole mission.
    # proven: wallis-needs-cannon-and-sniper (docs/proven-requirements.json)
    18: [["Sniper"], ["Cannon"]],
    # Ever After. The ONLY mission where standard logic demands BOTH weapons -
    # two separate groups, so both must be held:
    #   "you need Miners, morters and cannons. hard requirement. There's jsut too
    #    much generation of creep on the map otherwise. and not enough space,
    #    defendable area."
    # Confirmed as literal rather than loose phrasing.
    20: [["Miner"], ["Cannon"], ["Mortar"]],
    # No Miner on Tower of Darkness. proven:
    # tower-of-darkness-beatable-without-miner (docs/proven-requirements.json).
    # Where Miner does appear is pinned by
    # test_miner_appears_only_where_verified.
}

# Requirements that LOGIC asserts but physics does not.
#
# The generator asks "may I assume the player can do this?" and must not
# assume a hard-mode run. The in-game tracker asks "can this be reached at all?"
# and should paint an icon red only when the answer is no. A requirement that is
# true for the first question and false for the second belongs HERE, so the
# tracker can show it yellow: reachable, but not promised. None of these is
# about offense.
#
# Not My Mars - a MOVER. The objectives sit on separate islands; hovering the
# rift lab across works but "shouldn't be in logic", so no mover means yellow,
# not red. Pylon or Porter only: with a PLATFORM the designer rated it yellow
# too ("with miner + weapon and platform it's yellow"), so adding Platform
# here would wrongly make a platform-only seed green. (Its Miner is a hard
# requirement - MISSION_EXTRA.)
#
# Ruins Repurposed - a Miner, for the same energy problem one notch easier:
#   "I think it is doable, but it's hard mode/out of logic."
MISSION_SOFT = {
    3: [["Pylon", "Porter"]],
    4: [["Miner"]],
    # Wallis. Logic assumes a Miner; without one it is yellow, not red.
    # proven: wallis-needs-cannon-and-sniper (docs/proven-requirements.json)
    18: [["Miner"]],
}


# Per-objective requirements, mission by mission, EXCLUDING whatever completing
# the mission needs (added separately unless waived below). Every entry traces to
# a line in the worksheet or to a proven: entry; objectives not listed need
# nothing of their own.
OBJECTIVE_OWN = {
    # Home: "Need nullifier to nullyfy the single enemy/objective". Its totems
    # run off a liftic cache, so they need no refinery.
    (2, "Nullify"): [["Nullifier"]],

    # We Know Nothing: "Refinery and Factory, to store liftic to give to totems."
    (5, "Totems"): [["Factory"]],

    # We Were Never Alone. HEDGED: "I think nullifier is probably nessesary to
    # reclaim as there's just too much to keep it under raps".
    (6, "Reclaim"): [["Nullifier"]],

    # Serious. The wall is an ENERGY BUDGET, not firepower: static defence
    # spends all the generation tower ground yields, so there is no surplus to
    # push with. Any one of Cannon (holds a choke for less energy), Terp (cuts
    # the line, adds tower spots) or Miner (the early RESO field) clears it;
    # Mortars alone are very hard mode, so this is HARD - red, not yellow.
    # proven: serious-wall-cleared-by-cannon-terp-or-miner
    # (docs/proven-requirements.json)
    (8, "Nullify"): [["Cannon", "Terp", "Miner"]],
    (8, "Reclaim"): [["Cannon", "Terp", "Miner"]],

    # Founders. The nullify targets are on the enemy islands, so the rule is
    # really "you have to leave the starting island" - which is why the same
    # crossing appears on Custom below and on Totems 2-4 in
    # OBJECTIVE_INSTANCE_EXTRA; Collect gets it through its Terp.
    #
    # PLATFORM OR TERP. A Platform crosses (a Pylon will not; a Porter would be
    # very hard mode), and the ENEMY builds a land bridge to the starting
    # island that a Terp makes usable - graded green, equal to the platform.
    # proven: founders-land-bridge-terp-crossing (docs/proven-requirements.json)
    #
    # The mixed group is deliberate and _expand handles it: Platform needs the
    # greenar chain and Terp does not, so the expansion emits
    # ["Terp", "Factory"] alongside, and a Terp route never pays for a factory
    # it is not using while a lone Platform still does.
    (19, "Nullify"): [["Platform", "Terp"]],

    # Not My Mars contributes nothing of its own: the Miner (MISSION_EXTRA[3])
    # and the soft Pylon-or-Porter mover (MISSION_SOFT[3]) are mission-wide, and
    # the nullifier comes from the Nullify kind. Weapon and Miner with no mover
    # is yellow: the rift lab hovers across the gap. proven:
    # not-my-mars-mover-is-soft (docs/proven-requirements.json)

    # Sequence's reclaim means clearing everything, so it takes what all
    # fourteen nullify targets need: Sniper and Chronat
    # (OBJECTIVE_INSTANCE_EXTRA[(17, "Nullify")]), plus the Miner and the mover
    # its RESO needs ("miner access to get to the RESO", which needs a Pylon,
    # Porter or Platform). Both are HARD here even though the Miner is soft per
    # instance, because reclaiming needs every target, not a reachable subset.
    (17, "Reclaim"): [["Sniper"], ["Miner"], ["Pylon", "Porter", "Platform"],
                      ["Chronat"]],

    # Wallis' reclaim likewise needs the firepower its later nullifies need.
    (18, "Reclaim"): [["Cannon"]],

    # Greenar-crystal missions: "requires refinery and factory to fill the
    # totems", repeated near-verbatim on each of these.
    (7, "Totems"): [["Factory"]],
    (8, "Totems"): [["Factory"]],
    (9, "Totems"): [["Factory"]],
    (10, "Totems"): [["Factory"]],
    (12, "Totems"): [["Factory"]],
    (13, "Totems"): [["Factory"]],
    (14, "Totems"): [["Factory"]],
    (15, "Totems"): [["Factory"]],
    (16, "Totems"): [["Factory"]],
    (20, "Totems"): [["Factory"]],

    # Founders has no liftic cache, so its totems need the Factory like the
    # rest. Three of the five ALSO need a crossing - OBJECTIVE_INSTANCE_EXTRA.
    (19, "Totems"): [["Factory"]],

    # Shattered and Wallis need the Factory too. proven:
    # shattered-wallis-totems-need-factory (docs/proven-requirements.json).
    # That leaves Home, Not My Mars and Ruins Repurposed as the ONLY missions
    # whose totems run on loose liftic (test_early_totems_run_on_loose_liftic).
    (11, "Totems"): [["Factory"]],
    (18, "Totems"): [["Factory"]],

    # Shattered: "To get to the Enemy (nullify) ... you either need porter, or
    # platform to cross space."
    (11, "Nullify"): [["Nullifier"], ["Porter", "Platform"]],

    # Archon: "Both items are burried, need TERP to get". The Terp is
    # objective-wide; everything else differs per cache and lives in
    # OBJECTIVE_INSTANCE_EXTRA / _SOFT. No Pylon for reach. proven:
    # archon-single-land-component (docs/proven-requirements.json)
    (12, "Collect"): [["Terp"]],

    # Tower of Darkness: "Need beacon to get to the center where all enemies
    # are. nullifier to nullify enemies."
    (15, "Nullify"): [["Nullifier"], ["Chronat"]],

    # Buried caches.
    (16, "Collect"): [["Terp"]],
    # (17, "Collect") deliberately absent: Sequence's two caches differ, so the
    # Terp is keyed to the buried one in OBJECTIVE_INSTANCE_EXTRA.
    (18, "Collect"): [["Terp"]],

    # Founders: "The item is in darkness (BEACON), and burried (TERP), and behind
    # enemy lines. You will need Platforms" - pylon explicitly does not work.
    # No crossing group: Platform or Terp (see (19, "Nullify")) is already
    # satisfied by the Terp this requires to dig the item up.
    (19, "Collect"): [["Terp"], ["Chronat"]],
    # "You need to nullify the 4 obelisk reactors, and 1 neutron reactor to
    # finish the custom 'End the Beginning' objective."
    #
    # Platform OR Terp for the crossing, as on (19, "Nullify"). It also needs
    # the finale count: see FINALE_LOCKED_LOCATIONS.
    (19, "Custom"): [["Nullifier"], ["Platform", "Terp"]],

    # Ever After: "REFINERY, FACTORY for totems. Nullifier for enemies."
    (20, "Nullify"): [["Nullifier"]],
}

# Per-objective requirements that LOGIC asserts and PHYSICS does not.
#
# MISSION_SOFT says "this mission", which cannot express "this mission's Nullify
# and Reclaim but not its caches". Somewhere in Spacetime needs exactly that:
#
#   "with morters and nullifiers it is doable. i'd say medium/hard, so out of
#    logic, but not by much (yellow)."
#
# So the generator must not assume a mortar-only run there, while the map still
# shows the checks as reachable-but-unpromised. The members are the routes that
# make it comfortable on THAT map - Miner is deliberately absent, because
# "There's no RESO so miners won't help here", and a Miner in this group would
# tell a player the checks were reachable when they are not.
OBJECTIVE_SOFT = {
    (14, "Nullify"): [["Cannon", "Sniper", "Terp"]],
    (14, "Reclaim"): [["Cannon", "Sniper", "Terp"]],
}


# Requirements that differ BETWEEN THE INSTANCES of one counted objective.
#
# Instances are numbered by MAP CELL, sorted (cellY, cellX) ascending, so an
# index is a specific structure and difficulty is NOT monotonic in the index:
# Sequence's two easy targets sort to 6 and 11, through the middle of the hard
# ones.
#
# Indices come from tools/instance-dump.sh (proven: campaign-instance-cells,
# docs/proven-requirements.json), except Founders', which came from play (cited
# on its entry). Instances not listed need only their objective's and
# mission's own requirements.
OBJECTIVE_INSTANCE_EXTRA = {
    # Shattered's totems. "You can get 2 of the 3 totems with a refinery
    # (greenar crystal), and factory. To get to the Enemy (nullify), and the 3rd
    # totem you either need porter, or platform to cross space", and which totem
    # that is: "it's the one in the top left, near the enemies that need to be
    # nullified".
    #
    # Dumped totem cells (54,48), (201,141), (18,185) sort to instances 1, 2, 3.
    # Instance 3 at (18,185) is 21 cells from the nearest nullify target where
    # the other two are 96 and 86 away, and it is the low-X high-Y corner - so
    # "top left, near the enemies" identifies instance 3 on both counts.
    (11, "Totems"): {
        3: [["Porter", "Platform"]],
    },

    # Sequence's 14 nullify targets, in four groups (designer). The
    # dumped cells match the described groups exactly by unit type as well as by
    # count, which is what makes the mapping a derivation rather than a guess:
    #
    #   instances 1-4    bottom-right   (198,25)E (199,40)Skimmer (233,45)E
    #                                   (244,55)Blob
    #                                   "the 4 enemies in the right bottom
    #                                    (skimmer, 2 emitters, 1 blob) that you
    #                                    don't need pylon/platform/porter to get
    #                                    to, you can just get to these with a
    #                                    tower"
    #   instances 5,7-10 dark tower     (209,73)Spore (194,88)Denier (204,88)E
    #                                   (180,102)Skimmer (209,103)Spore
    #                                   "the dark tower that covers 1 skimmer,
    #                                    2 spore, 1 emitter in the center right"
    #                                   - five with the Denier, as in "final 5
    #                                   enemies are in darkness"
    #   instances 6,11   top-left       (17,76)E (35,124)E
    #                                   "you can nullify the 2 creep emitters in
    #                                    the top left side of the map without
    #                                    anything special (need weapon)"
    #   instances 12-14  top-right      (165,132)E (212,135)E (146,144)Blob
    #                                   "either need to go through the dark tower
    #                                    (beacon) with normal towers, or
    #                                    pylon/porter/platform can get you up
    #                                    there"
    #
    # Sniper is on all twelve non-top-left targets: "you'll need nullifier, and
    # snipers to get close to it as well. same with all of the other enemies."
    # Miner is NOT here - see OBJECTIVE_INSTANCE_SOFT for why it is soft.
    (17, "Nullify"): {
        1: [["Sniper"]],
        2: [["Sniper"]],
        3: [["Sniper"]],
        4: [["Sniper"]],
        5: [["Sniper"], ["Chronat"]],
        # 6 - top-left, weapon and nullifier only
        7: [["Sniper"], ["Chronat"]],
        8: [["Sniper"], ["Chronat"]],
        9: [["Sniper"], ["Chronat"]],
        10: [["Sniper"], ["Chronat"]],
        # 11 - top-left, weapon and nullifier only
        12: [["Sniper"], ["Chronat", "Pylon", "Porter", "Platform"]],
        13: [["Sniper"], ["Chronat", "Pylon", "Porter", "Platform"]],
        14: [["Sniper"], ["Chronat", "Pylon", "Porter", "Platform"]],
    },

    # Founders: "you can only get the right 2 totems with factory/refinery. you
    # need platforms to get to anything else in the stage". The two on the
    # starting island are instances 1 and 5, so 2, 3 and 4 are across the
    # chasm. proven: founders-starting-island-totems-are-1-and-5
    # (docs/proven-requirements.json)
    #
    # The Factory is objective-wide (OBJECTIVE_OWN), so _expand's liftic clause
    # for the Platform is already satisfied and simplifies away.
    #
    # Platform OR Terp, for the reason recorded on (19, "Nullify"): the enemy
    # builds a land bridge to the starting island and a Terp makes it usable.
    (19, "Totems"): {
        2: [["Platform", "Terp"]],
        3: [["Platform", "Terp"]],
        4: [["Platform", "Terp"]],
    },

    # Sequence's two caches are NOT alike. Dumped cells (239,89) and (89,125)
    # sort to instances 1 and 2:
    #
    #   1  (239,89)  far right   "The 2nd item in the right side is burried
    #                             below ground (needs terp)"
    #   2  (89,125)  left-middle "You can also get the item on the top left
    #                             middle with the same" - i.e. a weapon only
    (17, "Collect"): {
        1: [["Terp"]],
    },

    # Archon's two caches are NOT alike, and the reason is the RAIN.
    #
    # Archon is the only campaign mission with creeper falling constantly, and
    # that - not terrain - separates its two caches: the near one sits inside
    # the starting shield, the far one outside it. So the Shield here is what
    # makes a patch of map survivable at all, not the usual defensive hedge -
    # do not delete it as over-cautious - and the Factory builds it. A terrain
    # analysis (tools/reachability.py) cannot see this. proven:
    # archon-cache-requirements (docs/proven-requirements.json)
    #
    # Instance 1 is the FAR cache, (144,53); instance 2, (95,74), is near the
    # centre (proven: campaign-instance-cells) and needs nothing beyond the
    # objective-wide Terp.
    #
    # Instance 1 takes an OR group here because the two routes share no item:
    # a Pylon or a Shield gets you there physically. Which one you used is what
    # decides the colour, and that is the SOFT entry below.
    (12, "Collect"): {
        1: [["Cannon", "Mortar"], ["Pylon", "Shield"]],
    },
}


# Per-INSTANCE requirements that logic asserts and physics does not. The
# instance-level twin of OBJECTIVE_SOFT, for the same reason that table exists:
# the generator must not assume a hard-mode run, while the map should still show
# the check reachable-but-unpromised rather than red.
OBJECTIVE_INSTANCE_SOFT = {
    (17, "Nullify"): {
        # Miner, on the twelve targets away from the top-left pair.
        #
        # DELIBERATELY SOFT, a judgement call: one worksheet note wants "miner
        # access to get to the RESO", the fuller description of the groups does
        # not mention a Miner. Hard would paint reachable checks red; dropping it
        # would risk a green check that cannot be reached. Rationale and the open
        # question: docs/design/mission-requirements-worksheet.md, 17. Sequence.
        1: [["Miner"]], 2: [["Miner"]], 3: [["Miner"]], 4: [["Miner"]],
        5: [["Miner"]], 7: [["Miner"]], 8: [["Miner"]], 9: [["Miner"]],
        10: [["Miner"]], 12: [["Miner"]], 13: [["Miner"]], 14: [["Miner"]],
    },
    (17, "Collect"): {
        # The buried right-side cache. "out of logic you could get there with
        # platforms. else you'll need nullifier, and snipers to get close to it
        # as well." So logic wants the nullifier-and-sniper approach; physically
        # a platform route exists, which is why these two are not hard.
        1: [["Nullifier"], ["Sniper"]],
    },

    # Archon's far cache sits OUTSIDE the starting shield, in the rain. The
    # pylon route is the "some trickery" the designer describes - it works, so
    # it is physical, but logic must not assume a hard-mode run. Holding weapon
    # + terp + pylon leaves it reachable-but-unpromised (yellow); shield and
    # factory, the required path, turns it green.
    (12, "Collect"): {
        1: [["Shield"], ["Factory"]],
    },
}


# Objectives that need NONE of what completing the mission needs - no weapon, no
# mission-wide extra. Almost all are the cache a player can take with the rift
# lab and a single tower before the creeper reaches it; the worksheet says so
# mission by mission ("You can get the item immediately with rift lab and single
# tower", "spawn in the rift lab near it and place a single tower").
#
# This is what makes a starting weapon unnecessary, and why cannon, mortar and
# sprayer can all stay real checks instead of one being handed over up front.
#
# Archon is here for a different reason: its caches are buried rather than close,
# and its NEAR-CENTRE one "you can get with just a terp". The waiver is
# objective-wide, so its far cache re-states the weapon for itself in
# OBJECTIVE_INSTANCE_EXTRA - it needs a weapon on either route.
#
# Deliberately NOT here, because the worksheet says the opposite: More and More
# ("No easy way to get the item at the start of this one. it starts under
# creep"), Tower of Darkness ("No easy way to get item. need to fight back creep
# to do it"), The Compound, Sequence, Wallis and Founders.
WAIVES_MISSION_REQUIREMENTS = {
    (2, "Collect"), (3, "Collect"), (4, "Collect"), (5, "Collect"),
    (7, "Collect"), (10, "Collect"), (11, "Collect"), (12, "Collect"),
    (13, "Collect"), (14, "Collect"),
}

# Waived for ONE INSTANCE rather than for the whole objective type.
#
# Farsite needs this and is the only mission that does. The worksheet splits its
# two caches: "first item can get with just tower, 2nd item needs weapon to get
# over creep." A per-TYPE waiver would waive the weapon for both, so the rule is
# keyed (mission, kind, instance), and an instance is a SPECIFIC structure
# (numbering: the comment on OBJECTIVE_INSTANCE_EXTRA).
#
# Farsite's cache cells (66,51) and (150,63) sort to instances 1 and 2 (proven:
# campaign-instance-cells, docs/proven-requirements.json). The free one is
# instance 1: "The one nearest to the rift lab is the only free one ... you
# need a weapon to get to the 2nd item (right side)", and (150,63) is the
# right-hand one.
WAIVES_INSTANCE = {
    (1, "Collect", 1),
}


# Anti-air, for the casual logic tier. The worksheet never makes these a WIN
# requirement - "technically you don't need snipers", "possible without missles" -
# but it flags them on nearly every mission from the first spores onward:
# "medium difficulty without snipers" (War and Peace), "without i think it's hard
# mode" (Sequence), "really nice to have snipers" (Founders).
#
# Making that real logic rather than a note is the whole point. Logic is what
# decides sphere order, so requiring anti-air from mission 6 makes Archipelago
# place one before those missions are reachable, instead of a seed legally
# leaving the Sniper in the finale.
DEFENSIVE = ["Sniper", "Missile Launcher"]

# We Were Never Alone is the first mission with spores; skimmers arrive at 14 and
# air sacs at 19, so the pressure only grows from there.
#
# NOT A HEDGE: the designer stated a mission is beatable without them (proven:
# tower-of-darkness-beatable-without-snipers, docs/proven-requirements.json),
# unlike Archon's hedged MISSION_EXTRA entries, which were promoted on purpose.
# It belongs in the casual tier and nowhere else. Do not promote it.
CASUAL_DEFENSE_FROM = 6

# THE LOGIC TIERS, in the order they assume more. The value is the option's,
# and it is what every `casual` parameter in this module carries: 0 adds
# nothing, 1 adds one anti-air unit from CASUAL_DEFENSE_FROM, 2 (easy) adds the
# same one anti-air unit there and then BOTH anti-air units and BOTH weapons
# from EASY_FULL_FROM. The parameter keeps the name `casual`: read it as "how
# much more than standard". It is truthy for both tiers above standard, which
# is what every caller that only branches on it wants.
LOGIC_STANDARD, LOGIC_CASUAL, LOGIC_EASY = 0, 1, 2
LOGIC_TIERS = (LOGIC_STANDARD, LOGIC_CASUAL, LOGIC_EASY)

# What easy adds from EASY_FULL_FROM, each item on its own - all four held, not
# any one. With a weapon already required (OFFENSE), this is the point at which
# logic expects your whole early arsenal.
EASY_DEFENSE = ["Sniper", "Missile Launcher", "Cannon", "Mortar"]

# The Experiment, by story number: where the designer said the campaign
# "starts to get harder". The worksheet's note on mission 10 (War and Peace)
# also says "the map difficulty starts to ramp here"; mission 13 is the chosen
# boundary. Its note names a difficulty spike and both pairs:
#
#   "This is a tougher map, as there's a lot of starting creep ... Sniper and
#    Missle (factory) nice to have to make easier. might be able to do with
#    only moarter, but cannon will make this easier ... This is one of the
#    first levels where you really need to turtle for a minute to build up,
#    another small spike in map difficulty."
#
# Before it, easy asks what casual asks.
EASY_FULL_FROM = 13


def is_casual(world) -> int:
    """The seed's logic tier - LOGIC_STANDARD, LOGIC_CASUAL or LOGIC_EASY;
    truthy above standard (see LOGIC_TIERS)."""
    return world.options.logic_difficulty.value


# ------------------------------------------------------------------- SPAN
#
# EVERYTHING BELOW IS DERIVED, NOT PLAYED. The Farsite tables above each trace
# to a line in the worksheet where someone finished the mission and said what
# they needed. These trace to a measurement, and the reading rule at the top of
# this file - "where the worksheet hedges, require rather than not" - applies to
# all of it, because all of it is a hedge.
#
# Three requirements, and nothing else:
#
#   Nullifier      already type-wide for Nullify and Reclaim CHECKS, so every
#                  SPAN map gets it there without an entry here; none is added.
#                  A SPAN Mission Complete asks for it only as one way to
#                  finish an objective (mission_complete_requirements).
#   Factory        for Totems, on the 23 maps whose totem ware has no Pod on the
#                  map to supply it, by a per-map ware lookup.
#   a mover        on the three maps whose objectives do not all share one
#                  tower-connected component. MISSION-wide rather than per
#                  objective: turning "these two objectives are in different
#                  components" into "this objective needs the mover" needs the
#                  landing site, and there is no rift lab on the map at load to
#                  read one from.
#
# What is NOT here, and why each absence is deliberate:
#
#   no per-instance rules  - the campaign has them (Archon's two caches differ),
#                            and no detector built can find the equivalent here
#   no Sniper, no Shield   - hazards are invisible to every detector built; The
#                            Compound and Archon are the campaign's proof that
#                            the class exists
#   no Miner               - no detector measures economy; every campaign Miner
#                            rule came from playing the map
#
# The honest summary is that a SPAN map is modelled as "a weapon, a nullifier,
# and a factory", which is a floor rather than the truth. That is why the option
# is off by default and why the worksheet exists.
for _n, _needs in SPAN_TOTEMS_NEED_FACTORY.items():
    if _needs:
        OBJECTIVE_OWN[(_n, "Totems")] = [list(GREENAR_CHAIN)]

for _n in SPAN_NEEDS_MOVER:
    MISSION_EXTRA[_n] = [["Pylon", "Porter", "Platform"]]


def _casual_defense(mission: int, casual: int) -> list:
    if not casual or mission < CASUAL_DEFENSE_FROM:
        return []
    if casual >= LOGIC_EASY and mission >= EASY_FULL_FROM:
        return [[item] for item in EASY_DEFENSE]
    return [list(DEFENSIVE)]


def _simplify(groups: list) -> list:
    """Drop OR-groups that a REQUIRED single item already satisfies.

    Ever After requires both weapons, so its rules came out as
    "(Cannon or Mortar) + Miner + Cannon + Mortar" - correct, since holding
    Cannon satisfies the or-group, but three ways of saying the same thing. Any
    group containing an item that is required on its own is redundant by
    definition, so removing it cannot change what the rule accepts.

    Kept separate from _expand because it is presentation and size, not meaning:
    every entry travels to the client in slot_data and gets read by a human
    reviewing the logic.
    """
    singles = {g[0] for g in groups if len(g) == 1}
    out = []
    for g in groups:
        if len(g) > 1 and any(item in singles for item in g):
            continue
        if g not in out:
            out.append(g)
    return out


def _expand(groups: list) -> list:
    """Add the prerequisites of any required building.

    A rule asking for a Platform is really asking for a Platform AND the greenar
    chain that builds one - platforms and beacons run on liftic, so neither can
    be built before the refinery and factory exist (one item, see
    GREENAR_CHAIN).

    THE HARD CASE IS A MIXED GROUP. "Porter or Platform" must not demand the
    chain from a Porter holder, but must from someone holding only a Platform.
    The answer is a clause, not a choice. For prerequisite P needed by subset S of
    group G, "G, and P if you are relying on S" is exactly:

        G  AND  ((G - S) OR P)

    which is still the AND-of-ORs shape the rest of the logic speaks:

        Pylon or Porter or Platform          <- the original group
        Pylon or Porter or Factory           <- pay for the platform, or route around it

    Hold a Pylon and both clauses pass with no factory. Hold only a Platform and
    the second clause stops you until the Factory arrives. Hold both and it is
    satisfied. When S is the whole group the left side is empty, so the clause
    is just [P].
    """
    out = [list(g) for g in groups]
    for group in groups:
        # Every prerequisite anything in this group needs, in a stable order.
        needed: list = []
        for name in group:
            for req in PREREQUISITES.get(name, ()):  # type: ignore[arg-type]
                if req not in needed:
                    needed.append(req)
        for req in needed:
            # The options that do NOT need it are the ways to route around it.
            alternatives = [n for n in group
                            if req not in PREREQUISITES.get(n, ())]
            clause = alternatives + [req]
            # An option that IS the prerequisite makes the clause vacuous.
            if req in group:
                continue
            if clause not in out:
                out.append(clause)
    return _simplify(out)


def mission_requirements(mission: int, casual: bool = False,
                         physical: bool = False) -> list:
    """What COMPLETING this mission needs, before its objectives are considered.

    Not "what every location on the mission needs" - a waived cache needs none
    of it.

    `physical` drops everything logic asserts but physics does not - the
    MISSION_SOFT entries and the casual and easy tiers - leaving only what a
    player genuinely cannot proceed without. That is the set the tracker needs
    in order to tell red (unreachable) from yellow (reachable, out of logic).
    """
    groups = [list(OFFENSE)]
    groups += [list(g) for g in MISSION_EXTRA.get(mission, [])]
    if not physical:
        groups += [list(g) for g in MISSION_SOFT.get(mission, [])]
        groups += _casual_defense(mission, casual)
    return _expand(groups)


def requirements_for_kind(mission: int, kind: str, casual: bool = False,
                          physical: bool = False) -> list:
    """The requirement every check of one objective type on one mission shares.

    Instances can differ on top of it: OBJECTIVE_INSTANCE_EXTRA and _SOFT add to
    one instance, and WAIVES_INSTANCE drops the mission's requirements for one.
    location_requirements applies those, so this is the complete answer only for
    an instance none of them name."""
    groups = []

    # Type-wide: nullifying anything needs the Nullifier, on every mission,
    # whether or not that mission REQUIRES its nullify objective.
    #
    # Deliberately no type-wide rule for Totems: missions 2, 3 and 4 power theirs
    # from loose liftic and genuinely need nothing.
    if kind == "Nullify":
        groups.append(["Nullifier"])

    # Type-wide, for the same reason: Reclaim is "clear the map", which cannot
    # be finished while anything is still producing creeper - so it inherits the
    # Nullifier whether or not that mission's own notes mention one.
    #
    #   "that's typically the last thing you do in a level as you need to lock
    #    down all the enemies, it's possible, but typically need a lot of
    #    firepower."
    #
    # proven: hints-reclaim-needs-nullifier (docs/proven-requirements.json).
    # Firepower beyond that is deliberately NOT modelled: there is no item for
    # "more cannons", and anti-air stays in the casual tier (designer's call)
    # rather than becoming a hard requirement here. We Were Never Alone keeps
    # its own hedged entry in OBJECTIVE_OWN; it dedupes.
    if kind == "Reclaim":
        groups.append(["Nullifier"])

    for group in OBJECTIVE_OWN.get((mission, kind), []):
        if list(group) not in groups:
            groups.append(list(group))
    if not physical:
        for group in OBJECTIVE_SOFT.get((mission, kind), []):
            if list(group) not in groups:
                groups.append(list(group))
    if (mission, kind) not in WAIVES_MISSION_REQUIREMENTS:
        for group in mission_requirements(mission, casual, physical):
            if group not in groups:
                groups.append(group)
    return _expand(groups)


def _objective_requirements(mission: int, kind: str, casual: bool = False,
                            physical: bool = False) -> list:
    """Every requirement group of every check of one objective on one mission:
    doing the whole objective means doing each of its checks."""
    groups = []
    for name in LOCATIONS_PER_MISSION[mission]:
        if location_kind(name) != kind:
            continue
        for group in location_requirements(name, mission, casual, physical):
            if group not in groups:
                groups.append(group)
    return groups


def _any_one(alternatives: list) -> list:
    """The requirement "at least one of these alternatives holds", as groups.

    Each alternative is itself a list of groups. The disjunction is distributed:
    one group per way of picking a group from every alternative, holding the
    items of all the picks. A group that contains another adds nothing and is
    dropped. An empty alternative is always satisfied, and so is the whole.
    """
    if not alternatives or any(not alt for alt in alternatives):
        return []
    picks = [[]]
    for alt in alternatives:
        picks = [pick + [i for i in group if i not in pick]
                 for pick in picks for group in alt]
    out = []
    for pick in sorted(picks, key=len):
        if not any(set(kept) <= set(pick) for kept in out):
            out.append(pick)
    return out


def mission_complete_requirements(mission: int, casual: bool = False,
                                  physical: bool = False) -> list:
    """Completing a mission means completing every REQUIRED objective on it.

    So this is the mission's own requirements plus every group of every check
    of each required objective - per-instance rules and the type-wide Nullifier
    included. A waived cache waives the weapon for ITS check only - the mission
    still cannot be finished without one, which is why mission_requirements
    seeds the list.

    A SPAN map is won by completing any ONE of its objectives in full
    (locations.SPAN_WIN_OBJECTIVES), so it also needs whatever one of them
    needs beyond the groups above: usually "Factory or Nullifier", and nothing
    where some objective needs nothing more.
    """
    groups = [list(g) for g in mission_requirements(mission, casual, physical)]
    for slot in ALL_REQUIRED_OBJECTIVES[mission]:
        kind = OBJECTIVE_TYPES[slot]
        for group in _objective_requirements(mission, kind, casual, physical):
            if group not in groups:
                groups.append(group)
    if mission in SPAN_WIN_OBJECTIVES:
        # Only what each objective adds: the groups already above hold for
        # every alternative, so they factor out of the disjunction.
        extra = [[g for g in _objective_requirements(mission, OBJECTIVE_TYPES[slot],
                                                     casual, physical)
                  if g not in groups]
                 for slot in SPAN_WIN_OBJECTIVES[mission]]
        for group in _expand(_any_one(extra)):
            if group not in groups:
                groups.append(group)
        groups = _simplify(groups)
    return groups


def _instance_index(name: str) -> int | None:
    """The trailing instance number of a per-instance location name, or None."""
    tail = name.rsplit(" ", 1)[-1]
    return int(tail) if tail.isdigit() else None


def location_requirements(name: str, mission: int, casual: bool = False,
                          physical: bool = False) -> list:
    """The COMPLETE requirement for one location, by name.

    Instances of an objective type usually share their type's rule. Where they
    do not, the difference is keyed to the INSTANCE - a specific structure,
    identified by its map cell, not "the Nth one you did":

      OBJECTIVE_INSTANCE_EXTRA  extra requirements for one instance
      OBJECTIVE_INSTANCE_SOFT   the same, but logic-only (yellow, not red)
      WAIVES_INSTANCE           drops the MISSION's requirements for one
                                instance - Farsite's free cache
    """
    if name == mission_complete_location_name(mission):
        return mission_complete_requirements(mission, casual, physical)
    kind = location_kind(name)
    if not kind:
        return []
    index = _instance_index(name)
    hard = OBJECTIVE_INSTANCE_EXTRA.get((mission, kind))
    soft = OBJECTIVE_INSTANCE_SOFT.get((mission, kind))
    if index is not None and (hard is not None or soft is not None):
        groups = [list(g) for g in requirements_for_kind(mission, kind, casual,
                                                         physical)]
        for group in (hard or {}).get(index, []):
            if list(group) not in groups:
                groups.append(list(group))
        if not physical:
            for group in (soft or {}).get(index, []):
                if list(group) not in groups:
                    groups.append(list(group))
        return _expand(groups)
    if index is not None and (mission, kind, index) in WAIVES_INSTANCE:
        # The instance's own requirements, without the mission's. Only Collect
        # instances are waived, so only OBJECTIVE_OWN applies (the Nullify
        # line covers the general case).
        groups = []
        if kind == "Nullify":
            groups.append(["Nullifier"])
        for group in OBJECTIVE_OWN.get((mission, kind), []):
            if list(group) not in groups:
                groups.append(list(group))
        return _expand(groups)
    return requirements_for_kind(mission, kind, casual, physical)


def requirement_groups(casual: bool = False, physical: bool = False,
                       missions_in_seed=None) -> dict:
    """Both requirement tables. Only "location_requirements" is exported to
    slot_data (fill_slot_data); "mission_requirements" stays in generation,
    where logic_item_names reads it. See the module docstring for the
    contract: location entries are complete and must not be combined.

    `missions_in_seed` defaults to ALL 46 rather than to a seed's 20, because the
    one caller that must not be narrowed is logic_item_names(): classification is
    computed per item NAME and shared by every seed, so an item that gates only a
    SPAN map still has to read as progression even in a seed with SPAN off.
    Callers building slot data pass the roster and get only that seed.
    """
    if missions_in_seed is None:
        missions_in_seed = ALL_MISSION_NUMBERS
    missions = {mission_specifier(n): mission_requirements(n, casual, physical)
                for n in missions_in_seed}
    locations = {}
    for n in missions_in_seed:
        for name in LOCATIONS_PER_MISSION[n]:
            reqs = location_requirements(name, n, casual, physical)
            if reqs:
                locations[name] = reqs
    return {"mission_requirements": missions, "location_requirements": locations}


_LOGIC_ITEMS: set | None = None


def logic_item_names() -> set:
    """Every item name that appears in any access rule.

    Archipelago's rule is that an item referenced in logic MUST be classified
    progression. The converse matters too: marking an item progression when it
    gates nothing puts it in the pool the fill prioritises and that progression
    balancing pulls into early spheres, which distorts the sphere structure with
    items no one is waiting on.

    Deriving the set from the rules means classification cannot drift from
    logic - add a rule mentioning Sprayer and it becomes progression by itself.
    """
    global _LOGIC_ITEMS
    if _LOGIC_ITEMS is None:
        names = set()
        # EVERY tier. An item that gates only under casual or easy logic must
        # still be classified progression: classification is computed per item
        # NAME, not per seed, so such a seed could otherwise place it behind
        # itself.
        for casual in LOGIC_TIERS:
            groups = requirement_groups(casual)
            for table in (groups["mission_requirements"], groups["location_requirements"]):
                for entry in table.values():
                    for group in entry:
                        names.update(group)
        _LOGIC_ITEMS = names
    return _LOGIC_ITEMS


def _satisfies(state, player: int, groups: list) -> bool:
    return all(state.has_any(tuple(group), player) for group in groups)


def missions_for_finale(world) -> int:
    return world.options.missions_for_finale.value


# Founders checks that FinaleLock blocks along with the win. While fewer than
# missions_for_finale missions are beaten, FinaleLock hides the neutron reactor
# from nullifiers, so neither the reactor's own Nullify check nor End the
# Beginning, which needs the reactor nullified, can be sent. Logic gives them
# the Victory event's Beaten count, so the fill cannot put an item that count
# depends on behind them. The reactor is instance 11: proven:
# founders-reactor-is-nullify-11 (docs/proven-requirements.json)
FINALE_LOCKED_LOCATIONS = (
    single_location_name(FINAL_MISSION, "Custom"),
    instance_location_name(FINAL_MISSION, "Nullify", 11),
)


def set_all_rules(world) -> None:
    player = world.player
    groups = requirement_groups(is_casual(world),
                                missions_in_seed=world.mission_roster)
    tracked = universal_tracker.passthrough(world) is not None

    def satisfies(needs):
        return lambda state: _satisfies(state, player, needs)

    def set_check_rule(name, logic_needs, physical_needs):
        rule = satisfies(logic_needs)
        if tracked:
            rule = universal_tracker.or_glitched(world, rule, satisfies(physical_needs))
        set_rule(world.get_location(name), rule)

    for n in world.mission_roster:
        for name in LOCATIONS_PER_MISSION[n]:
            loc_groups = groups["location_requirements"].get(name, [])
            if loc_groups:
                set_check_rule(name, loc_groups,
                               location_requirements(name, n, physical=True))
        # The completion event needs exactly what completing the mission needs.
        # It has no glitched alternative, so out-of-logic reach never adds to
        # the count the finale waits for.
        if n != FINAL_MISSION:
            done = mission_complete_requirements(n, is_casual(world))
            set_rule(world.get_location(beaten_event_name(n)), satisfies(done))

    # The Victory event sits in the final mission's region and needs everything
    # finishing that mission needs.
    set_check_rule(VICTORY_EVENT,
                   mission_complete_requirements(FINAL_MISSION, is_casual(world)),
                   mission_complete_requirements(FINAL_MISSION, physical=True))

    needed = missions_for_finale(world)
    if needed > 0:
        if universal_tracker.counts_reported(world):
            def finale_open(state):
                return len(world.ut_beaten) >= needed
        else:
            def finale_open(state):
                return state.has(BEATEN_ITEM, player, needed)
        for name in (VICTORY_EVENT, *FINALE_LOCKED_LOCATIONS):
            add_rule(world.get_location(name), finale_open)

    world.multiworld.completion_condition[player] = lambda state: state.has(VICTORY_ITEM, player)
