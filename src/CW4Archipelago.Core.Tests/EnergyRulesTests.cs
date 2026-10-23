using CW4Archipelago.Core;
using Xunit;

public class EnergyRulesTests
{
    private static SlotState WithItems(params string[] items)
    {
        var s = new SlotState();
        s.ApplyReceivedItems(items);
        return s;
    }

    private static SlotState Copies(string item, int n)
    {
        var s = new SlotState();
        var all = new string[n];
        for (int i = 0; i < n; i++) all[i] = item;
        s.ApplyReceivedItems(all);
        return s;
    }

    // Both curves are linear and capped; the per-copy step is derived from the
    // maximum and the copy count (EnergyRules.StorageBonus).

    [Fact]
    public void NoUpgrades_NoBonus()
    {
        var s = new SlotState();
        Assert.Equal(0f, EnergyRules.StorageBonus(s, 200, 8));
        Assert.Equal(0f, EnergyRules.GenerationBonus(s, 10, 8));
    }

    [Fact]
    public void Storage_ReachesTheMaximumOnItsLastCopy()
    {
        // "+200 when you have 8" - so 25 each, exactly on the cap at copy 8.
        Assert.Equal(25f, EnergyRules.StorageBonus(Copies(EnergyRules.StorageItem, 1), 200, 8), 3);
        Assert.Equal(100f, EnergyRules.StorageBonus(Copies(EnergyRules.StorageItem, 4), 200, 8), 3);
        Assert.Equal(200f, EnergyRules.StorageBonus(Copies(EnergyRules.StorageItem, 8), 200, 8), 3);
    }

    [Fact]
    public void Storage_AtTheCeiling_Is36CopiesOf25()
    {
        // The top of the option range: +900 over 36 copies is still 25 each.
        Assert.Equal(25f, EnergyRules.StorageBonus(Copies(EnergyRules.StorageItem, 1), 900, 36), 3);
        Assert.Equal(900f, EnergyRules.StorageBonus(Copies(EnergyRules.StorageItem, 36), 900, 36), 3);
    }

    [Fact]
    public void Generation_ReachesTheMaximumOnItsLastCopy()
    {
        // "+10 max when you have 8" - 1.25 each, which is why the step is
        // DERIVED rather than configured: 1.25 is not an integer setting.
        Assert.Equal(1.25f, EnergyRules.GenerationBonus(Copies(EnergyRules.GenerationItem, 1), 10, 8), 3);
        Assert.Equal(5f, EnergyRules.GenerationBonus(Copies(EnergyRules.GenerationItem, 4), 10, 8), 3);
        Assert.Equal(10f, EnergyRules.GenerationBonus(Copies(EnergyRules.GenerationItem, 8), 10, 8), 3);
    }

    [Fact]
    public void NeitherRunsPastItsMaximum()
    {
        // A hand-edited yaml, or a seed generated before a cap was lowered.
        Assert.Equal(200f, EnergyRules.StorageBonus(Copies(EnergyRules.StorageItem, 99), 200, 8), 3);
        Assert.Equal(10f, EnergyRules.GenerationBonus(Copies(EnergyRules.GenerationItem, 99), 10, 8), 3);
    }

    [Fact]
    public void EveryCopyUpToTheMaximumIsWorthTheSame()
    {
        float prev = 0f;
        for (int n = 1; n <= 8; n++)
        {
            var v = EnergyRules.StorageBonus(Copies(EnergyRules.StorageItem, n), 200, 8);
            Assert.Equal(25f, v - prev, 3);
            prev = v;
        }
    }

    [Fact]
    public void ZeroOrNegativeSettings_AreInertRatherThanHarmful()
    {
        var s = Copies(EnergyRules.StorageItem, 5);
        Assert.Equal(0f, EnergyRules.StorageBonus(s, 0, 8));
        Assert.Equal(0f, EnergyRules.StorageBonus(s, 200, 0));
        Assert.Equal(0f, EnergyRules.StorageBonus(s, -5, 8));
    }

    [Fact]
    public void OtherItems_DoNotCount()
    {
        var s = WithItems("Cannon", "Mission Unlock: Home", EnergyRules.StorageItem);
        Assert.Equal(1, EnergyRules.Count(s, EnergyRules.StorageItem));
        Assert.Equal(0, EnergyRules.Count(s, EnergyRules.GenerationItem));
    }
}
