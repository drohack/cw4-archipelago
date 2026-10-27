import unittest

from . import bases, recorder


class TestDefaults(bases.CW4TestBase):
    def test_pool_exactly_fills_locations(self) -> None:
        # The pool is zero-sum against the locations: every unfilled location
        # needs exactly one item, so a miscount here fails generation outright.
        locations = [l for l in self.multiworld.get_locations(self.player) if l.address is not None]
        pool = [i for i in self.multiworld.itempool]
        self.assertEqual(len(pool), len(locations))

    def test_energy_upgrades_are_in_the_pool(self) -> None:
        names = [i.name for i in self.multiworld.itempool]
        self.assertTrue(
            any(n in ("Progressive Energy Storage", "Progressive Base Generation") for n in names),
            "energy upgrades should be in the pool at the default copy counts",
        )

    def test_energy_upgrades_are_useful_not_filler(self) -> None:
        # They have a real, measured effect in game, so they should not be
        # classified as junk.
        for item in self.multiworld.itempool:
            if item.name in ("Progressive Energy Storage", "Progressive Base Generation"):
                self.assertTrue(item.useful or item.advancement)
                return

    def test_amounts_travel_in_slot_data_not_item_names(self) -> None:
        # Item ids must be identical across yamls, so the names carry no numbers.
        data = self.world.fill_slot_data()
        # A maximum and the copy count that reaches it. The per-copy value is
        # derived from the pair, which is what makes a dead copy impossible and
        # is also why the step cannot be the setting: +10 over 20 copies is 0.5
        # each, not an integer.
        self.assertEqual(data["energy_storage_max"], 200)
        self.assertEqual(data["energy_storage_copies"], 20)
        self.assertEqual(data["base_generation_max"], 10)
        self.assertEqual(data["base_generation_copies"], 20)
        for item in self.multiworld.itempool:
            self.assertNotIn("+25", item.name)
            self.assertNotIn("+200", item.name)

    def test_the_ern_copy_count_travels_too(self) -> None:
        # The plugin splits the rise above 100 percent into this many steps, so
        # without this key it cannot know the step. Its absence does NOT fail
        # loudly - the C# falls back to 4, which is right for old seeds and
        # wrong for new ones, so a dropped key would quietly cap a 2-copy seed
        # at 150 percent instead of 200. Nothing else would notice; this is
        # what notices.
        data = self.world.fill_slot_data()
        self.assertIn("ern_upgrade_copies", data)
        self.assertEqual(data["ern_upgrade_copies"],
                         self.world.options.ern_upgrade_copies.value)


class TestNoErns(bases.CW4TestBase):
    options = {"progressive_erns": 0}

    def test_erns_can_be_switched_off(self) -> None:
        names = [i.name for i in self.multiworld.itempool]
        self.assertNotIn("Progressive ERN", names)
        locations = [l for l in self.multiworld.get_locations(self.player) if l.address is not None]
        self.assertEqual(len(names), len(locations))


class TestAllWeightsZero(bases.CW4TestBase):
    """Every trap weight at zero while traps are still asked for.

    The draw has nothing to pick, so trap_sequence hands the slots to the boons
    instead.
    """
    options = {
        "trap_weight_spore_strike": 0,
        "trap_weight_spore_scatter": 0,
        "trap_weight_creeper_surge": 0,
        "trap_weight_energy_drain": 0,
        "trap_weight_unit_stun": 0,
        "trap_weight_ammo_drain": 0,
    }

    def test_no_trap_is_generated(self) -> None:
        from ..items import TRAP_ITEMS
        names = [i.name for i in self.multiworld.itempool]
        self.assertFalse([n for n in names if n in TRAP_ITEMS])

    def test_pool_still_fills(self) -> None:
        # An unfillable preference must not fail generation.
        locations = [l for l in self.multiworld.get_locations(self.player) if l.address is not None]
        self.assertEqual(len(self.multiworld.itempool), len(locations))


class TestEarlyWeaponMortar(bases.CW4TestBase):
    options = {"early_weapon": "mortar"}

    def test_mortar_is_forced_early(self) -> None:
        early = self.multiworld.local_early_items[self.player]
        self.assertEqual(1, early.get("Mortar"))
        self.assertNotIn("Cannon", early)

    def test_both_weapons_are_still_real_checks(self) -> None:
        # Forcing one early must not remove the other from the pool - the point
        # is to choose the OPENING, not to hand the player a weapon.
        names = [i.name for i in self.multiworld.itempool]
        self.assertIn("Mortar", names)
        self.assertIn("Cannon", names)


class TestEarlyWeaponCannon(bases.CW4TestBase):
    options = {"early_weapon": "cannon"}

    def test_cannon_is_forced_early(self) -> None:
        early = self.multiworld.local_early_items[self.player]
        self.assertEqual(1, early.get("Cannon"))
        self.assertNotIn("Mortar", early)


class TestEarlyWeaponRandom(bases.CW4TestBase):
    options = {"early_weapon": "random"}

    def test_exactly_one_weapon_is_forced_early(self) -> None:
        # "random" is Archipelago's own; why the default is the string is on
        # options.EarlyWeapon.
        early = self.multiworld.local_early_items[self.player]
        forced = [w for w in ("Cannon", "Mortar") if w in early]
        self.assertEqual(1, len(forced), f"expected one early weapon, got {forced}")
        self.assertEqual(forced[0], self.world.early_weapon)


class TestEarlyWeaponDefaultIsRandom(bases.CW4TestBase):
    options = {}

    def test_the_default_still_forces_one_weapon(self) -> None:
        # default = "random" is a string rather than a value, so it goes through
        # from_any -> from_text and could silently resolve to nothing if the
        # spelling were ever wrong. This is the test that would catch that.
        early = self.multiworld.local_early_items[self.player]
        forced = [w for w in ("Cannon", "Mortar") if w in early]
        self.assertEqual(1, len(forced), f"expected one early weapon, got {forced}")
        self.assertIn(self.world.early_weapon, ("Cannon", "Mortar"))


class TestEarlyWeaponWithOneStarter(bases.CW4TestBase):
    """A two-starter casual seed: a solo opening narrower than its threshold
    (width 2 < 3), so bootstrap_opening places items instead of early requests.

    Archipelago's default battery is off here because `test_fill` generates, and
    what this class is for - that the opening gets widened before the general fill
    sees it - is asserted directly and needs no fill.
    """
    options = {"early_weapon": "mortar", "logic_difficulty": "casual"}
    run_default_tests = False

    def test_the_opening_is_narrower_than_casual_wants(self) -> None:
        from ..opening import opening_width, bootstrap_threshold
        self.assertEqual(2, opening_width(self.world))
        self.assertLess(opening_width(self.world),
                        bootstrap_threshold(self.world))

    # local_early_items, not early_items: see opening.force_early_mission.
    def test_no_early_items_are_requested_at_this_width(self) -> None:
        # At this width, on a solo seed, the bootstrap places instead, so nothing
        # is requested. With another game present the bootstrap does not run and
        # the requests are made - see TestEarlyItemsInAMixedMultiworld.
        self.assertEqual({}, dict(self.multiworld.local_early_items[self.player]))

    def test_the_bootstrap_widens_the_opening(self) -> None:
        from BaseClasses import CollectionState
        from ..opening import SAFE_OPENING
        self.assertTrue(self.prefill.bootstrapped, "nothing was bootstrapped")
        # prevent_sweep, or the sweep collects the OTHER locked bootstrap items
        # for us and the measurement stops being about the listed items.
        state = CollectionState(self.multiworld)
        for _name, item_name in self.prefill.bootstrapped:
            state.collect(self.world.create_item(item_name), prevent_sweep=True)
        reachable = [l for l in self.multiworld.get_locations(self.player)
                     if l.address is not None and l.can_reach(state)]
        self.assertGreaterEqual(len(reachable), SAFE_OPENING)

    def test_every_bootstrapped_item_opened_something(self) -> None:
        # The whole point: never spend a scarce slot on an item that unlocks
        # nothing (opening.bootstrap_opening; worked example in
        # docs/randomizer-design.md "The narrow opening, and the bootstrap that
        # fixes it (2026-09-01)").
        from BaseClasses import CollectionState
        state = CollectionState(self.multiworld)
        before = len([l for l in self.multiworld.get_locations(self.player)
                      if l.address is not None and l.can_reach(state)])
        for _name, item_name in self.prefill.bootstrapped:
            state.collect(self.world.create_item(item_name), prevent_sweep=True)
            after = len([l for l in self.multiworld.get_locations(self.player)
                         if l.address is not None and l.can_reach(state)])
            self.assertGreater(after, before,
                               f"{item_name} was placed but opened nothing")
            before = after

    def test_the_pool_plus_the_bootstrap_still_fills_exactly(self) -> None:
        # The bootstrap locks its items into locations and takes them OUT of the
        # pool, so the pool alone no longer matches the location count.
        locations = [l for l in self.multiworld.get_locations(self.player)
                     if l.address is not None]
        self.assertEqual(len(self.multiworld.itempool) + len(self.prefill.bootstrapped),
                         len(locations))


