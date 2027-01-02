using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.Integrations.Rmm;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Core.Signatures;
using CrestApps.OrchardCore.Webhooks.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Integrations.Rmm;

/// <summary>
/// A real SQLite store with the RMM core services, a recording ticket service, a provider the test feeds, a data
/// connection with a webhook secret, and an inbox that keeps each delivery id once (as the provider webhook inbox does).
/// </summary>
internal sealed class RmmTestHarness : IAsyncDisposable
{
    public const string WebhookSecret = "rmm-webhook-secret";
    public const string DataConnectionId = "dc-rmm";
    public const string TriageDesk = "desk-triage";
    public const string ServiceDesk = "desk-service";
    public const string SolvedStatus = "status-solved";

    public static readonly DateTime Now = new(2026, 12, 14, 15, 0, 0, DateTimeKind.Utc);

    private readonly string _path;
    private readonly ServiceProvider _provider;

    private RmmTestHarness(string path, ServiceProvider provider)
    {
        _path = path;
        _provider = provider;
    }

    /// <summary>The tickets opened, by id.</summary>
    public Dictionary<string, ContentItem> Tickets { get; } = new(StringComparer.Ordinal);

    /// <summary>The ticket requests, in order.</summary>
    public List<TicketCreateRequest> Created { get; } = [];

    /// <summary>The status changes, by ticket.</summary>
    public List<(string TicketId, TicketUpdate Update)> Updates { get; } = [];

    /// <summary>Whether the site stops right after the next ticket is committed.</summary>
    public bool StopAfterNextTicket { get; set; }

    /// <summary>What the fake provider lists.</summary>
    public FakeRmmProvider Provider { get; } = new();

    /// <summary>The inbox deliveries kept, by delivery id.</summary>
    public Dictionary<string, ProviderWebhookInboxDelivery> Inbox { get; } = new(StringComparer.Ordinal);

