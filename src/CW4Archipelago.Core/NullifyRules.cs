namespace CW4Archipelago.Core;

/// <summary>
/// How many of a mission's nullify targets are done: the count of targets whose
/// UnitManager.IsSuppressed() is true. Nullifying marks a structure in place; it
/// is neither removed from GameSpace.nullifiableUnits nor destroyed, so counting
/// what is LEFT in that set never moves.
/// proven: nullified-units-stay-in-nullifiable-set (docs/proven-requirements.json)
/// </summary>
public static class NullifyRules
{
    /// <summary>Nullify checks owed, from the suppressed count.</summary>
    /// <param name="suppressed">Targets whose IsSuppressed() is true.</param>
    /// <param name="locationCount">Nullify locations this slot has for the
    /// mission - the number of checks that exist.</param>
    public static int Completed(int suppressed, int locationCount)
    {
        if (suppressed < 0)
            return -1;                  // the set could not be read; send nothing
        // Never claim more than there are checks: SendCounted turns this
        // straight into location names, and a name past the last instance does
        // not exist. A mission may hold more nullifiable units than checks.
        return suppressed > locationCount ? locationCount : suppressed;
    }
}
