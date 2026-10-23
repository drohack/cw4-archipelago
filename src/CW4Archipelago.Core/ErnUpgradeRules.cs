
namespace CW4Archipelago.Core;

/// <summary>
/// The two ERN port upgrade items, as pure arithmetic over received items.
///
/// CW4's ERN port (ERNInterface) has six upgrades. You dock an ERN into a slot
/// and that upgrade's efficiency ramps from nothing to full over EFFICIENCY_TIME.
/// Two Archipelago items act on that, one pair per upgrade:
///
///     Progressive ERN Efficiency Rate: Fire Rate    the efficiency FILLS faster
///     Progressive ERN Efficiency Cap:  Fire Rate    the efficiency CEILING is higher
///
/// Neither is a progression item and neither depends on the other. Both do
/// nothing at all until the player owns a portal and docks an ERN, which is
/// deliberate: the gate is the game's own, so the items need no logic entry and
/// can be pure filler.
///
/// WHY THE CAP LIVES HERE and not at the call site: a copy past the configured
/// count does nothing, so every caller clamps the same way. The apworld
/// generates at most ern_upgrade_copies of each, so in a generated seed the
/// clamp only matters for a copy that arrives some other way (start_inventory,
/// /send).
/// </summary>
public static class ErnUpgradeRules
{
    /// <summary>The six upgrades, in ERNInterface's UPGRADE_* index order
    /// (checked at runtime by ErnUpgrades.CheckIndexOrder).</summary>
    public static readonly string[] UpgradeNames =
    {
        "Energy Production",
        "Mine Production",
        "Build Speed",
        "Move Speed",
        "Fire Range",
        "Fire Rate",
    };

    public const string RatePrefix = "Progressive ERN Efficiency Rate: ";
    public const string CapPrefix = "Progressive ERN Efficiency Cap: ";

    /// <summary>Copy count the convenience overloads assume when state.Hints is
    /// null, which SlotState's own initializer prevents in practice. A seed
    /// without the ern_upgrade_copies key gets SlotData.ErnUpgradeCopies'
    /// default, the same 4. Not the option default (apworld/cw4/options.py
    /// ErnUpgradeCopies).</summary>
    public const int MaxCopies = 4;

    /// <summary>Index of Build Speed in UpgradeNames, the one upgrade with its
    /// own ceiling. Pinned to the name table by
    /// ErnUpgradeRulesTests.BuildSpeedIndexMatchesTheNameTable.</summary>
    public const int BuildSpeedIndex = 2;

    /// <summary>The efficiency ceiling for one upgrade: buildSpeedMaxPercent for
    /// Build Speed, capMaxPercent for the rest, never below 1.0. Build Speed has
    /// its own because its build-time curve is steep and quantized - see
    /// docs/ern-upgrade-measurements.md "Results".
    /// proven: ern-build-speed-ceiling (docs/proven-requirements.json)</summary>
    public static float CeilingFor(int index, int capMaxPercent, int buildSpeedMaxPercent)
    {
        if (!IsValidIndex(index)) return 1f;
        int pct = index == BuildSpeedIndex ? buildSpeedMaxPercent : capMaxPercent;
        // Never below 1.0: a ceiling under the game's own would make the item a
        // PENALTY, which is not a thing a filler item may be.
        if (pct < 100) pct = 100;
        return pct / 100f;
    }

    public static bool IsValidIndex(int index) => index >= 0 && index < UpgradeNames.Length;

    /// <summary>How much faster this upgrade's efficiency fills. 1.0 means the
    /// game's own rate, 4.0 is four times as fast.
    ///
    /// Step derived from the maximum, like the cap, so the LAST copy lands
    /// exactly on it and no copy is ever a no-op - at a 400 percent maximum,
    /// 1.75, 2.5, 3.25, 4.0 at four copies, 2.5 and 4.0 at two.</summary>
    public static float RateMultiplier(SlotState state, int index,
                                       int rateMaxPercent, int copiesForMax)
    {
        if (state == null || !IsValidIndex(index)) return 1f;
        if (copiesForMax <= 0) return 1f;
        int copies = state.Count(RatePrefix + UpgradeNames[index]);
        if (copies <= 0) return 1f;
        if (copies > copiesForMax) copies = copiesForMax;
        // Never below 1.0 - a rate under the game's own would SLOW the ramp and
        // turn the item into a penalty.
        if (rateMaxPercent < 100) rateMaxPercent = 100;
        float max = rateMaxPercent / 100f;
        return 1f + copies * (max - 1f) / copiesForMax;
    }

    /// <summary>What this upgrade's efficiency may reach. 1.0 means the game's
    /// own ceiling.
    ///
    /// The per-copy step is derived from that upgrade's ceiling rather than
    /// fixed at 0.25, so the LAST copy always lands exactly on the ceiling and
    /// no copy is ever a no-op. Build Speed's 1.5 ceiling therefore means four
    /// copies of +12.5 percent instead of four of +25 - or two of +25 if the
    /// pool holds two.</summary>
    public static float EfficiencyCap(SlotState state, int index,
                                      int capMaxPercent, int buildSpeedMaxPercent,
                                      int copiesForMax)
    {
        if (state == null || !IsValidIndex(index)) return 1f;
        if (copiesForMax <= 0) return 1f;
        int copies = state.Count(CapPrefix + UpgradeNames[index]);
        if (copies <= 0) return 1f;
        if (copies > copiesForMax) copies = copiesForMax;
        float ceiling = CeilingFor(index, capMaxPercent, buildSpeedMaxPercent);
        return 1f + copies * (ceiling - 1f) / copiesForMax;
    }

    /// <summary>Convenience overloads reading the player's configured values
    /// straight off the slot data, which is what every caller in the mod wants.
    /// Kept separate from the explicit-percent versions so the pure rules stay
    /// testable without constructing slot data.</summary>
    public static float RateMultiplier(SlotState state, int index)
        => RateMultiplier(state, index,
                          state?.Hints?.ErnRateMaxPercent ?? 400,
                          state?.Hints?.ErnUpgradeCopies ?? MaxCopies);

    public static float EfficiencyCap(SlotState state, int index)
        => EfficiencyCap(state, index,
                         state?.Hints?.ErnCapMaxPercent ?? 200,
                         state?.Hints?.ErnCapMaxBuildSpeedPercent ?? 150,
                         state?.Hints?.ErnUpgradeCopies ?? MaxCopies);
}
