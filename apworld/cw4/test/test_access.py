from BaseClasses import CollectionState

from ..locations import BEATEN_ITEM, VICTORY_EVENT
from .bases import CW4TestBase


class TestAccess(CW4TestBase):
    def test_something_is_reachable_with_nothing(self) -> None:
        # No starting weapon is granted, so the opening rests entirely on caches
        # that can be taken with the rift lab and one tower. If this breaks, the
        # generator has nowhere to place a first item and generation fails.
        reachable = [
            loc.name for loc in self.multiworld.get_locations(self.player)
            if loc.address is not None and self.can_reach_location(loc.name)
        ]
        self.assertTrue(reachable, "nothing is reachable with an empty inventory")
        # Whatever the starters are, the free thing is always a cache.
        self.assertTrue(any(" - Cache " in n for n in reachable))

    def test_starters_are_drawn_from_the_eligible_set(self) -> None:
        from ..roster import STARTER_ELIGIBLE
        for n in self.world.starter_missions:
            self.assertIn(n, STARTER_ELIGIBLE)

    def test_starter_eligibility_matches_the_logic(self) -> None:
        # A mission may only start unlocked if its cache is genuinely free -
        # waives the mission's requirements AND has none of its own. Archon
        # waives the weapon but still needs a Terp, so it must not qualify.
        from ..roster import STARTER_ELIGIBLE
        from ..rules import OBJECTIVE_OWN, WAIVES_INSTANCE, WAIVES_MISSION_REQUIREMENTS
        eligible = {
            m for (m, kind) in WAIVES_MISSION_REQUIREMENTS
            if kind == "Collect" and not OBJECTIVE_OWN.get((m, "Collect"))
        }
        # A per-INSTANCE waiver qualifies too: it is enough that ONE cache on the
        # mission is free, which is exactly Farsite's case.
        eligible |= {
            m for (m, kind, _i) in WAIVES_INSTANCE
            if kind == "Collect" and not OBJECTIVE_OWN.get((m, "Collect"))
        }
        self.assertEqual(set(STARTER_ELIGIBLE), eligible)

    def test_farsites_two_caches_have_different_rules(self) -> None:
        # The reason WAIVES_INSTANCE exists. The worksheet: "first item can get
        # with just tower, 2nd item needs weapon to get over creep." If these ever
        # come out equal, the split has been lost and Farsite either lies about
        # its second cache or cannot open a seed.
        from ..rules import location_requirements
        first = location_requirements("Farsite - Cache 1", 1)
        second = location_requirements("Farsite - Cache 2", 1)
        self.assertEqual([], first, "Farsite's first cache must need nothing")
        self.assertIn(["Cannon", "Mortar"], second, "the second cache needs a weapon")

    def test_farsite_can_open_a_seed(self) -> None:
        from ..roster import STARTER_ELIGIBLE
        self.assertIn(1, STARTER_ELIGIBLE)

    def test_no_weapon_is_granted(self) -> None:
        precollected = [i.name for i in self.multiworld.precollected_items[self.player]]
        self.assertNotIn("Cannon", precollected)
        self.assertNotIn("Mortar", precollected)
        pool = [i.name for i in self.multiworld.itempool]
        for weapon in ("Cannon", "Mortar", "Sprayer"):
            self.assertIn(weapon, pool)

    def test_starter_missions_need_no_unlock(self) -> None:
        from ..items import MISSION_TITLES
        pool = [i.name for i in self.multiworld.itempool]
        starters = set(self.world.starter_missions)
        for n in range(1, 21):
            name = f"Mission Unlock: {MISSION_TITLES[n]}"
            if n in starters:
                self.assertNotIn(name, pool, f"{name} should not be in the pool")
            else:
                self.assertIn(name, pool, f"{name} should be in the pool")

    def test_every_unlock_has_an_id_even_when_it_starts_unlocked(self) -> None:
        # Item ids must not shift with the starter set, or a player changing the
        # option would break the client's name-to-id mapping.
        from ..items import ITEM_NAME_TO_ID, MISSION_TITLES
        for n in range(1, 21):
            self.assertIn(f"Mission Unlock: {MISSION_TITLES[n]}", ITEM_NAME_TO_ID)

    def test_missions_need_their_unlock(self) -> None:
        # Pick a mission this seed did NOT start with - starters are random, so
        # naming one would fail whenever it happened to be a starter.
        from ..items import MISSION_TITLES
        from ..roster import STARTER_ELIGIBLE
        n = next(m for m in STARTER_ELIGIBLE if m not in self.world.starter_missions)
        title = MISSION_TITLES[n]
        self.assertAccessDependency(
            [f"{title} - Cache 1", f"{title} - Mission Complete"],
            [[f"Mission Unlock: {title}"]],
            only_check_listed=True,
        )

    def test_free_caches_need_no_weapon(self) -> None:
        # "You can get the item immediately with rift lab and single tower."
        self.collect_all_but(["Cannon", "Mortar"])
        for name in (
            "Home - Cache 1",
            "Not My Mars - Cache 1",
            "War and Peace - Cache 1",
            "The Experiment - Cache 1",
        ):
            with self.subTest(location=name):
                self.assertTrue(self.can_reach_location(name))

    def test_caches_the_worksheet_calls_hard_do_need_a_weapon(self) -> None:
        # "No easy way to get the item at the start of this one. it starts under
        # creep" (More and More); "need to fight back creep to do it" (Tower of
        # Darkness).
        self.collect_all_but(["Cannon", "Mortar"])
        self.assertFalse(self.can_reach_location("More and More - Cache 1"))
        self.assertFalse(self.can_reach_location("Tower of Darkness - Cache 1"))

    def test_completing_a_mission_still_needs_a_weapon(self) -> None:
        # A free cache waives the weapon for its own check only.
        self.collect_all_but(["Cannon", "Mortar"])
        self.assertTrue(self.can_reach_location("Home - Cache 1"))
        self.assertFalse(self.can_reach_location("Home - Mission Complete"))

    # Archon's two caches differ. Instance 2 (near centre) needs only a Terp;
    # instance 1 (far, in the rain) needs a weapon, plus Shield and Factory in
    # logic, or a Pylon or Shield physically. No Pylon is needed for reach
    # (proven: archon-single-land-component). Which cell is which instance, and
    # the spec: rules.OBJECTIVE_INSTANCE_EXTRA[(12, "Collect")]; proven:
    # archon-cache-requirements (docs/proven-requirements.json).

    def test_archon_near_cache_needs_only_a_terp(self) -> None:
        self.collect_all_but(["Cannon", "Mortar", "Pylon", "Shield", "Factory"])
        self.assertTrue(
            self.can_reach_location("Archon - Cache 2"),
            "the near-centre cache should need nothing but a Terp")

    def test_archon_far_cache_needs_a_weapon(self) -> None:
        self.collect_all_but(["Cannon", "Mortar"])
        self.assertFalse(
            self.can_reach_location("Archon - Cache 1"),
            "the far cache needs a weapon on either route")

    def test_archon_far_cache_routes_differ_by_layer(self) -> None:
        # The green route is shield-and-factory; the pylon route is physical
        # only, which is what paints it yellow. BOTH halves are asserted: a rule
        # that demanded neither would sail through a test that only checked the
        # logic layer.
        from ..rules import requirement_groups
        logic = requirement_groups(False)["location_requirements"]["Archon - Cache 1"]
        physical = requirement_groups(False, physical=True)[
            "location_requirements"]["Archon - Cache 1"]
        self.assertIn(["Shield"], logic)
        self.assertIn(["Factory"], logic)
        # Physically either a Pylon or a Shield gets you there...
        self.assertIn(["Pylon", "Shield"], physical)
        # ...and the Factory is a logic assumption, not a physical need.
        self.assertNotIn(["Factory"], physical)

    def test_early_totems_run_on_loose_liftic(self) -> None:
        # Missions 2, 3 and 4 power totems from liftic caches on the ground.
        self.collect_all_but(["Greenar Refinery", "Factory"])
        self.assertTrue(self.can_reach_location("Home - Totem 1"))
        self.assertTrue(self.can_reach_location("Not My Mars - Totem 1"))
        self.assertTrue(self.can_reach_location("Ruins Repurposed - Totem 1"))
        self.assertFalse(self.can_reach_location("We Know Nothing - Totem 1"))
        self.assertFalse(self.can_reach_location("Serious - Totem 1"))

    def test_nullify_objectives_need_nullifier(self) -> None:
        self.assertAccessDependency(
            ["Home - Nullify 1", "Ever After - Nullify 1"],
            [["Nullifier"]],
            only_check_listed=True,
        )

    def test_buried_caches_need_the_terp(self) -> None:
        self.assertAccessDependency(
            ["The Compound - Cache 1", "Sequence - Cache 1", "Wallis - Cache 1"],
            [["Terp"]],
            only_check_listed=True,
        )

    def test_compound_needs_a_sniper(self) -> None:
        self.collect_all_but("Sniper")
        self.assertFalse(self.can_reach_location("The Compound - Cache 1"))
        self.assertFalse(self.can_reach_location("The Compound - Mission Complete"))

    def test_founders_cache_needs_terp_and_beacon_but_not_a_platform(self) -> None:
        # The crossing is Platform OR Terp and this objective already needs a
        # Terp to dig the item up, so no Platform is required
        # (rules.OBJECTIVE_OWN[(19, "Collect")]).
        self.assertAccessDependency(
            ["Founders - Cache 1"],
            [["Terp", "Chronat"]],               # held together
            only_check_listed=True,
        )
        # assertAccessDependency proves only that the cache is closed without
        # the listed items and open with them; this half proves the Platform is
        # not needed.
        self.collect_all_but(["Platform"])
        self.assertTrue(
            self.can_reach_location("Founders - Cache 1"),
            "the cache must not want a Platform - its own Terp does the "
            "crossing",
        )

    def test_ever_after_is_an_ordinary_mission(self) -> None:
        # Founders is the finale (its completion is the Victory event), so Ever
        # After has a Mission Complete check and Founders does not.
        names = [loc.name for loc in self.multiworld.get_locations(self.player)]
        self.assertIn("Ever After - Mission Complete", names)
        self.assertNotIn("Founders - Mission Complete", names)
        self.assertIn("Founders - Victory", names)

    def test_prerequisites_are_expanded(self) -> None:
        # A Chronat needs the greenar chain to build (rules.PREREQUISITES), so
        # Founders' Collect, which asks for one, asks for the Factory too - one
        # item, since the Factory also unlocks the refinery.
        from ..rules import requirements_for_kind
        groups = requirements_for_kind(19, "Collect")  # Founders
        self.assertIn(["Factory"], groups)
        # The retired name must never reappear in a rule - it is no longer
        # generated, so requiring it would be unsatisfiable.
        self.assertNotIn(["Greenar Refinery"], groups)

    def test_the_retired_refinery_gates_nothing_but_keeps_its_id(self) -> None:
        # Retiring an item is only safe if its NAME survives: ids are positional
        # and the client's table has to match across every yaml, so a removed
        # name would renumber everything after it and break existing seeds.
        from ..items import ITEM_NAME_TO_ID, RETIRED_ITEMS, UNIT_ITEMS
        from ..rules import logic_item_names, requirement_groups
        self.assertIn("Greenar Refinery", RETIRED_ITEMS)
        self.assertIn("Greenar Refinery", ITEM_NAME_TO_ID)
        self.assertIn("Greenar Refinery", UNIT_ITEMS)
        # Its id sits where it always did, immediately after Factory's.
        self.assertEqual(ITEM_NAME_TO_ID["Factory"] + 1,
                         ITEM_NAME_TO_ID["Greenar Refinery"])
        # And nothing requires it any more.
        self.assertNotIn("Greenar Refinery", logic_item_names())
        for casual in (False, True):
            groups = requirement_groups(casual)
            for table in (groups["mission_requirements"],
                          groups["location_requirements"]):
                for entry in table.values():
                    for group in entry:
                        self.assertNotIn("Greenar Refinery", group)

    def test_a_retired_item_is_never_placed(self) -> None:
        # The positive half: the pool must not contain it, or a player would
        # receive an item that unlocks a building they already have.
        from ..items import RETIRED_ITEMS
        names = [i.name for i in self.multiworld.itempool]
        for retired in RETIRED_ITEMS:
            self.assertNotIn(retired, names)

    def test_alternatives_do_not_inherit_prerequisites(self) -> None:
        # The group survives as "Porter or Platform", and the retired Greenar
        # Refinery name never appears. (The Factory arrives only as the clause
        # ["Porter", "Factory"] - see test_platforms_and_beacons_run_on_liftic.)
        from ..rules import requirements_for_kind
        groups = requirements_for_kind(11, "Nullify")  # Shattered
        self.assertIn(["Porter", "Platform"], groups)
        self.assertNotIn(["Greenar Refinery"], groups)

    def test_not_my_mars_colours_match_the_spec(self) -> None:
        """The designer's table, asserted row by row.

        weapon only                   RED     no Miner, no power on the far island
        weapon + Miner                YELLOW  crossable by hovering the rift lab
        weapon + Miner + Platform     YELLOW  a platform crosses it, but it is work
        weapon + Miner + Pylon        GREEN
        weapon + Miner + Porter       GREEN

        Every row matters: a soft Miner turns row 1 yellow, Platform in the
        logic group turns row 3 green, and hard movers turn rows 2 and 3 red.
        """
        from ..rules import location_requirements

        def colour(held):
            strict = location_requirements("Not My Mars - Totem 1", 3, physical=True)
            logical = location_requirements("Not My Mars - Totem 1", 3)
            ok = lambda groups: all(any(i in held for i in g) for g in groups)
            if not ok(strict):
                return "RED"
            return "GREEN" if ok(logical) else "YELLOW"

        self.assertEqual("RED", colour({"Cannon"}))
        self.assertEqual("YELLOW", colour({"Cannon", "Miner"}))
        self.assertEqual("YELLOW", colour({"Cannon", "Miner", "Platform", "Factory"}))
        self.assertEqual("GREEN", colour({"Cannon", "Miner", "Pylon"}))
        self.assertEqual("GREEN", colour({"Cannon", "Miner", "Porter"}))

    def test_not_my_mars_cache_stays_free(self) -> None:
        # Not My Mars's mission needs a Miner; its cache must not. It waives the
        # mission's requirements for its cache, which is what lets it open a
        # seed - and a starter-eligible mission whose cache silently acquired a
        # Miner requirement would break generation's opening.
        from ..rules import location_requirements
        self.assertEqual([], location_requirements("Not My Mars - Cache 1", 3))
        from ..roster import STARTER_ELIGIBLE
        self.assertIn(3, STARTER_ELIGIBLE)

    def test_shattered_needs_movement_for_the_THIRD_totem_only(self) -> None:
        # "You can get 2 of the 3 totems with a refinery (greenar crystal), and
        # factory. To get to the Enemy (nullify), and the 3rd totem you either
        # need porter, or platform to cross space."
        #
        # The tier is the whole point, so both halves are asserted: a flat
        # mission-wide rule would satisfy the negative assertion below and be
        # wrong about the other two, and a missing rule would satisfy the
        # positives and be wrong about the third.
        self.collect_all_but(["Porter", "Platform"])
        self.assertTrue(self.can_reach_location("Shattered - Totem 1"))
        self.assertTrue(self.can_reach_location("Shattered - Totem 2"))
        self.assertFalse(self.can_reach_location("Shattered - Totem 3"))

    def test_platforms_and_beacons_run_on_liftic(self) -> None:
        # "platforms require liftic, so they need the factory and refinery item
        # before they can be used. flows into logic." Same for beacons.
        #
        # Asserted through the clause rules._expand emits, not by holding a
        # platform and hoping.
        from ..rules import requirements_for_kind
        groups = requirements_for_kind(11, "Nullify")  # Shattered
        self.assertIn(["Porter", "Platform"], groups)
        # Porter needs no liftic, so it routes around the factory; a Platform
        # on its own does not.
        self.assertIn(["Porter", "Factory"], groups)
        self.assertNotIn(["Factory"], groups)

    # ---------------------------------------------------------------- per instance
    #
    # An instance is a specific structure, ordered by map cell ((cellY, cellX)
    # ascending, as InstanceIndex.Assign in the mod). Every index asserted below
    # came from tools/instance-dump.sh (proven: campaign-instance-cells,
    # docs/proven-requirements.json).
    #
    # Each of these asserts BOTH halves: a flat per-objective rule satisfies the
    # negative assertions and a missing rule the positives, so only a test that
    # pins both can tell them apart.

    def test_sequence_nullify_is_keyed_to_specific_targets(self) -> None:
        # Instances 6 and 11 are the two top-left creep emitters, cells (17,76)
        # and (35,124): "you can nullify the 2 creep emitters in the top left
        # side of the map without anything special (need weapon)".
        self.collect_all_but(["Chronat"])
        for easy in (6, 11):
            self.assertTrue(self.can_reach_location(f"Sequence - Nullify {easy}"))
        # The five under the dark tower need the beacon.
        for dark in (5, 7, 8, 9, 10):
            self.assertFalse(self.can_reach_location(f"Sequence - Nullify {dark}"))
        # The bottom-right four never needed it.
        for lit in (1, 2, 3, 4):
            self.assertTrue(self.can_reach_location(f"Sequence - Nullify {lit}"))
        # The top-right three take the beacon OR a mover, and a mover is held.
        for either in (12, 13, 14):
            self.assertTrue(self.can_reach_location(f"Sequence - Nullify {either}"))

    def test_sequence_top_right_targets_accept_a_mover_instead_of_the_beacon(self) -> None:
        # "The top right 3 (blob, 2 emitters) either need to go through the dark
        # tower (beacon) with normal towers, or pylon/porter/platform can get
        # you up there." With neither, the top-right three are unreachable,
        # while the bottom-right four do not care.
        self.collect_all_but(["Chronat", "Pylon", "Porter", "Platform"])
        for either in (12, 13, 14):
            self.assertFalse(self.can_reach_location(f"Sequence - Nullify {either}"))
        for lit in (1, 2, 3, 4):
            self.assertTrue(self.can_reach_location(f"Sequence - Nullify {lit}"))

    def test_sequence_two_caches_are_not_alike(self) -> None:
        # Cell (239,89) sorts to instance 1 - "The 2nd item in the right side is
        # burried below ground (needs terp)". Cell (89,125) sorts to instance 2
        # - "the item on the top left middle" needs only a weapon. An
        # objective-wide Terp would claim both were buried.
        self.collect_all_but(["Terp"])
        self.assertFalse(self.can_reach_location("Sequence - Cache 1"))
        self.assertTrue(self.can_reach_location("Sequence - Cache 2"))

    def test_sequence_buried_cache_is_yellow_without_the_approach(self) -> None:
        # "out of logic you could get there with platforms. else you'll need
        # nullifier, and snipers to get close to it as well." So the nullifier
        # and sniper are what LOGIC assumes, and physics does not - the map must
        # not paint it red for want of them.
        from ..rules import location_requirements
        logical = location_requirements("Sequence - Cache 1", 17)
        physical = location_requirements("Sequence - Cache 1", 17, physical=True)
        self.assertIn(["Nullifier"], logical)
        self.assertIn(["Sniper"], logical)
        self.assertNotIn(["Nullifier"], physical)
        self.assertNotIn(["Sniper"], physical)
        # Terp is physical - the item really is under the ground.
        self.assertIn(["Terp"], physical)

    def test_farsite_free_cache_is_the_one_nearest_the_rift_lab(self) -> None:
        # The waiver belongs to instance 1, the cache nearest the rift lab
        # (derivation on rules.WAIVES_INSTANCE). This is what lets Farsite open
        # a seed, so the positive half matters as much as the negative.
        self.collect_all_but(["Cannon", "Mortar"])
        self.assertTrue(self.can_reach_location("Farsite - Cache 1"))
        self.assertFalse(self.can_reach_location("Farsite - Cache 2"))

    def test_wallis_needs_a_cannon_specifically(self) -> None:
        # OFFENSE's "Cannon or Mortar" is not enough here, so a mortar-only seed
        # must not treat Wallis as openable (proven: wallis-needs-cannon-and-sniper,
        # docs/proven-requirements.json).
        from ..rules import mission_requirements
        self.assertIn(["Cannon"], mission_requirements(18))
        self.assertIn(["Cannon"], mission_requirements(18, physical=True))
        self.collect_all_but(["Cannon"])
        self.assertFalse(self.can_reach_location("Wallis - Nullify 1"))
        self.assertFalse(self.can_reach_location("Wallis - Cache 1"))

    def test_wallis_miner_is_yellow_not_red(self) -> None:
        # "You could put just Snipers and Cannons as out of logic (yellow) as it
        # might be possible." Logic assumes the miner; the map does not call the
        # checks unreachable without one.
        from ..rules import location_requirements
        self.assertIn(["Miner"], location_requirements("Wallis - Nullify 1", 18))
        self.assertNotIn(["Miner"],
                         location_requirements("Wallis - Nullify 1", 18, physical=True))
        # Wallis's totems still need the factory for liftic, in both readings.
        self.assertIn(["Factory"], location_requirements("Wallis - Totem 1", 18))
        self.assertIn(["Factory"],
                      location_requirements("Wallis - Totem 1", 18, physical=True))

    def test_wallis_nullify_is_flat_across_its_nine_targets(self) -> None:
        # Per-structure instances cannot carry an order claim, so all nine share
        # one rule - asserted so no tier can apply to arbitrary structures.
        from ..rules import location_requirements
        first = location_requirements("Wallis - Nullify 1", 18)
        for i in range(2, 10):
            self.assertEqual(first, location_requirements(f"Wallis - Nullify {i}", 18))

    def test_mission_complete_inherits_its_objectives(self) -> None:
        self.collect_all_but("Chronat")
        self.assertFalse(self.can_reach_location("Tower of Darkness - Nullify 1"))
        self.assertFalse(self.can_reach_location("Tower of Darkness - Mission Complete"))

    def test_slot_data_matches_rules(self) -> None:
        data = self.world.fill_slot_data()
        self.assertEqual(data["location_requirements"]["Home - Nullify 1"],
                         [["Nullifier"], ["Cannon", "Mortar"]])
        # A waived cache carries no requirement at all.
        self.assertNotIn("Home - Cache 1", data["location_requirements"])

    def test_slot_data_carries_nothing_the_mod_does_not_read(self) -> None:
        # The mod reads none of these: titles come from its own generated table
        # and a mission's requirements reach the tracker as its locations'
        # requirements. A key nobody reads is a promise nobody keeps.
        data = self.world.fill_slot_data()
        for key in ("mission_requirements", "mission_titles", "span_missions",
                    "ern_per_item"):
            self.assertNotIn(key, data)

    def test_location_count(self) -> None:
        # One check per INSTANCE: 20 caches + 63 totems + 120 nullify targets,
        # plus 11 reclaim and 3 custom objectives, plus 19 rift jumps (the
        # finale's completion is the Victory event, not a location).
        real = [loc for loc in self.multiworld.get_locations(self.player) if loc.address is not None]
        self.assertEqual(len(real), 236)

    def test_every_instance_of_a_type_shares_its_rule(self) -> None:
        # Instances share their type's rule unless rules.OBJECTIVE_INSTANCE_EXTRA,
        # _SOFT or WAIVES_INSTANCE names them. We Know Nothing has no instance
        # entry, so its four totems must match.
        data = self.world.fill_slot_data()
        reqs = data["location_requirements"]
        for i in range(1, 5):
            self.assertEqual(reqs["We Know Nothing - Totem 1"],
                             reqs[f"We Know Nothing - Totem {i}"])

    def test_optional_objectives_are_locations_too(self) -> None:
        # Not My Mars does not REQUIRE nullifying, but its two nullifiable
        # enemies are still checks - clearing a map fully is rewarded.
        names = [loc.name for loc in self.multiworld.get_locations(self.player)]
        self.assertIn("Not My Mars - Nullify 1", names)
        self.assertIn("Not My Mars - Nullify 2", names)
        self.assertNotIn("Not My Mars - Nullify 3", names)

    def test_optional_nullify_still_needs_the_nullifier(self) -> None:
        self.collect_all_but("Nullifier")
        self.assertFalse(self.can_reach_location("Not My Mars - Nullify 1"))
        self.assertTrue(self.can_reach_location("Not My Mars - Cache 1"))

    def test_instance_counts_match_the_survey(self) -> None:
        names = [loc.name for loc in self.multiworld.get_locations(self.player)]
        # War and Peace has 8 totems, the most of any campaign mission.
        self.assertIn("War and Peace - Totem 8", names)
        self.assertNotIn("War and Peace - Totem 9", names)
        # Founders has 17 nullify targets.
        self.assertIn("Founders - Nullify 17", names)
        self.assertNotIn("Founders - Nullify 18", names)

    def test_no_mission_uses_the_hold_objective(self) -> None:
        names = [loc.name for loc in self.multiworld.get_locations(self.player)]
        self.assertFalse([n for n in names if n.endswith(" - Hold")])

    def test_archon_needs_nullifier_and_shield(self) -> None:
        # Both from hedged worksheet notes, both treated as required
        # (rules.MISSION_EXTRA[12]). Asserts only that the totem is unreachable
        # without both and reachable with both; it does not show each is needed
        # on its own.
        for missing in ("Nullifier", "Shield"):
            with self.subTest(missing=missing):
                self.assertAccessDependency(
                    ["Archon - Totem 1"],
                    [["Nullifier", "Shield"]],
                    only_check_listed=True,
                )

    def test_snipers_gate_only_where_stated(self) -> None:
        # Snipers are nice-to-have almost everywhere, and a MISSION-WIDE
        # requirement on exactly two missions, each for a stated reason:
        #
        #   16 The Compound - saw blades "can only be killed with snipers. You
        #      need snipers to get past them. no way to do any objectives
        #      without."
        #   18 Wallis - "You need snipers to actually do this level as a hard
        #      requirement. (regardless of energy/weapons)"
        #
        # Sequence (17) needs them per objective (its nullifies, Reclaim and
        # buried cache, and so its Mission Complete), which this mission-wide
        # check does not cover.
        from ..rules import mission_requirements
        MISSION_WIDE = {16, 18}
        for n in range(1, 21):
            groups = mission_requirements(n)
            has_sniper = any("Sniper" in g for g in groups)
            self.assertEqual(has_sniper, n in MISSION_WIDE,
                             f"story{n} sniper requirement")

    def test_missile_launcher_is_never_required_on_standard(self) -> None:
        # Every mention in the worksheet is a negative: "possible without
        # missles", "no need for missles". It gates nothing on standard logic -
        # under casual it becomes one half of the anti-air requirement.
        from ..rules import requirement_groups
        groups = requirement_groups(casual=False)
        for table in (groups["mission_requirements"], groups["location_requirements"]):
            for entry in table.values():
                for group in entry:
                    self.assertNotIn("Missile Launcher", group)

    def test_miner_appears_only_where_verified(self) -> None:
        # Miner gates only these missions, each traceable to a specific play or
        # map review. Tower of Darkness stays clear: proven:
        # tower-of-darkness-beatable-without-miner (docs/proven-requirements.json);
        # a controlled play outranks a later map review.
        #
        # Where Miner IS in logic, and why:
        #
        #   3  Not My Mars       HARD, mission-wide - islands, towers cannot
        #                        carry the energy
        #   4  Ruins Repurposed  SOFT - same energy problem, one notch easier
        #   8  Serious           one of three OR alternatives past its wall
        #   17 Sequence          HARD on the Reclaim, SOFT on the twelve
        #                        nullifies away from the top-left pair
        #   18 Wallis            SOFT, mission-wide - beaten with Miners,
        #                        yellow without
        #   20 Ever After        HARD, mission-wide - "you need Miners, morters
        #                        and cannons. hard requirement."
        MISSIONS = {3, 4, 8, 17, 18, 20}
        from ..rules import requirement_groups
        from ..locations import LOCATIONS_PER_MISSION
        allowed_locs = set()
        for m in MISSIONS:
            allowed_locs |= set(LOCATIONS_PER_MISSION[m])
        allowed_specs = {f"story{m}" for m in MISSIONS}
        for casual in (False, True):
            groups = requirement_groups(casual)
            for spec, entry in groups["mission_requirements"].items():
                for group in entry:
                    if "Miner" in group:
                        self.assertIn(spec, allowed_specs)
            for name, entry in groups["location_requirements"].items():
                for group in entry:
                    if "Miner" in group:
                        self.assertIn(name, allowed_locs)

    def test_energy_missions_need_a_miner_in_logic(self) -> None:
        # The positive half: asserting Miner is absent elsewhere proves nothing
        # if the rule failed to land at all.
        from ..rules import mission_requirements, location_requirements
        for mission, cache in ((3, "Not My Mars - Cache 1"),
                               (4, "Ruins Repurposed - Cache 1")):
            for casual in (False, True):
                flat = [n for g in mission_requirements(mission, casual) for n in g]
                self.assertIn("Miner", flat)
                # A waived cache stays free, or the mission can no longer open a
                # seed.
                self.assertEqual([], location_requirements(cache, mission, casual))

    def test_miner_is_physical_only_where_it_was_played(self) -> None:
        # The soft layer's whole point: on Ruins Repurposed logic asks for a
        # Miner and PHYSICS DOES NOT, so those checks paint yellow rather than
        # red. If a Miner requirement leaks into the physical layer there, the
        # tracker starts calling a reachable check unreachable.
        #
        # Ever After and Sequence's Reclaim are different. Ever After's Miner is
        # the designer's stated hard requirement; Sequence's Reclaim needs every
        # target, so the Miner that is soft per instance is hard there
        # (rules.OBJECTIVE_OWN[(17, "Reclaim")]). A Miner in either is physical
        # on purpose.
        # Wallis is in PHYSICAL_OK but its Miner is soft (MISSION_SOFT), which
        # test_wallis_miner_is_yellow_not_red pins.
        # Not My Mars's Miner is physical ("weapon only is red"); Ruins
        # Repurposed's stays soft ("doable, but it's hard mode/out of logic").
        PHYSICAL_OK = {3, 17, 18, 20}
        SOFT_ONLY = {4}
        from ..rules import requirement_groups
        from ..locations import LOCATIONS_PER_MISSION
        soft_locs = set()
        for m in SOFT_ONLY:
            soft_locs |= set(LOCATIONS_PER_MISSION[m])
        ok_locs = set()
        for m in PHYSICAL_OK:
            ok_locs |= set(LOCATIONS_PER_MISSION[m])
        # A Miner as one option in an OR-group is an ALTERNATIVE, not a
        # requirement - Serious offers (Cannon or Terp or Miner), and holding a
        # cannon satisfies it. Only a group that is Miner ALONE means the player
        # cannot proceed without one, so that is what this asserts on.
        def required_alone(entry):
            return any(g == ["Miner"] for g in entry)

        for casual in (False, True):
            groups = requirement_groups(casual, physical=True)
            for spec, entry in groups["mission_requirements"].items():
                if required_alone(entry):
                    self.assertNotIn(spec, {f"story{m}" for m in SOFT_ONLY},
                                     f"{spec}: soft Miner leaked into physics")
            for name, entry in groups["location_requirements"].items():
                if required_alone(entry):
                    self.assertNotIn(name, soft_locs,
                                     f"{name}: soft Miner leaked into physics")
                    self.assertIn(name, ok_locs,
                                  f"{name}: unexpected physical Miner")

    def test_reclaim_always_needs_a_nullifier(self) -> None:
        # Reclaim is "clear the map", and nothing clears while a source is still
        # producing - see rules.requirements_for_kind; proven:
        # hints-reclaim-needs-nullifier (docs/proven-requirements.json).
        #
        # Required in BOTH layers: this is physics, not a logic preference, so a
        # Reclaim check with no Nullifier is red rather than yellow.
        from ..rules import location_requirements
        from ..locations import LOCATIONS_PER_MISSION
        seen = 0
        for m in range(1, 21):
            for name in LOCATIONS_PER_MISSION[m]:
                if " - Reclaim" not in name:
                    continue
                seen += 1
                for casual in (False, True):
                    for physical in (False, True):
                        reqs = location_requirements(name, m, casual, physical)
                        self.assertTrue(
                            any(g == ["Nullifier"] for g in reqs),
                            f"{name} (casual={casual}, physical={physical}) "
                            f"does not require a Nullifier: {reqs}")
        # A loop that found no Reclaim checks would pass while asserting nothing.
        self.assertEqual(11, seen, "expected 11 Reclaim checks")

    def test_reclaim_does_not_hard_require_anti_air(self) -> None:
        # Anti-air stays in the casual tier rather than becoming a hard Reclaim
        # requirement (rules.requirements_for_kind). Pinned so it cannot drift
        # in quietly.
        from ..rules import location_requirements, DEFENSIVE
        from ..locations import LOCATIONS_PER_MISSION
        for m in range(1, 21):
            for name in LOCATIONS_PER_MISSION[m]:
                if " - Reclaim" not in name:
                    continue
                std = location_requirements(name, m, False)
                for group in std:
                    self.assertNotEqual(sorted(group), sorted(DEFENSIVE),
                                        f"{name} hard-requires anti-air")

    def test_sniper_on_tower_of_darkness_is_casual_only(self) -> None:
        # story15 is beatable without snipers (proven:
        # tower-of-darkness-beatable-without-snipers, docs/proven-requirements.json),
        # so the sniper belongs to casual only - not a hedge to promote later
        # (reasoning on rules.CASUAL_DEFENSE_FROM). Asserted in both directions.
        from ..rules import mission_requirements
        self.assertNotIn(["Sniper", "Missile Launcher"], mission_requirements(15, casual=False))
        self.assertIn(["Sniper", "Missile Launcher"], mission_requirements(15, casual=True))

    def test_defensive_units_are_progression_because_casual_uses_them(self) -> None:
        # Classification is per item NAME, not per seed, so anything that gates
        # under EITHER tier must be progression - otherwise a casual seed could
        # place it behind itself.
        from ..items import classification
        from BaseClasses import ItemClassification
        for name in ("Sniper", "Missile Launcher"):
            self.assertTrue(classification(name) & ItemClassification.progression)


