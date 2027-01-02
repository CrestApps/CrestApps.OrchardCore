using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telnyx.Services;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// The same calls through the real Telnyx adapter, its API and its signed webhooks.
/// </summary>
public sealed class TelnyxTests(TelnyxSiteFixture fixture) : IClassFixture<TelnyxSiteFixture>
{
    [Theory]
    [InlineData(DialerMode.Preview)]
    [InlineData(DialerMode.Progressive)]
    [InlineData(DialerMode.Power)]
    [InlineData(DialerMode.Predictive)]
    public async Task Record_IsCalledAndJoinedToAnAgent(DialerMode mode)
    {
        // Act
        var world = await RunAsync(TestScenarios.OneRecord(mode: mode));

        // Assert
        SimulationAssert.Holds(world);
        Assert.NotNull(SimulationAssert.Single(world, LegKind.Customer).FirstJoinedUtc);
    }

    [Fact]
    public async Task Caller_WaitsAndIsJoinedToAnAgent()
    {
        // Act
        var world = await RunAsync(TestScenarios.OneCaller());

        // Assert
        SimulationAssert.Holds(world);
        Assert.NotNull(SimulationAssert.Single(world, LegKind.Caller).FirstJoinedUtc);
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
        Assert.Null(SimulationAssert.Single(world, LegKind.Customer).AnsweredUtc);
    }

    [Theory]
    [MemberData(nameof(CarrierTests.Faults), MemberType = typeof(CarrierTests))]
    public async Task Record_WithAFault_KeepsEveryPromise(string boundary, string name, string kind, int milliseconds)
    {
        // Act
        var world = await RunAsync(TestScenarios.OneRecord(faults: TestScenarios.Fault(boundary, name, kind, milliseconds: milliseconds)));

        // Assert
        SimulationAssert.Holds(world);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Run_WithFaults_KeepsEveryPromise(int seed)
    {
        // Arrange
        var scenario = CallScenarioGenerator.Create(Testing.Simulation.SimulationSeed.Parse($"v1:{seed:x16}"), calls: 15, agents: 4);

        // Act
        var world = await RunAsync(scenario);

        // Assert
        SimulationAssert.Holds(world);
    }

    [Theory]
    [InlineData(LegState.Initiated, null, null, "call.initiated")]
    [InlineData(LegState.Ringing, null, null, "call.ringing")]
    [InlineData(LegState.Answered, null, null, "call.answered")]
    [InlineData(LegState.Answered, AnswerClassification.Machine, null, "call.machine.premium.detection.ended")]
    [InlineData(LegState.Ended, null, HangupCause.Busy, "call.hangup")]
    public void Message_IsReadByTheAdapterAsItWasMeant(LegState state, AnswerClassification? verdict, HangupCause? cause, string expected)
    {
        // Arrange
        var leg = new SimulatedLeg { Id = "sim-1", Kind = LegKind.Customer, Party = "+12125550101", OwnNumber = SimulatedVoiceProvider.OwnNumber, CreatedUtc = DateTime.UnixEpoch, ClientState = "{\"i\":\"x\"}" };
        var notice = new CarrierNotice("notice-1", leg, state, new DateTime(2027, 2, 1, 15, 0, 0, DateTimeKind.Utc), cause, verdict);

        // Act
        var isRead = TelnyxCallEventParser.TryParse(TelnyxWebhooks.Create(notice, "connection").ToJsonString(), out var read);

        // Assert
        Assert.True(isRead);
        Assert.Equal((expected, "sim-1", "notice-1", leg.ClientState, notice.AtUtc), (read.EventType, read.CallControlId, read.EventId, read.ClientState, read.OccurredUtc));
        Assert.Equal(verdict is null ? null : "machine", read.MachineDetectionResult);
        Assert.Equal(cause is null ? null : "user_busy", read.HangupCause);
    }

    private Task<CallWorld> RunAsync(CallScenario scenario)
        => CallWorld.RunAsync(
            fixture.Site,
            scenario with { Settings = scenario.Settings with { Carrier = CarrierKind.Telnyx } },
            cancellationToken: TestContext.Current.CancellationToken);
}
