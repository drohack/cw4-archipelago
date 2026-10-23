using CW4Archipelago.Core;
using Xunit;

public class TrackerRulesTests
{
    // Location entries are COMPLETE (rules.requirement_groups): the mission's
    // requirements are folded in, except where a waiver
    // (rules.WAIVES_MISSION_REQUIREMENTS, rules.WAIVES_INSTANCE) drops them -
    // "Farsite - Cache 1" carries no entry. mission_requirements and
    // ern_per_item are keys SlotData does not read, kept to show they change
    // nothing; Home's type-shaped names are opaque strings to TrackerRules.
    private const string Hints = @"{
        ""starter_missions"": [""story1""],
        ""mission_requirements"": { ""story1"": [[""Cannon"", ""Mortar""]], ""story2"": [[""Cannon"", ""Mortar""]] },
        ""location_requirements"": {
            ""Farsite - Cache 2"": [[""Cannon"", ""Mortar""]],
            ""Home - Nullify"": [[""Nullifier""], [""Cannon"", ""Mortar""]],
            ""Home - Totems"": [[""Cannon"", ""Mortar""]],
            ""Home - Collect"": [[""Cannon"", ""Mortar""]],
            ""Home - Mission Complete"": [[""Cannon"", ""Mortar""]] },
        ""ern_per_item"": 1 }";

    // Casual logic asks for anti-air the design notes call optional, so a check
    // gated only by that is REACHABLE but not promised - yellow rather than
    // red, as for any soft requirement. Strict keeps the weapon requirement only.
    private const string CasualHints = @"{
        ""starter_missions"": [""story1""],
        ""mission_requirements"": { ""story2"": [[""Cannon"", ""Mortar""]] },
        ""location_requirements"": {
            ""Home - Totems"": [[""Cannon"", ""Mortar""], [""Sniper"", ""Missile Launcher""]] },
        ""strict_location_requirements"": {
            ""Home - Totems"": [[""Cannon"", ""Mortar""]] },
        ""ern_per_item"": 1 }";

    private static SlotState Make(params string[] items) => Build(Hints, items);

    private static SlotState Casual(params string[] items) => Build(CasualHints, items);

    private static SlotState Build(string hints, string[] items)
    {
        var s = new SlotState { Hints = SlotData.FromJson(hints) };
        s.SetAllLocations(new[]
        {
            "Farsite - Cache 1", "Farsite - Cache 2", "Farsite - Mission Complete",
            "Home - Nullify", "Home - Totems", "Home - Collect", "Home - Mission Complete",
        });
        s.ApplyReceivedItems(items);
        return s;
    }

    [Fact]
    public void Locked_WhenUnlockMissing()
    {
        var s = Make("Cannon", "Nullifier");
        Assert.Equal(TrackerStatus.Locked, TrackerRules.LocationStatus(s, 2, "Home - Totems"));
        Assert.Equal(TrackerStatus.Locked, TrackerRules.MissionStatus(s, 2));
    }

    /// <summary>The regression test for the waiver. Farsite's first cache needs
    /// nothing, so it is GREEN with an empty inventory even though the mission
    /// itself needs a weapon - and its second cache is red at the same moment.
    /// </summary>
    [Fact]
    public void WaivedInstance_IsInLogic_WhileItsSiblingIsUnreachable()
    {
        var s = Make();
        Assert.Equal(TrackerStatus.InLogic, TrackerRules.LocationStatus(s, 1, "Farsite - Cache 1"));
        Assert.Equal(TrackerStatus.Locked, TrackerRules.LocationStatus(s, 1, "Farsite - Cache 2"));
        // One takeable check and one unreachable one is Partial (drawn green),
        // not red: the map must not hide the check that can be taken right now.
        Assert.Equal(TrackerStatus.Partial, TrackerRules.MissionStatus(s, 1));
    }

    /// <summary>No weapon means the check cannot be taken at all, so it is RED,
    /// even inside an unlocked mission.
    /// </summary>
    [Fact]
    public void Locked_WhenUnlockedButNoOffense()
    {
        var s = Make("Mission Unlock: Home", "Nullifier");
        Assert.Equal(TrackerStatus.Locked, TrackerRules.LocationStatus(s, 2, "Home - Totems"));
        Assert.Equal(TrackerStatus.Locked, TrackerRules.MissionStatus(s, 2));
    }

    [Fact]
    public void OutOfLogic_WhenOnlyTheSoftTierIsUnmet()
    {
        var s = Casual("Mission Unlock: Home", "Cannon");
        // Reachable (the weapon is held) but casual logic wants anti-air: yellow.
        Assert.Equal(TrackerStatus.OutOfLogic, TrackerRules.LocationStatus(s, 2, "Home - Totems"));

        var armed = Casual("Mission Unlock: Home", "Cannon", "Sniper");
        Assert.Equal(TrackerStatus.InLogic, TrackerRules.LocationStatus(armed, 2, "Home - Totems"));

        var unarmed = Casual("Mission Unlock: Home", "Sniper");
        // No weapon fails the STRICT tier, so red beats yellow.
        Assert.Equal(TrackerStatus.Locked, TrackerRules.LocationStatus(unarmed, 2, "Home - Totems"));
    }

    [Fact]
    public void Partial_WhenSomeObjectivesUnreachable()
    {
        var s = Make("Mission Unlock: Home", "Mortar");
        Assert.Equal(TrackerStatus.InLogic, TrackerRules.LocationStatus(s, 2, "Home - Totems"));
        Assert.Equal(TrackerStatus.Locked, TrackerRules.LocationStatus(s, 2, "Home - Nullify"));
        Assert.Equal(TrackerStatus.Partial, TrackerRules.MissionStatus(s, 2));
    }

    /// <summary>The mission colour is tiered by the best thing left to do: any
    /// green check makes it green, otherwise any yellow makes it yellow, and it
    /// is red only when everything left is red. Done checks do not count.</summary>
    [Fact]
    public void Aggregate_IsTieredByTheBestRemainingCheck()
    {
        TrackerStatus Of(params TrackerStatus[] s) => TrackerRules.Aggregate(s);

        Assert.Equal(TrackerStatus.OutOfLogic, Of(TrackerStatus.Locked, TrackerStatus.OutOfLogic));
        Assert.Equal(TrackerStatus.OutOfLogic,
            Of(TrackerStatus.Done, TrackerStatus.Locked, TrackerStatus.OutOfLogic));
        Assert.Equal(TrackerStatus.Partial,
            Of(TrackerStatus.Locked, TrackerStatus.OutOfLogic, TrackerStatus.InLogic));
        Assert.Equal(TrackerStatus.Partial, Of(TrackerStatus.OutOfLogic, TrackerStatus.InLogic));
        Assert.Equal(TrackerStatus.Partial, Of(TrackerStatus.Locked, TrackerStatus.InLogic));
        Assert.Equal(TrackerStatus.Locked, Of(TrackerStatus.Done, TrackerStatus.Locked));
        Assert.Equal(TrackerStatus.Done, Of(TrackerStatus.Done, TrackerStatus.Done));
    }

    [Fact]
    public void InLogic_WhenEverythingHeld()
    {
        var s = Make("Mission Unlock: Home", "Cannon", "Nullifier");
        Assert.Equal(TrackerStatus.InLogic, TrackerRules.MissionStatus(s, 2));
    }

    [Fact]
    public void Done_WhenAllChecked_AndDoneChecksIgnoredForRemaining()
    {
        var s = Make("Mission Unlock: Home", "Cannon");
        s.MarkChecked("Home - Nullify", true);
        Assert.Equal(TrackerStatus.Done, TrackerRules.LocationStatus(s, 2, "Home - Nullify"));
        // remaining (Totems, Collect, Complete) are all in logic -> InLogic, not Partial
        Assert.Equal(TrackerStatus.InLogic, TrackerRules.MissionStatus(s, 2));

        foreach (var l in MissionRules.LocationsFor(s, 2))
            s.MarkChecked(l, true);
        Assert.Equal(TrackerStatus.Done, TrackerRules.MissionStatus(s, 2));
    }

    /// <summary>A finished check stays grey even when what remains cannot be
    /// reached - the mission goes red, the done check does not.</summary>
    [Fact]
    public void Done_SurvivesAnUnreachableRemainder()
    {
        var s = Make("Mission Unlock: Home");
        s.MarkChecked("Home - Totems", true);
        Assert.Equal(TrackerStatus.Done, TrackerRules.LocationStatus(s, 2, "Home - Totems"));
        Assert.Equal(TrackerStatus.Locked, TrackerRules.MissionStatus(s, 2));
    }

    [Fact]
    public void Done_TakesPriorityOverLocked()
    {
        var s = Make();
        s.MarkChecked("Home - Totems", true);
        Assert.Equal(TrackerStatus.Done, TrackerRules.LocationStatus(s, 2, "Home - Totems"));
    }

    /// <summary>The plugin infers a mission's required-objective checks from its
    /// completion, so the slot_data field carrying that table has to survive the
    /// JSON round trip under its real wire name.</summary>
    [Fact]
    public void RequiredObjectives_ParseFromSlotData()
    {
        var d = SlotData.FromJson(@"{
            ""required_objectives"": { ""story1"": [5], ""story2"": [0, 1, 4] } }");
        Assert.Equal(new[] { 5 }, d.RequiredObjectivesFor("story1"));
        Assert.Equal(new[] { 0, 1, 4 }, d.RequiredObjectivesFor("story2"));
        // A seed generated before the table existed must simply switch the
        // inference off, not throw.
        Assert.Empty(SlotData.FromJson(@"{}").RequiredObjectivesFor("story1"));
        Assert.Empty(d.RequiredObjectivesFor("story9"));
    }

    [Fact]
    public void StrictTableAbsent_TreatsTheTierTableAsStrict()
    {
        // A seed generated before the strict table existed. Unmet requirements
        // must still read red rather than silently becoming yellow.
        var s = Make("Mission Unlock: Home");
        Assert.Empty(s.Hints.StrictLocationRequirements);
        Assert.Equal(TrackerStatus.Locked, TrackerRules.LocationStatus(s, 2, "Home - Totems"));
    }
}
