namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// Somebody who doesn't want to be called isn't.
/// </summary>
public sealed class StopTests(SimulatedSiteFixture fixture) : IClassFixture<SimulatedSiteFixture>
{
    [Fact]
    public async Task Stop_BeforeTheCall_NothingGoesOut()
    {
        // Act
        var world = await RunAsync(new CallSettings(), Stops(1_000), TestScenarios.Record(1, afterMs: 2_000));

        // Assert
        SimulationAssert.Holds(world);
        Assert.Empty(world.Carrier.Legs);
    }

    [Fact]
    public async Task Stop_BetweenTwoAttempts_TheSecondDoesNotGoOut()
    {
        // Act
        var world = await RunAsync(
            new CallSettings { MaxAttempts = 2 },
            TestScenarios.Record(1, TestScenarios.Talks with { Answer = CustomerAnswer.Busy }),
            Stops(60_000));

        // Assert
        SimulationAssert.Holds(world);
        SimulationAssert.Single(world, LegKind.Customer);
    }

    private static CallOperation Stops(int afterMs)
        => new() { Kind = CallOperationKind.Stops, Person = 1, AfterMs = afterMs };

    private Task<CallWorld> RunAsync(CallSettings settings, params CallOperation[] operations)
        => CallWorld.RunAsync(fixture.Site, TestScenarios.Create(settings, agents: 1, operations), cancellationToken: TestContext.Current.CancellationToken);
}
