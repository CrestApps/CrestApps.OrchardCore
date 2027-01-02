using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Telephony.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// The real contact center on the simulated carrier: each kind of call completes, and each thing that can go wrong reaches the
/// application and is dealt with.
/// </summary>
public sealed class CarrierTests(SimulatedSiteFixture fixture) : IClassFixture<SimulatedSiteFixture>
{
    public static TheoryData<DialerMode> PacedModes { get; } = [DialerMode.Progressive, DialerMode.Power, DialerMode.Predictive];

    public static TheoryData<string, string, string, int> Faults { get; } = new()
    {
        { CarrierFaults.Command, "dial", CarrierFaults.Refused, 0 },
        { CarrierFaults.Command, "dial", CarrierFaults.Error, 0 },
        { CarrierFaults.Command, "dial", CarrierFaults.NoAnswer, 0 },
        { CarrierFaults.Command, "ring-agent", CarrierFaults.Refused, 0 },
        { CarrierFaults.Command, "ring-agent", CarrierFaults.Error, 0 },
        { CarrierFaults.Command, "ring-agent", CarrierFaults.NoAnswer, 0 },
        { CarrierFaults.Command, "join", CarrierFaults.Refused, 0 },
        { CarrierFaults.Command, "join", CarrierFaults.NoAnswer, 0 },
        { CarrierFaults.Command, "hangup", CarrierFaults.Error, 0 },
        { CarrierFaults.Webhook, "initiated", CarrierFaults.Lost, 0 },
        { CarrierFaults.Webhook, "ringing", CarrierFaults.Lost, 0 },
        { CarrierFaults.Webhook, "answered", CarrierFaults.Lost, 0 },
        { CarrierFaults.Webhook, "ended", CarrierFaults.Lost, 0 },
        { CarrierFaults.Webhook, "answered", CarrierFaults.Twice, 0 },
        { CarrierFaults.Webhook, "ended", CarrierFaults.Twice, 0 },
        { CarrierFaults.Webhook, "answered", CarrierFaults.Late, 30_000 },
        { CarrierFaults.Webhook, "ended", CarrierFaults.Late, 15_000 },
        { CarrierFaults.Timing, "initiated", CarrierFaults.Early, 0 },
        { CarrierFaults.Line, "answer", CarrierFaults.HangsUpAtOnce, 0 },
    };

    [Theory]
    [MemberData(nameof(PacedModes))]
    public async Task Record_IsCalledAndJoinedToAnAgent(DialerMode mode)
    {
        // Act
        var world = await RunAsync(TestScenarios.OneRecord(mode: mode));

        // Assert
        SimulationAssert.Holds(world);
        var customer = Assert.Single(world.Carrier.Legs, leg => leg.Kind == LegKind.Customer);
        Assert.NotNull(customer.FirstJoinedUtc);
        Assert.Equal(HangupCause.NormalClearing, customer.Cause);
    }

    [Theory]
    [InlineData(CustomerAnswer.Busy)]
    [InlineData(CustomerAnswer.Declined)]
    [InlineData(CustomerAnswer.Nobody)]
    [InlineData(CustomerAnswer.NotInService)]
    public async Task Record_WhoIsNotReached_LeavesTheAgentFree(CustomerAnswer answer)
    {
        // Act
        var world = await RunAsync(TestScenarios.OneRecord(TestScenarios.Talks with { Answer = answer }));

        // Assert
        SimulationAssert.Holds(world);
        Assert.Null(Assert.Single(world.Carrier.Legs, leg => leg.Kind == LegKind.Customer).AnsweredUtc);
        Assert.Equal(AgentPresenceStatus.Available, Assert.Single(world.View.Agents).PresenceStatus);
    }

    [Fact]
    public async Task Caller_WaitsAndIsJoinedToAnAgent()
    {
        // Act
        var world = await RunAsync(TestScenarios.OneCaller());

        // Assert
        SimulationAssert.Holds(world);
        Assert.NotNull(Assert.Single(world.Carrier.Legs, leg => leg.Kind == LegKind.Caller).FirstJoinedUtc);
    }

    [Theory]
    [MemberData(nameof(Faults))]
    public async Task Fault_OnACallOut_IsDealtWith(string boundary, string name, string kind, int milliseconds)
    {
        // Act
        var world = await RunAsync(TestScenarios.OneRecord(faults: TestScenarios.Fault(boundary, name, kind, milliseconds: milliseconds)));

        // Assert
        Assert.Single(world.GetResult().Faults.Items);
        SimulationAssert.Holds(world);
    }

    [Theory]
    [InlineData(CarrierFaults.Command, "answer", CarrierFaults.Refused, 0)]
    [InlineData(CarrierFaults.Command, "answer", CarrierFaults.NoAnswer, 0)]
    [InlineData(CarrierFaults.Command, "ring-agent", CarrierFaults.Error, 0)]
    [InlineData(CarrierFaults.Command, "join", CarrierFaults.Refused, 0)]
    [InlineData(CarrierFaults.Webhook, "initiated", CarrierFaults.Twice, 0)]
    [InlineData(CarrierFaults.Webhook, "answered", CarrierFaults.Lost, 0)]
    [InlineData(CarrierFaults.Webhook, "ended", CarrierFaults.Lost, 0)]
    [InlineData(CarrierFaults.Webhook, "answered", CarrierFaults.Late, 15_000)]
    public async Task Fault_OnACallIn_IsDealtWith(string boundary, string name, string kind, int milliseconds)
    {
        // Act
        var world = await RunAsync(TestScenarios.OneCaller(TestScenarios.Fault(boundary, name, kind, milliseconds: milliseconds)));

        // Assert
        Assert.Single(world.GetResult().Faults.Items);
        SimulationAssert.Holds(world);
    }

    private Task<CallWorld> RunAsync(CallScenario scenario)
        => CallWorld.RunAsync(fixture.Site, scenario, world => world.LongestRun = TimeSpan.FromMinutes(40), TestContext.Current.CancellationToken);
}
