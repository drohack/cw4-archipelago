using System.Collections.Generic;
using System.Linq;

namespace CW4Archipelago.Core;

/// <summary>
/// The map's four colours, PopTracker's palette: Locked = red (not accessible),
/// OutOfLogic = yellow (reachable, not in logic), InLogic = green, Done = grey
/// (finished).
///
/// A group of checks (a mission, or one map marker) takes the best colour of
/// what is left in it: green if any check is in logic, else yellow if any is
/// out of logic, else red. Partial - some remaining checks in logic, some not -
/// is a status but not a colour of its own: TrackerView draws it green.
/// </summary>
public enum TrackerStatus
{
    Locked,
    OutOfLogic,
    InLogic,
    Partial,
    Done,
}

public static class TrackerRules
{
    public static bool Satisfies(SlotState state, IReadOnlyList<IReadOnlyList<string>> groups)
        => groups.All(group => group.Any(state.Has));

    public static TrackerStatus LocationStatus(SlotState state, int mission, string location)
    {
        if (state.CheckedLocations.Contains(location))
            return TrackerStatus.Done;
        if (!MissionRules.IsUnlocked(state, mission))
            return TrackerStatus.Locked;

        // A location entry is COMPLETE (rules.requirement_groups): the apworld
        // folds the mission's requirements in, except where a waiver
        // (rules.WAIVES_MISSION_REQUIREMENTS, rules.WAIVES_INSTANCE) drops them,
        // so they must not be ANDed back in here.
        if (!Satisfies(state, state.Hints.ForLocationStrict(location)))
            return TrackerStatus.Locked;                 // cannot be reached at all
        if (!Satisfies(state, state.Hints.ForLocation(location)))
            return TrackerStatus.OutOfLogic;             // reachable, not promised
        return TrackerStatus.InLogic;
    }

    public static TrackerStatus MissionStatus(SlotState state, int mission)
    {
        // The finale reads as LOCKED until enough missions are beaten, even
        // though its checks other than Custom and the neutron reactor's Nullify
        // (see FinaleLock) are reachable. It cannot be won yet, and a map
        // that showed it as playable would be lying about the one thing the
        // player most needs to know.
        if (mission == MissionRules.FinalMission && !MissionRules.FinaleCounts(state))
            return TrackerStatus.Locked;

        var locations = MissionRules.LocationsFor(state, mission);
        if (locations.Count == 0)
            return MissionRules.IsUnlocked(state, mission) ? TrackerStatus.InLogic : TrackerStatus.Locked;

        return Aggregate(locations.Select(l => LocationStatus(state, mission, l)));
    }

    /// <summary>One status for a group of locations, by the tracker convention.
    /// Used for a whole mission and for a single map marker, which stands for
    /// every instance of one objective.</summary>
    public static TrackerStatus Aggregate(IEnumerable<TrackerStatus> input)
    {
        var statuses = input.ToList();
        if (statuses.Count == 0)
            return TrackerStatus.InLogic;
        if (statuses.All(s => s == TrackerStatus.Done))
            return TrackerStatus.Done;

        // Judge on what is LEFT to do, tiered by the best of it: any check in
        // logic makes the group green (Partial when mixed), otherwise any check
        // out of logic makes it yellow, and it is red only when nothing left can
        // be reached.
        var remaining = statuses.Where(s => s != TrackerStatus.Done).ToList();
        if (remaining.All(s => s == TrackerStatus.InLogic))
            return TrackerStatus.InLogic;
        if (remaining.Any(s => s == TrackerStatus.InLogic))
            return TrackerStatus.Partial;
        if (remaining.Any(s => s == TrackerStatus.OutOfLogic))
            return TrackerStatus.OutOfLogic;
        return TrackerStatus.Locked;
    }
}
