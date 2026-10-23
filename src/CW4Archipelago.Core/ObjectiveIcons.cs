using System.Collections.Generic;

namespace CW4Archipelago.Core;

/// <summary>Which objective icon the mission map DRAWS, which is not always
/// the objective a mission really has. Purely cosmetic; what a seed contains is
/// MissionRules'.</summary>
public static class ObjectiveIcons
{
    /// <summary>Objective icons the map draws in place of the real ones.
    ///
    /// Farsite's only required objective is Custom (slot 5), but what it asks is
    /// to light its two totems after taking the second cache, so it is drawn as
    /// Totems (designer's call). Cosmetic: the check is still "Farsite - Custom".
    /// Must stay one-to-one, because the marker's objective field is the only
    /// record of the drawn index and the colouring pass maps it back; safe on
    /// Farsite because it has no Totems objective.
    /// proven: farsite-has-no-totems, map-objective-markers-dumped (docs/proven-requirements.json)</summary>
    private static readonly Dictionary<int, (int Logical, int Display)> IconAlias = new()
    {
        [1] = (5, 1),      // Farsite: Custom is drawn as Totems
    };

    /// <summary>The index to DRAW for a real objective slot.</summary>
    public static int DisplayObjective(int mission, int logical)
        => IconAlias.TryGetValue(mission, out var a) && a.Logical == logical ? a.Display : logical;

    /// <summary>The real objective slot behind a drawn index - the inverse of
    /// <see cref="DisplayObjective"/>, used when reading a marker back.</summary>
    public static int LogicalObjective(int mission, int display)
        => IconAlias.TryGetValue(mission, out var a) && a.Display == display ? a.Logical : display;
}
