using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Telephony.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// Each promise is broken by a state made by hand, and kept by the same state put right. A check that never fails proves
/// nothing.
/// </summary>
public sealed class InvariantTests
{
    private static readonly DateTime _now = new(2027, 2, 2, 17, 0, 0, DateTimeKind.Utc);
    private static readonly string _person = People.GetNumber(1);

    [Fact]
    public void EveryLegHasItsDecision_WithoutOne_Breaks()
    {
        // Arrange
        var leg = Leg(LegKind.Customer, decisionId: "decision");
        var decision = new OutboundDecisionRecord
        {
            ItemId = "decision",
            Outcome = OutboundOutcome.Allowed,
            DecidedUtc = _now.AddSeconds(-1),
            Request = new OutboundContactRequest { Destination = PhoneNumber.FromE164(_person) },
        };

        var good = View() with { NewLegs = [leg], Decisions = [decision] };

        // Act & Assert
        AssertBreaks(() => new EveryLegHasItsDecision(), good, good with { NewLegs = [Leg(LegKind.Customer)] });
        AssertBreaks(() => new EveryLegHasItsDecision(), good, good with { Decisions = [] });
        AssertBreaks(() => new EveryLegHasItsDecision(), good, good with { NewLegs = [leg, leg] });
    }

    [Fact]
    public void EveryCallIsLawful_SellingWithoutConsent_Breaks()
    {
        // Arrange
        var bad = View() with { NewLegs = [Leg(LegKind.Customer)], Sells = true };

        // Act & Assert
        AssertBreaks(() => new EveryCallIsLawful(), bad with { Sells = false }, bad);
        AssertBreaks(() => new EveryCallIsLawful(), bad with { IsPaced = false }, bad);
    }

    [Fact]
    public void NoAgentIsStuck_BusyWithNothingToDo_Breaks()
    {
        // Arrange
        var bad = View() with { Agents = [Agent(AgentPresenceStatus.Busy)] };
        var good = bad with { Legs = [Leg(LegKind.Agent, party: "user-01")] };

        // Act & Assert
        AssertBreaksAfter(() => new NoAgentIsStuck(), good, bad, TimeSpan.FromSeconds(181));
        AssertBreaksAfter(() => new NoAgentIsStuck(), bad with { IsCarrierReachable = false }, bad, TimeSpan.FromSeconds(181));
    }

    [Fact]
    public void WrapUpEnds_AfterTheLongestTime_Breaks()
    {
        // Arrange
        var bad = View() with { Agents = [Agent(AgentPresenceStatus.WrapUp)], MaximumWrapUp = TimeSpan.FromMinutes(15) };

        // Act & Assert
        AssertBreaksAfter(() => new WrapUpEnds(), bad with { Agents = [Agent(AgentPresenceStatus.Available)] }, bad, TimeSpan.FromMinutes(18));
    }

    [Fact]
    public void OffersEnd_OpenAfterItsEndOrMadeTwice_Breaks()
    {
        // Arrange
        var offer = Offer("agent-01", _now.AddSeconds(20));
        var good = View() with { Reservations = [offer] };

        // Act & Assert
        AssertBreaks(() => new OffersEnd(), good, good with { Reservations = [Offer("agent-01", _now.AddSeconds(-121))] });
        AssertBreaks(() => new OffersEnd(), good, good with { Reservations = [offer, Offer("agent-02", _now.AddSeconds(20))] });
    }

    [Fact]
    public void NobodyIsLeftAlone_HeardNobodyAndNotCounted_Breaks()
    {
        // Arrange
        var alone = Leg(LegKind.Customer, answeredUtc: _now.AddSeconds(-30));
        alone.EndedUtc = _now.AddSeconds(-20);
        alone.State = LegState.Ended;

        var joined = Leg(LegKind.Customer, answeredUtc: _now.AddSeconds(-30));
        joined.FirstJoinedUtc = _now.AddSeconds(-29);

        var bad = View() with { Legs = [alone], Interactions = [Interaction(alone)], HasEnded = true };

        // Act & Assert
        AssertBreaks(() => new NobodyIsLeftAlone(), bad with { Legs = [joined] }, bad);
    }

