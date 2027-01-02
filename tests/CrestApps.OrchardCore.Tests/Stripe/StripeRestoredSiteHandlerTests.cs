using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Stripe.Indexes;
using CrestApps.OrchardCore.Stripe.Migrations;
using CrestApps.OrchardCore.Stripe.Models;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Stripe;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// A site that was restored asks Stripe what happened since that moment. The Stripe API is answered by a handler that
/// lists events newest first and in pages, like Stripe does.
/// </summary>
public sealed class StripeRestoredSiteHandlerTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _restorePoint = _now.AddDays(-2);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-stripe-restored-{Guid.NewGuid():N}.db");
    private readonly RecordingPaymentEvents _heard = new();
    private readonly Mock<IRestoredPaymentRecorder> _payments = new();
    private IStore _store;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new ProcessedStripeWebhookEventIndexProvider()]);
        await _store.InitializeAsync(Token);

        await using var connection = _store.Configuration.ConnectionFactory.CreateConnection();
        await connection.OpenAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await new StripeWebhookMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(Token);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task RenewalsPaidMeanwhile_AreHeardOnce_InTheOrderTheyHappened()
    {
        // Arrange
        var stripe = new EventsHandler(Renewal("evt_3", "in_3"), Renewal("evt_2", "in_2"), Renewal("evt_1", "in_1"));
        await MarkHandledAsync("evt_1");

        // Act
        await CatchUpAsync(stripe);
        await CatchUpAsync(stripe);

        // Assert
        Assert.Equal(["in_2", "in_3"], _heard.Renewals);
        Assert.All(stripe.Queries, query => Assert.Contains($"created[gte]={new DateTimeOffset(_restorePoint.AddMinutes(-10)).ToUnixTimeSeconds()}", query, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASavedCardChargedMeanwhile_IsRecordedOnWhatItPaid()
    {
        // Arrange
        RestoredPayment recorded = null;
        _payments
            .Setup(payments => payments.RecordAsync(It.IsAny<RestoredPayment>(), It.IsAny<CancellationToken>()))
            .Callback((RestoredPayment payment, CancellationToken _) => recorded = payment)
            .ReturnsAsync(true);
        var metadata = StripeAttemptMetadata.Create(
            new PaymentAttempt { ItemId = "attempt-1", SessionId = "session-1", ReferenceType = "Transaction", ReferenceId = "transaction-1", ExpectedAmount = 90m, ExpectedTaxAmount = 9.5m },
            (StripeCheckoutPaymentProvider.OffSessionMetadataKey, "true"));

        // Act
        await CatchUpAsync(new EventsHandler(Event("evt_1", EventTypes.PaymentIntentSucceeded, new JsonObject
        {
            ["object"] = "payment_intent",
            ["id"] = "pi_1",
            ["amount"] = 10250,
            ["amount_received"] = 10250,
            ["currency"] = "usd",
            ["created"] = 1_800_000_000,
            ["livemode"] = true,
            ["metadata"] = new JsonObject(metadata.Select(pair => KeyValuePair.Create(pair.Key, (JsonNode)pair.Value))),
        })));

        // Assert
        Assert.Equal("attempt-1", recorded.PaymentAttemptId);
        Assert.Equal("transaction-1", recorded.ReferenceId);
        Assert.Equal("Transaction", recorded.ReferenceType);
        Assert.Equal("pi_1", recorded.ProviderReference);
        Assert.Equal(99.5m, recorded.Amount);
        Assert.Equal("USD", recorded.Currency);
        Assert.Equal(GatewayMode.Live, recorded.GatewayMode);
        Assert.True(recorded.IsOffSession);
    }

    [Fact]
    public async Task AnEventThatFails_IsTriedAgain_AndTheOthersAreNot()
    {
        // Arrange
        var stripe = new EventsHandler(Renewal("evt_2", "in_2"), Renewal("evt_1", "in_1"));
        _heard.Fails = "in_1";

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => CatchUpAsync(stripe));
        _heard.Fails = null;
        await CatchUpAsync(stripe);

        // Assert
        Assert.Equal(["in_2", "in_1"], _heard.Renewals);
    }

    [Fact]
    public async Task ASiteWithoutAKey_AsksNothing()
    {
        // Arrange
        var stripe = new EventsHandler(Renewal("evt_1", "in_1"));

        // Act
        await CatchUpAsync(stripe, apiKey: null);

        // Assert
        Assert.Empty(stripe.Queries);
    }

    private async Task CatchUpAsync(EventsHandler stripe, string apiKey = "sk_test_x")
    {
        await using var services = new ServiceCollection()
            .AddScoped(_ => _store.CreateSession())
            .AddSingleton<IPaymentEvent>(_heard)
            .AddSingleton(_payments.Object)
            .BuildServiceProvider();
        using var httpClient = new HttpClient(stripe, disposeHandler: false);
        var options = Mock.Of<IOptionsMonitor<StripeOptions>>(monitor => monitor.CurrentValue == new StripeOptions { ApiKey = apiKey });
        var handler = new StripeRestoredSiteHandler(
            new StripeClient("sk_test_x", httpClient: new SystemNetHttpClient(httpClient)),
            options,
            services.GetRequiredService<IServiceScopeFactory>(),
            new TestClock(_now),
            NullLogger<StripeRestoredSiteHandler>.Instance);

        await handler.CatchUpAsync(_restorePoint, Token);
    }

    private async Task MarkHandledAsync(string eventId)
    {
        await using var session = _store.CreateSession();
        await session.SaveAsync(new ProcessedStripeWebhookEvent { EventId = eventId, EventType = EventTypes.InvoicePaymentSucceeded, ProcessedUtc = _restorePoint }, cancellationToken: Token);
        await session.SaveChangesAsync(Token);
    }

    private static JsonObject Renewal(string eventId, string invoiceId)
        => Event(eventId, EventTypes.InvoicePaymentSucceeded, new JsonObject
        {
            ["object"] = "invoice",
            ["id"] = invoiceId,
            ["amount_paid"] = 2500,
            ["currency"] = "usd",
            ["billing_reason"] = "subscription_cycle",
            ["parent"] = new JsonObject { ["subscription_details"] = new JsonObject { ["subscription"] = "sub_1" } },
        });

    private static JsonObject Event(string eventId, string type, JsonObject content)
        => new()
        {
            ["object"] = "event",
            ["id"] = eventId,
            ["type"] = type,
            ["api_version"] = StripeConfiguration.ApiVersion,
            ["data"] = new JsonObject { ["object"] = content },
        };

    private sealed class RecordingPaymentEvents : PaymentEventBase
    {
        public List<string> Renewals { get; } = [];

        public string Fails { get; set; }

        public override Task PaymentSucceededAsync(PaymentSucceededContext context, CancellationToken cancellationToken = default)
        {
            if (context.TransactionId == Fails)
            {
                throw new InvalidOperationException("No.");
            }

            Assert.Equal(PaymentReason.SubscriptionCycle, context.Reason);
            Assert.Equal("sub_1", context.Subscription.SubscriptionId);
            Renewals.Add(context.TransactionId);

            return Task.CompletedTask;
        }
    }

    // Two events a page.
    private sealed class EventsHandler(params JsonObject[] newestFirst) : HttpMessageHandler
    {
        public List<string> Queries { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/v1/events", request.RequestUri.AbsolutePath);
            var query = Uri.UnescapeDataString(request.RequestUri.Query);
            Queries.Add(query);

            var after = query.TrimStart('?').Split('&').FirstOrDefault(part => part.StartsWith("starting_after=", StringComparison.Ordinal))?["starting_after=".Length..];
            var rest = newestFirst.SkipWhile(item => after is not null && (string)item["id"] != after).Skip(after is null ? 0 : 1).ToList();
            var page = new JsonObject
            {
                ["object"] = "list",
                ["url"] = "/v1/events",
                ["has_more"] = rest.Count > 2,
                ["data"] = new JsonArray([.. rest.Take(2).Select(item => item.DeepClone())]),
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(page.ToJsonString(), Encoding.UTF8, "application/json") });
        }
    }
}