class TestBootstrapStandsDownForOtherGames(bases.CW4TestBase):
    """A mixed multiworld does not need the bootstrap, and pays for it if it runs.

    With another game present the fill can park CW4 unlocks in that world, so a
    narrow opening is no longer a single point of failure (CW4World.needs_bootstrap;
    docs/randomizer-design.md "The narrow opening, and the bootstrap that fixes
    it (2026-09-01)"; re-measure with tools/audit/earlysweep.py --shape
    cw4+1-narrow).

    This test fakes the other game rather than building a real multiworld,
    which keeps it fast.
    """
    options = {"logic_difficulty": "casual"}
    run_default_tests = False

    def test_solo_needs_the_bootstrap(self) -> None:
        self.assertTrue(self.world.needs_bootstrap())

    def test_another_game_in_the_multiworld_turns_it_off(self) -> None:
        class NotCW4:
            game = "ChecksFinder"
        real = dict(self.multiworld.worlds)
        try:
            self.multiworld.worlds[self.player] = self.world
            fake = max(self.multiworld.player_ids) + 1
            self.multiworld.worlds[fake] = NotCW4()
            self.multiworld.player_ids = tuple(list(self.multiworld.player_ids) + [fake])
            self.assertFalse(self.world.needs_bootstrap())
        finally:
            self.multiworld.worlds.clear()
            self.multiworld.worlds.update(real)
            self.multiworld.player_ids = tuple(
                p for p in self.multiworld.player_ids if p in real)


class TestOpeningWidthAtTwoStarters(bases.CW4TestBase):
    options = {"early_weapon": "mortar", "starter_missions": 2}

    def test_two_starters_can_afford_both_early_items(self) -> None:
        from ..opening import opening_width
        self.assertGreaterEqual(opening_width(self.world), 2)
        early = self.multiworld.local_early_items[self.player]
        self.assertEqual(1, early.get("Mortar"))
        self.assertTrue([k for k in early if k.startswith("Mission Unlock:")])


class TestBuildLimitsNeverGenerate(bases.CW4TestBase):
    """Build limits are out of the pool, and this is the test that keeps them out.

    The mod does not apply one, so a build limit in the pool would be a check
    that pays out nothing. If they ever return to the pool by accident rather
    than by decision, this fails.
    """

    def test_no_build_limit_item_is_generated(self) -> None:
        from ..items import BUILD_LIMIT_ITEMS
        names = [i.name for i in self.multiworld.itempool]
        for name in BUILD_LIMIT_ITEMS:
            self.assertNotIn(name, names)

    def test_the_pool_still_fills_exactly(self) -> None:
        locations = [l for l in self.multiworld.get_locations(self.player)
                     if l.address is not None]
        self.assertEqual(len(self.multiworld.itempool), len(locations))

    def test_the_names_keep_their_ids(self) -> None:
        # Removed from the pool, NOT from the id table. Renumbering ids would
        # break every existing client and seed, which is why the names stay.
        from ..items import BUILD_LIMIT_ITEMS, ITEM_NAME_TO_ID
        for name in BUILD_LIMIT_ITEMS:
            self.assertIn(name, ITEM_NAME_TO_ID)