    [Fact]
    public void CallsMatchTheCarrier_KnownOnOneSideOnly_Breaks()
    {
        // Arrange
        var leg = Leg(LegKind.Customer);
        var session = new CallSession { ItemId = "session", ProviderCallId = leg.Id }.RestorePersistedState(VoiceCallState.Connected);
        var good = View() with { Legs = [leg], Sessions = [session] };

        // Act & Assert
        AssertBreaksAfter(() => new CallsMatchTheCarrier(), good, good with { Sessions = [] }, TimeSpan.FromSeconds(121));
        AssertBreaksAfter(() => new CallsMatchTheCarrier(), good, good with { Legs = [] }, TimeSpan.FromSeconds(421));
    }

    [Fact]
    public void NobodyHasTwoCalls_TwoAtOnce_Breaks()
    {
        // Arrange
        var first = Leg(LegKind.Agent, "leg-1", "user-01");
        first.JoinedTo.Add("leg-3");
        var second = Leg(LegKind.Agent, "leg-2", "user-01");
        second.JoinedTo.Add("leg-4");

        var good = View() with { Agents = [Agent(AgentPresenceStatus.Busy)], Legs = [first, Leg(LegKind.Customer, "leg-3")] };

        // Act & Assert
        AssertBreaks(() => new NobodyHasTwoCalls(), good, good with { Legs = [first, second] });
        AssertBreaks(() => new NobodyHasTwoCalls(), good, good with { Legs = [Leg(LegKind.Customer, "leg-3"), Leg(LegKind.Customer, "leg-4")] });
    }

    [Fact]
    public void CountsMatchTheCarrier_AnswerNotCounted_Breaks()
    {
        // Arrange
        var answered = Leg(LegKind.Customer, answeredUtc: _now.AddSeconds(-30));
        var unanswered = Leg(LegKind.Customer);
        var bad = View() with { Legs = [answered], Interactions = [Interaction(answered)], HasEnded = true };

        // Act & Assert
        AssertBreaks(() => new CountsMatchTheCarrier(), bad with { Legs = [unanswered] }, bad);
        AssertBreaks(() => new CountsMatchTheCarrier(), bad with { Legs = [unanswered] }, bad with { Interactions = [] });
    }

    [Fact]
    public void FewCallsAreAbandoned_FourInAHundred_Breaks()
    {
        // Arrange
        var good = View() with { HasEnded = true, MaximumAbandonedPercent = 3, Legs = Answers(abandoned: 3) };

        // Act & Assert
        AssertBreaks(() => new FewCallsAreAbandoned(), good, good with { Legs = Answers(abandoned: 4) });
    }

    [Fact]
    public void NoRecordIsLost_InTheMiddleOfNothing_Breaks()
    {
        // Arrange
        var bad = View() with { HasEnded = true, Activities = [new OmnichannelActivity { ItemId = "record", Status = ActivityStatus.Dialing, PreferredDestination = _person }] };

        // Act & Assert
        AssertBreaks(() => new NoRecordIsLost(), bad with { QueueItems = [new QueueItem { ActivityItemId = "record" }] }, bad);
    }

    [Fact]
    public void NobodyIsCalledAfterAStop_CalledASecondLater_Breaks()
    {
        // Arrange
        var bad = View() with { NewLegs = [Leg(LegKind.Customer)], Stops = new Dictionary<string, DateTime> { [_person] = _now.AddSeconds(-1) } };

        // Act & Assert
        AssertBreaks(() => new NobodyIsCalledAfterAStop(), bad with { Stops = new Dictionary<string, DateTime> { [_person] = _now.AddSeconds(1) } }, bad);
    }

