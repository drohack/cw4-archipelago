"""Creeper World 4 Archipelago world.

The in-game client is the BepInEx mod in src/CW4Archipelago. Logic lives in
rules.py; design rationale in docs/randomizer-design.md.
"""
from collections.abc import Mapping
from typing import Any

from worlds.AutoWorld import WebWorld, World
from BaseClasses import Tutorial

from . import groups, items, locations, opening, regions, roster, rules, universal_tracker
from . import options
from .options import CW4Options


def _world_version(package: str = __name__) -> str:
    """This apworld's version, from the manifest that already declares it.

    The manifest is the canonical place (tools/check_release.py holds it equal to
    the csproj and Plugin.cs), so it is read rather than duplicated. It is read
    through the package's loader, not with open(): a released .apworld is
    imported by zipimport, where __file__ points inside the zip and no file sits
    beside it on disk. pkgutil works from a zip and from a directory alike.
    """
    import json
    import pkgutil
    try:
        raw = pkgutil.get_data(package, "archipelago.json")
        return str(json.loads(raw.decode("utf-8")).get("world_version", ""))
    except Exception:
        # Never fail generation over a version string. An empty value simply
        # means the mod cannot compare, which is the behaviour of every seed
        # generated before this key existed.
        return ""


class CW4WebWorld(WebWorld):
    game = "Creeper World 4"
    theme = "ice"
    bug_report_page = "https://github.com/drohack/cw4-archipelago/issues"
    setup_en = Tutorial(
        "Multiworld Setup Guide",
        "A guide to installing the Creeper World 4 mod and connecting to a multiworld.",
        "English",
        "setup_en.md",
        "setup/en",
        ["droha"],
    )
    tutorials = [setup_en]

    option_groups = options.option_groups
    options_presets = options.options_presets


