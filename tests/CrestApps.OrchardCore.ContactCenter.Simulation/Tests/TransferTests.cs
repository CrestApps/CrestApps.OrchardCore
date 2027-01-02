using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// An agent sends the person they talk to on, and that person is never left with nobody.
/// </summary>
public sealed class TransferTests(SimulatedSiteFixture fixture) : IClassFixture<SimulatedSiteFixture>
{
    private const int _outsider = 1_000;
    private static readonly CustomerPlan _talksLong = TestScenarios.Talks with { TalkMs = 90_000, PatienceMs = 60_000 };
    private static readonly CustomerPlan _waitsLong = TestScenarios.Waits with { TalkMs = 90_000 };

    [Fact]
    public async Task ToAnotherAgent_TheNextAgentTalksToThem()
    {
        // Act
        var world = await RunAsync(agents: 2,
            TestScenarios.CallIn(1, _waitsLong),
            TestScenarios.Agent(AgentAction.TransfersToAgent, afterMs: 15_000) with { Person = 2 },
            TestScenarios.Agent(AgentAction.TransfersToAgent, afterMs: 15_000, agent: 2) with { Person = 1 });

        // Assert
        SimulationAssert.Holds(world);
        var caller = SimulationAssert.Single(world, LegKind.Caller);
        Assert.NotNull(caller.TransferredUtc);
        Assert.Equal(2, world.Carrier.Legs.Where(leg => leg is { Kind: LegKind.Agent, FirstJoinedUtc: not null }).Select(leg => leg.Party).Distinct().Count());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ToTheQueue_TheyWaitThereWithSomethingToHear(int agents)
    {
        // Act
        var world = await RunAsync(agents,
            TestScenarios.CallIn(1, _waitsLong),
            TestScenarios.Agent(AgentAction.TransfersToQueue, afterMs: 15_000),
            TestScenarios.Agent(AgentAction.TransfersToQueue, afterMs: 15_000, agent: agents));

        // Assert
        SimulationAssert.Holds(world);
        Assert.NotNull(SimulationAssert.Single(world, LegKind.Caller).TransferredUtc);
    }

    [Theory]
    [InlineData(CustomerAnswer.Person)]
    [InlineData(CustomerAnswer.Nobody)]
    [InlineData(CustomerAnswer.Busy)]
    [InlineData(CustomerAnswer.Declined)]
    [InlineData(CustomerAnswer.NotInService)]
    public async Task ToANumberOutside_ACallerIsNotLeftInSilence(CustomerAnswer answer)
    {
        // Act
        var world = await RunAsync(agents: 1, TestScenarios.CallIn(1, _waitsLong), SendsOutside(answer));

        // Assert
        SimulationAssert.Holds(world);
        Assert.Equal(answer == CustomerAnswer.Person, SimulationAssert.Single(world, LegKind.Transfer).AnsweredUtc is not null);
    }

    [Theory]
    [InlineData(CustomerAnswer.Person)]
    [InlineData(CustomerAnswer.Nobody)]
    public async Task ToANumberOutside_SomebodyWhoWasCalledIsNotLeftInSilence(CustomerAnswer answer)
    {
        // Act
        var world = await RunAsync(agents: 1, TestScenarios.Record(1, _talksLong), SendsOutside(answer));

        // Assert
        SimulationAssert.Holds(world);
        SimulationAssert.Single(world, LegKind.Transfer);
    }

    [Fact]
    public async Task Hold_KeepsTheCall()
    {
        // Act
        var world = await RunAsync(agents: 1,
            TestScenarios.CallIn(1, _waitsLong),
            TestScenarios.Agent(AgentAction.HoldsCall, afterMs: 15_000) with { DurationMs = 20_000 });

        // Assert
        SimulationAssert.Holds(world);
        Assert.Contains("hold", SimulationAssert.Single(world, LegKind.Caller).Heard);
    }

    private static CallOperation SendsOutside(CustomerAnswer answer)
        => TestScenarios.Agent(AgentAction.TransfersOutside, afterMs: 15_000) with { Person = _outsider, Customer = TestScenarios.Talks with { Answer = answer } };

    private Task<CallWorld> RunAsync(int agents, params CallOperation[] operations)
        => CallWorld.RunAsync(
            fixture.Site,
            TestScenarios.Create(new CallSettings { Mode = DialerMode.Progressive }, agents, operations),
            cancellationToken: TestContext.Current.CancellationToken);
}
