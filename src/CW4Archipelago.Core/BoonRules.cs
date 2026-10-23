namespace CW4Archipelago.Core;

/// <summary>
/// One-shot BENEFICIAL items, the mirror of TrapRules.
///
/// Every cumulative item stops at a ceiling (the ERN upgrades at
/// ern_upgrade_copies, at most four; the energy upgrades at the count that
/// reaches their maximum), so none can absorb leftover slots. A one-shot effect
/// does not saturate, so boons are what pads the pool (apworld/cw4/items.py
/// PAD_ITEMS).
///
/// Fired by TrapApplier through the same exactly-once counter as traps
/// (SlotState.TrapsApplied).
/// </summary>
public static class BoonRules
{
    /// <summary>Fill every player weapon's ammo to full, once. Leaves no
    /// lasting change, so it is repeatable.
    /// proven: ammo-resupply-fills-weapons (docs/proven-requirements.json)</summary>
    public const string AmmoResupply = "Ammo Resupply";

    /// <summary>Energy into the rift lab's store, once, as a FRACTION of the
    /// current ceiling so it scales with storage upgrades. Does nothing when the
    /// store is already full.</summary>
    public const string EnergyCache = "Energy Cache";

    /// <summary>Make every unit GameUtil.IsPlayerUnit accepts impervious for a
    /// while, once. That filter also accepts SuperTower, a neutral tower a map
    /// can pre-place that becomes the player's once connected, so shielding it
    /// is intended. Mechanism: BoonEffects.Shield.</summary>
    public const string FieldShield = "Field Shield";

    /// <summary>Top up every player factory with whatever wares it can hold, once.
    ///
    /// One item, not one per ware: a factory only holds wares its mission gives
    /// it a channel for, so a per-ware item would be dead on most maps
    /// (BoonEffects.ResourceCache).
    /// proven: resource-cache-stacks-and-clamps (docs/proven-requirements.json)</summary>
    public const string ResourceCache = "Resource Cache";

    /// <summary>Temporary ERN surges, one per upgrade: the upgrade at the game's
    /// own 100 percent ceiling for one EFFICIENCY_TIME, no portal or docked ERN
    /// needed. Capped at 100 percent so the permanent Efficiency Cap items stay
    /// strictly better.
    /// proven: ern-surge-needs-no-portal (docs/proven-requirements.json)</summary>
    public const string SurgePrefix = "ERN Surge: ";

    private static string SurgeItem(string upgrade) => SurgePrefix + upgrade;

    private static bool IsSurge(string item)
        => item != null && item.StartsWith(SurgePrefix, System.StringComparison.Ordinal);

    /// <summary>The upgrade index a surge item names, or -1.</summary>
    public static int SurgeIndex(string item)
    {
        if (!IsSurge(item)) return -1;
        var name = item.Substring(SurgePrefix.Length);
        for (int i = 0; i < ErnUpgradeRules.UpgradeNames.Length; i++)
            if (string.Equals(ErnUpgradeRules.UpgradeNames[i], name,
                              System.StringComparison.Ordinal)) return i;
        return -1;
    }

    public static readonly string[] All = BuildAll();

    private static string[] BuildAll()
    {
        var names = new System.Collections.Generic.List<string>
            { AmmoResupply, EnergyCache, FieldShield, ResourceCache };
        foreach (var u in ErnUpgradeRules.UpgradeNames) names.Add(SurgeItem(u));
        return names.ToArray();
    }

    public static bool IsBoon(string item)
    {
        foreach (var b in All)
            if (string.Equals(b, item, System.StringComparison.Ordinal)) return true;
        return false;
    }
}
