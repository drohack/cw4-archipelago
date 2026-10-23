using System;
using System.Collections.Generic;

namespace CW4Archipelago.Core;

/// <summary>
/// WHICH instance a particular structure is, so a check belongs to the thing you
/// completed rather than to how many you have completed - the apworld puts
/// different requirements on different instances.
///
/// The identity is the structure's 1-based rank by MAP CELL, (cellY, cellX)
/// ascending. The cell is fixed by the map, so it survives save and reload; the
/// sort is explicit because the game holds these in HashSets. Cells come from
/// UnitManager.cellX/cellY (a totem uses the unit on the same object). A low
/// index is not an easy target. See docs/randomizer-design.md "Structural rules".
/// </summary>
public static class InstanceIndex
{
    /// <summary>A coordinate the game would not give us. The dumps print
    /// (-1,-1) for this.</summary>
    public const int Unknown = -1;

    /// <summary>1-based instance numbers, one per input structure, in the input's
    /// own order.
    ///
    /// Returns an EMPTY array when any cell is unreadable. That is deliberate and
    /// is the safety property of this whole file: a partial read would assign
    /// confident-looking numbers derived from a coordinate we never actually got,
    /// and the caller cannot tell that from a good answer. Empty means "no
    /// identity available - fall back to counting", which is wrong in a way that
    /// only loses ordering, not in a way that mislabels a check.</summary>
    public static int[] Assign(IReadOnlyList<(int X, int Y)> cells)
    {
        if (cells == null || cells.Count == 0)
            return Array.Empty<int>();
        for (int i = 0; i < cells.Count; i++)
            if (cells[i].X < 0 || cells[i].Y < 0)
                return Array.Empty<int>();

        var order = new int[cells.Count];
        for (int i = 0; i < order.Length; i++)
            order[i] = i;

        Array.Sort(order, (a, b) =>
        {
            int cy = cells[a].Y.CompareTo(cells[b].Y);
            if (cy != 0) return cy;
            int cx = cells[a].X.CompareTo(cells[b].X);
            if (cx != 0) return cx;
            // Two structures on one cell. Their numbers are interchangeable and
            // this last comparison is only here so the sort is total - see
            // HasSharedCell, which is how a caller finds out it happened.
            return a.CompareTo(b);
        });

        var instance = new int[cells.Count];
        for (int rank = 0; rank < order.Length; rank++)
            instance[order[rank]] = rank + 1;
        return instance;
    }

    /// <summary>Whether two structures share a cell, which makes their instance
    /// numbers interchangeable and the assignment non-deterministic between
    /// them. Harmless where every instance of the objective carries the same
    /// requirement; worth a log line, because on a mission with per-instance
    /// requirements it would make the map's verdict depend on HashSet order.</summary>
    public static bool HasSharedCell(IReadOnlyList<(int X, int Y)> cells)
    {
        if (cells == null || cells.Count < 2)
            return false;
        var seen = new HashSet<(int, int)>();
        foreach (var c in cells)
            if (!seen.Add((c.X, c.Y)))
                return true;
        return false;
    }

    /// <summary>A cell as a key, in the form MapCells writes it.</summary>
    public static string Key(int x, int y) => x + "," + y;

    /// <summary>Instances taken, for caches, which are DESTROYED when collected,
    /// so the live set says which are left but never which one was taken.
    /// proven: cache-pickup-is-destroyunit (docs/proven-requirements.json)
    ///
    /// `remembered` is the mission's full cell list in instance order (MapCells);
    /// a remembered cell missing from `remaining` was taken. Instances past
    /// locationCount are dropped.</summary>
    public static List<int> DoneFromRemembered(
        IReadOnlyList<string> remembered,
        IReadOnlyList<(int X, int Y)> remaining,
        int locationCount)
    {
        var result = new List<int>();
        if (remembered == null || remembered.Count == 0 || locationCount <= 0)
            return result;
        var present = new HashSet<string>();
        if (remaining != null)
            foreach (var c in remaining)
                if (c.X >= 0 && c.Y >= 0)
                    present.Add(Key(c.X, c.Y));
        for (int i = 0; i < remembered.Count; i++)
        {
            int instance = i + 1;
            if (instance > locationCount) break;
            if (!present.Contains(remembered[i]))
                result.Add(instance);
        }
        return result;
    }

    /// <summary>The instance numbers whose structure is complete, ascending.
    ///
    /// `locationCount` is how many checks the slot actually has for the
    /// objective, and instances past it are dropped: a mission can hold more
    /// nullifiable structures than it has nullify locations, and a name past the
    /// last instance is not a location at all. This is the same guard
    /// NullifyRules.Completed applies to the count, kept here so the two paths
    /// cannot disagree.
    ///
    /// An empty result covers both "nothing done yet" and "no identity
    /// available"; the caller distinguishes them by asking Assign directly, and
    /// falls back to the counted path for the second.</summary>
    public static List<int> DoneInstances(
        IReadOnlyList<(int X, int Y)> cells,
        IReadOnlyList<bool> done,
        int locationCount)
    {
        var result = new List<int>();
        if (cells == null || done == null || cells.Count != done.Count || locationCount <= 0)
            return result;
        var instance = Assign(cells);
        if (instance.Length == 0)
            return result;
        for (int i = 0; i < instance.Length; i++)
            if (done[i] && instance[i] <= locationCount)
                result.Add(instance[i]);
        result.Sort();
        return result;
    }
}