    [Fact]
    public void NobodyIsLeftInSilence_AfterATransfer_Breaks()
    {
        // Arrange
        var silent = Leg(LegKind.Caller);
        silent.TransferredUtc = _now.AddSeconds(-30);
        silent.AloneSinceUtc = _now.AddSeconds(-11);

        var listening = Leg(LegKind.Caller);
        listening.TransferredUtc = _now.AddSeconds(-30);
        listening.AloneSinceUtc = _now.AddSeconds(-11);
        listening.Audio = "music";

        // Act & Assert
        AssertBreaks(() => new NobodyIsLeftInSilence(), View() with { Legs = [listening] }, View() with { Legs = [silent] });
    }

    [Fact]
    public void NothingIsLeftOver_AfterEverythingEnded_Breaks()
    {
        // Arrange
        var good = View() with { HasEnded = true, Agents = [Agent(AgentPresenceStatus.Available)] };

        // Act & Assert
        AssertBreaks(() => new NothingIsLeftOver(), good, good with { HeldLocks = ["lock"] });
        AssertBreaks(() => new NothingIsLeftOver(), good, good with { Reservations = [Offer("agent-01", _now)] });
        AssertBreaks(() => new NothingIsLeftOver(), good, good with { Legs = [Leg(LegKind.Agent)] });
        AssertBreaks(() => new NothingIsLeftOver(), good, good with { Agents = [Agent(AgentPresenceStatus.Busy)] });
        AssertBreaks(() => new NothingIsLeftOver(), good, good with { QueueItems = [new QueueItem().RestorePersistedStatus(QueueItemStatus.Assigned)] });
    }

    private static WorldView View()
        => new() { NowUtc = _now };

    private static void AssertBreaks(Func<ICallInvariant> create, WorldView good, WorldView bad)
    {
        Assert.Empty(create().Check(good));
        Assert.NotEmpty(create().Check(bad));
    }

    // A promise with a time limit is kept until the limit has passed, and the clock starts when the state is first seen.
    private static void AssertBreaksAfter(Func<ICallInvariant> create, WorldView good, WorldView bad, TimeSpan limit)
    {
        var invariant = create();

        Assert.Empty(invariant.Check(bad));
        Assert.Empty(invariant.Check(bad with { NowUtc = _now.AddSeconds(60) }));
        Assert.NotEmpty(invariant.Check(bad with { NowUtc = _now + limit }));
        Assert.Empty(invariant.Check(good with { NowUtc = _now + limit }));
    }

    private static SimulatedLeg Leg(LegKind kind, string id = "leg-1", string party = null, string decisionId = null, DateTime? answeredUtc = null)
        => new()
        {
            Id = id,
            Kind = kind,
            Party = party ?? _person,
            CreatedUtc = _now,
            DecisionId = decisionId,
            Plan = TestScenarios.Talks,
            State = answeredUtc is null ? LegState.Ringing : LegState.Answered,
            AnsweredUtc = answeredUtc,
        };

    private static SimulatedLeg[] Answers(int abandoned)
        => [.. Enumerable.Range(1, 100).Select(number =>
        {
            var leg = Leg(LegKind.Customer, $"leg-{number}", answeredUtc: _now.AddMinutes(-5));
            leg.FirstJoinedUtc = leg.AnsweredUtc.Value.AddSeconds(number <= abandoned ? 10 : 1);

            return leg;
        })];

    private static Interaction Interaction(SimulatedLeg leg)
        => new Interaction { ItemId = "interaction", ProviderInteractionId = leg.Id }.RestorePersistedStatus(InteractionStatus.Ended);

    private static AgentProfile Agent(AgentPresenceStatus status)
        => new() { ItemId = "agent-01", UserId = "user-01", PresenceStatus = status, PresenceChangedUtc = _now };

    private static ActivityReservation Offer(string agentId, DateTime expiresUtc)
        => new ActivityReservation { AgentId = agentId, ActivityItemId = "record", ExpiresUtc = expiresUtc }.RestorePersistedStatus(ReservationStatus.Pending);
}
