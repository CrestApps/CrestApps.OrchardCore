using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Indexes;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

public sealed class OrphanedActivityRecoveryServiceTests
{
    private static readonly DateTime _now = new(2026, 8, 28, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task RecoverCandidates_WhenReservationIsStillLive_LeavesTheRecordAlone()
    {
        // Arrange - an offer that is still ringing (live reservation) is owned by the reservation-expiry sweep.
        var harness = new Harness();
        var activity = harness.NewActivity(ActivityStatus.Reserved, reservationId: "res-1");

        harness.Reservations
            .Setup(m => m.FindByIdAsync("res-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActivityReservation { ExpiresUtc = _now.AddMinutes(5) });

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert
        Assert.Equal(0, recovered);
        harness.VerifyNoRecovery();
    }

    [Fact]
    public async Task RecoverCandidates_WhenInteractionIsUnsettled_LeavesTheRecordAlone()
    {
        // Arrange - a connected, still-live call must never be touched, however old its reservation is.
        var harness = new Harness();
        var activity = harness.NewActivity(ActivityStatus.InProgress);

        harness.Interactions
            .Setup(m => m.FindByActivityIdAsync(activity.ItemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction());

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert
        Assert.Equal(0, recovered);
        harness.VerifyNoRecovery();
    }

    [Fact]
    public async Task RecoverCandidates_WhenStatusIsInProgressAndSettled_TerminatesWithoutRedialing()
    {
        // Arrange - a stranded InProgress record may already have reached the customer, so it is failed, not dialed.
        var harness = new Harness();
        var activity = harness.NewActivity(ActivityStatus.InProgress, campaignId: "campaign-1");

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert
        Assert.Equal(1, recovered);
        Assert.Equal(ActivityStatus.Failed, activity.Status);
        Assert.Equal("orphaned-recovered", activity.TerminalReasonCode);
        Assert.Equal(_now, activity.CompletedUtc);
        harness.VerifyNeverEnqueued();
    }

    [Fact]
    public async Task RecoverCandidates_WhenPreAnswerStatusButInteractionWasAnswered_Terminates()
    {
        // Arrange - the status says pre-answer, but an answered interaction proves the customer was reached.
        var harness = new Harness();
        var activity = harness.NewActivity(ActivityStatus.AwaitingCustomerAnswer, campaignId: "campaign-1");

        harness.Interactions
            .Setup(m => m.FindByActivityIdAsync(activity.ItemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction { AnsweredUtc = _now.AddMinutes(-20) }
                .RestorePersistedStatus(InteractionStatus.Ended));

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert
        Assert.Equal(1, recovered);
        Assert.Equal(ActivityStatus.Failed, activity.Status);
        harness.VerifyNeverEnqueued();
    }

    [Fact]
    public async Task RecoverCandidates_WhenTheAgentIsStillWrappingUp_LeavesTheRecordAlone()
    {
        // Arrange - live, an agent taking longer than the grace period over a call an AI handed them had the record
        // failed under them. The disposition they give is what finishes it.
        var harness = new Harness();
        var activity = harness.NewActivity(ActivityStatus.InProgress);

        harness.Interactions
            .Setup(m => m.FindByActivityIdAsync(activity.ItemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction { AnsweredUtc = _now.AddMinutes(-20), WrapUpStartedUtc = _now.AddMinutes(-15) }
                .RestorePersistedStatus(InteractionStatus.Ended));

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert
        Assert.Equal(0, recovered);
        Assert.Equal(ActivityStatus.InProgress, activity.Status);
        harness.VerifyNoRecovery();
    }

    [Fact]
    public async Task RecoverCandidates_WhenTheAgentLeftWithoutWrappingUp_RecoversTheRecord()
    {
        // Arrange - an agent who signed out while the call was ringing took it all the same, and never closed it.
        var harness = new Harness();
        var activity = harness.NewActivity(ActivityStatus.Dialing);

        harness.Interactions
            .Setup(m => m.FindByActivityIdAsync(activity.ItemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction { AnsweredUtc = _now.AddMinutes(-20), WrapUpStartedUtc = _now.AddMinutes(-17) }
                .RestorePersistedStatus(InteractionStatus.Ended));

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert
        Assert.Equal(1, recovered);
        Assert.Equal(ActivityStatus.Failed, activity.Status);
        harness.VerifyNeverEnqueued();
    }

    [Fact]
    public async Task RecoverCandidates_WhenAnInboundCallerHungUpBeforeAnAgentAnswered_ClosesItAsAbandoned()
    {
        // Arrange - live, two callers who hung up in the phone menu were both recorded as failed calls. The platform
        // answered them to play the menu, so the interaction looks answered; the recorded abandon says otherwise.
        var harness = new Harness();
        var activity = harness.NewActivity(ActivityStatus.InProgress);
        var interaction = new Interaction
        {
            ItemId = "interaction-1",
            Direction = InteractionDirection.Inbound,
            CreatedUtc = _now.AddMinutes(-20),
            AnsweredUtc = _now.AddMinutes(-20),
            EndedUtc = _now.AddMinutes(-19),
        }.RestorePersistedStatus(InteractionStatus.Ended);

        harness.Interactions
            .Setup(m => m.FindByActivityIdAsync(activity.ItemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(interaction);
        harness.RecordedEvents.Add(new InteractionEvent
        {
            InteractionId = "interaction-1",
            AggregateId = "interaction-1",
            EventType = ContactCenterConstants.Events.CallAbandoned,
            OccurredUtc = _now.AddMinutes(-19),
        });

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert
        Assert.Equal(1, recovered);
        Assert.Equal(ActivityStatus.Cancelled, activity.Status);
        Assert.Equal(OrphanedActivityRecoveryService.CallerAbandonedReasonCode, activity.TerminalReasonCode);
        Assert.Equal(_now, activity.CompletedUtc);
        harness.VerifyNeverEnqueued();
    }

    [Fact]
    public async Task RecoverCandidates_WhenTheWrapUpIsFinished_RecoversTheRecord()
    {
        // Arrange
        var harness = new Harness();
        var activity = harness.NewActivity(ActivityStatus.InProgress);

        harness.Interactions
            .Setup(m => m.FindByActivityIdAsync(activity.ItemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction
            {
                AnsweredUtc = _now.AddMinutes(-20),
                WrapUpStartedUtc = _now.AddMinutes(-15),
                WrapUpCompletedUtc = _now.AddMinutes(-14),
            }.RestorePersistedStatus(InteractionStatus.Ended));

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert
        Assert.Equal(1, recovered);
        Assert.Equal(ActivityStatus.Failed, activity.Status);
    }

    [Fact]
    public async Task RecoverCandidates_WhenNeverAnswered_ReturnsToPendingAndReQueues()
    {
        // Arrange - a pre-answer record with no answered interaction was never reached, so it is safe to retry.
        var harness = new Harness();
        var activity = harness.NewActivity(ActivityStatus.Reserved, campaignId: "campaign-1");

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert
        Assert.Equal(1, recovered);
        Assert.Equal(ActivityStatus.Pending, activity.Status);
        Assert.Null(activity.ReservationId);
        Assert.Equal(ActivityAssignmentStatus.Available, activity.AssignmentStatus);
        harness.Queues.Verify(
            q => q.EnqueueAsync(activity.ItemId, "__campaign-queue__campaign-1", null, It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RecoverCandidates_WhenNeverAnsweredButNoCampaign_ReturnsToPendingWithoutReQueuing()
    {
        // Arrange - without a campaign there is no campaign queue to re-enqueue onto; still clear the stuck status.
        var harness = new Harness();
        var activity = harness.NewActivity(ActivityStatus.Dialing);

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert
        Assert.Equal(1, recovered);
        Assert.Equal(ActivityStatus.Pending, activity.Status);
        harness.VerifyNeverEnqueued();
    }

    [Fact]
    public async Task RecoverCandidates_WhenActivityIsAiAutomatic_LeavesTheRecordAlone()
    {
        // Arrange - an AI-automatic activity is owned end to end by the omnichannel AI voice processor. It carries
        // no Contact Center reservation or interaction, so without this guard an InProgress AI call would be read as
        // a connected orphan and terminated to Failed, racing the call's own hangup conclusion.
        var harness = new Harness();
        var activity = harness.NewActivity(
            ActivityStatus.InProgress,
            campaignId: "campaign-1",
            interactionType: ActivityInteractionType.Automated);

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([activity], _now, CancellationToken.None);

        // Assert - it is neither counted, mutated, nor re-enqueued.
        Assert.Equal(0, recovered);
        Assert.Equal(ActivityStatus.InProgress, activity.Status);
        harness.VerifyNoRecovery();
    }

    [Fact]
    public async Task RecoverCandidates_WhenOneRecordThrows_StillRecoversTheRest()
    {
        // Arrange - a failure on one record must not abort the batch.
        var harness = new Harness();
        var faulted = harness.NewActivity(ActivityStatus.InProgress, itemId: "faulted");
        var healthy = harness.NewActivity(ActivityStatus.InProgress, itemId: "healthy", campaignId: "campaign-1");

        harness.Interactions
            .Setup(m => m.FindByActivityIdAsync("faulted", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        // Act
        var recovered = await harness.Service.RecoverCandidatesAsync([faulted, healthy], _now, CancellationToken.None);

        // Assert
        Assert.Equal(1, recovered);
        Assert.Equal(ActivityStatus.Failed, healthy.Status);
    }

    // The automated AI voice dialer's calls stay InProgress for the whole conversation with no Contact Center reservation
    // or interaction, so to this sweep they look like the oldest orphans there are (confirmed live end to end with the
    // exclusion in place). The query never takes them: were they candidates, a batch would fill with calls the
    // per-record guard then skips, and an agent's stranded activity behind them would wait for a pass that never
    // reaches it.
    [Fact]
    public async Task RecoverAsync_OnTheStore_NeverTakesAnAiAutomaticActivity_SoTheAgentsOrphanBehindItIsRecovered()
    {
        // Arrange
        var databasePath = Path.Combine(Path.GetTempPath(), $"cc-orphan-recovery-{Guid.NewGuid():N}.db");
        var store = await CreateActivityStoreAsync(databasePath);

        try
        {
            await using var querySession = store.CreateSession();
            var harness = new Harness(querySession);
            var automated = harness.NewActivity(ActivityStatus.InProgress, itemId: "ai-call", campaignId: "campaign-1", interactionType: ActivityInteractionType.Automated);
            var manual = harness.NewActivity(ActivityStatus.InProgress, itemId: "agent-call", campaignId: "campaign-1");

            await using (var seedSession = store.CreateSession())
            {
                // The AI call is stored first, so it is first in the scan's order.
                await seedSession.SaveAsync(automated, collection: OmnichannelConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
                await seedSession.SaveAsync(manual, collection: OmnichannelConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
                await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            // Act
            var recovered = await harness.Service.RecoverAsync(TimeSpan.FromMinutes(5), maxToRecover: 1, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(1, recovered);
            Assert.Equal(ActivityStatus.Failed, manual.Status);
            Assert.Equal(ActivityStatus.InProgress, automated.Status);
            harness.Writer.Verify(
                w => w.UpdateAsync("ai-call", It.IsAny<Action<OmnichannelActivity>>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    [Theory]
    [InlineData(1, 1, false)]
    [InlineData(2, 2, true)]
    [InlineData(3, 2, true)]
    public async Task FindAsync_OnTheStore_SaysWhetherEveryCandidateWasExamined(int maxToFind, int found, bool readAll)
    {
        // Arrange
        var databasePath = Path.Combine(Path.GetTempPath(), $"cc-orphan-find-{Guid.NewGuid():N}.db");
        var store = await CreateActivityStoreAsync(databasePath);

        try
        {
            await using var querySession = store.CreateSession();
            var harness = new Harness(querySession);

            await using (var seedSession = store.CreateSession())
            {
                foreach (var id in new[] { "first", "second" })
                {
                    await seedSession.SaveAsync(harness.NewActivity(ActivityStatus.InProgress, itemId: id, campaignId: "campaign-1"), collection: OmnichannelConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
                }

                await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            // Act
            var search = await harness.Service.FindAsync(TimeSpan.FromMinutes(5), maxToFind, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(found, search.Activities.Count);
            Assert.Equal(readAll, search.ReadAll);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    private static async Task<IStore> CreateActivityStoreAsync(string databasePath)
    {
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={databasePath};Pooling=False"));
        store.RegisterIndexes([new OmnichannelActivityIndexProvider()]);
        await store.InitializeAsync(TestContext.Current.CancellationToken);
        await store.InitializeCollectionAsync(OmnichannelConstants.CollectionName, TestContext.Current.CancellationToken);

        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await CreateActivityIndexTableAsync(new SchemaBuilder(store.Configuration, transaction));
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }

    internal static Task CreateActivityIndexTableAsync(ISchemaBuilder schemaBuilder)
        => schemaBuilder.CreateMapIndexTableAsync<OmnichannelActivityIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<ActivityKind>("Kind")
            .Column<string>("Source", column => column.WithLength(50))
            .Column<string>("Channel", column => column.WithLength(50))
            .Column<string>("ChannelEndpointId", column => column.WithLength(26))
            .Column<string>("PreferredDestination", column => column.WithLength(255))
            .Column<string>("ContactContentItemId", column => column.WithLength(26))
            .Column<string>("ContactContentType", column => column.WithLength(255))
            .Column<string>("CampaignId", column => column.WithLength(26))
            .Column<string>("DialerProfileId", column => column.Nullable().WithLength(26))
            .Column<string>("SubjectContentType", column => column.WithLength(26))
            .Column<DateTime>("ScheduledUtc", column => column.NotNull())
            .Column<DateTime>("CompletedUtc")
            .Column<int>("Attempts", column => column.NotNull())
            .Column<string>("AssignedToId", column => column.WithLength(26))
            .Column<DateTime>("AssignedToUtc")
            .Column<ActivityAssignmentStatus>("AssignmentStatus")
            .Column<string>("ReservationId", column => column.WithLength(26))
            .Column<string>("ReservedById", column => column.WithLength(26))
            .Column<DateTime>("ReservedUtc")
            .Column<DateTime>("ReservationExpiresUtc")
            .Column<string>("CreatedById", column => column.WithLength(26))
            .Column<string>("DispositionId", column => column.WithLength(26))
            .Column<DateTime>("CreatedUtc", column => column.NotNull())
            .Column<ActivityUrgencyLevel>("UrgencyLevel")
            .Column<ActivityStatus>("Status")
            .Column<ActivityInteractionType>("InteractionType")
            .Column<bool>("AiEscalated")
            .Column<string>("TerminalReasonCode", column => column.Nullable().WithLength(64)),
            collection: OmnichannelConstants.CollectionName);

    private sealed class Harness
    {
        private readonly Dictionary<string, OmnichannelActivity> _activities = new(StringComparer.Ordinal);

        public Mock<IInteractionManager> Interactions { get; } = new();

        public Mock<IActivityReservationManager> Reservations { get; } = new();

        public Mock<IContactCenterActivityWriter> Writer { get; } = new();

        public Mock<IContactCenterWorkStateService> WorkState { get; } = new();

        public Mock<IActivityQueueService> Queues { get; } = new();

        public Mock<IQueueItemManager> QueueItems { get; } = new();

        public List<InteractionEvent> RecordedEvents { get; } = [];

        public Mock<IInteractionEventStore> Events { get; } = new();

        public OrphanedActivityRecoveryService Service { get; }

        public Harness(ISession session = null)
        {
            // The writer loads the activity by id and applies the mutation; here it looks the activity up in the
            // registry and applies the mutation to that same instance so the test can assert the outcome.
            Writer
                .Setup(w => w.UpdateAsync(It.IsAny<string>(), It.IsAny<Action<OmnichannelActivity>>(), It.IsAny<CancellationToken>()))
                .Returns((string id, Action<OmnichannelActivity> mutate, CancellationToken _) =>
                {
                    if (_activities.TryGetValue(id, out var activity))
                    {
                        mutate(activity);
                    }

                    return Task.CompletedTask;
                });

            WorkState
                .Setup(s => s.MutateAsync(It.IsAny<string>(), It.IsAny<Action<ContactCenterWorkState>>(), It.IsAny<CancellationToken>()))
                .Returns((string _, Action<ContactCenterWorkState> mutate, CancellationToken _) =>
                {
                    var state = new ContactCenterWorkState();
                    mutate(state);

                    return Task.FromResult(state);
                });

            Queues
                .Setup(q => q.EnqueueAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<InteractionPriority?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((QueueItem)null);

            Events
                .Setup(e => e.GetByAggregateWindowAsync(
                    It.IsAny<string>(),
                    It.IsAny<IEnumerable<string>>(),
                    It.IsAny<IEnumerable<string>>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => RecordedEvents);

            var clock = new Mock<IClock>();
            clock.SetupGet(c => c.UtcNow).Returns(_now);

            Service = new OrphanedActivityRecoveryService(
                session ?? Mock.Of<ISession>(),
                Interactions.Object,
                Reservations.Object,
                Writer.Object,
                WorkState.Object,
                Queues.Object,
                QueueItems.Object,
                clock.Object,
                NullLogger<OrphanedActivityRecoveryService>.Instance,
                dialerAttemptFinalizer: null,
                Events.Object,
                Options.Create(new AgentAvailabilityOptions()));
        }

        public OmnichannelActivity NewActivity(
            ActivityStatus status,
            string itemId = "activity-1",
            string reservationId = null,
            string campaignId = null,
            ActivityInteractionType interactionType = ActivityInteractionType.Manual)
        {
            var activity = new OmnichannelActivity
            {
                ItemId = itemId,
                Status = status,
                ReservationId = reservationId,
                ReservedUtc = _now.AddMinutes(-30),
                CampaignId = campaignId,
                InteractionType = interactionType,
            };

            _activities[itemId] = activity;

            return activity;
        }

        public void VerifyNoRecovery()
        {
            Writer.Verify(
                w => w.UpdateAsync(It.IsAny<string>(), It.IsAny<Action<OmnichannelActivity>>(), It.IsAny<CancellationToken>()),
                Times.Never);
            VerifyNeverEnqueued();
        }

        public void VerifyNeverEnqueued()
            => Queues.Verify(
                q => q.EnqueueAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<InteractionPriority?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
                Times.Never);
    }
}
