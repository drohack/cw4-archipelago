"""Universal Tracker support: the world rebuilt from slot data against its seed.

Universal Tracker (UT) is not installed here, so `track` follows the steps its
TrackerCore takes: one player with a local yaml, the seed's slot data in
multiworld.re_gen_passthrough, the generation steps up to generate_basic, and
the exclusions applied after set_rules. tools/ut_check.py drives the real UT.
"""
import itertools
import json
import random
import unittest

from BaseClasses import CollectionState, ItemClassification, LocationProgressType
from test.general import gen_steps, setup_multiworld
from worlds.AutoWorld import call_all
from worlds.generic.Rules import exclusion_rules

from .. import CW4World, items, locations, options, rules, universal_tracker

STEPS = tuple(step for step in gen_steps if step != "pre_fill")
FINALE_GATED = (locations.VICTORY_EVENT, *rules.FINALE_LOCKED_LOCATIONS)
FOUNDERS = locations.FINAL_MISSION

STARTERS = (options.StarterMissions.range_start, options.StarterMissions.range_end)
FINALE_COUNTS = (options.MissionsForFinale.range_start,
                 options.MissionsForFinale.default,
                 options.MissionsForFinale.range_end)


def generate(seed: int = 1, **yaml):
    return setup_multiworld(CW4World, STEPS, seed, yaml).worlds[1]


def slot_data_of(world) -> dict:
    """Slot data as a client receives it."""
    return json.loads(json.dumps(world.fill_slot_data()))


def start_tracking(slot_data: dict, mode: str = "default", seed: int = 999, **yaml):
    """The multiworld UT prepares, before its first generation step."""
    multiworld = setup_multiworld(CW4World, (), seed, yaml)
    multiworld.generation_is_fake = True
    multiworld.enforce_deferred_connections = mode
    multiworld.re_gen_passthrough = {
        CW4World.game: CW4World.interpret_slot_data(slot_data)}
    return multiworld


def track(slot_data: dict, mode: str = "default", **yaml):
    multiworld = start_tracking(slot_data, mode, **yaml)
    for step in STEPS:
        call_all(multiworld, step)
        if step == "set_rules":
            exclusion_rules(multiworld, 1,
                            multiworld.worlds[1].options.exclude_locations.value)
    return multiworld.worlds[1]


def state_with(world, names) -> CollectionState:
    """Everything reachable while holding these items, events included."""
    state = CollectionState(world.multiworld)
    for name in names:
        state.collect(world.create_item(name), True)
    state.sweep_for_advancements(
        [l for l in world.multiworld.get_locations(world.player) if l.address is None])
    return state


def in_logic(world, names) -> set:
    state = state_with(world, names)
    return {l.name for l in world.multiworld.get_locations(world.player)
            if l.can_reach(state)}


def checks(names) -> set:
    """Only the names the server knows, so no events."""
    return {n for n in names if n in locations.LOCATION_NAME_TO_ID}


def inventories(world, count: int, seed: int = 7) -> list:
    """Empty, full, and `count` partial inventories from this seed's own pool."""
    pool = sorted(i.name for i in world.multiworld.itempool if i.advancement)
    rng = random.Random(seed)
    partial = [rng.sample(pool, rng.randint(1, len(pool) - 1)) for _ in range(count)]
    return [[], pool, *partial]


def specifiers(missions) -> list:
    return [locations.mission_specifier(n) for n in missions]


def report(world, value) -> None:
    world.reconnect_found_entrances("cw4_beaten_0_1", value)


def beatable(world) -> list:
    return [n for n in world.mission_roster if n != FOUNDERS]


def everything(world) -> list:
    return [i.name for i in world.multiworld.itempool if i.advancement]


