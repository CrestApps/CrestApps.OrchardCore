using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.Tests.Testing.Simulation;

/// <summary>
/// The random source gives the numbers its authors published, so a seed means the same on every machine.
/// </summary>
public sealed class SimulationRandomTests
{
    [Fact]
    public void TheGenerator_MatchesItsPublishedNumbers()
    {
        // Arrange: xoshiro256** from the state 1, 2, 3, 4, and SplitMix64 from 1234567.
        var random = new SimulationRandom(1, 2, 3, 4);
        var state = 1234567UL;

        // Act
        var drawn = Enumerable.Range(0, 10).Select(_ => random.NextUInt64()).ToArray();
        var mixed = Enumerable.Range(0, 5).Select(_ => SimulationRandom.SplitMix(ref state)).ToArray();

        // Assert
        Assert.Equal(
            [
                11520UL, 0UL, 1509978240UL, 1215971899390074240UL, 1216172134540287360UL, 607988272756665600UL,
                16172922978634559625UL, 8476171486693032832UL, 10595114339597558777UL, 2904607092377533576UL,
            ],
            drawn);
        Assert.Equal([6457827717110365317UL, 3203168211198807973UL, 9817491932198370423UL, 4593380528125082431UL, 16408922859458223821UL], mixed);
    }

    [Fact]
    public void OneMoreDraw_FromAStream_LeavesTheOthersAsTheyWere()
    {
        // Arrange
        var first = new SimulationRandom(new SimulationSeed(7));
        var second = new SimulationRandom(new SimulationSeed(7));

        // Act
        second.Stream("prices").NextUInt64();
        second.NextUInt64();

        // Assert
        Assert.Equal(first.Stream("faults").NextUInt64(), second.Stream("faults").NextUInt64());
        Assert.NotEqual(first.Stream("prices").NextUInt64(), second.Stream("prices").NextUInt64());
        Assert.NotEqual(first.Stream("a").NextUInt64(), first.Stream("b").NextUInt64());
    }

    [Fact]
    public void Draws_StayWithinTheirBounds_AndReachThem()
    {
        // Arrange
        var random = new SimulationRandom(new SimulationSeed(11));

        // Act
        var numbers = Enumerable.Range(0, 2_000).Select(_ => random.Next(-3, 3)).ToHashSet();
        var amounts = Enumerable.Range(0, 2_000).Select(_ => random.NextAmount(0.99m, 1.02m)).ToHashSet();
        var days = Enumerable.Range(0, 2_000).Select(_ => random.NextDate(new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 2))).ToHashSet();
        var quantities = Enumerable.Range(0, 2_000).Select(_ => random.NextQuantity(9)).ToHashSet();
        var weighted = Enumerable.Range(0, 2_000).Count(_ => random.PickWeighted([("often", 3.0), ("never", 0), ("rarely", 1.0)]) == "often");
        var waits = Enumerable.Range(0, 20_000).Average(_ => random.NextExponential(TimeSpan.FromSeconds(10)).TotalSeconds);
        var talks = Enumerable.Range(0, 2_001).Select(_ => random.NextLogNormal(TimeSpan.FromMinutes(3), 0.5)).Order().ElementAt(1_000);

        // Assert
        Assert.Equal(Enumerable.Range(-3, 7), numbers.Order());
        Assert.Equal([0.99m, 1.00m, 1.01m, 1.02m], amounts.Order());
        Assert.Equal(3, days.Count);
        Assert.Equal(Enumerable.Range(1, 9), quantities.Order());
        Assert.InRange(weighted, 1_400, 1_600);
        Assert.InRange(waits, 9.5, 10.5);
        Assert.InRange(talks.TotalMinutes, 2.8, 3.2);
        Assert.Equal([1, 2, 3, 4, 5], random.Shuffle([5, 4, 3, 2, 1]).Order());
    }

    [Fact]
    public void ASeed_IsReadBack_AndOneOfAnotherVersionIsRefused()
    {
        // Arrange
        var seed = new SimulationSeed(0x9F3C);

        // Act
        var refused = Assert.Throws<FormatException>(() => SimulationSeed.Parse("v99:0000000000009f3c"));

        // Assert
        Assert.Equal("v1:0000000000009f3c", seed.ToString());
        Assert.Equal(seed, SimulationSeed.Parse(seed.ToString()));
        Assert.Contains("version 99", refused.Message, StringComparison.Ordinal);
        Assert.Throws<FormatException>(() => SimulationSeed.Parse("9f3c"));
        Assert.Equal(1_000, Enumerable.Range(0, 1_000).Select(index => seed.Derive(index)).Distinct().Count());
    }
}
