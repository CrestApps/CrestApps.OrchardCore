using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AI;

/// <summary>
/// Explains why an agent is not getting calls, with the real availability and routing code over doubles, so the reasons are
/// the ones routing acts on.
/// </summary>
public sealed class ExplainAgentNoCallsToolTests
{
    private const string QueueId = "q-preview";

    [Fact]
    public async Task InvokeAsync_WhenTheAgentIsPresentButHoldsAnUnfinishedActivity_SaysThatBlocksNewOffers()
    {
        // Arrange: Available with a live session, but a call they never finished is still open, and their one slot is taken.
        var agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", AgentPresenceStatus.Available, QueueId);
        var session = ContactCenterToolHost.LiveSession(agent, QueueId);
        var open = new Interaction
        {
            ItemId = "int-9",
            ActivityItemId = "act-9",
            AgentId = agent.ItemId,
            CreatedUtc = ContactCenterToolHost.Now.AddHours(-2),
            StartedUtc = ContactCenterToolHost.Now.AddHours(-2),
        }.RestorePersistedStatus(InteractionStatus.Connected);
        var host = HostFor(agent, session, activeCounts: new Dictionary<string, int> { [agent.ItemId] = 1 }, active: [open], waiting: 5);

        // Act
        var result = await host.RunAsync(new ExplainAgentNoCallsTool(), ("agent", "OdayAyoub"));

        // Assert
        var codes = ContactCenterToolHost.FindingCodes(result);
        Assert.Contains("UnfinishedActivity", codes);
        Assert.Equal("certain", result.GetProperty("findings")[0].GetProperty("likelihood").GetString());
        Assert.Contains("act-9", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains("not getting calls", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.False(result.GetProperty("queues").GetProperty("items")[0].GetProperty("eligibleNow").GetBoolean());
    }

    [Fact]
    public async Task InvokeAsync_WhenTheLastCallEndedButTheAfterCallWorkWasNeverFinished_SaysSo()
    {
        // Arrange: the call is over, so it takes none of the agent's capacity; what holds them is their wrap-up state.
        var agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", AgentPresenceStatus.WrapUp, QueueId);
        var wrapUp = new Interaction
        {
            ItemId = "int-7",
            ActivityItemId = "act-7",
            AgentId = agent.ItemId,
            CreatedUtc = ContactCenterToolHost.Now.AddHours(-5),
            WrapUpStartedUtc = ContactCenterToolHost.Now.AddHours(-5),
        }.RestorePersistedStatus(InteractionStatus.Ended);
        var host = HostFor(agent, ContactCenterToolHost.LiveSession(agent, QueueId), wrapUps: [wrapUp], waiting: 3);

        // Act
        var result = await host.RunAsync(new ExplainAgentNoCallsTool(), ("agent", "oday ayoub"));

        // Assert
        var finding = result.GetProperty("findings").EnumerateArray().First(entry => entry.GetProperty("code").GetString() == "UnfinishedActivity");
        Assert.Equal("certain", finding.GetProperty("likelihood").GetString());
        Assert.Contains("routing offers nothing to an agent in wrap-up", finding.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Contains("after-call work was never completed", finding.GetProperty("summary").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheAgentHoldsOneChatOfThree_SaysTheyCanTakeTwoMoreAndDoesNotBlameIt()
    {
        // Arrange: Available, allowed three items at once, and one chat open.
        var agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", AgentPresenceStatus.Available, QueueId);
        agent.MaxConcurrentInteractions = 3;
        var chat = new Interaction
        {
            ItemId = "int-3",
            ActivityItemId = "act-3",
            AgentId = agent.ItemId,
            Channel = InteractionChannel.Chat,
            CreatedUtc = ContactCenterToolHost.Now.AddMinutes(-10),
        }.RestorePersistedStatus(InteractionStatus.Connected);
        var host = HostFor(agent, ContactCenterToolHost.LiveSession(agent, QueueId), activeCounts: new Dictionary<string, int> { [agent.ItemId] = 1 }, active: [chat], waiting: 5);

        // Act
        var result = await host.RunAsync(new ExplainAgentNoCallsTool(), ("agent", "OdayAyoub"));

        // Assert
        var finding = result.GetProperty("findings").EnumerateArray().First(entry => entry.GetProperty("code").GetString() == "UnfinishedActivity");
        Assert.Equal("informational", finding.GetProperty("likelihood").GetString());
        Assert.Contains("can take 2 more", finding.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain(result.GetProperty("findings").EnumerateArray(), entry => entry.GetProperty("likelihood").GetString() == "certain");
        Assert.Contains("nothing blocks them", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.True(result.GetProperty("queues").GetProperty("items")[0].GetProperty("eligibleNow").GetBoolean());
    }

    [Theory]
    [InlineData(1, "Chat", AgentPresenceStatus.Busy, false, "certain", "nothing more until an item is finished")]
    [InlineData(3, "Chat", AgentPresenceStatus.Busy, false, "informational", "can take 2 more")]
    [InlineData(3, "Voice", AgentPresenceStatus.Busy, false, "certain", "one call at a time")]
    [InlineData(3, "Voice", AgentPresenceStatus.WrapUp, true, "certain", "agent in wrap-up")]
    [InlineData(3, "Voice", AgentPresenceStatus.Available, true, "informational", "can take 3 more")]
    public void Analyze_WhenTheAgentHoldsOneItem_BlamesItOnlyWhenRoutingHoldsThemForIt(
        int capacity,
        string channel,
        AgentPresenceStatus presence,
        bool awaitingWrapUp,
        string likelihood,
        string says)
    {
        // Arrange
        var agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", presence, "q-a");
        agent.MaxConcurrentInteractions = capacity;
        var diagnosis = new CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentAvailabilityDiagnosis
        {
            Agent = agent,
            SessionLive = true,
            HasSession = true,
            SignedInAnywhere = true,
        };
        var open = new AgentOpenWork("int-1", "act-1", awaitingWrapUp ? "Ended" : "Connected", ContactCenterToolHost.Now.AddMinutes(-10), awaitingWrapUp, channel);

        // Act
        var analysis = AgentCallAnalyzer.Analyze(new AgentCallFacts(diagnosis, [open], [], [], [], ContactCenterToolHost.Now, TimeSpan.FromHours(12), null, null), ContactCenterToolHost.Times);

        // Assert: the verdict names the open work as a reason only when the finding is certain.
        var finding = Assert.Single(analysis.Findings, entry => entry.Code == "UnfinishedActivity");
        Assert.Equal(likelihood, finding.Likelihood);
        Assert.Contains(says, finding.Summary, StringComparison.Ordinal);
        Assert.Equal(likelihood == "certain", analysis.Verdict.Contains("unfinished item", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvokeAsync_WhenOffersRangOutAfterThirtySecondsAndTheAgentLostTheRecord_ExplainsTheExpiry()
    {
        // Arrange: the agent is Available and eligible, but the last two offers rang for 30 s unanswered and expired.
        var agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", AgentPresenceStatus.Available, QueueId);
        var offers = new[]
        {
            OfferEvent(ContactCenterConstants.Events.OfferExpired, agent.ItemId, "act-1", ContactCenterToolHost.Now.AddMinutes(-40), ringSeconds: 30),
            OfferEvent(ContactCenterConstants.Events.OfferExpired, agent.ItemId, "act-2", ContactCenterToolHost.Now.AddMinutes(-10), ringSeconds: 30),
            OfferEvent(ContactCenterConstants.Events.OfferExpired, "someone-else", "act-3", ContactCenterToolHost.Now.AddMinutes(-5), ringSeconds: 30),
        };
        var host = HostFor(agent, ContactCenterToolHost.LiveSession(agent, QueueId), offers: offers, waiting: 4);

        // Act
        var result = await host.RunAsync(new ExplainAgentNoCallsTool(), ("agent", "OdayAyoub"));

        // Assert
        var expired = result.GetProperty("findings").EnumerateArray().First(entry => entry.GetProperty("code").GetString() == "OfferExpired");
        Assert.Equal("likely", expired.GetProperty("likelihood").GetString());
        Assert.Equal(2, expired.GetProperty("facts").GetProperty("count").GetInt32());
        Assert.Contains("after ringing 30 s", expired.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Contains("act-2", expired.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Contains("loses the reservation", expired.GetProperty("summary").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheAgentIsEligibleAndNothingIsWaiting_SaysThereIsNothingToOfferInsteadOfBlamingTheAgent()
    {
        // Arrange: the preview queue drained, which is what left the agent idle.
        var agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", AgentPresenceStatus.Available, QueueId);
        var host = HostFor(agent, ContactCenterToolHost.LiveSession(agent, QueueId), waiting: 0);

        // Act
        var result = await host.RunAsync(new ExplainAgentNoCallsTool(), ("agent", "OdayAyoub"));

        // Assert
        Assert.Contains("Queue.NothingWaiting", ContactCenterToolHost.FindingCodes(result));
        Assert.DoesNotContain(result.GetProperty("findings").EnumerateArray(), finding => finding.GetProperty("likelihood").GetString() == "certain");
        Assert.Contains("Nothing is waiting", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheAgentIsSignedInNowhereAndHasNoSession_SaysBothAsCertain()
    {
        // Arrange
        var agent = new AgentProfile
        {
            ItemId = "oday",
            UserId = "user-oday",
            UserName = "OdayAyoub",
            PresenceStatus = AgentPresenceStatus.Offline,
            AllowedQueueIds = [QueueId],
        };
        var host = HostFor(agent, null);

        // Act
        var result = await host.RunAsync(new ExplainAgentNoCallsTool(), ("agent", "OdayAyoub"));

        // Assert
        var codes = ContactCenterToolHost.FindingCodes(result);
        Assert.Contains("NotSignedIn", codes);
        Assert.Contains("NoLiveSession", codes);
        Assert.Contains("NotAvailable", codes);
    }

    [Fact]
    public async Task TheRule_WhenTheSupervisorDoesNotOverseeTheAgentsQueues_RefusesAsForANameNobodyHas()
    {
        // Arrange
        var agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", AgentPresenceStatus.Available, QueueId);
        var host = HostFor(agent, ContactCenterToolHost.LiveSession(agent, QueueId));
        host.DoesNotOversee(QueueId);

        // Act
        var notOverseen = await host.DecideAsync(ExplainAgentNoCallsTool.ToolName, ("agent", "OdayAyoub"));
        var nobody = await host.DecideAsync(ExplainAgentNoCallsTool.ToolName, ("agent", "Nobody"));

        // Assert
        Assert.False(notOverseen.IsAllowed);
        Assert.Contains(AgentRosterTool.ToolName, nobody.Reason, StringComparison.Ordinal);
        Assert.Equal(nobody.Reason.Replace("Nobody", "OdayAyoub", StringComparison.Ordinal), notOverseen.Reason);
    }

    [Fact]
    public async Task TheRule_WhenANameFitsSeveralAgents_NamesOnlyTheOnesTheSupervisorOversees()
    {
        // Arrange
        var host = new ContactCenterToolHost()
            .WithAgents(
                ContactCenterToolHost.Agent("a1", "maria one", AgentPresenceStatus.Available, QueueId),
                ContactCenterToolHost.Agent("a2", "maria two", AgentPresenceStatus.Available, QueueId),
                ContactCenterToolHost.Agent("a3", "maria three", AgentPresenceStatus.Available, "q-other"))
            .DoesNotOversee("q-other");

        // Act
        var several = await host.DecideAsync(ExplainAgentNoCallsTool.ToolName, ("agent", "maria"));
        var one = await host.DecideAsync(ExplainAgentNoCallsTool.ToolName, ("agent", "maria t"));

        // Assert: the third fits "maria t" as well as the second, but only the second is there for this person.
        Assert.False(several.IsAllowed);
        Assert.Contains("maria one", several.Reason, StringComparison.Ordinal);
        Assert.Contains("maria two", several.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("maria three", several.Reason, StringComparison.Ordinal);
        Assert.True(one.IsAllowed, one.Reason);
        Assert.Equal("a2", Assert.IsType<AgentProfile>(one.Record).ItemId);
    }

    [Theory]
    [InlineData("?")]
    [InlineData(" - ")]
    [InlineData("...")]
    public async Task TheRule_WhenTheTextHasNoLetterOrDigit_FindsNoAgent(string text)
    {
        // Arrange: with a single agent, a loose match on nothing would pick that agent.
        var host = new ContactCenterToolHost().WithAgents(ContactCenterToolHost.Agent("a1", "maria"));

        // Act
        var decision = await host.DecideAsync(ExplainAgentNoCallsTool.ToolName, ("agent", text));

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public async Task TheRule_WhenTheAgentIsInNoQueue_AllowsEverySupervisor()
    {
        // Arrange: being in no queue is the most common reason an agent gets no calls.
        var host = new ContactCenterToolHost().WithAgents(ContactCenterToolHost.Agent("a1", "maria"));

        // Act & Assert
        Assert.True((await host.DecideAsync(ExplainAgentNoCallsTool.ToolName, ("agent", "maria"))).IsAllowed);
    }

    [Fact]
    public void Analyze_WhenTheAgentIsSignedInOnlyWhereThePersonDoesNotOversee_DoesNotNameThatQueue()
    {
        // Arrange: entitled to Alpha, signed in to Beta, and the person asking oversees Alpha alone.
        var diagnosis = new CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentAvailabilityDiagnosis
        {
            Agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", AgentPresenceStatus.Available, "q-a", "q-b"),
            SessionLive = true,
            HasSession = true,
            SignedInAnywhere = true,
            SignedInQueues = ["Beta"],
            Queues =
            [
                new CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentQueueEligibility { QueueId = "q-a", Name = "Alpha", Entitled = true, Capacity = 1 },
                new CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentQueueEligibility { QueueId = "q-b", Name = "Beta", Entitled = true, SignedIn = true, Capacity = 1 },
            ],
        };
        var overseen = new HashSet<string> { "q-a" };

        // Act
        var signedInElsewhere = AgentCallAnalyzer.Analyze(new AgentCallFacts(diagnosis, [], [], [], [], ContactCenterToolHost.Now, TimeSpan.FromHours(12), "Alpha", overseen), ContactCenterToolHost.Times);
        var askedAboutBeta = AgentCallAnalyzer.Analyze(new AgentCallFacts(diagnosis, [], [], [], [], ContactCenterToolHost.Now, TimeSpan.FromHours(12), "q-b", overseen), ContactCenterToolHost.Times);

        // Assert
        var finding = Assert.Single(signedInElsewhere.Findings, entry => entry.Code == "NotSignedInToQueue");
        Assert.Contains("no queue or campaign you oversee", finding.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("Beta", System.Text.Json.JsonSerializer.Serialize(signedInElsewhere), StringComparison.Ordinal);
        Assert.DoesNotContain("Beta", System.Text.Json.JsonSerializer.Serialize(askedAboutBeta), StringComparison.Ordinal);
    }

    [Fact]
    public void Analyze_WhenOnlyOneQueueIsAskedAbout_FindingsCoverOnlyThatQueue()
    {
        // Arrange
        var diagnosis = new CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentAvailabilityDiagnosis
        {
            Agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", AgentPresenceStatus.Available, "q-a", "q-b"),
            SessionLive = true,
            HasSession = true,
            SignedInAnywhere = true,
            Queues =
            [
                new CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentQueueEligibility { QueueId = "q-a", Name = "Alpha", Entitled = true, SignedIn = true, WaitingCount = 0, Capacity = 1 },
                new CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentQueueEligibility { QueueId = "q-b", Name = "Beta", Entitled = true, SignedIn = true, WaitingCount = 0, Capacity = 1 },
            ],
        };

        // Act
        var analysis = AgentCallAnalyzer.Analyze(new AgentCallFacts(diagnosis, [], [], [], [], ContactCenterToolHost.Now, TimeSpan.FromHours(12), "Alpha", null), ContactCenterToolHost.Times);

        // Assert
        Assert.Single(analysis.Findings, finding => finding.Code == "Queue.NothingWaiting");
        Assert.Contains("Alpha", analysis.Findings.First(finding => finding.Code == "Queue.NothingWaiting").Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheAgentHasNoPhoneOpen_SaysThatIsWhyRoutingPassesThemOver()
    {
        // Arrange: Available, signed in and live, but the soft phone is closed.
        var agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", AgentPresenceStatus.Available, QueueId);
        var host = HostFor(agent, ContactCenterToolHost.LiveSession(agent, QueueId), waiting: 5).HasNoPhoneOpen(agent);

        // Act
        var result = await host.RunAsync(new ExplainAgentNoCallsTool(), ("agent", "OdayAyoub"));

        // Assert
        var finding = Assert.Single(result.GetProperty("findings").EnumerateArray(), entry => entry.GetProperty("code").GetString() == "NoPhoneOpen");
        Assert.Equal("certain", finding.GetProperty("likelihood").GetString());
        Assert.Contains("no phone open", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains("not getting calls", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheLiveSessionDoesNotCarryTheQueue_SaysToSignInAgain()
    {
        // Arrange: the profile is signed in to the queue, the workspace the agent has open is not.
        var agent = ContactCenterToolHost.Agent("oday", "OdayAyoub", AgentPresenceStatus.Available, QueueId);
        var host = HostFor(agent, ContactCenterToolHost.LiveSession(agent), waiting: 5);

        // Act
        var result = await host.RunAsync(new ExplainAgentNoCallsTool(), ("agent", "OdayAyoub"));

        // Assert
        var finding = Assert.Single(result.GetProperty("findings").EnumerateArray(), entry => entry.GetProperty("code").GetString() == "Queue.SessionNotSignedIn");
        Assert.Equal("certain", finding.GetProperty("likelihood").GetString());
        Assert.Contains("Signing in to it again", finding.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("NoLiveSession", ContactCenterToolHost.FindingCodes(result));
    }

    [Theory]
    [InlineData(true, true, null, "informational", false)]
    [InlineData(true, false, null, "informational", false)]
    [InlineData(false, true, null, "certain", true)]
    [InlineData(false, false, null, "informational", false)]
    [InlineData(true, true, "Night desk", "certain", true)]
    [InlineData(true, false, "Night desk", "certain", true)]
    public void Analyze_WhenOneQueueIsClosed_BlamesItOnlyWhenNoOtherQueueCanHandTheAgentWork(
        bool alsoInAnOpenQueue,
        bool signedInToTheClosedQueue,
        string askedAbout,
        string likelihood,
        bool blamed)
    {
        // Arrange
        var closed = new CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentQueueEligibility
        {
            QueueId = "q-night",
            Name = "Night desk",
            Entitled = true,
            SignedIn = signedInToTheClosedQueue,
            Blocker = CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentQueueBlocker.Closed,
            Capacity = 1,
        };
        var open = new CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentQueueEligibility { QueueId = "q-support", Name = "Support", Entitled = true, SignedIn = true, Capacity = 1 };
        var diagnosis = new CrestApps.OrchardCore.ContactCenter.Reports.Models.AgentAvailabilityDiagnosis
        {
            Agent = ContactCenterToolHost.Agent("tom", "Tom", AgentPresenceStatus.Available, "q-support", "q-night"),
            SessionLive = true,
            HasSession = true,
            SignedInAnywhere = true,
            Queues = alsoInAnOpenQueue ? [open, closed] : [closed],
        };

        // Act
        var analysis = AgentCallAnalyzer.Analyze(new AgentCallFacts(diagnosis, [], [], [], [], ContactCenterToolHost.Now, TimeSpan.FromHours(12), askedAbout, null), ContactCenterToolHost.Times);

        // Assert
        var finding = Assert.Single(analysis.Findings, entry => entry.Code == "Queue.Closed");
        Assert.Equal(likelihood, finding.Likelihood);
        Assert.Equal(blamed, analysis.Verdict.Contains("Night desk", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvokeAsync_WhenTheAgentsWorkIsOfAQueueNotOverseen_CountsItWithoutNamingIt()
    {
        // Arrange: two chats and an offer, one chat and the offer from a queue this person does not oversee.
        const string elsewhere = "q-payroll";
        var agent = ContactCenterToolHost.Agent("tom", "Tom", AgentPresenceStatus.Reserved, QueueId, elsewhere);
        agent.MaxConcurrentInteractions = 2;
        Interaction Chat(string id, string queueId) => new Interaction
        {
            ItemId = "int-" + id,
            ActivityItemId = "act-" + id,
            AgentId = agent.ItemId,
            QueueId = queueId,
            Channel = InteractionChannel.Chat,
            CreatedUtc = ContactCenterToolHost.Now.AddMinutes(-10),
        }.RestorePersistedStatus(InteractionStatus.Connected);
        var offer = OfferEvent(ContactCenterConstants.Events.OfferExpired, agent.ItemId, "hidden-offer", ContactCenterToolHost.Now.AddMinutes(-10), ringSeconds: 30, elsewhere);
        var host = new ContactCenterToolHost().DoesNotOversee(elsewhere);
        host.WithAvailability(
            [agent],
            [ContactCenterToolHost.LiveSession(agent, QueueId, elsewhere)],
            new Dictionary<string, int> { [agent.ItemId] = 2 },
            activeInteractions: [Chat("mine", QueueId), Chat("hidden", elsewhere)],
            offerEvents: [offer],
            queues: [new ActivityQueue { ItemId = QueueId, Name = "Preview", Enabled = true }, new ActivityQueue { ItemId = elsewhere, Name = "Payroll", Enabled = true }],
            reservations: [new ActivityReservation { ItemId = "res-hidden", ActivityItemId = "act-hidden-2", QueueId = elsewhere, AgentId = agent.ItemId, CreatedUtc = ContactCenterToolHost.Now.AddSeconds(-5), ExpiresUtc = ContactCenterToolHost.Now.AddSeconds(25) }]);
        host.WithDecisionLog();

        // Act
        var result = await host.RunAsync(new ExplainAgentNoCallsTool(), ("agent", "Tom"));

        // Assert: what holds the agent is still said, and counted.
        var open = Assert.Single(result.GetProperty("findings").EnumerateArray(), entry => entry.GetProperty("code").GetString() == "UnfinishedActivity");
        Assert.Contains("act-mine", open.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Contains("outside the queues you oversee", open.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Contains("OfferExpired", ContactCenterToolHost.FindingCodes(result));
        Assert.DoesNotContain("hidden", result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(elsewhere, result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Payroll", result.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(25, "informational")]
    [InlineData(-25, "certain")]
    public async Task InvokeAsync_WhenRoutingReservedTheAgent_BlamesTheOfferAndNotTheirPresence(int expiresInSeconds, string presenceLikelihood)
    {
        // Arrange: an offer that is open, and one that expired and was never released.
        var agent = ContactCenterToolHost.Agent("maria", "Maria", AgentPresenceStatus.Reserved, QueueId);
        var host = new ContactCenterToolHost();
        host.WithAvailability(
            [agent],
            [ContactCenterToolHost.LiveSession(agent, QueueId)],
            new Dictionary<string, int>(),
            queues: [new ActivityQueue { ItemId = QueueId, Name = "Preview", Enabled = true }],
            reservations: [new ActivityReservation { ItemId = "res-1", ActivityItemId = "act-1", QueueId = QueueId, AgentId = agent.ItemId, CreatedUtc = ContactCenterToolHost.Now.AddSeconds(-35), ExpiresUtc = ContactCenterToolHost.Now.AddSeconds(expiresInSeconds) }]);
        host.WithDecisionLog();

        // Act
        var result = await host.RunAsync(new ExplainAgentNoCallsTool(), ("agent", "Maria"));

        // Assert
        var presence = Assert.Single(result.GetProperty("findings").EnumerateArray(), entry => entry.GetProperty("code").GetString() == "NotAvailable");
        Assert.Equal(presenceLikelihood, presence.GetProperty("likelihood").GetString());
        Assert.Contains("res-1", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    private static ContactCenterToolHost HostFor(
        AgentProfile agent,
        AgentSession session,
        IReadOnlyDictionary<string, int> activeCounts = null,
        IReadOnlyList<Interaction> active = null,
        IReadOnlyList<Interaction> wrapUps = null,
        IReadOnlyList<InteractionEvent> offers = null,
        int waiting = 0)
    {
        var host = new ContactCenterToolHost();
        host.WithAvailability(
            [agent],
            session is null ? [] : [session],
            activeCounts ?? new Dictionary<string, int>(),
            active,
            wrapUps,
            offers,
            queues: [new ActivityQueue { ItemId = QueueId, Name = "Preview", Enabled = true }],
            waiting: new Dictionary<string, int> { [QueueId] = waiting });
        host.WithDecisionLog();

        return host;
    }

    private static InteractionEvent OfferEvent(string eventType, string agentId, string activityId, DateTime occurredUtc, double ringSeconds, string queueId = QueueId)
    {
        var offer = new InteractionEvent
        {
            ItemId = Guid.NewGuid().ToString("N"),
            EventType = eventType,
            AggregateType = nameof(ActivityReservation),
            AggregateId = "res-" + activityId,
            OccurredUtc = occurredUtc,
        };

        offer.SetData(new OfferLifecycleEventData
        {
            ReservationId = "res-" + activityId,
            ActivityItemId = activityId,
            QueueId = queueId,
            AgentId = agentId,
            RingSeconds = ringSeconds,
            SettledUtc = occurredUtc,
        });

        return offer;
    }
}
