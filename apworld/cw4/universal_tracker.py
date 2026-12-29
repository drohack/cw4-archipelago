"""Universal Tracker (UT) support: rebuild a seed's world from its slot data.

UT runs generation again on the player's machine, with this game's slot data in
multiworld.re_gen_passthrough. Everything a seed draws or takes from its yaml
that decides regions or rules is restored from there, so rules.py builds the
seed's own logic.

How UT works: docs/universal-tracker.md
"""
from .items import GLITCH_ITEM
from .locations import FINAL_MISSION, MISSION_BY_SPECIFIER

# Where the mod reports the missions it counts as beaten. The name must match
# CW4Archipelago.Core.MissionRules.BeatenReportKey; UT fills it in with the
# server's own team and slot numbers.
BEATEN_REPORT_KEY = "cw4_beaten_{team}_{player}"

REQUIRED_KEYS = ("starter_missions", "mission_roster", "logic_difficulty",
                 "missions_for_finale", "exclude_locations")


def passthrough(world) -> dict | None:
    """This seed's slot data when UT is rebuilding it, None in a generation."""
    return getattr(world.multiworld, "re_gen_passthrough", {}).get(world.game)


def restore(world, data: dict) -> None:
    """Take from slot data what generate_early would otherwise draw, and the
    options the rules read."""
    missing = [key for key in REQUIRED_KEYS if key not in data]
    if missing:
        raise _cannot_track(
            "This seed was made by an older Creeper World 4 apworld and cannot "
            f"be tracked. Its slot data has no {', '.join(missing)}.")
    world.starter_missions = [MISSION_BY_SPECIFIER[s] for s in data["starter_missions"]]
    world.mission_roster = [MISSION_BY_SPECIFIER[s] for s in data["mission_roster"]]
    world.options.logic_difficulty.value = data["logic_difficulty"]
    world.options.missions_for_finale.value = data["missions_for_finale"]
    world.options.exclude_locations.value = set(data["exclude_locations"])
    world.ut_beaten = set()


def _cannot_track(message: str) -> Exception:
    """UT's own exception, which it reports as a message and not a crash.

    Imported here so that this apworld never needs UT installed.
    """
    try:
        from worlds.tracker import TrackerException
    except ImportError:
        return RuntimeError(message)
    return TrackerException(message=message)


def record_beaten(world, specifiers: list | None) -> None:
    """Replace the reported missions; None means the mod has reported nothing."""
    reported = {MISSION_BY_SPECIFIER.get(s) for s in specifiers or ()}
    world.ut_beaten = reported & set(world.mission_roster) - {FINAL_MISSION}


def or_glitched(world, logic, physical):
    """`logic`, or `physical` for a state holding the glitch item: a check in
    reach only out of logic, which UT shows apart as the game shows it yellow."""
    player = world.player
    return lambda state: logic(state) or (
        state.has(GLITCH_ITEM, player) and physical(state))


def counts_reported(world) -> bool:
    """Whether the finale waits for missions reported beaten. With UT's deferred
    entrances off it counts completable missions, as generation does."""
    return (passthrough(world) is not None
            and world.multiworld.enforce_deferred_connections != "off")