class TestMissionCompleteRequirements(CW4TestBase):
    """A Mission Complete check, and the Beaten event that counts toward the
    finale, need everything every check of each REQUIRED objective needs:
    per-instance rules and the type-wide Nullifier included
    (rules.mission_complete_requirements)."""

    # Every campaign Mission Complete outside Sequence and Archon's strict
    # layer, keyed (mission, casual, physical). On these no per-instance rule
    # of a required objective adds anything, so a change here is a change to
    # the objective-wide rules and should be deliberate.
    UNCHANGED = {
        (1, False, False): [["Cannon", "Mortar"]],
        (1, False, True): [["Cannon", "Mortar"]],
        (1, True, False): [["Cannon", "Mortar"]],
        (1, True, True): [["Cannon", "Mortar"]],
        (2, False, False): [["Cannon", "Mortar"], ["Nullifier"]],
        (2, False, True): [["Cannon", "Mortar"], ["Nullifier"]],
        (2, True, False): [["Cannon", "Mortar"], ["Nullifier"]],
        (2, True, True): [["Cannon", "Mortar"], ["Nullifier"]],
        (3, False, False): [["Cannon", "Mortar"], ["Miner"],
                            ["Pylon", "Porter"]],
        (3, False, True): [["Cannon", "Mortar"], ["Miner"]],
        (3, True, False): [["Cannon", "Mortar"], ["Miner"],
                           ["Pylon", "Porter"]],
        (3, True, True): [["Cannon", "Mortar"], ["Miner"]],
        (4, False, False): [["Cannon", "Mortar"], ["Miner"]],
        (4, False, True): [["Cannon", "Mortar"]],
        (4, True, False): [["Cannon", "Mortar"], ["Miner"]],
        (4, True, True): [["Cannon", "Mortar"]],
        (5, False, False): [["Cannon", "Mortar"], ["Factory"]],
        (5, False, True): [["Cannon", "Mortar"], ["Factory"]],
        (5, True, False): [["Cannon", "Mortar"], ["Factory"]],
        (5, True, True): [["Cannon", "Mortar"], ["Factory"]],
        (6, False, False): [["Cannon", "Mortar"], ["Nullifier"]],
        (6, False, True): [["Cannon", "Mortar"], ["Nullifier"]],
        (6, True, False): [["Cannon", "Mortar"],
                           ["Sniper", "Missile Launcher"], ["Nullifier"]],
        (6, True, True): [["Cannon", "Mortar"], ["Nullifier"]],
        (7, False, False): [["Cannon", "Mortar"], ["Factory"]],
        (7, False, True): [["Cannon", "Mortar"], ["Factory"]],
        (7, True, False): [["Cannon", "Mortar"],
                           ["Sniper", "Missile Launcher"], ["Factory"]],
        (7, True, True): [["Cannon", "Mortar"], ["Factory"]],
        (8, False, False): [["Cannon", "Mortar"], ["Factory"]],
        (8, False, True): [["Cannon", "Mortar"], ["Factory"]],
        (8, True, False): [["Cannon", "Mortar"],
                           ["Sniper", "Missile Launcher"], ["Factory"]],
        (8, True, True): [["Cannon", "Mortar"], ["Factory"]],
        (9, False, False): [["Cannon", "Mortar"], ["Factory"]],
        (9, False, True): [["Cannon", "Mortar"], ["Factory"]],
        (9, True, False): [["Cannon", "Mortar"],
                           ["Sniper", "Missile Launcher"], ["Factory"]],
        (9, True, True): [["Cannon", "Mortar"], ["Factory"]],
        (10, False, False): [["Cannon", "Mortar"], ["Factory"]],
        (10, False, True): [["Cannon", "Mortar"], ["Factory"]],
        (10, True, False): [["Cannon", "Mortar"],
                            ["Sniper", "Missile Launcher"], ["Factory"]],
        (10, True, True): [["Cannon", "Mortar"], ["Factory"]],
        (11, False, False): [["Cannon", "Mortar"], ["Nullifier"],
                             ["Porter", "Platform"], ["Porter", "Factory"]],
        (11, False, True): [["Cannon", "Mortar"], ["Nullifier"],
                            ["Porter", "Platform"], ["Porter", "Factory"]],
        (11, True, False): [["Cannon", "Mortar"],
                            ["Sniper", "Missile Launcher"], ["Nullifier"],
                            ["Porter", "Platform"], ["Porter", "Factory"]],
        (11, True, True): [["Cannon", "Mortar"], ["Nullifier"],
                           ["Porter", "Platform"], ["Porter", "Factory"]],
        (12, False, False): [["Cannon", "Mortar"], ["Nullifier"], ["Shield"],
                             ["Factory"], ["Terp"]],
        (12, True, False): [["Cannon", "Mortar"], ["Nullifier"], ["Shield"],
                            ["Sniper", "Missile Launcher"], ["Factory"],
                            ["Terp"]],
        (13, False, False): [["Cannon", "Mortar"], ["Factory"]],
        (13, False, True): [["Cannon", "Mortar"], ["Factory"]],
        (13, True, False): [["Cannon", "Mortar"],
                            ["Sniper", "Missile Launcher"], ["Factory"]],
        (13, True, True): [["Cannon", "Mortar"], ["Factory"]],
        (14, False, False): [["Cannon", "Mortar"], ["Factory"]],
        (14, False, True): [["Cannon", "Mortar"], ["Factory"]],
        (14, True, False): [["Cannon", "Mortar"],
                            ["Sniper", "Missile Launcher"], ["Factory"]],
        (14, True, True): [["Cannon", "Mortar"], ["Factory"]],
        (15, False, False): [["Cannon", "Mortar"], ["Nullifier"], ["Chronat"],
                             ["Factory"]],
        (15, False, True): [["Cannon", "Mortar"], ["Nullifier"], ["Chronat"],
                            ["Factory"]],
        (15, True, False): [["Cannon", "Mortar"],
                            ["Sniper", "Missile Launcher"], ["Nullifier"],
                            ["Chronat"], ["Factory"]],
        (15, True, True): [["Cannon", "Mortar"], ["Nullifier"], ["Chronat"],
                           ["Factory"]],
        (16, False, False): [["Cannon", "Mortar"], ["Sniper"], ["Factory"],
                             ["Terp"]],
        (16, False, True): [["Cannon", "Mortar"], ["Sniper"], ["Factory"],
                            ["Terp"]],
        (16, True, False): [["Cannon", "Mortar"], ["Sniper"], ["Factory"],
                            ["Terp"]],
        (16, True, True): [["Cannon", "Mortar"], ["Sniper"], ["Factory"],
                           ["Terp"]],
        (18, False, False): [["Sniper"], ["Cannon"], ["Miner"], ["Terp"]],
        (18, False, True): [["Sniper"], ["Cannon"], ["Terp"]],
        (18, True, False): [["Sniper"], ["Cannon"], ["Miner"], ["Terp"]],
        (18, True, True): [["Sniper"], ["Cannon"], ["Terp"]],
        (19, False, False): [["Cannon", "Mortar"], ["Terp"], ["Chronat"],
                             ["Factory"], ["Nullifier"], ["Platform", "Terp"],
                             ["Terp", "Factory"]],
        (19, False, True): [["Cannon", "Mortar"], ["Terp"], ["Chronat"],
                            ["Factory"], ["Nullifier"], ["Platform", "Terp"],
                            ["Terp", "Factory"]],
        (19, True, False): [["Cannon", "Mortar"],
                            ["Sniper", "Missile Launcher"], ["Terp"],
                            ["Chronat"], ["Factory"], ["Nullifier"],
                            ["Platform", "Terp"], ["Terp", "Factory"]],
        (19, True, True): [["Cannon", "Mortar"], ["Terp"], ["Chronat"],
                           ["Factory"], ["Nullifier"], ["Platform", "Terp"],
                           ["Terp", "Factory"]],
        (20, False, False): [["Miner"], ["Cannon"], ["Mortar"], ["Nullifier"],
                             ["Factory"]],
        (20, False, True): [["Miner"], ["Cannon"], ["Mortar"], ["Nullifier"],
                            ["Factory"]],
        (20, True, False): [["Miner"], ["Cannon"], ["Mortar"],
                            ["Sniper", "Missile Launcher"], ["Nullifier"],
                            ["Factory"]],
        (20, True, True): [["Miner"], ["Cannon"], ["Mortar"], ["Nullifier"],
                           ["Factory"]],
    }

    def test_sequence_mission_complete_carries_the_buried_cache(self) -> None:
        # Sequence's only required objective is Collect, and its Cache 1 is
        # buried: a hard Terp, plus the Nullifier and Sniper that logic assumes
        # for the approach (rules.OBJECTIVE_INSTANCE_EXTRA and _SOFT).
        from ..rules import mission_complete_requirements
        self.assertIn(["Terp"], mission_complete_requirements(17, physical=True))
        logical = mission_complete_requirements(17)
        for group in (["Terp"], ["Nullifier"], ["Sniper"]):
            self.assertIn(group, logical)

    def test_sequence_cannot_be_beaten_without_the_buried_cache(self) -> None:
        names = ("Sequence - Mission Complete", "Sequence - Beaten")
        self.collect_by_name(["Cannon", "Mission Unlock: Sequence"])
        for name in names:
            self.assertFalse(self.can_reach_location(name), name)
        # The approach alone is not enough: the cache is still buried.
        self.collect_by_name(["Nullifier", "Sniper"])
        for name in names:
            self.assertFalse(self.can_reach_location(name), name)
        self.collect_by_name(["Terp"])
        for name in names:
            self.assertTrue(self.can_reach_location(name), name)

    def test_archon_strict_mission_complete_carries_the_far_cache(self) -> None:
        # The far cache's physical route, a Pylon or a Shield, reaches the
        # strict layer as its own group; in logic the required Shield subsumes
        # it. It does not allow a Pylon-only finish: MISSION_EXTRA[12] requires
        # the Shield in both layers.
        from ..rules import location_requirements, mission_complete_requirements
        self.assertIn(["Pylon", "Shield"],
                      location_requirements("Archon - Cache 1", 12, physical=True))
        self.assertIn(["Pylon", "Shield"],
                      mission_complete_requirements(12, physical=True))

    def test_every_other_mission_complete_is_unchanged(self) -> None:
        from ..rules import mission_complete_requirements
        for (n, casual, physical), want in self.UNCHANGED.items():
            with self.subTest(mission=n, casual=casual, physical=physical):
                self.assertEqual(want,
                                 mission_complete_requirements(n, casual, physical))