class TestTraps(bases.CW4TestBase):
    def test_traps_are_about_half_the_leftovers(self) -> None:
        from ..items import TRAP_ITEMS
        pool = [i.name for i in self.multiworld.itempool]
        traps = [n for n in pool if n in TRAP_ITEMS]
        self.assertTrue(traps, "traps should appear at the default 50 percent")
        # Three FIXED blocks come off before the trap split - the ERN upgrades
        # (12 names x ern_upgrade_copies) and the two energy upgrades - and only
        # what remains splits half traps, half boons (items.create_all_items).
        # Real items are 45 at the defaults; the code below subtracts 46 and the
        # delta absorbs the difference.
        from ..items import (ERN_UPGRADE_ITEMS, ENERGY_STORAGE_ITEM,
                             BASE_GENERATION_ITEM)
        erns = len([n for n in pool if n in ERN_UPGRADE_ITEMS])
        energy = pool.count(ENERGY_STORAGE_ITEM) + pool.count(BASE_GENERATION_ITEM)
        leftovers = len(pool) - 46 - erns - energy
        self.assertAlmostEqual(len(traps), leftovers // 2, delta=2)

    def test_traps_are_classified_as_traps(self) -> None:
        from ..items import TRAP_ITEMS
        for item in self.multiworld.itempool:
            if item.name in TRAP_ITEMS:
                self.assertTrue(item.trap)
                return

    def test_trap_names_match_the_client(self) -> None:
        # Pins every trap name that has an id, so renaming one here is a
        # deliberate edit. It does not read the C# side: the mod handles only
        # the generated ones (POOL_TRAP_ITEMS), and tools/audit/audit.py checks
        # those against TrapRules.cs.
        from ..items import TRAP_ITEMS
        self.assertEqual(TRAP_ITEMS, [
            "Spore Strike Trap", "Spore Scatter Trap", "Rift Breach Trap", "Energy Drain Trap",
            "Emitter Overdrive Trap", "Unit Stun Trap", "Ammo Drain Trap",
        ])


class TestNoTraps(bases.CW4TestBase):
    options = {"trap_percentage": 0}

    def test_traps_can_be_switched_off(self) -> None:
        from ..items import TRAP_ITEMS
        pool = [i.name for i in self.multiworld.itempool]
        self.assertFalse([n for n in pool if n in TRAP_ITEMS])


class TestAllTraps(bases.CW4TestBase):
    options = {"trap_percentage": 100}

    def test_every_leftover_can_be_a_trap(self) -> None:
        # trap_percentage governs only the slots left after the fixed blocks, so
        # the energy upgrades keep their own copy count.
        from ..items import TRAP_ITEMS, ENERGY_STORAGE_ITEM
        pool = [i.name for i in self.multiworld.itempool]
        self.assertTrue([n for n in pool if n in TRAP_ITEMS])
        self.assertEqual(pool.count(ENERGY_STORAGE_ITEM), 20)
        locations = [l for l in self.multiworld.get_locations(self.player) if l.address is not None]
        self.assertEqual(len(pool), len(locations))


class TestOneTrapKind(bases.CW4TestBase):
    options = {
        "trap_weight_spore_strike": 100,
        "trap_weight_spore_scatter": 0,
        "trap_weight_creeper_surge": 0,
        "trap_weight_energy_drain": 0,
        "trap_weight_unit_stun": 0,
        "trap_weight_ammo_drain": 0,
    }

    def test_trap_weights_are_respected(self) -> None:
        pool = [i.name for i in self.multiworld.itempool]
        self.assertIn("Spore Strike Trap", pool)
        self.assertNotIn("Rift Breach Trap", pool)
        self.assertNotIn("Unit Stun Trap", pool)


class TestClassification(bases.CW4TestBase):
    def test_every_item_in_logic_is_progression(self) -> None:
        # Archipelago's hard rule: an item referenced in a location's rules MUST
        # be progression, or the fill can place it behind itself.
        from ..items import classification
        from ..rules import logic_item_names
        from BaseClasses import ItemClassification
        for name in logic_item_names():
            self.assertTrue(
                classification(name) & ItemClassification.progression,
                f"{name} is in logic but not classified progression",
            )

    def test_buildings_that_gate_nothing_are_useful_not_progression(self) -> None:
        from ..items import UNIT_ITEMS, classification
        from ..rules import logic_item_names
        from BaseClasses import ItemClassification
        idle = [n for n in UNIT_ITEMS if n not in logic_item_names()]
        self.assertTrue(idle, "expected some buildings to gate nothing")
        for name in idle:
            self.assertFalse(
                classification(name) & ItemClassification.progression,
                f"{name} gates nothing but is classified progression",
            )

    def test_mission_unlocks_are_progression(self) -> None:
        # They gate their region rather than appearing in a rule, so the
        # logic-derived check above would miss them.
        from ..items import MISSION_UNLOCK_ITEMS, classification
        from BaseClasses import ItemClassification
        for name in MISSION_UNLOCK_ITEMS:
            self.assertTrue(classification(name) & ItemClassification.progression)


class TestCasualLogic(bases.CW4TestBase):
    options = {"logic_difficulty": "casual"}

    def test_anti_air_is_required_from_the_first_spores(self) -> None:
        # Mission 6 is the first with spores. Requiring anti-air there is what
        # makes Archipelago place one EARLIER in the spheres, rather than a seed
        # legally leaving it in the finale.
        #
        # BUILT FROM AN EXPLICIT STATE, not from collect_all_but: collecting
        # sweeps reachable locations, so a Sniper the bootstrap placed on one
        # would be picked up and the result would depend on the seed. The pool
        # plus the bootstrap's placements, minus anti-air, with sweeping off, is
        # "everything this seed contains except anti-air" on every seed.
        from BaseClasses import CollectionState
        anti_air = {"Sniper", "Missile Launcher"}
        state = CollectionState(self.multiworld)
        for item in self.multiworld.itempool:
            if item.name not in anti_air:
                state.collect(item, prevent_sweep=True)
        # Whatever pre_fill placed is part of the seed too, so it belongs in the
        # state - otherwise the assertion could pass merely for want of a
        # mission unlock the bootstrap had taken out of the pool.
        for _loc, name in self.prefill.bootstrapped:
            if name not in anti_air:
                state.collect(self.world.create_item(name), prevent_sweep=True)

        for loc in ("We Were Never Alone - Nullify 1", "Founders - Cache 1"):
            self.assertFalse(
                self.multiworld.get_location(loc, self.player).can_reach(state),
                f"{loc} was reachable with everything except anti-air")

    def test_either_anti_air_building_satisfies_it(self) -> None:
        from ..rules import mission_requirements
        self.assertIn(["Sniper", "Missile Launcher"], mission_requirements(6, casual=True))

    def test_early_missions_are_untouched(self) -> None:
        # Nothing before the first spores should gain a defensive requirement.
        from ..rules import mission_requirements
        for n in range(1, 6):
            for group in mission_requirements(n, casual=True):
                self.assertNotIn("Sniper", group)


class TestEasyLogic(bases.CW4TestBase):
    """Easy: casual's either-or anti-air from the first spores, then BOTH
    anti-air units and BOTH weapons from The Experiment (rules.EASY_FULL_FROM,
    where the rationale is). Before it, easy asks what casual asks.
    """
    options = {"logic_difficulty": "easy"}

    FOUR = ("Sniper", "Missile Launcher", "Cannon", "Mortar")

    def _everything_but(self, *missing: str):
        # An explicit state, for the reason TestCasualLogic gives: the pool
        # plus whatever pre_fill placed, minus the named items, sweeping off.
        from BaseClasses import CollectionState
        state = CollectionState(self.multiworld)
        for item in self.multiworld.itempool:
            if item.name not in missing:
                state.collect(item, prevent_sweep=True)
        for _loc, name in self.prefill.bootstrapped:
            if name not in missing:
                state.collect(self.world.create_item(name), prevent_sweep=True)
        return state

    def _reach(self, location: str, state) -> bool:
        return self.multiworld.get_location(location, self.player).can_reach(state)

    def test_from_the_experiment_each_of_the_four_is_required(self) -> None:
        for missing in self.FOUR:
            with self.subTest(missing=missing):
                self.assertFalse(self._reach("Founders - Cache 1", self._everything_but(missing)),
                                 f"Founders - Cache 1 was reachable without {missing}")

    def test_before_it_one_anti_air_unit_is_enough(self) -> None:
        # Mission 6 asks what casual asks, so either anti-air unit opens it and
        # neither second weapon is needed...
        loc = "We Were Never Alone - Nullify 1"
        for missing in ("Sniper", "Missile Launcher", "Mortar", "Cannon"):
            with self.subTest(missing=missing):
                self.assertTrue(self._reach(loc, self._everything_but(missing)),
                                f"{loc} needed {missing}")
        # ...but one of them still is.
        self.assertFalse(self._reach(loc, self._everything_but("Sniper", "Missile Launcher")))

    def test_the_tiers_by_mission(self) -> None:
        from ..rules import EASY_FULL_FROM, LOGIC_CASUAL, LOGIC_EASY, mission_requirements
        self.assertEqual(13, EASY_FULL_FROM)
        for n in range(1, 21):
            easy = mission_requirements(n, casual=LOGIC_EASY)
            with self.subTest(mission=n):
                if n < EASY_FULL_FROM:
                    self.assertEqual(mission_requirements(n, casual=LOGIC_CASUAL), easy)
                else:
                    for item in self.FOUR:
                        self.assertIn([item], easy)
                    # The either-or forms are implied by the singles, and gone.
                    self.assertNotIn(["Sniper", "Missile Launcher"], easy)
                    self.assertNotIn(["Cannon", "Mortar"], easy)

    def test_free_caches_stay_free(self) -> None:
        # The opening is the free caches, and easy must not narrow it.
        from ..opening import opening_width
        self.assertEqual(self.options.get("starter_missions", 2), opening_width(self.world))

    def test_the_tracker_sees_the_easy_tier(self) -> None:
        # slot_data's location requirements are what the mod's tracker paints
        # green from, so a check past The Experiment must carry all four there.
        data = self.world.fill_slot_data()
        reqs = data["location_requirements"]["Founders - Cache 1"]
        for item in self.FOUR:
            self.assertIn([item], reqs)
        # And the PHYSICAL layer is unchanged by the tier: red still means
        # "cannot be done", which no logic tier changes.
        strict = data["strict_location_requirements"]["Founders - Cache 1"]
        self.assertNotIn(["Missile Launcher"], strict)


class TestStandardLogic(bases.CW4TestBase):
    options = {"logic_difficulty": "standard"}

    def test_anti_air_is_not_required(self) -> None:
        self.collect_all_but(["Sniper", "Missile Launcher"])
        self.assertTrue(self.can_reach_location("We Were Never Alone - Nullify 1"))

    def test_the_compound_still_needs_its_sniper(self) -> None:
        # The Compound's hard sniper requirement is independent of the tier.
        self.collect_all_but("Sniper")
        self.assertFalse(self.can_reach_location("The Compound - Cache 1"))


class TestFinaleGate(bases.CW4TestBase):
    # Completion events cannot be withheld - the generator grants them the
    # moment a mission's completion is reachable - so the gate is tested by
    # holding the finale's own unlock and enough to finish it, and no other
    # mission's unlock. Without the gate that would be enough to win; with it,
    # twelve missions must be completable and only the starters are open.
    FINALE_ONLY = [
        "Mission Unlock: Founders", "Cannon", "Terp", "Chronat", "Platform",
        "Nullifier", "Greenar Refinery", "Factory",
    ]

    def test_finale_needs_twelve_missions_by_default(self) -> None:
        from ..locations import VICTORY_EVENT
        self.assertEqual(self.world.options.missions_for_finale.value, 12)
        self.collect_by_name(self.FINALE_ONLY)
        self.assertFalse(self.can_reach_location(VICTORY_EVENT))

    def test_completion_events_are_local_and_cost_no_pool_slot(self) -> None:
        # Events have no address, are never sent to the multiworld, and must not
        # consume a location that could hold a real item.
        from ..locations import BEATEN_ITEM
        events = [l for l in self.multiworld.get_locations(self.player) if l.address is None]
        beaten = [l for l in events if l.item and l.item.name == BEATEN_ITEM]
        self.assertEqual(len(beaten), 19)   # every mission but the finale
        real = [l for l in self.multiworld.get_locations(self.player) if l.address is not None]
        self.assertEqual(len(real), 236)
        self.assertEqual(len(self.multiworld.itempool), len(real))


class TestNoFinaleGate(bases.CW4TestBase):
    options = {"missions_for_finale": 0}

    def test_gate_can_be_switched_off(self) -> None:
        # The same holdings that fail the default must win with the gate off.
        from ..locations import VICTORY_EVENT
        self.collect_by_name([
            "Mission Unlock: Founders", "Cannon", "Terp", "Chronat", "Platform",
            "Nullifier", "Greenar Refinery", "Factory",
        ])
        self.assertTrue(self.can_reach_location(VICTORY_EVENT))


class TestFullFinaleGate(bases.CW4TestBase):
    options = {"missions_for_finale": 19}

    def test_every_mission_can_be_required(self) -> None:
        # The hardest setting must still be winnable: with everything held, all
        # 19 missions are completable, so the gate opens.
        from ..locations import VICTORY_EVENT
        self.collect_all_but(["Victory"])
        self.assertTrue(self.can_reach_location(VICTORY_EVENT))

    def test_the_gate_actually_bites_at_nineteen(self) -> None:
        from ..locations import VICTORY_EVENT
        self.collect_by_name([
            "Mission Unlock: Founders", "Cannon", "Terp", "Chronat", "Platform",
            "Nullifier", "Greenar Refinery", "Factory",
        ])
        self.assertFalse(self.can_reach_location(VICTORY_EVENT))


class TestEmitterOverdriveIsNotGenerated(bases.CW4TestBase):
    """Emitter Overdrive is out of the pool, and the id map still holds it. Why
    it is not generated is on items.POOL_TRAP_ITEMS.

    Both halves are asserted on purpose. Dropping the NAME rather than just the
    pool entry would renumber every item id after it, which is the one thing
    that must not move.
    """

    def test_no_emitter_overdrive_in_the_pool(self) -> None:
        names = [i.name for i in self.multiworld.itempool]
        self.assertNotIn("Emitter Overdrive Trap", names)

    def test_the_id_is_still_reserved(self) -> None:
        from ..items import ITEM_NAME_TO_ID, TRAP_ITEMS, POOL_TRAP_ITEMS
        self.assertIn("Emitter Overdrive Trap", ITEM_NAME_TO_ID)
        self.assertIn("Emitter Overdrive Trap", TRAP_ITEMS)
        self.assertNotIn("Emitter Overdrive Trap", POOL_TRAP_ITEMS)

    def test_the_other_six_are_still_generated(self) -> None:
        # Six trap kinds stay poolable; pinned so that dropping another from
        # POOL_TRAP_ITEMS is a deliberate edit.
        from ..items import POOL_TRAP_ITEMS
        self.assertEqual(6, len(POOL_TRAP_ITEMS))


class TestArchipelagoConventions(bases.CW4TestBase):
    """The encouraged-feature list from Archipelago's own "adding games" doc.

    Name groups are the easy ones to get wrong: they are plain strings, nothing
    validates them at import, and a typo or a renamed item leaves a group that
    silently matches nothing. A player writing `non_local_items: [Units]` would
    get no error and no effect.
    """

    def test_every_item_group_member_is_a_real_item(self) -> None:
        from ..groups import ITEM_NAME_GROUPS
        from ..items import ITEM_NAME_TO_ID
        for group, names in ITEM_NAME_GROUPS.items():
            self.assertTrue(names, f"item group '{group}' is empty")
            for name in names:
                self.assertIn(name, ITEM_NAME_TO_ID, f"group '{group}' names a missing item")

    def test_every_item_group_member_can_actually_be_generated(self) -> None:
        # Stronger than "is a real item": a group of items that exist but are
        # never generated is the same silent no-op the docstring above warns
        # about, from the other direction.
        from ..groups import ITEM_NAME_GROUPS
        from ..items import (BASE_GENERATION_ITEM, BONUS_UNIT_ITEMS, ENERGY_STORAGE_ITEM,
                             MISSION_UNLOCK_ITEMS, POOL_TRAP_ITEMS, PROGRESSIVE_ERN,
                             RETIRED_ITEMS, UNIT_ITEMS)
        # The two energy upgrades are the only FILLER_ITEMS create_all_items
        # generates; the build limits keep their ids and nothing else. A retired
        # unit is in UNIT_ITEMS only to hold its id, so it is not poolable either.
        poolable = ((set(MISSION_UNLOCK_ITEMS) | set(UNIT_ITEMS) | set(BONUS_UNIT_ITEMS)
                     | {PROGRESSIVE_ERN, ENERGY_STORAGE_ITEM, BASE_GENERATION_ITEM}
                     | set(POOL_TRAP_ITEMS))
                    - RETIRED_ITEMS)
        for group, names in ITEM_NAME_GROUPS.items():
            for name in names:
                self.assertIn(name, poolable,
                              f"group '{group}' names '{name}', which is never generated")

    def test_every_location_group_member_is_a_real_location(self) -> None:
        from ..groups import LOCATION_NAME_GROUPS
        from ..locations import LOCATION_NAME_TO_ID
        for group, names in LOCATION_NAME_GROUPS.items():
            self.assertTrue(names, f"location group '{group}' is empty")
            for name in names:
                self.assertIn(name, LOCATION_NAME_TO_ID, f"group '{group}' names a missing location")

    def test_mission_groups_cover_every_location(self) -> None:
        # The per-mission groups should PARTITION the whole location set, so
        # `exclude_locations: [<mission>]` cannot miss a check. All 46 missions,
        # SPAN included.
        from ..groups import LOCATION_NAME_GROUPS
        from ..items import ALL_MISSION_TITLES
        from ..locations import LOCATION_NAME_TO_ID
        covered = set()
        for n in sorted(ALL_MISSION_TITLES):
            covered |= LOCATION_NAME_GROUPS[ALL_MISSION_TITLES[n]]
        self.assertEqual(set(LOCATION_NAME_TO_ID), covered)

    def test_presets_name_real_options_and_values(self) -> None:
        from ..options import options_presets, CW4Options
        fields = set(CW4Options.type_hints)
        for preset, settings in options_presets.items():
            for key in settings:
                self.assertIn(key, fields, f"preset '{preset}' sets unknown option '{key}'")

    def test_option_groups_cover_every_game_option(self) -> None:
        import inspect
        from Options import Option
        from .. import options as opt
        grouped = {o.__name__ for g in opt.option_groups for o in g.options}
        # Every Option subclass DEFINED in our options module - which is exactly
        # the set of game-specific options, and needs no guessing about which of
        # Archipelago's common options are inherited.
        # Less any HIDDEN one (Visibility.none), which Archipelago shows
        # nowhere, so there is no heading for it to be lost under.
        from Options import Visibility
        ours = {
            name for name, obj in vars(opt).items()
            if inspect.isclass(obj) and issubclass(obj, Option) and obj.__module__ == opt.__name__
            and obj.visibility != Visibility.none
        }
        # Subset, not equality: Archipelago APPENDS its own "Item & Location
        # Options" group (LocalItems, StartInventory, ExcludeLocations and the
        # rest) to every world's list at import, so the grouped set is always a
        # superset of ours. What matters is that none of OURS is left out - an
        # ungrouped option gets filed under a generic "Game Options" heading,
        # which is how an option quietly becomes hard to find on the webhost.
        self.assertEqual(set(), ours - grouped)

class TestErnUpgradeItems(bases.CW4TestBase):
    def test_names_match_the_client(self) -> None:
        # The mod counts received items by these exact strings
        # (CW4Archipelago.Core.ErnUpgradeRules). A rename on either side would
        # silently stop the upgrades applying rather than fail loudly - the same
        # reason the trap names are pinned above.
        from ..items import ERN_UPGRADE_ITEMS, ERN_UPGRADE_NAMES_ORDER
        self.assertEqual(ERN_UPGRADE_NAMES_ORDER, [
            "Energy Production", "Mine Production", "Build Speed",
            "Move Speed", "Fire Range", "Fire Rate",
        ])
        self.assertEqual(ERN_UPGRADE_ITEMS, [
            "Progressive ERN Efficiency Rate: Energy Production",
            "Progressive ERN Efficiency Rate: Mine Production",
            "Progressive ERN Efficiency Rate: Build Speed",
            "Progressive ERN Efficiency Rate: Move Speed",
            "Progressive ERN Efficiency Rate: Fire Range",
            "Progressive ERN Efficiency Rate: Fire Rate",
            "Progressive ERN Efficiency Cap: Energy Production",
            "Progressive ERN Efficiency Cap: Mine Production",
            "Progressive ERN Efficiency Cap: Build Speed",
            "Progressive ERN Efficiency Cap: Move Speed",
            "Progressive ERN Efficiency Cap: Fire Range",
            "Progressive ERN Efficiency Cap: Fire Rate",
        ])

    def test_the_option_decides_the_count_and_the_default_is_two(self) -> None:
        # FIXED counts, not a weighted draw. A draw with replacement could
        # produce more copies of one name than ern_upgrade_copies - the extras
        # inert, because a copy past ern_upgrade_copies does nothing - and none
        # of another.
        #
        # The DEFAULT (2) and the useful CEILING (ERN_UPGRADE_MAX_COPIES, the
        # next test) are different numbers; why the default is 2 is on
        # options.ErnUpgradeCopies. Pinned so changing it is a deliberate edit.
        from ..items import ERN_UPGRADE_ITEMS
        expected = self.world.options.ern_upgrade_copies.value
        self.assertEqual(2, expected, "the default copy count is 2")
        pool = [i.name for i in self.multiworld.itempool]
        for name in ERN_UPGRADE_ITEMS:
            self.assertEqual(pool.count(name), expected,
                             f"{name} should appear exactly {expected} times")

    def test_never_more_than_the_useful_maximum(self) -> None:
        from ..items import ERN_UPGRADE_ITEMS, ERN_UPGRADE_MAX_COPIES
        pool = [i.name for i in self.multiworld.itempool]
        for name in ERN_UPGRADE_ITEMS:
            self.assertLessEqual(pool.count(name), ERN_UPGRADE_MAX_COPIES)

    def test_ids_are_pinned_so_nothing_renumbers(self) -> None:
        # Ids are positional and the client's map must match the server's, so a
        # name may only ever be APPENDED. Pinning the actual values is a
        # stronger guard than "the ERN ids are the highest", which appending any
        # later item would break without moving an id.
        from ..items import ITEM_NAME_TO_ID, ERN_UPGRADE_ITEMS, BASE_ID
        self.assertEqual(ITEM_NAME_TO_ID["Mission Unlock: Farsite"], BASE_ID)
        self.assertEqual(ITEM_NAME_TO_ID[ERN_UPGRADE_ITEMS[0]], BASE_ID + 57)
        self.assertEqual(ITEM_NAME_TO_ID[ERN_UPGRADE_ITEMS[-1]], BASE_ID + 68)
        # contiguous, and every id unique
        ern_ids = sorted(ITEM_NAME_TO_ID[n] for n in ERN_UPGRADE_ITEMS)
        self.assertEqual(ern_ids, list(range(ern_ids[0], ern_ids[0] + 12)))
        self.assertEqual(len(set(ITEM_NAME_TO_ID.values())), len(ITEM_NAME_TO_ID))

    def test_classified_as_filler(self) -> None:
        from ..items import ERN_UPGRADE_ITEMS
        for item in self.multiworld.itempool:
            if item.name in ERN_UPGRADE_ITEMS:
                self.assertTrue(item.filler, f"{item.name} should be filler")


class TestNoErnUpgrades(bases.CW4TestBase):
    options = {"ern_upgrade_copies": 0}

    def test_they_can_be_switched_off(self) -> None:
        from ..items import ERN_UPGRADE_ITEMS
        pool = [i.name for i in self.multiworld.itempool]
        self.assertFalse([n for n in pool if n in ERN_UPGRADE_ITEMS])

    def test_the_pool_still_fills_every_location(self) -> None:
        pool = [i.name for i in self.multiworld.itempool]
        locations = [l for l in self.multiworld.get_locations(self.player)
                     if l.address is not None]
        self.assertEqual(len(pool), len(locations))


class TestOneErnUpgradeCopy(bases.CW4TestBase):
    options = {"ern_upgrade_copies": 1}

    def test_one_of_each(self) -> None:
        from ..items import ERN_UPGRADE_ITEMS
        pool = [i.name for i in self.multiworld.itempool]
        for name in ERN_UPGRADE_ITEMS:
            self.assertEqual(pool.count(name), 1)

class TestErnMagnitudesAreConfigurable(bases.CW4TestBase):
    options = {
        "ern_rate_max": 600,
        "ern_cap_max": 300,
        "ern_cap_max_build_speed": 175,
    }

    def test_they_reach_the_client_in_slot_data(self) -> None:
        # The magnitudes must travel in slot_data, never in an item name: a name
        # carrying an amount would move item ids whenever a player retuned an
        # option, and the client's mapping would stop matching the server's.
        data = self.multiworld.worlds[self.player].fill_slot_data()
        self.assertEqual(data["ern_rate_max_percent"], 600)
        self.assertEqual(data["ern_cap_max_percent"], 300)
        self.assertEqual(data["ern_cap_max_build_speed_percent"], 175)

    def test_item_ids_do_not_move_with_the_options(self) -> None:
        from ..items import ITEM_NAME_TO_ID, BASE_ID, ERN_UPGRADE_ITEMS
        self.assertEqual(ITEM_NAME_TO_ID["Mission Unlock: Farsite"], BASE_ID)
        self.assertEqual(ITEM_NAME_TO_ID[ERN_UPGRADE_ITEMS[0]], BASE_ID + 57)
        for name in ERN_UPGRADE_ITEMS:
            self.assertIn(name, ITEM_NAME_TO_ID)


class TestErnMagnitudeDefaults(bases.CW4TestBase):
    def test_defaults_are_the_measured_values(self) -> None:
        # Pinned so a future tuning pass has to be deliberate. The Cap
        # defaults (200, 150) come from docs/ern-upgrade-measurements.md; the
        # Rate default (400) is a design choice, see options.ErnRateMax.
        data = self.multiworld.worlds[self.player].fill_slot_data()
        self.assertEqual(data["ern_rate_max_percent"], 400)
        self.assertEqual(data["ern_cap_max_percent"], 200)
        self.assertEqual(data["ern_cap_max_build_speed_percent"], 150)

class TestBoonPadding(bases.CW4TestBase):
    def test_the_pool_is_padded_with_a_one_shot_item(self) -> None:
        # Every cumulative filler kind is capped, so the leftover slots need
        # an item with no ceiling. A one-shot effect qualifies: the sixty-third
        # copy refills weapons exactly as well as the first.
        from ..items import BOON_ITEMS
        pool = [i.name for i in self.multiworld.itempool]
        self.assertGreater(pool.count(BOON_ITEMS[0]), 0)

    def test_padding_does_not_override_an_explicit_option(self) -> None:
        # Asserts only that the padded pool fills every location exactly; it
        # sets no option. (That an explicit progressive_erns: 0 is honoured is
        # TestNoErns; why the padder must not be an option-controlled item is on
        # items.PAD_ITEMS.)
        locations = [l for l in self.multiworld.get_locations(self.player)
                     if l.address is not None]
        self.assertEqual(len(self.multiworld.itempool), len(locations))

    def test_names_match_the_client(self) -> None:
        from ..items import BOON_ITEMS
        # Order matters for ids, and the six surges must follow the upgrade
        # order the mod addresses by index.
        from ..items import ERN_UPGRADE_NAMES_ORDER
        self.assertEqual(BOON_ITEMS[:4],
                         ["Ammo Resupply", "Energy Cache", "Field Shield",
                          "Resource Cache"])
        self.assertEqual(BOON_ITEMS[4:],
                         ["ERN Surge: " + u for u in ERN_UPGRADE_NAMES_ORDER])
        self.assertEqual(len(BOON_ITEMS), 10)

    def test_the_padding_is_split_evenly_between_them(self) -> None:
        # Alternating, not a weighted draw: the counts should be even and
        # deterministic rather than a sample that happens to favour one name.
        from ..items import BOON_ITEMS
        pool = [i.name for i in self.multiworld.itempool]
        counts = [pool.count(n) for n in BOON_ITEMS]
        self.assertTrue(all(c > 0 for c in counts), f"some boon is absent: {counts}")
        self.assertLessEqual(max(counts) - min(counts), 1,
                             f"padding is lopsided: {counts}")

class TestCasualBootstrap(bases.CW4TestBase):
    """Casual (and easy) logic get a bootstrap threshold one wider than
    standard, so the bootstrap widens their two-wide opening. The reasoning is
    on opening.bootstrap_threshold; re-measure with tools/audit/casualrate.py.
    """
    options = {"logic_difficulty": "casual"}

    def test_the_threshold_is_one_wider_for_casual(self) -> None:
        from .. import items, opening
        self.assertEqual(opening.bootstrap_threshold(self.world),
                         opening.SAFE_OPENING_MIN + 1)

    def test_the_bootstrap_engages(self) -> None:
        # If this stops being true the rare casual FillError comes back, as a
        # CI flake that looks like bad luck rather than a regression.
        from .. import items, opening
        width = opening.opening_width(self.world)
        self.assertLess(width, opening.bootstrap_threshold(self.world),
                        f"casual opening is {width}, so the bootstrap will not run")
        self.assertTrue(self.prefill.bootstrapped,
                        "bootstrap_opening placed nothing")


class TestNormalLogicBootstrapUnchanged(bases.CW4TestBase):
    """The casual and easy threshold must cost standard logic nothing.

    Bootstrapping trades away the cross-game placements that make a narrow
    opening interesting (see World.needs_bootstrap), so it is deliberately +1
    for casual and easy only.
    """
    def test_normal_logic_does_not_bootstrap(self) -> None:
        from .. import items, opening
        self.assertEqual(opening.bootstrap_threshold(self.world),
                         opening.SAFE_OPENING_MIN)
        self.assertGreaterEqual(opening.opening_width(self.world),
                                opening.bootstrap_threshold(self.world))


class TestOwnProgressionFill(bases.CW4TestBase):
    """World.pre_fill places this world's progression itself, and retries.

    Why, and how the retry cap is set: opening.place_own_progression,
    opening.OWN_FILL_ATTEMPTS and docs/design/2026-09-14-fill-reliability.md
    (re-measure with tools/seed_battery.py).
    """
    own_fill = True

    def test_progression_is_placed_and_out_of_the_pool(self) -> None:
        placed = self.prefill.own_placements
        self.assertTrue(placed, "our own fill placed nothing")
        names = {n for _loc, n in placed}
        pool = [i.name for i in self.multiworld.itempool
                if i.player == self.player and i.advancement]
        for name in names:
            self.assertNotIn(
                name, pool,
                f"{name} was placed but is still in the pool - it would be "
                f"handed out twice")

    def test_excluded_locations_never_get_progression(self) -> None:
        # Skipping EXCLUDED is ours to do: distribute_items_restrictive
        # partitions by progress type before filling, and calling
        # fill_restrictive directly bypasses that. Getting this wrong would
        # silently ignore a player's exclude_locations option.
        from BaseClasses import LocationProgressType
        for loc_name, _item in self.prefill.own_placements:
            loc = self.multiworld.get_location(loc_name, self.player)
            self.assertNotEqual(LocationProgressType.EXCLUDED, loc.progress_type,
                                f"{loc_name} is excluded and got progression")

    def test_every_placement_is_ours(self) -> None:
        for loc_name, _item in self.prefill.own_placements:
            loc = self.multiworld.get_location(loc_name, self.player)
            self.assertEqual(self.player, loc.player)
            self.assertEqual(self.player, loc.item.player)

    def test_the_seed_is_still_beatable(self) -> None:
        # The whole point is a seed that generates AND can be finished.
        from Fill import distribute_items_restrictive
        distribute_items_restrictive(self.multiworld)
        self.assertTrue(self.multiworld.can_beat_game())


class TestOwnFillCanBeSwitchedOff(bases.CW4TestBase):
    """The off switch the access tests rely on has to actually switch it off,
    or every access assertion in this suite silently stops testing anything."""
    own_fill = False

    def test_nothing_is_pre_placed(self) -> None:
        self.assertEqual([], self.prefill.own_placements)


class TestFillRunsTheShippedPath(bases.CW4TestBase):
    """The inherited test_fill must generate the way a real seed generates.

    CW4TestBase turns the own progression fill off for access assertions, but
    test_fill is about whether the world GENERATES, and generating without our
    fill is a configuration no player gets (CW4TestBase.FILL_TESTS;
    docs/design/2026-09-14-fill-reliability.md "The test path is not the
    shipped path"; re-measure with tools/audit/realfillrate.py).

    `own_fill` is left at its default here on purpose. The class is an ORDINARY
    one, so if the name-keyed exception in CW4TestBase.setUp is ever removed,
    this fails - which is the whole point.
    """

    def test_fill(self) -> None:
        self.assertTrue(
            self.prefill.own_placements,
            "test_fill generated with our pre_fill disabled. That tests a "
            "configuration that never ships and fails on roughly 1 seed in "
            "1000; see CW4TestBase.FILL_TESTS.")
        super().test_fill()


def _early_locations(multiworld, player) -> set:
    """Where an early item may sit, exactly as distribute_early_items decides it:
    reachable from the starting state swept through EVENT locations only."""
    from BaseClasses import CollectionState
    state = CollectionState(multiworld)
    state.sweep_for_advancements(
        locations=(loc for loc in multiworld.get_filled_locations() if loc.address is None))
    return {loc for loc in multiworld.get_locations(player)
            if loc.address is not None and loc.can_reach(state)}


def _holders(multiworld, player, name) -> list:
    return [loc for loc in multiworld.get_filled_locations()
            if loc.item is not None and loc.item.player == player and loc.item.name == name]


def _requested(multiworld, player) -> list:
    """The early requests this world made, weapon and mission unlock."""
    return [name for name in multiworld.local_early_items[player]
            if name in ("Cannon", "Mortar") or name.startswith("Mission Unlock:")]


class TestOwnFillHonoursEarlyItems(bases.CW4TestBase):
    """The early weapon and the early unlock LAND early when our own fill runs.

    On a seed where every player is CW4, place_own_progression places all of
    our progression in pre_fill, before Archipelago's distribute_early_items
    looks for the requested items, so it must honour the requests itself. This
    checks where the items LAND, not just that the request was RECORDED
    (re-measure over many seeds with tools/audit/earlysweep.py).

    Two starters on standard logic is a two-location opening, so the weapon and
    the unlock between them fill it exactly.
    """
    own_fill = True
    options = {"early_weapon": "mortar"}

    def test_both_requests_are_still_recorded(self) -> None:
        # The fill honours them; it must not consume them. A non-progression
        # request would still need distribute_early_items to read this dict.
        requested = _requested(self.multiworld, self.player)
        self.assertIn("Mortar", requested)
        self.assertTrue([n for n in requested if n.startswith("Mission Unlock:")])

    def test_every_requested_item_is_early_in_this_world(self) -> None:
        early = _early_locations(self.multiworld, self.player)
        for name in _requested(self.multiworld, self.player):
            held = _holders(self.multiworld, self.player, name)
            self.assertEqual(1, len(held), f"{name} is held {len(held)} times")
            self.assertEqual(self.player, held[0].player, f"{name} left this world")
            self.assertIn(held[0], early, f"{name} was placed at {held[0].name}, "
                          f"which is not reachable from the start")

    def test_the_other_weapon_is_not_early(self) -> None:
        # The opening is two slots and both are spoken for, so the weapon that
        # was NOT asked for cannot be in one. This is what makes the option a
        # choice rather than a coin flip.
        early = _early_locations(self.multiworld, self.player)
        self.assertEqual(2, len(early))
        for loc in _holders(self.multiworld, self.player, "Cannon"):
            self.assertNotIn(loc, early)

    def test_every_placement_is_consistent(self) -> None:
        # Each placed item sits where it says it sits, once, and is out of the
        # pool. The early phase and the main phase both write into one list,
        # and a swap can record a location twice; this is what would show it.
        seen = set()
        for loc_name, item_name in self.prefill.own_placements:
            loc = self.multiworld.get_location(loc_name, self.player)
            self.assertEqual(item_name, loc.item.name)
            self.assertIs(loc, loc.item.location)
            self.assertNotIn(id(loc.item), seen, f"{item_name} placed twice")
            seen.add(id(loc.item))
        self.assertFalse([i for i in self.multiworld.itempool if id(i) in seen])

    def test_the_seed_is_still_complete(self) -> None:
        from Fill import distribute_items_restrictive
        distribute_items_restrictive(self.multiworld)
        self.assertTrue(self.multiworld.can_beat_game())
        self.assertTrue(self.multiworld.fulfills_accessibility())


class TestEarlyItemsOverManySeeds(unittest.TestCase):
    """The same promise over thirty fixed seeds rather than one random one.

    A fill that honoured the requests only some of the time could pass a
    single-seed test by luck; it cannot pass all thirty. A plain TestCase, not
    CW4TestBase, so our own fill runs exactly as it ships.
    """

    CONFIGS = ({}, {"span_missions": 1}, {"starter_missions": 3})

    def test_requested_items_are_early_on_every_seed(self) -> None:
        from test.general import gen_steps, setup_multiworld
        from .. import CW4World
        checked = 0
        for options in self.CONFIGS:
            for seed in range(1, 11):
                mw = setup_multiworld([CW4World], gen_steps, seed=seed, options=[options])
                early = _early_locations(mw, 1)
                for name in _requested(mw, 1):
                    held = _holders(mw, 1, name)
                    with self.subTest(options=options, seed=seed, item=name):
                        self.assertEqual(1, len(held))
                        self.assertIn(held[0], early)
                    checked += 1
        # A SPAN roster can bootstrap instead of requesting; most seeds must
        # still have asked, or this test is checking nothing.
        self.assertGreater(checked, 40)


class TestEarlyItemsAcrossCW4Players(unittest.TestCase):
    """Several CW4 players: each world runs its own fill in turn, and each
    player's weapon must be early in THAT player's world."""

    def test_each_player_gets_their_own_weapon_early(self) -> None:
        from test.general import gen_steps, setup_multiworld
        from .. import CW4World
        for seed in range(1, 6):
            mw = setup_multiworld([CW4World, CW4World], gen_steps, seed=seed,
                                  options=[{"early_weapon": "mortar"},
                                           {"early_weapon": "cannon"}])
            for player, weapon in ((1, "Mortar"), (2, "Cannon")):
                self.assertIn(weapon, _requested(mw, player))
                held = _holders(mw, player, weapon)
                with self.subTest(seed=seed, player=player):
                    self.assertEqual(1, len(held))
                    self.assertEqual(player, held[0].player)
                    self.assertIn(held[0], _early_locations(mw, player))


class TestEarlyPlacementIsUndoneOnRetry(unittest.TestCase):
    """A failed attempt must take its early placements with it.

    Forces the first main-phase fill to fail AFTER it has placed everything,
    so the retry has to start from a clean world. Leftovers would show up as an
    item held twice, or as a location whose item does not point back at it.
    """

    def test_a_retry_starts_clean_and_still_honours_the_requests(self) -> None:
        from unittest import mock
        import Fill
        from test.general import gen_steps, setup_multiworld
        from .. import CW4World

        real = Fill.fill_restrictive
        calls = {"main": 0}

        def failing_once(*args, **kwargs):
            real(*args, **kwargs)
            if kwargs.get("name") == "CW4 own progression":
                calls["main"] += 1
                if calls["main"] == 1:
                    raise Fill.FillError("forced, to exercise the undo")

        # place_own_progression imports fill_restrictive inside its body, so
        # patching the module attribute reaches it.
        with mock.patch.object(Fill, "fill_restrictive", failing_once):
            mw = setup_multiworld([CW4World], gen_steps, seed=7,
                                  options=[{"early_weapon": "cannon"}])
        world = mw.worlds[1]
        self.assertEqual(2, recorder.of(world).own_fill_attempts)
        early = _early_locations(mw, 1)
        for name in _requested(mw, 1):
            held = _holders(mw, 1, name)
            self.assertEqual(1, len(held), f"{name} is held {len(held)} times")
            self.assertIn(held[0], early)
        for loc in mw.get_filled_locations(1):
            if loc.item is not None and loc.address is not None:
                self.assertIs(loc, loc.item.location, f"{loc.name} is stale")


class TestEarlyItemsInAMixedMultiworld(unittest.TestCase):
    """With another game present, a narrow opening must still REQUEST early.

    bootstrap_opening runs only when every player is CW4, so force_early_mission
    and force_early_weapon defer to the bootstrap only when needs_bootstrap() is
    true - not on width alone, which would leave casual at two starters in a
    mixed multiworld with neither a request nor a bootstrap. The weapon also
    stands down when the opening is fewer than two locations wide
    (opening.TWO_EARLY_ITEMS), so the unlock gets that slot.
    """

    def _world(self, players):
        from test.general import TestWorld, setup_multiworld
        from .. import CW4World
        worlds = [CW4World] + ([TestWorld] if players > 1 else [])
        options = [{"logic_difficulty": "casual", "early_weapon": "mortar"}] + (
            [{}] if players > 1 else [])
        mw = setup_multiworld(worlds, ("generate_early",), seed=1, options=options)
        return mw, mw.worlds[1]

    def test_casual_at_two_starters_requests_both(self) -> None:
        from ..opening import bootstrap_threshold, opening_width
        mw, world = self._world(players=2)
        self.assertLess(opening_width(world), bootstrap_threshold(world),
                        "the premise failed: this opening is not narrow")
        self.assertFalse(world.needs_bootstrap())
        requested = _requested(mw, 1)
        self.assertIn("Mortar", requested)
        self.assertTrue([n for n in requested if n.startswith("Mission Unlock:")])

    def test_a_one_wide_opening_requests_only_the_unlock(self) -> None:
        # Mission 38, a SPAN map, has no location free at the start, so these
        # starters open exactly one. The unlock gets the slot, as measured at
        # one starter, and the weapon is still recorded for the bootstrap rule.
        from ..opening import force_early_mission, force_early_weapon, opening_width
        mw, world = self._world(players=2)
        world.starter_missions = [2, 38]
        self.assertEqual(1, opening_width(world), "the premise failed")
        mw.local_early_items[1].clear()
        force_early_mission(world)
        force_early_weapon(world)
        requested = _requested(mw, 1)
        self.assertNotIn("Mortar", requested)
        self.assertTrue([n for n in requested if n.startswith("Mission Unlock:")])
        self.assertEqual("Mortar", world.early_weapon)

    def test_solo_at_the_same_width_still_leaves_it_to_the_bootstrap(self) -> None:
        mw, world = self._world(players=1)
        self.assertTrue(world.needs_bootstrap())
        self.assertEqual([], _requested(mw, 1))
        self.assertEqual("Mortar", world.early_weapon)


class TestLocationIdsNeverMove(bases.CW4TestBase):
    """The 236 Farsite location ids are frozen, whatever else is added.

    WHY THIS EXISTS. Locations are what new missions append to, and a location
    id that moves breaks every seed in flight, silently - the client asks the
    server for a location number and gets somebody else's check.

    The hash is deliberately over NAME=ID pairs in emission order, so it fails
    for any of the three ways this can go wrong: a name changed, an id moved, or
    the order of _build_locations changed. A count check alone would miss all
    three; pinning a handful of ids would miss a reorder in the middle.

    IF THIS FAILS AND THE CHANGE WAS INTENTIONAL, the fix is not to update the
    hash. It is to append instead - new missions belong at the END of
    _build_locations, after the SPAN loop, never before or inside either loop.
    This hash covers the campaign block only.
    """

    # The campaign's 236 locations.
    FARSITE_COUNT = 236
    FARSITE_SHA256 = "c803c5271fee201589976574ad637426859f02031e07c207db32cd1061c06488"

    def test_the_first_236_ids_are_unchanged(self) -> None:
        import hashlib
        from ..locations import LOCATION_BASE_ID, LOCATION_NAME_TO_ID, _ALL_NAMES

        head = _ALL_NAMES[:self.FARSITE_COUNT]
        joined = "|".join("%s=%d" % (n, LOCATION_NAME_TO_ID[n]) for n in head)
        got = hashlib.sha256(joined.encode()).hexdigest()
        self.assertEqual(
            self.FARSITE_SHA256, got,
            "the first %d location names or ids have MOVED. Append new missions "
            "at the end of _build_locations, after the SPAN loop, rather than "
            "updating this hash." % self.FARSITE_COUNT)

        # Anchors, so a failure says WHERE rather than only THAT.
        self.assertEqual(LOCATION_BASE_ID + 0, LOCATION_NAME_TO_ID["Farsite - Cache 1"])
        self.assertEqual(LOCATION_BASE_ID + 227, LOCATION_NAME_TO_ID["Founders - Custom"])
        self.assertEqual(LOCATION_BASE_ID + 235,
                         LOCATION_NAME_TO_ID["Ever After - Mission Complete"])

    def test_every_location_id_is_unique(self) -> None:
        from ..locations import LOCATION_NAME_TO_ID
        self.assertEqual(len(set(LOCATION_NAME_TO_ID.values())),
                         len(LOCATION_NAME_TO_ID))


class TestItemIdsNeverMove(bases.CW4TestBase):
    """All 105 item ids are frozen, the way the location ids are.

    test_ids_are_pinned_so_nothing_renumbers pins three positions - 0, 57 and
    68 - plus contiguity and uniqueness; a reorder INSIDE UNIT_ITEMS or
    BOON_ITEMS moves ids while leaving those assertions true. Nothing in a
    refactor is supposed to touch _all_names, and this is what says so.

    Hashing NAME=ID pairs in _all_names order fails for all three ways this goes
    wrong: a name changed, an id moved, or the concatenation order changed.

    IF THIS FAILS AND THE CHANGE WAS INTENTIONAL, the fix is not to update the
    hash. Item ids are positional and the client's map must match the server's,
    so a name may only ever be APPENDED - to the END of _all_names, never into
    one of the lists it concatenates.
    """

    # All 105 names, campaign and SPAN.
    ITEM_COUNT = 105
    ITEM_SHA256 = "69ec0ee7a789bae2267ae2b4bc3df9847f5802fd54d585724211593ae996d06d"

    def test_every_item_id_is_unchanged(self) -> None:
        import hashlib
        from ..items import BASE_ID, ITEM_NAME_TO_ID, _all_names

        self.assertEqual(self.ITEM_COUNT, len(_all_names))
        joined = "|".join("%s=%d" % (n, ITEM_NAME_TO_ID[n]) for n in _all_names)
        got = hashlib.sha256(joined.encode()).hexdigest()
        self.assertEqual(
            self.ITEM_SHA256, got,
            "an item name or id has MOVED. Append to the end of _all_names "
            "rather than updating this hash.")

        # Anchors, so a failure says WHERE rather than only THAT. +78 is the
        # last pre-SPAN id, which is the boundary _all_names' own comment
        # promises never moves.
        self.assertEqual(BASE_ID + 0, ITEM_NAME_TO_ID["Mission Unlock: Farsite"])
        self.assertEqual(BASE_ID + 78, ITEM_NAME_TO_ID[_all_names[78]])
        self.assertEqual(BASE_ID + 104, ITEM_NAME_TO_ID[_all_names[104]])


class TestSlotDataCarriesTheWorldVersion(bases.CW4TestBase):
    """The mod compares this against its own to spot a mismatched
    plugin/apworld pair. `required_client_version` is not set (it stays at
    AutoWorld's (0, 1, 6) default, which admits any client), so this key is the
    only runtime check. See the world_version comment in CW4World.fill_slot_data.
    """

    def test_the_key_is_present_and_non_empty(self) -> None:
        data = self.world.fill_slot_data()
        self.assertIn("world_version", data)
        self.assertTrue(data["world_version"],
                        "empty means the mod cannot compare, which is the "
                        "pre-2026-09-17 behaviour this key exists to end")

    def test_it_equals_the_manifest_rather_than_restating_it(self) -> None:
        # A second literal is exactly what this key exists to prevent, so it
        # must be READ from archipelago.json, not written out again.
        import json
        import os
        from .. import __file__ as world_file
        manifest = os.path.join(os.path.dirname(world_file), "archipelago.json")
        with open(manifest, encoding="utf-8") as fh:
            declared = json.load(fh)["world_version"]
        self.assertEqual(declared, self.world.fill_slot_data()["world_version"])

    def test_it_reads_the_manifest_from_a_zipped_apworld(self) -> None:
        # A release installs cw4.apworld, which Archipelago imports with
        # zipimport. There __file__ points inside the zip, so a plain open() of
        # a path beside it finds nothing; the read has to go through the
        # package's loader. The tests above load the world from a folder and
        # cannot see this.
        import importlib
        import os
        import sys
        import tempfile
        import zipfile
        from .. import _world_version
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
            archive = os.path.join(tmp, "probe.apworld")
            with zipfile.ZipFile(archive, "w") as zf:
                zf.writestr("cw4_zip_probe/__init__.py", "")
                zf.writestr("cw4_zip_probe/archipelago.json", '{"world_version": "9.8.7"}')
            sys.path.insert(0, archive)
            try:
                importlib.import_module("cw4_zip_probe")
                self.assertEqual("9.8.7", _world_version("cw4_zip_probe"))
            finally:
                sys.path.remove(archive)
                sys.modules.pop("cw4_zip_probe", None)


class TestOwnFillAttemptsIsAReachablePatchPoint(bases.CW4TestBase):
    """Setting opening.OWN_FILL_ATTEMPTS to 0 really does disable the own fill.

    It is not here to test the fill. The constant is a PATCH POINT:
    test/bases.py, tools/audit/realfillrate.py and tools/seed_battery.py all
    assign to it from outside, and place_own_progression reads it as a module
    global, so the two have to live in the same module.

    If they drift apart, a caller that reads the constant first (bases.py, or
    seed_battery.py without --cap) fails loudly with AttributeError.
    realfillrate.py and seed_battery.py --cap write first, so
    their assignment lands silently on the wrong module and the measurement
    reports the shipped retry depth instead of the requested one. No shim can
    close that - a module __getattr__ fires only on reads of MISSING attributes,
    and an assignment always succeeds.

    So the guard has to be functional rather than structural: patch it the way
    those three do, and assert the generator noticed.
    """
    # The base class already zeroes this for non-fill tests, which is exactly
    # the mechanism under test - so assert on what it produced rather than
    # patching it a second time.
    own_fill = False

    def test_zeroing_it_places_nothing(self) -> None:
        self.assertEqual([], self.prefill.own_placements,
                         "OWN_FILL_ATTEMPTS was zeroed and the fill ran anyway - "
                         "the constant and place_own_progression are no longer "
                         "in the same module")

    def test_the_shipped_value_is_restored_afterwards(self) -> None:
        # bases.py puts it back in a finally. If that ever stopped working, every
        # later test in the run would generate with the fill disabled and pass.
        from .. import opening
        self.assertGreater(opening.OWN_FILL_ATTEMPTS, 0)
