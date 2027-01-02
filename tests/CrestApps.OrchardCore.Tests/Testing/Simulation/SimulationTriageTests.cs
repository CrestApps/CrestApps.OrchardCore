using CrestApps.OrchardCore.Testing.Simulation.Reports;

namespace CrestApps.OrchardCore.Tests.Testing.Simulation;

/// <summary>
/// What a night that ran in many parts is reported as.
/// </summary>
public sealed class SimulationTriageTests
{
    private const string Stuck = "I3 Agent # is busy with nothing to do after hangup";

    [Fact]
    public void GetGroups_OneCauseInManyParts_IsOneReport()
    {
        // Arrange
        var parts = Enumerable.Range(1, 4)
            .Select(part => Part(new SimulationFailure("I3", Stuck, $"v1:{part:x16}", $"Agent {part} is busy.", part == 3 ? "failures/I3-1.json" : null)))
            .ToArray();

        // Act
        var group = Assert.Single(SimulationTriage.GetGroups(parts, "https://example.com/run"));

        // Assert
        Assert.False(group.IsPrivate);
        Assert.Contains("I3", group.Title, StringComparison.Ordinal);
        Assert.EndsWith($"({group.Key})", group.Title, StringComparison.Ordinal);
        Assert.Contains("4 runs", group.Body, StringComparison.Ordinal);
        Assert.Contains("`I3-1.json`", group.Body, StringComparison.Ordinal);
        Assert.Contains("v1:0000000000000003", group.Body, StringComparison.Ordinal);
        Assert.Contains("https://example.com/run", group.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void GetGroups_TheSameCauseAnotherNight_HasTheSameKey()
    {
        // Act
        var first = SimulationTriage.GetGroups([Part(new SimulationFailure("I3", Stuck, "v1:0000000000000001", "Agent 1 is busy."))]);
        var second = SimulationTriage.GetGroups([Part(new SimulationFailure("I3", Stuck, "v1:0000000000000002", "Agent 7 is busy."))]);
        var other = SimulationTriage.GetGroups([Part(new SimulationFailure("I4", "I4 Agent # writes on", "v1:0000000000000002", "Agent 7 writes on."))]);

        // Assert
        Assert.Equal(first.Single().Key, second.Single().Key);
        Assert.NotEqual(first.Single().Key, other.Single().Key);
    }

    [Fact]
    public void APrivateFailure_IsMarked_AndTheDescriptionOnlyCountsIt()
    {
        // Arrange
        var open = Part() with { PrivateFailures = 1 };
        var hidden = Part(new SimulationFailure("I2", "I2 US-FL hours", "v1:00000000000000ab", "Called at 21:10 in Florida.", IsPrivate: true)) with { IsPrivate = true };

        // Act
        var group = Assert.Single(SimulationTriage.GetGroups([open, hidden]));
        var description = SimulationTriage.Describe([open]);

        // Assert
        Assert.True(group.IsPrivate);
        Assert.Contains("| calls | 10 | 300 | 9000 | 100 | 3.0 | 1 | 33.33 |", description, StringComparison.Ordinal);
        Assert.Contains("1 of the failures", description, StringComparison.Ordinal);
        Assert.DoesNotContain("Florida", description, StringComparison.Ordinal);
        Assert.DoesNotContain("US-FL", description, StringComparison.Ordinal);
    }

    private static SimulationSummary Part(params SimulationFailure[] failures)
        => new()
        {
            Kind = "calls",
            Seed = "v1:0000000000001738",
            Runs = 10,
            Count = 300,
            Events = 9000,
            Seconds = 100,
            Failures = failures,
        };
}