class TestMovementRequirements(CW4TestBase):
    """Objectives that cannot be reached without a way to move things around the
    map, and the OR-group form of that requirement.

    Each test collects everything except Porter and Platform, the movers
    Shattered accepts, so the mover is the only missing piece. From an empty
    inventory the missing weapon would make the location unreachable on its
    own, and the test would pass for the wrong reason.

    The fixture needs a mission whose mover requirement is hard. Not My Mars's
    is logic-only: rules.MISSION_SOFT[3] asks for a Pylon or Porter, never a
    Platform, and physically none is needed (proven: not-my-mars-mover-is-soft,
    docs/proven-requirements.json).
    """

    MOVERS = ["Pylon", "Porter", "Platform"]

    def test_shattered_third_totem_needs_a_mover_but_the_first_two_do_not(self) -> None:
        # Same assertions as TestAccess.test_shattered_needs_movement_for_the_THIRD_totem_only,
        # which carries the worksheet quote.
        self.collect_all_but(["Porter", "Platform"])
        self.assertTrue(self.can_reach_location("Shattered - Totem 1"))
        self.assertTrue(self.can_reach_location("Shattered - Totem 2"))
        self.assertFalse(
            self.can_reach_location("Shattered - Totem 3"),
            "the third totem is across space - it needs Porter or Platform",
        )

    def test_shattered_third_totem_opens_with_either_mover(self) -> None:
        for mover in ("Porter", "Platform"):
            with self.subTest(mover=mover):
                self.collect_all_but(["Porter", "Platform"])
                self.collect_by_name([mover])
                self.assertTrue(
                    self.can_reach_location("Shattered - Totem 3"),
                    f"{mover} should open the third totem",
                )
                self.remove_by_name([mover])