class TestRoundTrip(unittest.TestCase):
    def test_slot_data_carries_the_two_tracker_keys(self) -> None:
        excluded = ["Home - Totem 2", "Archon - Cache 1", "Home - Cache 1"]
        for tier in rules.LOGIC_TIERS:
            data = slot_data_of(generate(logic_difficulty=tier,
                                         exclude_locations=excluded))
            self.assertEqual(data["logic_difficulty"], tier)
            self.assertEqual(data["exclude_locations"], sorted(excluded))
        self.assertEqual(slot_data_of(generate())["exclude_locations"], [])

    def test_the_seed_is_restored_and_opens_for_the_same_items(self) -> None:
        compared = 0
        for tier, span, starters, needed in itertools.product(
                rules.LOGIC_TIERS, (False, True), STARTERS, FINALE_COUNTS):
            with self.subTest(tier=tier, span=span, starters=starters, needed=needed):
                seed = generate(seed=needed + 1, logic_difficulty=tier,
                                span_missions=span, starter_missions=starters,
                                missions_for_finale=needed)
                data = slot_data_of(seed)
                # A local yaml that disagrees on every restored option.
                other = {"logic_difficulty": (tier + 1) % len(rules.LOGIC_TIERS),
                         "span_missions": not span, "starter_missions": 4,
                         "missions_for_finale": 5}
                tracked = track(data, **other)
                counted = track(data, mode="off", **other)

                self.assertEqual(tracked.starter_missions, seed.starter_missions)
                self.assertEqual(tracked.mission_roster, seed.mission_roster)
                self.assertEqual(tracked.options.logic_difficulty.value, tier)
                self.assertEqual(tracked.options.missions_for_finale.value, needed)

                for held in inventories(seed, 12):
                    expected = in_logic(seed, held)
                    # "off" counts completable missions, as generation does.
                    self.assertEqual(in_logic(counted, held), expected)
                    # Otherwise only the finale's gate may differ.
                    self.assertEqual(in_logic(tracked, held) - set(FINALE_GATED),
                                     expected - set(FINALE_GATED))
                    # With the same missions reported as generation counts, the
                    # gate agrees too.
                    done = [n for n in beatable(seed)
                            if locations.beaten_event_name(n) in expected]
                    report(tracked, specifiers(done))
                    self.assertEqual(in_logic(tracked, held), expected)
                    report(tracked, None)
                    compared += 1
        self.assertGreater(compared, 0)

    def test_nothing_is_drawn_or_requested_early(self) -> None:
        for span in (False, True):
            data = slot_data_of(generate(span_missions=span))
            multiworld = start_tracking(data, span_missions=span)
            world = multiworld.worlds[1]
            before = world.random.getstate(), multiworld.random.getstate()
            call_all(multiworld, "generate_early")
            self.assertEqual((world.random.getstate(), multiworld.random.getstate()),
                             before)
            self.assertFalse(multiworld.early_items[1])
            self.assertFalse(multiworld.local_early_items[1])

    def test_slot_data_is_the_cache_key_and_stays_as_it_was(self) -> None:
        data = slot_data_of(generate(exclude_locations=["Home - Cache 1"]))
        copy = json.loads(json.dumps(data))
        self.assertIs(CW4World.interpret_slot_data(data), data)
        world = track(data)
        world.options.exclude_locations.value.add("Home - Totem 1")
        world.mission_roster.append(0)
        self.assertEqual(data, copy)

    def test_every_specifier_maps_back_to_its_mission(self) -> None:
        self.assertEqual(
            {locations.mission_specifier(n): n for n in locations.ALL_MISSION_NUMBERS},
            locations.MISSION_BY_SPECIFIER)
        self.assertEqual(len(locations.MISSION_BY_SPECIFIER),
                         len(locations.ALL_MISSION_NUMBERS))


class TestRosterOnly(unittest.TestCase):
    def test_only_the_seeds_missions_exist(self) -> None:
        for span, number in itertools.product((False, True), range(1, 6)):
            with self.subTest(span=span, seed=number):
                seed = generate(seed=number, span_missions=span)
                # The local yaml asks for the opposite.
                world = track(slot_data_of(seed), span_missions=not span)
                roster = set(seed.mission_roster)
                if span:
                    self.assertTrue(roster - set(range(1, 21)))
                    self.assertTrue(set(range(1, 21)) - roster)
                else:
                    self.assertEqual(roster, set(range(1, 21)))

                self.assertEqual({r.name for r in world.multiworld.get_regions(1)},
                                 {"Menu"} | {f"mission{n}" for n in roster})
                expected = {name for n in roster
                            for name in locations.location_names_for_mission(n)}
                expected |= {locations.beaten_event_name(n) for n in roster
                             if n != FOUNDERS}
                expected.add(locations.VICTORY_EVENT)
                self.assertEqual(
                    {l.name for l in world.multiworld.get_locations(1)}, expected)


