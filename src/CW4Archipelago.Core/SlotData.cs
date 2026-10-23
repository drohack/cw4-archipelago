using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CW4Archipelago.Core;

/// <summary>
/// Logic hints shipped by the apworld in slot_data. A requirement is a list of
/// any-of groups of item names; it is satisfied when every group has at least
/// one held item. The client evaluates these lists and never encodes rules.
///
/// Only the keys the mod reads are here. The deserialiser ignores any other
/// key, so a seed generated before a key was dropped still loads.
/// </summary>
public sealed class SlotData
{
    [JsonPropertyName("starter_missions")]
    public List<string> StarterMissions { get; set; } = new() { "story1" };

    /// <summary>The 20 missions this seed contains, IN LEVEL-SELECT ORDER.
    ///
    /// Sent for every seed, not just a SPAN one: a campaign seed's roster is
    /// story1..story20 in order, which is exactly what the untouched galaxy view
    /// already shows, so every guid and title write leaves the mission
    /// unchanged there (see SpiralRoster). That is deliberate - there is one
    /// code path, and the common case exercises it.
    ///
    /// EMPTY MEANS AN OLD SEED. A seed generated before this key existed sends
    /// nothing, and MissionRules.Roster then gives it the campaign roster, which
    /// is what it was built with.</summary>
    [JsonPropertyName("mission_roster")]
    public List<string> MissionRoster { get; set; } = new();

    [JsonPropertyName("location_requirements")]
    public Dictionary<string, List<List<string>>> LocationRequirements { get; set; } = new();

    /// <summary>The PHYSICAL requirements (rules.requirement_groups(physical=True)):
    /// what a player cannot proceed without.
    ///
    /// Lets the tracker paint red only where a check is unreachable, and yellow
    /// where it is reachable but out of logic. Differs from
    /// <see cref="LocationRequirements"/> wherever a soft entry or the casual
    /// or easy tier adds a requirement.</summary>
    [JsonPropertyName("strict_location_requirements")]
    public Dictionary<string, List<List<string>>> StrictLocationRequirements { get; set; } = new();

    /// <summary>Objective slots each mission must finish to be won, by
    /// specifier. Lets a completion imply its required objectives' checks,
    /// because the game can report a mission complete while an objective still
    /// reads incomplete. A SPAN map is won by finishing any one objective, so
    /// its entry is empty - except Chanson's Custom (slot 5), which the game
    /// itself flags required.
    /// proven: mission-complete-before-objective-flag (docs/proven-requirements.json)</summary>
    [JsonPropertyName("required_objectives")]
    public Dictionary<string, List<int>> RequiredObjectives { get; set; } = new();

    /// <summary>How many other missions must be completed before the finale
    /// counts as the goal. 0 disables the requirement.</summary>
    [JsonPropertyName("missions_for_finale")]
    public int MissionsForFinale { get; set; }

    // Amounts for the energy upgrades. They travel here rather than in the item
    // names so that item ids stay identical across every yaml. Each is a whole
    // number - a maximum, or the copy count that reaches it; see EnergyRules.
    /// <summary>Where the storage total stops (energy_storage_max). Range and
    /// default: apworld/cw4/options.py.</summary>
    [JsonPropertyName("energy_storage_max")]
    public int EnergyStorageMax { get; set; } = 200;

    /// <summary>How many copies reach that maximum; the per-copy step is
    /// derived from the pair (EnergyRules).</summary>
    [JsonPropertyName("energy_storage_copies")]
    public int EnergyStorageCopies { get; set; } = 8;

    /// <summary>How many copies reach the generation maximum; the per-copy
    /// step is derived from the pair (EnergyRules).</summary>
    [JsonPropertyName("base_generation_copies")]
    public int BaseGenerationCopies { get; set; } = 8;

    /// <summary>Where the generation total stops, in energy per second.</summary>
    [JsonPropertyName("base_generation_max")]
    public int BaseGenerationMax { get; set; } = 10;

    // Magnitudes for the ERN port upgrade items, as whole PERCENTS, here for the
    // same reason as the energy amounts above.
    //
    // The Build Speed default (150) is measured - see ErnUpgradeRules.CeilingFor;
    // the rate and cap defaults mirror apworld/cw4/options.py; the copy count's
    // default is a compatibility value, below.

    /// <summary>How many copies of each ERN upgrade item reach the maxima
    /// below, exactly as EnergyStorageCopies does for the energy curve.
    ///
    /// THE DEFAULT OF 4 IS THE COMPATIBILITY VALUE, not the current option
    /// default. A seed generated before this key existed sends nothing, and 4
    /// is what those seeds were built with - so an old seed keeps behaving
    /// exactly as it did. New seeds send their real count.</summary>
    [JsonPropertyName("ern_upgrade_copies")]
    public int ErnUpgradeCopies { get; set; } = 4;

    /// <summary>What a full set of ERN Efficiency Rate items is worth, as a
    /// percent of the game's own fill speed. 400 means a slot that normally
    /// takes 3600 ticks fills in 900.</summary>
    [JsonPropertyName("ern_rate_max_percent")]
    public int ErnRateMaxPercent { get; set; } = 400;

    /// <summary>How high a full set of ERN Efficiency Cap items lets an
    /// upgrade's efficiency reach, as a percent. 200 is double.</summary>
    [JsonPropertyName("ern_cap_max_percent")]
    public int ErnCapMaxPercent { get; set; } = 200;

    /// <summary>The same, for Build Speed only (see
    /// ErnUpgradeRules.CeilingFor).</summary>
    [JsonPropertyName("ern_cap_max_build_speed_percent")]
    public int ErnCapMaxBuildSpeedPercent { get; set; } = 150;

    /// <summary>The apworld version that generated this seed.
    ///
    /// EMPTY MEANS AN OLDER SEED, generated before the key existed, and is not a
    /// mismatch - it simply cannot be compared. See
    /// <see cref="VersionRules.Describe"/> for what is done with it.</summary>
    [JsonPropertyName("world_version")]
    public string WorldVersion { get; set; } = "";

    public static SlotData FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new SlotData();
        return JsonSerializer.Deserialize<SlotData>(json) ?? new SlotData();
    }

    public string ToJson() => JsonSerializer.Serialize(this);

    public IReadOnlyList<IReadOnlyList<string>> ForLocation(string location)
        => LocationRequirements.TryGetValue(location, out var g) ? g : NoGroups;

    /// <summary>The strict (physical) requirement for one location. A seed
    /// generated before the strict table existed sends none; the tier table then
    /// stands in, which errs toward red rather than yellow.</summary>
    public IReadOnlyList<IReadOnlyList<string>> ForLocationStrict(string location)
    {
        var table = StrictLocationRequirements.Count > 0
            ? StrictLocationRequirements
            : LocationRequirements;
        return table.TryGetValue(location, out var g) ? g : NoGroups;
    }

    /// <summary>The objective slots this mission needs to be won. Empty for a
    /// seed generated before the table was sent, which simply means the
    /// completion-implies-objectives path stays off for it.</summary>
    public IReadOnlyList<int> RequiredObjectivesFor(string specifier)
        => RequiredObjectives.TryGetValue(specifier, out var v) ? v : NoSlots;

    private static readonly List<int> NoSlots = new();

    private static readonly List<List<string>> NoGroups = new();
}