class TestLifticPrerequisites(CW4TestBase):
    """Platforms and beacons run on liftic, so neither can be built without the
    Factory (which also unlocks the refinery).

    The interesting case is a MIXED or-group: it pays for the chain only on the
    route that needs it. The clause form is documented on rules._expand.
    """

    # Shattered's Nullify is the fixture: [["Nullifier"], ["Porter", "Platform"]]
    # is a mixed group, since Platform needs the Factory and Porter does not.
    LOC = "Shattered - Nullify 1"

    def test_a_lone_platform_is_not_enough_without_the_factory(self) -> None:
        self.collect_all_but(["Porter", "Factory"])
        # Platform is held (collect_all_but grants it), Factory is not.
        self.assertFalse(
            self.can_reach_location(self.LOC),
            "a Platform with no Factory cannot be built, so this is not reachable",
        )

    def test_a_platform_with_the_factory_is_enough(self) -> None:
        self.collect_all_but(["Porter"])
        self.assertTrue(
            self.can_reach_location(self.LOC),
            "Platform plus Factory should open it",
        )

    def test_a_porter_routes_around_the_chain_entirely(self) -> None:
        # The point of the clause form: an option that needs no liftic must not
        # be made to pay for one that does.
        self.collect_all_but(["Platform", "Factory"])
        self.assertTrue(
            self.can_reach_location(self.LOC),
            "a Porter needs no liftic, so no Factory should be required",
        )

    def test_a_porter_routes_around_it_too(self) -> None:
        # Asserts Not My Mars - Totem 1 is reachable holding a Porter with no
        # Pylon, Platform or Factory. Its mover group is Pylon or Porter
        # (rules.MISSION_SOFT), so no liftic clause is involved here.
        self.collect_all_but(["Pylon", "Platform", "Factory"])
        self.assertTrue(
            self.can_reach_location("Not My Mars - Totem 1"),
            "a Porter needs no liftic either",
        )

    def test_shattered_nullify_platform_still_needs_the_factory(self) -> None:
        # Same location and inventory as
        # test_a_lone_platform_is_not_enough_without_the_factory.
        self.collect_all_but(["Porter", "Factory"])
        self.assertFalse(
            self.can_reach_location("Shattered - Nullify 1"),
            "crossing space by Platform needs the liftic chain",
        )

    def test_the_platform_route_still_pays_for_its_chain(self) -> None:
        # Founders' crossing is Platform OR Terp. _expand therefore emits
        # ["Terp", "Factory"] alongside, meaning "pay for the platform, or route
        # around it". Remove BOTH the Terp and the Factory and neither half is
        # available: the Terp route is gone and the Platform route is unbuilt.
        self.collect_all_but(["Terp", "Factory"])
        self.assertFalse(
            self.can_reach_location("Founders - Nullify 1"),
            "no Terp to cross with, and no Factory to build the Platform",
        )

    def test_founders_crosses_by_either_platform_or_terp(self) -> None:
        # A Terp flattens the enemy's land bridge, so it is a full route, not
        # hard mode (proven: founders-land-bridge-terp-crossing,
        # docs/proven-requirements.json).
        self.collect_all_but(["Platform"])
        self.assertTrue(
            self.can_reach_location("Founders - Nullify 1"),
            "a Terp should cross the land bridge with no Platform at all",
        )

        self.remove(self.get_items_by_name("Terp"))
        self.assertFalse(
            self.can_reach_location("Founders - Nullify 1"),
            "with neither a Platform nor a Terp there is no way off the island",
        )

    def test_a_lone_terp_needs_no_greenar_to_cross(self) -> None:
        # The half that would break if the mixed group were expanded wrongly.
        # Terp has no prerequisites, so demanding the Platform's greenar chain
        # from a Terp route would be a requirement nobody is relying on.
        self.collect_all_but(["Platform", "Factory"])
        self.assertTrue(
            self.can_reach_location("Founders - Nullify 1"),
            "a Terp route must not pay for a Factory it is not using",
        )

    def test_founders_chasm_totems_take_the_terp_route_too(self) -> None:
        # Instances 2, 3 and 4 are across the chasm; 1 and 5 are the
        # starting-island pair (proven: founders-starting-island-totems-are-1-and-5,
        # docs/proven-requirements.json).
        self.collect_all_but(["Platform"])
        self.assertTrue(
            self.can_reach_location("Founders - Totem 2"),
            "the far totems are reachable over a terped land bridge",
        )

        self.remove(self.get_items_by_name("Terp"))
        self.assertFalse(
            self.can_reach_location("Founders - Totem 2"),
            "without either route the far totems stay unreachable",
        )
        self.assertTrue(
            self.can_reach_location("Founders - Totem 1"),
            "the starting-island totems never needed a crossing",
        )