class TestGlitched(unittest.TestCase):
    """Out of logic but physically possible: the game's yellow."""

    def test_glitched_is_physical_but_not_logic(self) -> None:
        yellow = 0
        for tier, span in itertools.product(rules.LOGIC_TIERS, (False, True)):
            with self.subTest(tier=tier, span=span):
                seed = generate(seed=3, logic_difficulty=tier, span_missions=span)
                data = slot_data_of(seed)
                world = track(data)
                logic = data["location_requirements"]
                physical = data["strict_location_requirements"]
                starters = set(data["starter_missions"])
                for held in inventories(seed, 12):
                    have = set(held)

                    def met(groups) -> bool:
                        return all(have & set(group) for group in groups)

                    for count in (0, data["missions_for_finale"]):
                        report(world, specifiers(beatable(world)[:count]))
                        green = checks(in_logic(world, held))
                        glitched = checks(
                            in_logic(world, [*held, items.GLITCH_ITEM])) - green
                        want_green, want_glitched = set(), set()
                        for n in seed.mission_roster:
                            unlock = f"Mission Unlock: {items.ALL_MISSION_TITLES[n]}"
                            if (locations.mission_specifier(n) not in starters
                                    and unlock not in have):
                                continue
                            for name in locations.location_names_for_mission(n):
                                if name in FINALE_GATED and not count:
                                    continue
                                if met(logic.get(name, [])):
                                    want_green.add(name)
                                elif met(physical.get(name, [])):
                                    want_glitched.add(name)
                        self.assertEqual(green, want_green)
                        self.assertEqual(glitched, want_glitched)
                        yellow += len(glitched)
        self.assertGreater(yellow, 0)

    def test_the_glitch_item_opens_no_mission_and_no_finale(self) -> None:
        world = track(slot_data_of(generate(missions_for_finale=1)))
        units = [*items.UNIT_ITEMS, items.GLITCH_ITEM]
        state = state_with(world, units)
        for n in world.mission_roster:
            self.assertEqual(state.can_reach_region(f"mission{n}", 1),
                             n in world.starter_missions)
        self.assertTrue(FOUNDERS not in world.starter_missions)
        reached = in_logic(world, [*everything(world), items.GLITCH_ITEM])
        self.assertFalse(reached & set(FINALE_GATED))

    def test_the_win_can_be_glitched(self) -> None:
        # Easy logic asks for anti-air that the win does not physically need.
        world = track(slot_data_of(generate(logic_difficulty=rules.LOGIC_EASY,
                                            missions_for_finale=0)))
        held = [n for n in everything(world) if n not in rules.DEFENSIVE]
        self.assertNotIn(locations.VICTORY_EVENT, in_logic(world, held))
        self.assertIn(locations.VICTORY_EVENT,
                      in_logic(world, [*held, items.GLITCH_ITEM]))

    def test_the_glitch_item_never_completes_a_mission(self) -> None:
        world = track(slot_data_of(generate(logic_difficulty=rules.LOGIC_EASY)),
                      mode="off")
        held = [n for n in everything(world) if n not in rules.DEFENSIVE]
        plain = state_with(world, held)
        glitched = state_with(world, [*held, items.GLITCH_ITEM])
        self.assertEqual(glitched.count(locations.BEATEN_ITEM, 1),
                         plain.count(locations.BEATEN_ITEM, 1))

    def test_the_glitch_item_is_outside_the_datapackage(self) -> None:
        world = generate()
        name = CW4World.glitches_item_name
        self.assertEqual(name, items.GLITCH_ITEM)
        item = world.create_item(name)
        self.assertIsNone(item.code)
        self.assertEqual(item.classification, ItemClassification.progression)
        self.assertNotIn(name, items.ITEM_NAME_TO_ID)
        self.assertNotIn(name, CW4World.item_names)
        for group in CW4World.item_name_groups.values():
            self.assertNotIn(name, group)
        self.assertNotIn(name, [i.name for i in world.multiworld.itempool])
        with self.assertRaises(KeyError):
            world.create_item("No Such Item")

    def test_a_generated_seed_has_no_glitched_rule(self) -> None:
        world = generate(logic_difficulty=rules.LOGIC_EASY, missions_for_finale=0)
        for held in inventories(world, 20):
            self.assertEqual(in_logic(world, [*held, items.GLITCH_ITEM]),
                             in_logic(world, held))


