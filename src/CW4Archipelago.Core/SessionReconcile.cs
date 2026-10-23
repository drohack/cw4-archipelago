using System.Collections.Generic;
using System.Linq;

namespace CW4Archipelago.Core;

/// <summary>
/// What survives a connect, and what must not. A session is (seed, slot).
/// Offline checks and an offline goal are replayed, never discarded; the server
/// is authoritative for what is CHECKED, and everything else here is local
/// bookkeeping it cannot tell us. Rationale, and the reference client it follows:
/// docs/design/2026-09-04-offline-and-disconnects.md "The reference client is the model".
/// </summary>
public static class SessionReconcile
{
    /// <summary>Is this in-memory state the same session we are joining?
    /// Seed and slot both: location names are identical across seeds, so the
    /// slot name alone would replay one multiworld's checks into another.
    /// </summary>
    public static bool SameSession(SlotState state, string seed, string slot)
        => state.Seed == seed && state.Slot == slot;

    /// <summary>
    /// Build the state to run with, having just connected as (seed, slot).
    /// </summary>
    /// <param name="live">The state held in memory, which may belong to a
    /// different session entirely.</param>
    /// <param name="cached">The state persisted for THIS (seed, slot), or null
    /// if this slot has never been seen. Always the right session by
    /// construction - it is loaded by seed and slot.</param>
    public static SlotState OnConnected(
        SlotState? live,
        SlotState? cached,
        string seed,
        string slot,
        SlotData hints,
        IReadOnlyList<string> allLocations,
        IReadOnlyList<string> receivedItems,
        IEnumerable<string> serverChecked)
    {
        var carried = new List<SlotState>();
        if (live != null && SameSession(live, seed, slot))
            carried.Add(live);
        if (cached != null)
            carried.Add(cached);

        var state = new SlotState { Seed = seed, Slot = slot, Hints = hints };
        state.SetAllLocations(allLocations);
        state.ApplyReceivedItems(receivedItems);

        var acknowledged = new HashSet<string>(serverChecked);
        state.ReconcileChecked(acknowledged);

        // Everything we still owe: what either source had queued, minus what the
        // server already knows about. Displayed as checked AND still queued -
        // two different states.
        foreach (var loc in carried.SelectMany(s => s.PendingChecks).Distinct())
        {
            if (acknowledged.Contains(loc))
                continue;
            state.CheckedLocations.Add(loc);
            if (!state.PendingChecks.Contains(loc))
                state.PendingChecks.Add(loc);
        }

        // A goal reached while disconnected still has to reach the server.
        state.GoalPending = carried.Any(s => s.GoalPending);

        // The trap/boon high-water mark, which is the ONLY thing stopping a
        // reconnect from replaying every trap the player has ever been sent:
        // connecting re-delivers the whole received list. Take the highest mark
        // either source has, because this may only ever move forwards.
        state.TrapsApplied = carried.Count == 0 ? 0 : carried.Max(s => s.TrapsApplied);

        return state;
    }
}