def _held_without_beaten(test: CW4TestBase) -> CollectionState:
    """Every item except the Mission Beaten tokens, with no sweep.

    The test base's collect sweeps after each item, and a sweep grants every
    Beaten event whose mission is completable, so the count could not be held
    below the gate. Here the test adds them one at a time.
    """
    state = CollectionState(test.multiworld)
    for item in test.multiworld.get_items():
        if item.name != BEATEN_ITEM:
            state.collect(item, prevent_sweep=True)
    return state


class TestFoundersFinaleLockedChecks(CW4TestBase):
    """The two Founders checks FinaleLock blocks along with the win need the
    same Mission Beaten count as the Victory event. See
    rules.FINALE_LOCKED_LOCATIONS.
    """
    GATED = ("Founders - Custom", "Founders - Nullify 11")

    def reach(self, state: CollectionState, name: str) -> bool:
        return state.can_reach(name, "Location", self.player)

    def test_they_wait_for_the_mission_count(self) -> None:
        needed = self.world.options.missions_for_finale.value
        self.assertEqual(needed, 12)
        state = _held_without_beaten(self)
        tokens = [loc.item for loc in self.multiworld.get_locations(self.player)
                  if loc.item and loc.item.name == BEATEN_ITEM]
        self.assertGreaterEqual(len(tokens), needed)

        for item in tokens[:needed - 1]:
            state.collect(item, prevent_sweep=True)
        self.assertFalse(self.reach(state, VICTORY_EVENT))
        for name in self.GATED:
            self.assertFalse(self.reach(state, name),
                             f"{name} is reachable one mission short of the gate")

        state.collect(tokens[needed - 1], prevent_sweep=True)
        self.assertTrue(self.reach(state, VICTORY_EVENT))
        for name in self.GATED:
            self.assertTrue(self.reach(state, name),
                            f"{name} stays shut with the gate's count met")

    def test_no_other_founders_nullify_is_gated(self) -> None:
        state = _held_without_beaten(self)
        for i in range(1, 18):
            name = f"Founders - Nullify {i}"
            if name in self.GATED:
                continue
            self.assertTrue(self.reach(state, name),
                            f"{name} needs no beaten missions")


class TestFoundersFinaleLockedChecksGateOff(CW4TestBase):
    options = {"missions_for_finale": 0}

    def test_no_extra_rule_without_the_gate(self) -> None:
        state = _held_without_beaten(self)
        for name in TestFoundersFinaleLockedChecks.GATED:
            self.assertTrue(state.can_reach(name, "Location", self.player),
                            f"{name} is gated with missions_for_finale 0")