class CW4World(World):
    """
    Creeper World 4 is a real-time strategy tower defense game where you fight
    the Creeper, a fluid enemy that floods the terrain. Randomizes the Farsite
    Expedition campaign, optionally mixed with the SPAN Experiments: mission
    unlocks, unit unlocks, ERNs and upgrades, with optional traps.
    """

    game = "Creeper World 4"
    web = CW4WebWorld()

    options_dataclass = CW4Options
    options: CW4Options

    location_name_to_id = locations.LOCATION_NAME_TO_ID
    item_name_to_id = items.ITEM_NAME_TO_ID

    # Name groups for yaml lists and !hint - see groups.py.
    item_name_groups = groups.ITEM_NAME_GROUPS
    location_name_groups = groups.LOCATION_NAME_GROUPS

    starter_missions: list
    # The 20 missions this seed actually contains. With span_missions off this is
    # always 1..20; with it on, 19 of the 20 are drawn from the campaign and the
    # SPAN Experiments together. Every table in the apworld covers all 46 -
    # location and item ids are class-level and cannot vary with a yaml option -
    # so this is the only thing that says which 20 exist for THIS seed.
    mission_roster: list
    early_weapon: str

    # Universal Tracker's hooks, under the names it looks for.
    ut_can_gen_without_yaml = True
    glitches_item_name = items.GLITCH_ITEM
    found_entrances_datastorage_key = universal_tracker.BEATEN_REPORT_KEY
    # Missions reported beaten, set only while tracking (universal_tracker.restore).
    ut_beaten: set

    @staticmethod
    def interpret_slot_data(slot_data: dict[str, Any]) -> dict[str, Any]:
        # Returning it is what makes UT generate again with it.
        return slot_data

    def reconnect_found_entrances(self, key: str, value: list | None) -> None:
        universal_tracker.record_beaten(self, value)

    def generate_early(self) -> None:
        slot_data = universal_tracker.passthrough(self)
        if slot_data is not None:
            universal_tracker.restore(self, slot_data)
            return
        # Chosen before regions are built, because which missions start unlocked
        # decides which regions need no unlock item.
        self.starter_missions = roster.starter_missions(self)
        # STRICTLY AFTER the starters: the roster is built around them, so that a
        # seed can never start with a mission it does not contain.
        self.mission_roster = roster.mission_roster(self)
        opening.force_early_mission(self)
        opening.force_early_weapon(self)

    def create_regions(self) -> None:
        regions.create_and_connect_regions(self)
        locations.create_all_locations(self)

    def set_rules(self) -> None:
        rules.set_all_rules(self)

    def create_items(self) -> None:
        items.create_all_items(self)

    def needs_bootstrap(self) -> bool:
        """Whether this world has to widen its own opening before the fill runs.

        Both must hold. The opening is narrower than bootstrap_threshold - casual
        or easy logic at two starters, or a SPAN roster one location wide - and
        every player is CW4. With another game present the fill can place our
        unlocks in its world, so a narrow opening is not a single point of
        failure, and bootstrapping would take the cross-game placements out of
        the opening. force_early_mission stands its request down only when this
        is true; force_early_weapon also stands down when the opening is fewer
        than two locations wide (opening.TWO_EARLY_ITEMS), so the unlock gets
        that slot.

        Not covered: a player who forces their own items local (`local_items`)
        in a mixed multiworld recreates the narrow opening.

        Measurement: tools/audit/earlysweep.py --shape cw4+1-narrow (mixed.py
        measures nothing; docs/backlog.md); see docs/randomizer-design.md "The
        narrow opening, and the bootstrap that fixes it (2026-09-01)".
        """
        if opening.opening_width(self) >= opening.bootstrap_threshold(self):
            return False
        return opening.every_player_is_cw4(self)

    def pre_fill(self) -> None:
        if self.needs_bootstrap():
            opening.bootstrap_opening(self)
        # Our own progression, with retries - see opening.place_own_progression.
        opening.place_own_progression(self)

    def create_item(self, name: str) -> items.CW4Item:
        return items.create_item(self, name)

    def get_filler_item_name(self) -> str:
        return items.get_filler_item_name(self)

    def fill_slot_data(self) -> Mapping[str, Any]:
        # Only the LOCATION table travels. requirement_groups also builds the
        # per-mission table, which generation needs (logic_item_names reads it)
        # and the mod never has: a mission's requirements reach the tracker as
        # its locations' requirements.
        data = {"location_requirements": rules.requirement_groups(
            rules.is_casual(self),
            missions_in_seed=self.mission_roster)["location_requirements"]}
        # The PHYSICAL layer as well: what a player genuinely cannot proceed
        # without, as opposed to what logic is willing to assume. It lets the
        # in-game tracker paint red only where a check cannot be reached at all,
        # and yellow where it is reachable but out of logic - a hard-mode run
        # the generator must never count on. The two differ wherever a soft
        # entry applies (MISSION_SOFT, OBJECTIVE_SOFT, OBJECTIVE_INSTANCE_SOFT
        # in rules.py) or the casual or easy tier has added requirements.
        data["strict_location_requirements"] = (
            rules.requirement_groups(
                physical=True,
                missions_in_seed=self.mission_roster)["location_requirements"])
        # Which objective SLOTS each mission requires in order to be won. The
        # plugin sends those checks on completion, because IsMissionComplete()
        # can be true while an objective's own query is still false in the same
        # frame. proven: mission-complete-before-objective-flag
        # (docs/proven-requirements.json). A SPAN map is won by any one of its
        # objectives, so it lists only the slots the game itself flags required
        # (Chanson's Custom); its other checks are sent as each one completes.
        data["required_objectives"] = {
            locations.mission_specifier(n):
                sorted(locations.ALL_REQUIRED_OBJECTIVES[n])
            for n in self.mission_roster
        }
        data["starter_missions"] = [locations.mission_specifier(n)
                                    for n in self.starter_missions]
        # WHICH MISSION SITS IN WHICH SLOT of the level select.
        #
        # The spiral has 20 planets and the plugin retargets each one, so it
        # needs the roster in the order the slots run. Sent for every seed, SPAN
        # or not: a campaign-only seed's roster is simply story1..story20 in
        # order, which is what the untouched game already shows, so an older
        # plugin ignoring this key still behaves correctly.
        data["mission_roster"] = [locations.mission_specifier(n)
                                  for n in self.mission_roster]
        # Which apworld built this seed, so the mod can say when it differs from
        # the plugin (required_client_version is not set, so nothing else
        # checks the pair). Read from archipelago.json so the version has one
        # copy.
        data["world_version"] = _world_version()
        data["missions_for_finale"] = self.options.missions_for_finale.value
        # Amounts for the energy upgrades. They are here rather than in the item
        # names so that item ids stay identical across yamls.
        data["energy_storage_max"] = self.options.energy_storage_max.value
        data["energy_storage_copies"] = self.options.energy_storage_copies.value
        data["base_generation_max"] = self.options.base_generation_max.value
        data["base_generation_copies"] = self.options.base_generation_copies.value
        # Magnitudes for the ERN port upgrades, here for the same reason: an
        # amount in an item name would move item ids whenever a player retuned
        # an option. And the copy count, as for energy_storage_copies: the
        # plugin's per-copy step is the rise above 100 percent divided by it. A
        # seed without this key makes the plugin fall back to 4.
        data["ern_upgrade_copies"] = self.options.ern_upgrade_copies.value
        data["ern_rate_max_percent"] = self.options.ern_rate_max.value
        data["ern_cap_max_percent"] = self.options.ern_cap_max.value
        data["ern_cap_max_build_speed_percent"] = (
            self.options.ern_cap_max_build_speed.value)
        # Read by universal_tracker.restore, not by the mod.
        data["logic_difficulty"] = self.options.logic_difficulty.value
        data["exclude_locations"] = sorted(self.options.exclude_locations.value)
        return data
