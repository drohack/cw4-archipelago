using System.Collections.Generic;
using System.Linq;
using CW4Archipelago.Core;
using Xunit;

public class BeatenReportTests
{
    private static void Beat(SlotState state, int mission, bool connected = true)
        => state.MarkChecked(MissionRules.MissionCompleteLocation(mission), connected);

    private static bool Due(IReadOnlyList<string>? sent, SlotState state)
        => MissionRules.BeatenReportDue(sent, MissionRules.BeatenSpecifiers(state));

    [Fact]
    public void Key_IsRawTeamAndSlot()
        => Assert.Equal("cw4_beaten_0_1", MissionRules.BeatenReportKey(team: 0, slot: 1));

    [Fact]
    public void Key_KeepsTeamAndSlotApart()
        => Assert.Equal("cw4_beaten_2_13", MissionRules.BeatenReportKey(team: 2, slot: 13));

    [Fact]
    public void NothingBeaten_IsAnEmptyList()
        => Assert.Empty(MissionRules.BeatenSpecifiers(new SlotState()));

    [Fact]
    public void BothFamilies_InMissionOrder_WhateverOrderTheyWereBeaten()
    {
        var s = new SlotState();
        Beat(s, 22);
        Beat(s, 10);
        Beat(s, 2);
        Assert.Equal(new[] { "story2", "story10", "knucracker2" }, MissionRules.BeatenSpecifiers(s));
    }

    [Fact]
    public void EveryMissionButTheFinale_IsReportedOnceInOrder()
    {
        var s = new SlotState();
        foreach (var m in MissionRules.Titles.Keys)
            Beat(s, m);
        var expected = MissionRules.Titles.Keys
            .Where(m => m != MissionRules.FinalMission)
            .OrderBy(m => m)
            .Select(MissionRules.Specifier)
            .ToList();
        Assert.Equal(expected, MissionRules.BeatenSpecifiers(s));
        Assert.Equal(expected.Count, MissionRules.MissionsBeaten(s));
    }

    [Fact]
    public void BeforeAnythingIsSent_EvenAnEmptyListIsDue()
    {
        Assert.True(Due(null, new SlotState()));
        Assert.False(Due(new List<string>(), new SlotState()));
    }

    [Fact]
    public void ObjectiveCheck_IsNotDue_MissionCompleteIs()
    {
        var s = new SlotState();
        var sent = MissionRules.BeatenSpecifiers(s);
        s.MarkChecked("Home - Totem 1", connected: true);
        Assert.False(Due(sent, s));
        Beat(s, 2);
        Assert.True(Due(sent, s));
    }

    [Fact]
    public void ServerCollectedCompletion_IsDueOnce()
    {
        var s = new SlotState();
        var sent = MissionRules.BeatenSpecifiers(s);
        var collected = new[] { MissionRules.MissionCompleteLocation(5) };

        s.ReconcileChecked(collected);
        Assert.True(Due(sent, s));

        sent = MissionRules.BeatenSpecifiers(s);
        s.ReconcileChecked(collected);
        Assert.False(Due(sent, s));
    }

    [Fact]
    public void MissionBeatenOffline_IsInTheListAfterReconnect()
    {
        var live = new SlotState { Seed = "seed", Slot = "slot" };
        Beat(live, 3, connected: false);
        var state = SessionReconcile.OnConnected(
            live, null, "seed", "slot", new SlotData(),
            new[] { MissionRules.MissionCompleteLocation(3) },
            new List<string>(), new List<string>());
        Assert.Equal(new[] { "story3" }, MissionRules.BeatenSpecifiers(state));
    }

    [Fact]
    public void AnotherSlot_DoesNotInheritTheBeatenList()
    {
        var live = new SlotState { Seed = "seed", Slot = "slot" };
        Beat(live, 3);
        var state = SessionReconcile.OnConnected(
            live, null, "seed", "other", new SlotData(),
            new List<string>(), new List<string>(), new List<string>());
        Assert.Empty(MissionRules.BeatenSpecifiers(state));
    }
}