class TestBeatenReport(unittest.TestCase):
    needed = options.MissionsForFinale.default

    def setUp(self) -> None:
        self.data = slot_data_of(generate(missions_for_finale=self.needed))
        self.world = track(self.data)
        self.held = everything(self.world)

    def gate(self, world=None) -> set:
        return in_logic(world or self.world, self.held) & set(FINALE_GATED)

    def test_no_report_means_none_beaten(self) -> None:
        # Every mission is completable here, and that must not count.
        self.assertEqual(self.gate(), set())
        report(self.world, None)
        self.assertEqual(self.gate(), set())

    def test_only_the_needed_count_opens_the_finale(self) -> None:
        missions = specifiers(beatable(self.world))
        report(self.world, missions[:self.needed - 1])
        self.assertEqual(self.gate(), set())
        report(self.world, missions[:self.needed])
        self.assertEqual(self.gate(), set(FINALE_GATED))

    def test_items_are_still_needed_once_the_finale_opens(self) -> None:
        report(self.world, specifiers(beatable(self.world)))
        self.held = [n for n in self.held if n not in rules.OFFENSE]
        self.assertNotIn(locations.VICTORY_EVENT, self.gate())

    def test_a_locked_mission_that_was_beaten_counts(self) -> None:
        locked = [n for n in beatable(self.world)
                  if n not in self.world.starter_missions][:self.needed]
        unlocks = {f"Mission Unlock: {items.ALL_MISSION_TITLES[n]}" for n in locked}
        self.held = [n for n in self.held if n not in unlocks]
        report(self.world, specifiers(locked))
        self.assertEqual(self.gate(), set(FINALE_GATED))

    def test_each_report_replaces_the_last(self) -> None:
        missions = specifiers(beatable(self.world))
        for shorter in (missions[:1], [], None):
            report(self.world, missions)
            self.assertEqual(self.gate(), set(FINALE_GATED))
            report(self.world, shorter)
            self.assertEqual(self.gate(), set())

    def test_founders_and_missions_outside_the_seed_do_not_count(self) -> None:
        missions = specifiers(beatable(self.world))[:self.needed - 1]
        report(self.world, [*missions, missions[0],
                            locations.mission_specifier(FOUNDERS),
                            locations.mission_specifier(21), "no-such-map"])
        self.assertEqual(len(self.world.ut_beaten), self.needed - 1)
        self.assertEqual(self.gate(), set())

    def test_two_worlds_never_share_a_report(self) -> None:
        report(self.world, specifiers(beatable(self.world)))
        other = track(self.data)
        self.assertEqual(self.gate(other), set())
        self.assertEqual(self.gate(), set(FINALE_GATED))

    def test_a_finale_with_no_count_is_never_held(self) -> None:
        for mode in ("default", "on", "off"):
            world = track(slot_data_of(generate(missions_for_finale=0)), mode=mode)
            self.assertEqual(self.gate(world), set(FINALE_GATED))

    def test_the_mode_chooses_what_is_counted(self) -> None:
        # Nothing reported: only "off" counts completable missions.
        self.assertEqual(self.gate(track(self.data, mode="on")), set())
        off = track(self.data, mode="off")
        self.assertEqual(self.gate(off), set(FINALE_GATED))
        self.held = [n for n in self.held if n not in rules.OFFENSE]
        report(off, specifiers(beatable(off)))
        self.assertEqual(self.gate(off), set())

    def test_the_key_formats_from_team_and_slot(self) -> None:
        self.assertEqual(
            CW4World.found_entrances_datastorage_key.format(player=3, team=0),
            "cw4_beaten_0_3")


class TestExcluded(unittest.TestCase):
    def test_the_seeds_exclusions_replace_the_local_ones(self) -> None:
        excluded = {"Home - Cache 1", "Founders - Nullify 3"}
        data = slot_data_of(generate(exclude_locations=sorted(excluded)))
        world = track(data, exclude_locations=["Archon - Cache 1"])
        self.assertEqual(
            {l.name for l in world.multiworld.get_locations(1)
             if l.progress_type == LocationProgressType.EXCLUDED}, excluded)

    def test_an_excluded_check_outside_the_seed_is_harmless(self) -> None:
        seed = generate(span_missions=True)
        absent = next(n for n in locations.ALL_MISSION_NUMBERS
                      if n not in seed.mission_roster)
        name = locations.location_names_for_mission(absent)[0]
        seed = generate(span_missions=True, exclude_locations=[name])
        self.assertNotIn(absent, seed.mission_roster)
        world = track(slot_data_of(seed))
        self.assertNotIn(name, {l.name for l in world.multiworld.get_locations(1)})


class TestMissingKey(unittest.TestCase):
    def test_each_missing_key_is_named(self) -> None:
        data = slot_data_of(generate())
        for key in ("starter_missions", "mission_roster", "logic_difficulty",
                    "missions_for_finale", "exclude_locations"):
            with self.subTest(key=key):
                partial = {k: v for k, v in data.items() if k != key}
                with self.assertRaises(Exception) as caught:
                    track(partial)
                error = caught.exception
                text = getattr(error, "message", None) or str(error)
                self.assertIn(key, text)
                self.assertIn("older Creeper World 4 apworld", text)


class TestPassthrough(unittest.TestCase):
    def test_generation_is_not_tracked(self) -> None:
        world = generate()
        self.assertIsNone(universal_tracker.passthrough(world))
        self.assertFalse(hasattr(world, "ut_beaten"))

    def test_another_games_slot_data_is_not_ours(self) -> None:
        world = generate()
        world.multiworld.re_gen_passthrough = {"Another Game": {"a": 1}}
        self.assertIsNone(universal_tracker.passthrough(world))


if __name__ == "__main__":
    unittest.main()
