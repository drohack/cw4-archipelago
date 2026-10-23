using System.Collections.Generic;
using CW4Archipelago.Core;
using Xunit;

namespace CW4Archipelago.Core.Tests;

/// <summary>
/// The counted-objective naming contract, pinned because breaking it fails
/// SILENTLY: Nullify, Totems and Collect locations carry an instance number
/// ("Home - Nullify 1"), so a lookup by ObjectiveLocation's type-shaped name
/// ("Home - Nullify") misses.
/// </summary>
public class CountedObjectiveLocationTests
{
    private static SlotState HomeState()
    {
        var s = new SlotState();
        s.SetAllLocations(new List<string>
        {
            "Home - Cache 1", "Home - Totem 1", "Home - Totem 2",
            "Home - Nullify 1", "Home - Mission Complete",
        });
        // Held, or every location reads Locked and the colour assertions below
        // measure the mission gate instead of the objective they are about.
        s.ReceiveItem(MissionRules.UnlockItem(2));
        return s;
    }

    [Theory]
    [InlineData(0)]   // Nullify
    [InlineData(1)]   // Totems
    [InlineData(4)]   // Collect
    public void CountedObjectivesAreNumberedPerInstance(int objective)
    {
        Assert.True(MissionRules.IsCounted(objective));
        Assert.NotEqual("", MissionRules.InstanceKind(objective));
    }

    [Theory]
    [InlineData(2)]   // Reclaim
    [InlineData(5)]   // Custom
    public void SingleCheckObjectivesAreNot(int objective)
    {
        Assert.False(MissionRules.IsCounted(objective));
        Assert.Equal("", MissionRules.InstanceKind(objective));
    }

    [Fact]
    public void TheSingleCheckNameIsNotARealLocationForACountedObjective()
    {
        // The exact mistake: "Home - Nullify" looks plausible and is not a
        // location, so every lookup built from it silently misses.
        var state = HomeState();
        foreach (var objective in new[] { 0, 1, 4 })
        {
            var single = MissionRules.ObjectiveLocation(2, objective);
            Assert.DoesNotContain(single, state.AllLocations);
        }
    }

    [Fact]
    public void PerInstanceLookupFindsEveryInstance()
    {
        var state = HomeState();
        Assert.Equal(new[] { "Home - Nullify 1" },
            MissionRules.LocationsForObjective(state, 2, 0));
        Assert.Equal(new[] { "Home - Totem 1", "Home - Totem 2" },
            MissionRules.LocationsForObjective(state, 2, 1));
        Assert.Equal(new[] { "Home - Cache 1" },
            MissionRules.LocationsForObjective(state, 2, 4));
    }

    [Fact]
    public void EveryCountedInstanceIsAKnownLocation()
    {
        // What the backfill needs to be true: everything it would send on
        // mission completion is a location this slot actually has.
        var state = HomeState();
        foreach (var objective in new[] { 0, 1, 4 })
            foreach (var loc in MissionRules.LocationsForObjective(state, 2, objective))
                Assert.True(MissionRules.IsLocation(state, loc), loc);
    }

    /// <summary>TryObjectiveComplete backs the map's completion query
    /// (FakeCompletePatch).</summary>
    [Fact]
    public void ACountedObjectiveIsCompleteOnlyWhenEveryInstanceIsChecked()
    {
        var state = HomeState();
        state.MarkChecked("Home - Totem 1", connected: true);
        Assert.True(MissionRules.TryObjectiveComplete(state, 2, 1, out var complete));
        Assert.False(complete);

        state.MarkChecked("Home - Totem 2", connected: true);
        Assert.True(MissionRules.TryObjectiveComplete(state, 2, 1, out complete));
        Assert.True(complete);
    }

    [Fact]
    public void ACheckedCacheCompletesCollect()
    {
        var state = HomeState();
        state.MarkChecked("Home - Cache 1", connected: true);
        Assert.True(MissionRules.TryObjectiveComplete(state, 2, 4, out var complete));
        Assert.True(complete);
        Assert.True(MissionRules.TryObjectiveComplete(state, 2, 0, out complete));
        Assert.False(complete);   // Nullify untouched
    }

    [Fact]
    public void SingleCheckObjectivesAnswerFromTheirOneLocation()
    {
        var state = new SlotState();
        state.SetAllLocations(new List<string> { "Home - Reclaim", "Home - Custom" });
        state.MarkChecked("Home - Reclaim", connected: true);
        Assert.True(MissionRules.TryObjectiveComplete(state, 2, 2, out var complete));
        Assert.True(complete);
        Assert.True(MissionRules.TryObjectiveComplete(state, 2, 5, out complete));
        Assert.False(complete);
    }

    [Fact]
    public void AnObjectiveWithNoLocationLetsTheGameAnswer()
    {
        // Reclaim is not a location in HomeState, so there is nothing to answer
        // from and the caller must fall back to the game.
        Assert.False(MissionRules.TryObjectiveComplete(HomeState(), 2, 2, out _));
    }

    [Fact]
    public void TheMarkerGoesGreyOnlyWhenEveryInstanceIsChecked()
    {
        // Why a half-done objective still shows a colour: one totem is not both.
        var state = HomeState();
        state.MarkChecked("Home - Totem 1", connected: true);
        Assert.Equal(TrackerStatus.InLogic,
            TrackerRules.Aggregate(new[]
            {
                TrackerRules.LocationStatus(state, 2, "Home - Totem 1"),
                TrackerRules.LocationStatus(state, 2, "Home - Totem 2"),
            }));

        state.MarkChecked("Home - Totem 2", connected: true);
        Assert.Equal(TrackerStatus.Done,
            TrackerRules.Aggregate(new[]
            {
                TrackerRules.LocationStatus(state, 2, "Home - Totem 1"),
                TrackerRules.LocationStatus(state, 2, "Home - Totem 2"),
            }));
    }
}