    public static async Task<RmmTestHarness> CreateAsync(Action<IServiceCollection> configureServices = null)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-rmm-{Guid.NewGuid():N}.db");
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));

        store.RegisterIndexes([new RmmConnectionIndexProvider(), new RmmAccountMappingIndexProvider(), new RmmAlertIndexProvider(), new RmmDeviceIndexProvider()], RmmConstants.CollectionName);

        await store.InitializeAsync(cancellationToken);
        await store.InitializeCollectionAsync(RmmConstants.CollectionName, cancellationToken);

        await using (var connection = store.Configuration.ConnectionFactory.CreateConnection())
        {
            await connection.OpenAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

            await RmmIndexing.CreateAsync(new SchemaBuilder(store.Configuration, transaction));
            await transaction.CommitAsync(cancellationToken);
        }

        RmmTestHarness harness = null;
        var services = new ServiceCollection();

        services.AddSingleton(store);
        services.AddScoped(_ => store.CreateSession());
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton<IDistributedLock>(new LocalLock(NullLogger<LocalLock>.Instance));
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == Now));
        services.AddSingleton<IWebhookSignatureValidator, SharedKeyWebhookSignatureValidator>();

        // Tickets: each request opens one; a status change is recorded and moves the ticket's category. Both commit the
        // session, as the ticket service does, so a record read before them and saved after would be inserted again.
        services.AddScoped(serviceProvider =>
        {
            var session = serviceProvider.GetRequiredService<ISession>();
            var tickets = new Mock<ITicketService>();
            tickets.Setup(service => service.CreateAsync(It.IsAny<TicketCreateRequest>(), It.IsAny<CancellationToken>()))
                .Returns(async (TicketCreateRequest request, CancellationToken cancellationToken) =>
                {
                    if (string.IsNullOrEmpty(request.DeskId))
                    {
                        return new TicketResult { Errors = ["Choose a desk for the ticket."] };
                    }

                    var ticket = request.Ticket ?? new ContentItem { ContentItemId = $"ticket-{harness.Tickets.Count + 1}", ContentType = "Ticket" };
                    ticket.DisplayText = request.Subject;
                    ticket.Alter<TicketPart>(part =>
                    {
                        part.DeskId = request.DeskId;
                        part.AccountId = request.AccountId;
                        part.StatusCategory = TicketStatusCategory.New;
                    });
                    harness.Tickets[ticket.ContentItemId] = ticket;
                    harness.Created.Add(request);
                    await session.SaveChangesAsync(cancellationToken);

                    if (harness.StopAfterNextTicket)
                    {
                        harness.StopAfterNextTicket = false;

                        throw new InvalidOperationException("The site stopped.");
                    }

                    return new TicketResult { Ticket = ticket };
                });
            tickets.Setup(service => service.GetAsync(It.IsAny<string>()))
                .ReturnsAsync((string id) => harness.Tickets.GetValueOrDefault(id));
            tickets.Setup(service => service.UpdateAsync(It.IsAny<string>(), It.IsAny<TicketUpdate>(), It.IsAny<TicketActor>(), It.IsAny<CancellationToken>()))
                .Returns(async (string id, TicketUpdate update, TicketActor _, CancellationToken cancellationToken) =>
                {
                    harness.Updates.Add((id, update));
                    harness.Tickets[id].Alter<TicketPart>(part => part.StatusCategory = update.StatusId == SolvedStatus ? TicketStatusCategory.Solved : TicketStatusCategory.Open);
                    await session.SaveChangesAsync(cancellationToken);

                    return new TicketResult { Ticket = harness.Tickets[id] };
                });

            return tickets.Object;
        });

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.NewAsync(It.IsAny<string>()))
            .ReturnsAsync((string type) => new ContentItem { ContentItemId = $"ticket-{harness.Tickets.Count + 1}", ContentType = type });
        services.AddSingleton(contentManager.Object);

        var statuses = new Mock<ICatalog<TicketStatus>>();
        statuses.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TicketStatus>
            {
                new() { ItemId = "status-new", Name = "New", Category = TicketStatusCategory.New, Order = 0 },
                new() { ItemId = "status-closed", Name = "Closed", Category = TicketStatusCategory.Closed, Order = 9 },
                new() { ItemId = SolvedStatus, Name = "Solved", Category = TicketStatusCategory.Solved, Order = 5 },
                new() { ItemId = "status-solved-late", Name = "Solved later", Category = TicketStatusCategory.Solved, Order = 7 },
            });
        services.AddSingleton(statuses.Object);

        // The data connection with the tool's address, its client and the webhook key.
        var dataConnection = new DataConnection { ItemId = DataConnectionId, Name = "rmm", Connector = DataConnectorConstants.Connectors.HttpApi };
        dataConnection.Put(new HttpConnectionSettings
        {
            BaseUrl = "https://rmm.example.com",
            Authentication = new HttpAuthenticationSettings { Type = HttpAuthenticationType.OAuth2, ClientId = "client-1" },
        });
        var secrets = new Dictionary<string, string>
        {
            [RmmConstants.WebhookSecretName] = WebhookSecret,
            [HttpAuthenticationSecrets.ClientSecret] = "client-secret",
        };
        var resolver = new Mock<IDataConnectionResolver>();
        resolver.Setup(value => value.ResolveAsync(DataConnectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new DataConnectorContext(dataConnection, new DictionarySecrets(secrets)));
        services.AddSingleton(resolver.Object);

        // The inbox keeps a delivery once by its id, as the provider webhook inbox does.
        var inbox = new Mock<IProviderWebhookInbox>();
        inbox.Setup(value => value.AcceptAsync(It.IsAny<ProviderWebhookInboxDelivery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProviderWebhookInboxDelivery delivery, CancellationToken _) =>
            {
                if (!harness.Inbox.TryAdd(delivery.DeliveryId, delivery))
                {
                    return new ProviderWebhookInboxAcceptanceResult { Status = ProviderWebhookInboxAcceptanceStatus.Duplicate };
                }

                return new ProviderWebhookInboxAcceptanceResult { Status = ProviderWebhookInboxAcceptanceStatus.Accepted, MessageId = delivery.DeliveryId };
            });
        services.AddSingleton(inbox.Object);

        services.AddRmmCore();
        services.AddScoped<ICatalogEntryHandler<RmmConnection>, RmmConnectionHandler>();
        services.AddScoped<ICatalogEntryHandler<RmmAccountMapping>, RmmAccountMappingHandler>();
        services.AddSingleton<IRmmProvider>(_ => harness.Provider);
        configureServices?.Invoke(services);

        harness = new RmmTestHarness(path, services.BuildServiceProvider());

        return harness;
    }

    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = _provider.CreateAsyncScope();
        var result = await work(scope.ServiceProvider);

        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    public Task<RmmConnection> AddConnectionAsync(Action<RmmConnection> configure = null)
        => InScopeAsync(async services =>
        {
            var connection = new RmmConnection
            {
                ItemId = "conn-1",
                Name = "Monitoring",
                Provider = FakeRmmProvider.ProviderName,
                DataConnectionId = DataConnectionId,
                TriageDeskId = TriageDesk,
                DeskId = ServiceDesk,
            };
            configure?.Invoke(connection);
            await services.GetRequiredService<RmmConnectionStore>().CreateAsync(connection, TestContext.Current.CancellationToken);

            return connection;
        });

    public Task<RmmAccountMapping> MapAsync(string organizationId, string accountId, string deskId = null)
        => InScopeAsync(async services =>
        {
            var mapping = new RmmAccountMapping { ItemId = "map-" + organizationId, ConnectionId = "conn-1", ExternalOrganizationId = organizationId, AccountId = accountId, DeskId = deskId };
            await services.GetRequiredService<RmmAccountMappingStore>().CreateAsync(mapping, TestContext.Current.CancellationToken);

            return mapping;
        });

    public Task<RmmAlertResult> HandleAsync(RmmAlertEvent alert)
        => InScopeAsync(async services =>
        {
            var connection = await services.GetRequiredService<RmmConnectionStore>().FindByIdAsync("conn-1", TestContext.Current.CancellationToken);

            return await services.GetRequiredService<IRmmAlertService>().HandleAsync(connection, alert, TestContext.Current.CancellationToken);
        });

    /// <summary>
    /// Sends a webhook as the tool would: received, kept in the inbox, then handled from it.
    /// </summary>
    public async Task<RmmWebhookReceipt> SendWebhookAsync(string body, string key = WebhookSecret)
    {
        var receipt = await InScopeAsync(services => services.GetRequiredService<RmmWebhookReceiver>()
            .ReceiveAsync("conn-1", name => name == FakeRmmProvider.Header ? key : null, body, TestContext.Current.CancellationToken));

        if (receipt.Status == RmmWebhookReceiptStatus.Accepted)
        {
            await InScopeAsync(async services =>
            {
                var handler = services.GetServices<IProviderWebhookInboxHandler>().Single(candidate => candidate.TechnicalName == RmmConstants.WebhookHandlerName);
                await handler.HandleAsync(Inbox[receipt.MessageId].Payload, TestContext.Current.CancellationToken);

                return true;
            });
        }

        return receipt;
    }

    public Task<IReadOnlyCollection<RmmAlert>> AlertsAsync()
        => InScopeAsync(async services => await services.GetRequiredService<RmmAlertStore>().GetAllAsync(TestContext.Current.CancellationToken));

    public Task<IReadOnlyCollection<RmmConnection>> ConnectionsAsync()
        => InScopeAsync(async services => await services.GetRequiredService<RmmConnectionStore>().GetAllAsync(TestContext.Current.CancellationToken));

    public Task<IReadOnlyList<RmmDevice>> DevicesAsync()
        => InScopeAsync(async services => await services.GetRequiredService<RmmDeviceStore>().ListByConnectionAsync("conn-1", TestContext.Current.CancellationToken));

    public Task<RmmSyncResult> SyncAsync()
        => InScopeAsync(async services =>
        {
            var connection = await services.GetRequiredService<RmmConnectionStore>().FindByIdAsync("conn-1", TestContext.Current.CancellationToken);

            return await services.GetRequiredService<IRmmSyncService>().SyncAsync(connection, TestContext.Current.CancellationToken);
        });

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        try
        {
            File.Delete(_path);
        }
        catch (IOException)
        {
            // The temp file is removed with the temp folder.
        }
    }
}

