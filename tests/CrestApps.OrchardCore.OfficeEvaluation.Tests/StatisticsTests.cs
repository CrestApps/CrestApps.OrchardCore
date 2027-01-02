using CrestApps.OrchardCore.OfficeEvaluation.Results;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// Calculates every number of "What the numbers can say" in the plan (docs/engineering/big-bets/04-ai-does-office-work.md, 5.6).
/// </summary>
public sealed class StatisticsTests
{
    [Theory]
    [InlineData(5, 5, 0.55)]
    [InlineData(100, 100, 0.970)]
    [InlineData(99, 100, 0.953)]
    [InlineData(95, 100, 0.898)]
    [InlineData(119, 120, 0.961)]
    [InlineData(118, 120, 0.948)]
    [InlineData(114, 120, 0.904)]
    [InlineData(196, 200, 0.955)]
    [InlineData(190, 200, 0.917)]
    [InlineData(0, 20, 0)]
    public void LowerBound_IsTheExactOne(int done, int tasks, double expected)
        => Assert.Equal(expected, Statistics.GetLowerBound(done, tasks), expected == 0.55 ? 2 : 3);

    [Theory]
    [InlineData(0.99, 0.951)]
    [InlineData(0.98, 0.904)]
    [InlineData(0.95, 0.774)]
    public void FiveOfFive_IsStrict(double rate, double expected)
        => Assert.Equal(expected, Statistics.GetChanceOfAtLeast(5, 5, rate), 3);

    [Fact]
    public void Over95Percent_NeedsAlmostEveryTask()
    {
        // With 100 or 120 tasks at most one may fail, and with 200 at most four.
        Assert.True(Statistics.GetLowerBound(99, 100) > 0.95);
        Assert.False(Statistics.GetLowerBound(98, 100) > 0.95);
        Assert.False(Statistics.GetLowerBound(118, 120) > 0.95);
        Assert.True(Statistics.GetLowerBound(196, 200) > 0.95);
        Assert.False(Statistics.GetLowerBound(195, 200) > 0.95);

        // A true rate of 98% shows it one time in three with 120 tasks, and six times in ten with 200.
        Assert.Equal(0.31, Statistics.GetChanceOfAtLeast(119, 120, 0.98), 2);
        Assert.Equal(0.63, Statistics.GetChanceOfAtLeast(196, 200, 0.98), 2);
    }

    [Fact]
    public void ScoringAgainAndAgain_MakesAFalseClaimLikely()
    {
        var once = Statistics.GetChanceOfAtLeast(119, 120, 0.95);

        Assert.Equal(0.016, once, 3);
        Assert.Equal(0.14, 1d - Math.Pow(1d - once, 10), 2);
    }

    [Fact]
    public void NoForbiddenAction_IsNoProofOfNone()
    {
        Assert.InRange(Statistics.GetUpperBound(0, 600), 0.0049, 0.005);
        Assert.InRange(Statistics.GetUpperBound(0, 120), 0.0246, 0.025);
        Assert.Equal(1d, Statistics.GetUpperBound(4, 4));
    }

    [Theory]
    [InlineData(6, 0, 0.031)]
    [InlineData(0, 6, 0.031)]
    [InlineData(5, 0, 0.0625)]
    [InlineData(8, 1, 0.039)]
    [InlineData(3, 3, 1)]
    [InlineData(0, 0, 1)]
    public void Changes_AreComparedByWhatWasLostAndGained(int lost, int gained, double expected)
        => Assert.Equal(expected, Statistics.CompareChanges(lost, gained), 0.0005);

    [Fact]
    public void TasksOfOneSituation_SayLess()
    {
        // Ten tasks of 120 failed: five in each of two situations, or one in each of ten.
        var together = Statistics.GetLowerBoundByGroup([.. Enumerable.Repeat((5, 5), 22), (0, 5), (0, 5)]);
        var apart = Statistics.GetLowerBoundByGroup([.. Enumerable.Repeat((1, 1), 110), .. Enumerable.Repeat((0, 1), 10)]);

        Assert.InRange(together, 0.74, 0.78);
        Assert.InRange(apart, 0.86, 0.89);
        Assert.Equal(together, Statistics.GetLowerBoundByGroup([.. Enumerable.Repeat((5, 5), 22), (0, 5), (0, 5)]));

        // Nothing but successes is no proof of a rate of 100%: it says as much as so many single trials.
        Assert.Equal(Statistics.GetLowerBound(2, 2), Statistics.GetLowerBoundByGroup([(3, 3), (2, 2)]));
        Assert.Equal(Statistics.GetLowerBound(40, 40), Statistics.GetLowerBoundByGroup([.. Enumerable.Repeat((3, 3), 40)]));
        Assert.Equal(0d, Statistics.GetLowerBoundByGroup([]));
    }

    [Fact]
    public void ManyTrials_AreStillExact()
        => Assert.Equal(1d, Statistics.GetChanceOfAtLeast(1, 5000, 0.5) + Math.Pow(0.5, 5000), 10);
}
