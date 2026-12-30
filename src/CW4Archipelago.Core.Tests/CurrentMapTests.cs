using System.Collections.Generic;
using CW4Archipelago.Core;
using Xunit;

/// <summary>MissionRules.Roster memoises in a static, so a test class that calls
/// it over and over must not run beside another one that uses it.</summary>
[CollectionDefinition(nameof(CurrentMapTests), DisableParallelization = true)]
public class CurrentMapCollection { }

/// <summary>What Visual Tracker is told about the running mission. The tracker
/// ignores a key or value it does not know, so a wrong one shows only as a tab
/// that never opens.</summary>
[Collection(nameof(CurrentMapTests))]
public class CurrentMapTests
{
    /// <summary>A seed with these missions; none listed means the campaign.</summary>
    private static SlotState Seed(params string[] roster)
        => new() { Hints = new SlotData { MissionRoster = new List<string>(roster) } };

    [Theory]
    [InlineData(1, "Slot:1:Current Map")]
    [InlineData(13, "Slot:13:Current Map")]
    public void Key_IsTheOneVisualTrackerPicks(int slot, string key)
        => Assert.Equal(key, MissionRules.CurrentMapKey(slot));

    [Fact]
    public void CampaignMission_IsItsStoryNumber()
        => Assert.Equal("story2", MissionRules.CurrentMapValue(Seed(), 2));

    [Fact]
    public void SpanMissionInTheSeed_IsItsGuid()
        => Assert.Equal("knucracker1",
                        MissionRules.CurrentMapValue(Seed("story1", "knucracker1", "story19"), 21));

    [Fact]
    public void SpanMissionOutsideTheSeed_IsEmpty()
    {
        Assert.Equal("", MissionRules.CurrentMapValue(Seed(), 21));
        Assert.Equal("", MissionRules.CurrentMapValue(Seed("story1", "knucracker1", "story19"), 22));
    }

    [Fact]
    public void CampaignMissionThatSpanPushedOut_IsEmpty()
        => Assert.Equal("", MissionRules.CurrentMapValue(Seed("story1", "knucracker1", "story19"), 2));

    [Fact]
    public void NoMission_IsEmpty()
    {
        Assert.Equal("", MissionRules.CurrentMapValue(Seed(), 0));
        Assert.Equal("", MissionRules.CurrentMapValue(Seed("knucracker1"), 0));
    }

    [Fact]
    public void EveryMissionInASeedThatHoldsIt_IsItsSpecifier()
    {
        foreach (var mission in MissionRules.Titles.Keys)
        {
            var specifier = MissionRules.Specifier(mission);
            Assert.Equal(specifier, MissionRules.CurrentMapValue(Seed(specifier), mission));
        }
    }

    [Fact]
    public void SameMissionInAnotherSlot_FollowsThatSlotsRoster()
    {
        Assert.Equal("knucracker1", MissionRules.CurrentMapValue(Seed("knucracker1"), 21));
        Assert.Equal("", MissionRules.CurrentMapValue(Seed("knucracker2"), 21));
        Assert.Equal("knucracker1", MissionRules.CurrentMapValue(Seed("knucracker1"), 21));
    }
}