/// <summary>
/// A provider the test feeds: it lists what <see cref="Organizations"/> and <see cref="Devices"/> hold and reads a
/// webhook body of the form <c>key|raised-or-cleared|device|organization|title</c>.
/// </summary>
internal sealed class FakeRmmProvider : IRmmProvider
{
    public const string ProviderName = "Fake";

    public const string Header = "X-Test-Key";

    public List<RmmOrganizationInfo> Organizations { get; } = [];

    public List<RmmDeviceInfo> Devices { get; } = [];

    /// <summary>Where the syncs that list the devices at once wait for each other, as they do with a slow tool.</summary>
    public RaceWindow Listing { get; set; }

    /// <summary>What listing the devices fails with, when the tool is down.</summary>
    public Exception ListFailure { get; set; }

    public string Name => ProviderName;

    public global::OrchardCore.Localization.LocalizationSource DisplayName { get; } = global::OrchardCore.Localization.LocalizationSource.Create<FakeRmmProvider>("Fake");

    public string SignatureHeader => Header;

    public string SignatureScheme => SharedKeyWebhookSignatureValidator.SchemeName;

    public Task<IReadOnlyList<RmmOrganizationInfo>> ListOrganizationsAsync(DataConnectorContext connection, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<RmmOrganizationInfo>>(Organizations);

    public async Task<IReadOnlyList<RmmDeviceInfo>> ListDevicesAsync(DataConnectorContext connection, CancellationToken cancellationToken = default)
    {
        if (ListFailure is not null)
        {
            throw ListFailure;
        }

        if (Listing is not null)
        {
            await Listing.ArriveAsync(cancellationToken);
        }

        return [.. Devices];
    }

    public RmmAlertEvent ReadWebhook(string payload)
    {
        var parts = payload.Split('|');

        return new RmmAlertEvent
        {
            AlertKey = parts[0],
            Cleared = parts[1] == "cleared",
            ExternalDeviceId = parts[2],
            ExternalOrganizationId = string.IsNullOrEmpty(parts[3]) ? null : parts[3],
            Title = parts[4],

            // A sixth part is the alert's time, as a tool that signs one sends it.
            OccurredUtc = parts.Length > 5 ? DateTime.Parse(parts[5], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal) : null,
        };
    }

    public string DeliveryId(string payload)
        => null;
}

/// <summary>
/// The secrets of a data connection, by name.
/// </summary>
internal sealed class DictionarySecrets(IReadOnlyDictionary<string, string> secrets) : IDataConnectorSecrets
{
    public string Get(string name)
        => secrets.GetValueOrDefault(name);
}
