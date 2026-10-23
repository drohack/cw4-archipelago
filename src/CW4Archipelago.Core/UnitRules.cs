using System.Collections.Generic;

namespace CW4Archipelago.Core;

/// <summary>
/// Maps Archipelago item names to the game's BUILD-PANE keys.
///
/// WARNING: these values are NOT the game's unit names, despite looking like
/// them. They are the names of the availability flags on BuildUnitManager
/// ("cannonAvailable" -> "cannon"), which is all UnitGate needs. The game's unit
/// registry has no "pylon", "miner", "porter" or "riftlab", and
/// UnitManager.GetDataName() never returns them.
/// proven: unit-registry-lacks-pane-keys (docs/proven-requirements.json)
///
/// So never compare these values with GetDataName() untranslated.
/// GameUtil.IsPlayerUnit carries the aliases; the table is in
/// docs/research-findings.md "Unit naming: build-pane keys vs unit names".
/// </summary>
public static class UnitRules
{
    /// <summary>Units the player always has regardless of items. The rift lab
    /// and tower must be available from the start - without them there is no
    /// base and no energy, so gating them would make a mission unstartable.
    /// Pylon is NOT in this set: it is an unlockable item (towers relay on
    /// their own, so the network still functions without it).</summary>
    public static readonly string[] AlwaysAvailable = { "riftlab", "tower" };

    public static readonly IReadOnlyDictionary<string, string> ItemToUnit = new Dictionary<string, string>
    {
        ["Cannon"] = "cannon",
        ["Mortar"] = "mortar",
        ["Nullifier"] = "nullifier",
        ["Miner"] = "miner",
        ["Factory"] = "factory",
        ["Missile Launcher"] = "missilelauncher",
        ["Sprayer"] = "sprayer",
        ["Terp"] = "terp",
        ["ERN Portal"] = "ernportal",
        ["Sniper"] = "sniper",
        ["Porter"] = "porter",
        ["Pylon"] = "pylon",
        ["Bomber Pad"] = "bomberpad",
        ["Runway"] = "runway",
        ["Shield"] = "shield",
        ["AC Bomber Pad"] = "acbomberpad",
        ["Chronat"] = "chronat",
        ["Microrift"] = "microrift",
        ["Platform"] = "platform",
        ["Rocket Pad"] = "rocketpad",
        ["Airship"] = "airship",
        ["Bertha"] = "bertha",
        ["Sweeper"] = "sweeper",
    };

    /// <summary>Units an item unlocks IN ADDITION to its own.
    ///
    /// Factory also unlocks the greenar refinery: a refinery with nowhere to
    /// store greenar is useless, and as a pair of items fill could strand a seed
    /// on one half (apworld/cw4/rules.py GREENAR_CHAIN).
    ///
    /// "Greenar Refinery" is retired: never generated and not in ItemToUnit, so
    /// one arriving by start_inventory or /send unlocks nothing. Its name keeps
    /// its positional id (apworld items.RETIRED_ITEMS).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> ItemAlsoUnlocks =
        new Dictionary<string, string[]>
        {
            ["Factory"] = new[] { "greenarrefinery" },
        };

    /// <summary>Unit keys the player may build given the received items.</summary>
    public static HashSet<string> AllowedUnits(SlotState state)
    {
        var set = new HashSet<string>(AlwaysAvailable);
        foreach (var item in state.ReceivedItems)
        {
            if (ItemToUnit.TryGetValue(item, out var key))
                set.Add(key);
            if (ItemAlsoUnlocks.TryGetValue(item, out var extra))
                foreach (var k in extra)
                    set.Add(k);
        }
        return set;
    }
}
