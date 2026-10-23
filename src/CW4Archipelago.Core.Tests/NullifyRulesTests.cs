using CW4Archipelago.Core;
using Xunit;

namespace CW4Archipelago.Core.Tests;

/// <summary>
/// Nullify progress is the count of SUPPRESSED targets - see NullifyRules.
/// </summary>
public class NullifyRulesTests
{
    private const int Locations = 9;   // We Were Never Alone

    [Fact]
    public void NothingSuppressedIsNoProgress()
        => Assert.Equal(0, NullifyRules.Completed(suppressed: 0, Locations));

    [Fact]
    public void ProgressIsTheSuppressedCount()
    {
        Assert.Equal(2, NullifyRules.Completed(suppressed: 2, Locations));
        Assert.Equal(9, NullifyRules.Completed(suppressed: 9, Locations));
    }

    [Fact]
    public void AResumedSaveCountsWhatIsAlreadySuppressed()
    {
        // A loaded save with every target nullified owes all nine checks at
        // once, with no need to have watched it happen.
        Assert.Equal(9, NullifyRules.Completed(suppressed: 9, Locations));
    }

    [Fact]
    public void MoreSuppressedUnitsThanChecksDoesNotOverCount()
    {
        // A mission may hold nullifiable units that are not checks. Going past
        // the last instance would build a location name that does not exist.
        Assert.Equal(Locations, NullifyRules.Completed(suppressed: 12, Locations));
    }

    [Fact]
    public void AnUnreadableSetSendsNothing()
        => Assert.Equal(-1, NullifyRules.Completed(suppressed: -1, Locations));

    [Fact]
    public void AMissionWithNoNullifyChecksNeverSendsAny()
    {
        Assert.Equal(0, NullifyRules.Completed(suppressed: 0, locationCount: 0));
        Assert.Equal(0, NullifyRules.Completed(suppressed: 4, locationCount: 0));
    }
}
