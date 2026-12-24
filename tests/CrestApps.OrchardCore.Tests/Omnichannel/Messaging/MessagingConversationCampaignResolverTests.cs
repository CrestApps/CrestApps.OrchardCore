using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services.RoutingRules;
using CrestApps.OrchardCore.Tests.Utilities;
using Moq;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

/// <summary>
/// A text a workflow sends after a dialer's call, and the contact's reply to it, record no campaign, so the routing rules
/// find it from the contact's activities: the campaign the contact's latest worked campaign activity ran under.
/// </summary>
public sealed class MessagingConversationCampaignResolverTests
{
    private static readonly DateTime _now = new(2026, 12, 2, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task TheLatestWorkedCampaignActivity_OfAnyContactOnTheNumber_NamesTheCampaign()
    {
        // Arrange: the lead was called by the preview campaign last week and by the power campaign today, on the phone
        // channel, under the lead record; the conversation shows the customer record that shares the number.
        var databasePath = Path.Combine(Path.GetTempPath(), $"messaging-campaign-resolver-{Guid.NewGuid():N}.db");
        var store = await CreateActivityStoreAsync(databasePath);

        try
        {
            await SeedAsync(
                store,
                Activity("a1", "lead-1", "preview", completedUtc: _now.AddDays(-7)),
                Activity("a2", "lead-1", "power", completedUtc: _now.AddMinutes(-10)),
                Activity("a3", "lead-1", campaignId: null, completedUtc: _now.AddMinutes(-1)),
                Activity("a4", "someone-else", "other", completedUtc: _now));

            await using var session = store.CreateSession();
            var resolver = new MessagingConversationCampaignResolver(session, Channels(("+15550000001", ["customer-1", "lead-1"])));

            // Act
            var campaignId = await resolver.ResolveAsync(Conversation("+15550000001", "customer-1"), TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal("power", campaignId);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    [Fact]
    public async Task WithNoWorkedActivity_TheLatestCreatedOneNamesTheCampaign_AndNoActivityNamesNone()
    {
        // Arrange
        var databasePath = Path.Combine(Path.GetTempPath(), $"messaging-campaign-resolver-{Guid.NewGuid():N}.db");
        var store = await CreateActivityStoreAsync(databasePath);

        try
        {
            await SeedAsync(
                store,
                Activity("a1", "lead-1", "preview", createdUtc: _now.AddDays(-2)),
                Activity("a2", "lead-1", "power", createdUtc: _now.AddDays(-1)));

            await using var session = store.CreateSession();
            var resolver = new MessagingConversationCampaignResolver(session, Channels());

            // Act
            var queued = await resolver.ResolveAsync(Conversation("+15550000001", "lead-1"), TestContext.Current.CancellationToken);
            var unknown = await resolver.ResolveAsync(Conversation("+15550000009", "nobody"), TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal("power", queued);
            Assert.Null(unknown);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    private static MessagingConversation Conversation(string contactAddress, string contactId)
        => new()
        {
            ItemId = "c1",
            Channel = "sms",
            ServiceAddress = "+15551110000",
            ContactAddress = contactAddress,
            ContactContentItemId = contactId,
        };

    private static OmnichannelActivity Activity(string itemId, string contactId, string campaignId, DateTime? completedUtc = null, DateTime? createdUtc = null)
        => new()
        {
            ItemId = itemId,
            Channel = "phone",
            ContactContentItemId = contactId,
            CampaignId = campaignId,
            Status = completedUtc is null ? ActivityStatus.NotStated : ActivityStatus.Completed,
            InteractionType = ActivityInteractionType.Manual,
            ScheduledUtc = createdUtc ?? _now.AddDays(-10),
            CreatedUtc = createdUtc ?? _now.AddDays(-10),
            CompletedUtc = completedUtc,
        };

    private static IMessagingChannelResolver Channels(params (string Address, string[] ContactIds)[] contacts)
    {
        var channel = new Mock<IMessagingChannel>();
        channel.SetupGet(value => value.Name).Returns("sms");
        channel.Setup(value => value.FindContactIdsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string address, CancellationToken _) =>
                contacts.FirstOrDefault(contact => contact.Address == address).ContactIds ?? []);

        var resolver = new Mock<IMessagingChannelResolver>();
        resolver.Setup(value => value.Get("sms")).Returns(channel.Object);

        return resolver.Object;
    }

    private static async Task SeedAsync(IStore store, params OmnichannelActivity[] activities)
    {
        await using var session = store.CreateSession();

        foreach (var activity in activities)
        {
            await session.SaveAsync(activity, collection: OmnichannelConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<IStore> CreateActivityStoreAsync(string databasePath)
    {
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={databasePath};Pooling=False"));
        store.RegisterIndexes([new OmnichannelActivityIndexProvider()]);
        await store.InitializeAsync(TestContext.Current.CancellationToken);
        await store.InitializeCollectionAsync(OmnichannelConstants.CollectionName, TestContext.Current.CancellationToken);

        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var schemaBuilder = new SchemaBuilder(store.Configuration, transaction);
        await schemaBuilder.CreateMapIndexTableAsync<OmnichannelActivityIndex>(table => table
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
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }
}
