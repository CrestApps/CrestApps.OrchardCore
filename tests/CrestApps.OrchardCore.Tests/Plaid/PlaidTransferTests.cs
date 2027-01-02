using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Plaid;
using CrestApps.OrchardCore.Plaid.Models;
using CrestApps.OrchardCore.Plaid.Services;
using CrestApps.OrchardCore.Tests.Disbursements;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Plaid;

public sealed class PlaidTransferTests
{
    private const string Approved = """{"authorization":{"id":"auth-1","decision":"approved","decision_rationale":null},"request_id":"r"}""";

    [Fact]
    public async Task Release_SendsEachDisbursementAsAPlaidCredit_AndKeepsTheTransferIdAsItsTraceNumber()
    {
        // Arrange
        var (plaid, disbursements, _) = Create(new PlaidTransferSettings { SendToAccountsEnteredByNumber = true });
        plaid.Handler.Answer("transfer/migrate_account", """{"access_token":"access-migrated","account_id":"acc-1","request_id":"r"}""");
        plaid.Handler.Answer("transfer/authorization/create", Approved);
        plaid.Handler.Answer("transfer/create", """{"transfer":{"id":"tr-1","status":"pending"},"request_id":"r"}""");
        var origin = await disbursements.OriginAsync();
        var payee = await disbursements.PayeeAsync("987654321");
        var disbursement = await disbursements.AchAsync(origin, payee, 1250.5m);
        var (batch, _) = await disbursements.Service.CreateBatchAsync(PlaidConstants.TransferProviderName, [disbursement.ItemId], Today(disbursements), "PAYROLL", TestContext.Current.CancellationToken);

        // Act
        var errors = await disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(errors);
        var sent = await disbursements.Manager.FindByIdAsync(disbursement.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(DisbursementStatus.Submitted, sent.Status);
        Assert.Equal("tr-1", sent.TraceNumber);
        Assert.Equal(PlaidConstants.TransferProviderName, sent.Provider);

        var (_, _, migrate) = Assert.Single(plaid.Handler.CallsTo("transfer/migrate_account"));
        Assert.Equal("987654321", migrate["account_number"]!.GetValue<string>());
        Assert.Equal("checking", migrate["account_type"]!.GetValue<string>());

        var (_, _, authorization) = Assert.Single(plaid.Handler.CallsTo("transfer/authorization/create"));
        Assert.Equal("access-migrated", authorization["access_token"]!.GetValue<string>());
        Assert.Equal("acc-1", authorization["account_id"]!.GetValue<string>());
        Assert.Equal("credit", authorization["type"]!.GetValue<string>());
        Assert.Equal("ach", authorization["network"]!.GetValue<string>());
        Assert.Equal("1250.50", authorization["amount"]!.GetValue<string>());
        Assert.Equal("ppd", authorization["ach_class"]!.GetValue<string>());
        Assert.Equal("Pat Doe", authorization["user"]!["legal_name"]!.GetValue<string>());
        Assert.Equal(disbursement.ItemId, authorization["idempotency_key"]!.GetValue<string>());

        var (_, _, transfer) = Assert.Single(plaid.Handler.CallsTo("transfer/create"));
        Assert.Equal("auth-1", transfer["authorization_id"]!.GetValue<string>());
        Assert.Equal("PAYROLL", transfer["description"]!.GetValue<string>());
        Assert.Equal(disbursement.ItemId, transfer["metadata"]!["disbursement_id"]!.GetValue<string>());

        // The item made from the numbers is kept, so the next batch neither reads the number nor makes another.
        var kept = Assert.Single(plaid.Store.Items);
        Assert.True(kept.ForTransfer);
        Assert.Equal(payee.ItemId, kept.BankAccountId);
    }

    [Fact]
    public async Task Release_ReusesTheKeptItem_InsteadOfReadingTheNumberAgain()
    {
        // Arrange
        var (plaid, disbursements, _) = Create(new PlaidTransferSettings { SendToAccountsEnteredByNumber = true });
        plaid.Handler.Answer("transfer/authorization/create", Approved);
        plaid.Handler.Answer("transfer/create", """{"transfer":{"id":"tr-2","status":"pending"},"request_id":"r"}""");
        var origin = await disbursements.OriginAsync();
        var payee = await disbursements.PayeeAsync();
        await plaid.Store.SaveAsync(new PlaidItem
        {
            ItemId = "item-1",
            PlaidAccountId = "linked-acc",
            BankAccountId = payee.ItemId,
            AccessToken = plaid.Protector.Protect(PlaidConstants.AccessTokenPurpose, "access-linked", visibleCharacters: 0),
            Environment = PlaidEnvironment.Sandbox,
        }, TestContext.Current.CancellationToken);
        var disbursement = await disbursements.AchAsync(origin, payee);
        var (batch, _) = await disbursements.Service.CreateBatchAsync(PlaidConstants.TransferProviderName, [disbursement.ItemId], Today(disbursements), TestContext.Current.CancellationToken);

        // Act
        var errors = await disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(errors);
        Assert.Empty(plaid.Handler.CallsTo("transfer/migrate_account"));
        var (_, _, authorization) = Assert.Single(plaid.Handler.CallsTo("transfer/authorization/create"));
        Assert.Equal("access-linked", authorization["access_token"]!.GetValue<string>());
        Assert.Equal("linked-acc", authorization["account_id"]!.GetValue<string>());

        // A batch with no entry description of its own prints the funding account's, as a bank file does.
        Assert.Equal("PAYROLL", Assert.Single(plaid.Handler.CallsTo("transfer/create")).Body["description"]!.GetValue<string>());
    }

    [Fact]
    public void WebhookDeliveryId_KeepsEachTransferEventsUpdateApart_ButAResentItemWebhookIsOne()
    {
        // Arrange
        var transfer = System.Text.Encoding.UTF8.GetBytes("""{"webhook_type":"TRANSFER","webhook_code":"TRANSFER_EVENTS_UPDATE","environment":"sandbox"}""");
        var item = System.Text.Encoding.UTF8.GetBytes("""{"webhook_type":"ITEM","webhook_code":"ERROR","item_id":"item-1"}""");

        // Act + Assert
        Assert.NotEqual(
            global::CrestApps.OrchardCore.Plaid.Endpoints.PlaidWebhookEndpoint.DeliveryId(transfer, "jwt-1"),
            global::CrestApps.OrchardCore.Plaid.Endpoints.PlaidWebhookEndpoint.DeliveryId(transfer, "jwt-2"));
        Assert.Equal(
            global::CrestApps.OrchardCore.Plaid.Endpoints.PlaidWebhookEndpoint.DeliveryId(item, "jwt-1"),
            global::CrestApps.OrchardCore.Plaid.Endpoints.PlaidWebhookEndpoint.DeliveryId(item, "jwt-2"));
    }

    [Fact]
    public async Task Release_OfAnAccountNotLinkedThroughPlaid_SendsNothing_WhenAccountsEnteredByNumberAreOff()
    {
        // Arrange
        var (plaid, disbursements, _) = Create(new PlaidTransferSettings());
        var origin = await disbursements.OriginAsync();
        var payee = await disbursements.PayeeAsync();
        var disbursement = await disbursements.AchAsync(origin, payee);
        var (batch, _) = await disbursements.Service.CreateBatchAsync(PlaidConstants.TransferProviderName, [disbursement.ItemId], Today(disbursements), TestContext.Current.CancellationToken);

        // Act
        var errors = await disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(errors, error => error.Contains("wasn't linked through Plaid", StringComparison.Ordinal));
        Assert.Empty(plaid.Handler.Calls);
        Assert.Equal(DisbursementBatchStatus.Open, (await disbursements.Batches.FindByIdAsync(batch.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.Equal(DisbursementStatus.Batched, (await disbursements.Manager.FindByIdAsync(disbursement.ItemId, TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task Release_WhenPlaidDeclines_FailsThatDisbursementWithPlaidsReason()
    {
        // Arrange
        var (plaid, disbursements, _) = Create(new PlaidTransferSettings { SendToAccountsEnteredByNumber = true, SameDayAch = true });
        plaid.Handler.Answer("transfer/migrate_account", """{"access_token":"access-migrated","account_id":"acc-1","request_id":"r"}""");
        plaid.Handler.Answer("transfer/authorization/create", """{"authorization":{"id":"auth-2","decision":"declined","decision_rationale":{"code":"NSF","description":"Not enough money in the ledger."}},"request_id":"r"}""");
        var origin = await disbursements.OriginAsync();
        var payee = await disbursements.PayeeAsync();
        var disbursement = await disbursements.AchAsync(origin, payee);
        var (batch, _) = await disbursements.Service.CreateBatchAsync(PlaidConstants.TransferProviderName, [disbursement.ItemId], Today(disbursements), TestContext.Current.CancellationToken);

        // Act
        var errors = await disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(errors);
        var failed = await disbursements.Manager.FindByIdAsync(disbursement.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(DisbursementStatus.Failed, failed.Status);
        Assert.Contains("Not enough money in the ledger.", failed.FailureReason, StringComparison.Ordinal);
        Assert.Empty(plaid.Handler.CallsTo("transfer/create"));
        Assert.Equal("same-day-ach", Assert.Single(plaid.Handler.CallsTo("transfer/authorization/create")).Body["network"]!.GetValue<string>());
    }

    [Fact]
    public async Task Release_OfABatchArrivingTooFarAhead_SendsNothing()
    {
        // Arrange
        var (plaid, disbursements, _) = Create(new PlaidTransferSettings { SendToAccountsEnteredByNumber = true, MaxDaysEarly = 2 });
        var origin = await disbursements.OriginAsync();
        var payee = await disbursements.PayeeAsync();
        var disbursement = await disbursements.AchAsync(origin, payee);
        var (batch, _) = await disbursements.Service.CreateBatchAsync(PlaidConstants.TransferProviderName, [disbursement.ItemId], Today(disbursements).AddDays(5), TestContext.Current.CancellationToken);

        // Act
        var errors = await disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(errors, error => error.Contains("Release it on", StringComparison.Ordinal));
        Assert.Empty(plaid.Handler.Calls);
    }

    [Fact]
    public async Task Release_WhenPlaidRefusesTheKeys_LeavesTheBatchUnsent()
    {
        // Arrange
        var (plaid, disbursements, _) = Create(new PlaidTransferSettings { SendToAccountsEnteredByNumber = true });
        plaid.Handler.Answer("transfer/migrate_account", """{"access_token":"access-migrated","account_id":"acc-1","request_id":"r"}""");
        plaid.Handler.Error("transfer/authorization/create", "INVALID_INPUT", "INVALID_API_KEYS");
        var origin = await disbursements.OriginAsync();
        var payee = await disbursements.PayeeAsync();
        var disbursement = await disbursements.AchAsync(origin, payee);
        var (batch, _) = await disbursements.Service.CreateBatchAsync(PlaidConstants.TransferProviderName, [disbursement.ItemId], Today(disbursements), TestContext.Current.CancellationToken);

        // Act
        var errors = await disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(errors, error => error.Contains("before anything was sent", StringComparison.Ordinal));
        Assert.Equal(DisbursementStatus.Batched, (await disbursements.Manager.FindByIdAsync(disbursement.ItemId, TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task EventSync_SettlesAndReturnsTheDisbursementsByTransferId_AndRemembersWhereItStopped()
    {
        // Arrange
        var (plaid, disbursements, sync) = Create(new PlaidTransferSettings { SendToAccountsEnteredByNumber = true });
        plaid.Handler.Answer("transfer/migrate_account", """{"access_token":"access-migrated","account_id":"acc-1","request_id":"r"}""");
        plaid.Handler.Answer("transfer/authorization/create", Approved);
        plaid.Handler.Answer("transfer/create", """{"transfer":{"id":"tr-1","status":"pending"},"request_id":"r"}""");
        plaid.Handler.Answer("transfer/create", """{"transfer":{"id":"tr-2","status":"pending"},"request_id":"r"}""");
        var origin = await disbursements.OriginAsync();
        var payee = await disbursements.PayeeAsync();
        var first = await disbursements.AchAsync(origin, payee, 100m, "statement-1");
        var second = await disbursements.AchAsync(origin, payee, 200m, "statement-2");
        var (batch, _) = await disbursements.Service.CreateBatchAsync(PlaidConstants.TransferProviderName, [first.ItemId, second.ItemId], Today(disbursements), TestContext.Current.CancellationToken);
        Assert.Empty(await disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken));
        plaid.Handler.Answer("transfer/event/sync", """
            {"transfer_events":[
              {"event_id":7,"event_type":"posted","transfer_id":"tr-1","transfer_type":"credit"},
              {"event_id":8,"event_type":"settled","transfer_id":"tr-1","transfer_type":"credit"},
              {"event_id":9,"event_type":"returned","transfer_id":"tr-2","transfer_type":"credit","failure_reason":{"failure_code":"R03","description":"No account"}},
              {"event_id":10,"event_type":"sweep.settled","transfer_id":"","sweep_id":"sw-1"}
            ],"has_more":false,"request_id":"r"}
            """);

        // Act
        var moved = await sync.SyncAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, moved);
        Assert.Equal(DisbursementStatus.Settled, (await disbursements.Manager.FindByIdAsync(first.ItemId, TestContext.Current.CancellationToken)).Status);
        var returned = await disbursements.Manager.FindByIdAsync(second.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(DisbursementStatus.Returned, returned.Status);
        Assert.Equal("R03", returned.FailureCode);
        Assert.Equal(DisbursementBatchStatus.Settled, (await disbursements.Batches.FindByIdAsync(batch.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.Equal(10, plaid.Cursor.LastEventId);
        Assert.Equal(0, Assert.Single(plaid.Handler.CallsTo("transfer/event/sync")).Body["after_id"]!.GetValue<long>());

        // Running again asks only for what came after, and an event seen twice moves nothing.
        plaid.Handler.Answer("transfer/event/sync", """{"transfer_events":[],"has_more":false,"request_id":"r"}""");
        Assert.Equal(0, await sync.SyncAsync(TestContext.Current.CancellationToken));
        Assert.Equal(10, plaid.Handler.CallsTo("transfer/event/sync").Last().Body["after_id"]!.GetValue<long>());
    }

    private static DateOnly Today(DisbursementsTestContext context)
        => DateOnly.FromDateTime(context.Banking.Now);

    private static (PlaidTransferTestContext Plaid, DisbursementsTestContext Disbursements, PlaidTransferEventSync Sync) Create(PlaidTransferSettings settings)
    {
        var plaid = new PlaidTransferTestContext();
        var site = new SiteSettings();
        site.Put(settings);

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        DisbursementsTestContext disbursements = null;
        var clock = new Mock<IClock>();
        clock.SetupGet(entry => entry.UtcNow).Returns(() => disbursements.Banking.Now);

        var provider = new LateBoundProvider();
        disbursements = new DisbursementsTestContext(provider);
        provider.Inner = new PlaidTransferDisbursementProvider(
            plaid.Client,
            plaid.Credentials,
            plaid.Store,
            plaid.Protector,
            disbursements.Banking.Manager,
            disbursements.Banking.Service,
            [disbursements.Ach.ProfileService],
            siteService.Object,
            new global::CrestApps.OrchardCore.Ach.Services.FederalReserveBankingCalendar(),
            disbursements.Checks.LocalClock,
            clock.Object,
            RecipeRoundTrip.Localizer<PlaidTransferDisbursementProvider>());

        var sync = new PlaidTransferEventSync(
            plaid.Client,
            plaid.Credentials,
            disbursements.Manager,
            disbursements.Batches,
            disbursements.Service,
            disbursements.Locks,
            plaid.Cursor,
            NullLogger<PlaidTransferEventSync>.Instance);

        return (plaid, disbursements, sync);
    }

    /// <summary>
    /// The Plaid provider, made once the disbursement context it needs exists.
    /// </summary>
    private sealed class LateBoundProvider : global::CrestApps.OrchardCore.Banking.Disbursements.Services.IDisbursementProvider
    {
        public PlaidTransferDisbursementProvider Inner { get; set; }

        public string Name => PlaidConstants.TransferProviderName;

        public Microsoft.Extensions.Localization.LocalizedString DisplayName => new(Name, "Plaid Transfer (ACH)");

        public string Method => "Ach";

        public Task<DisbursementSubmitResult> SubmitAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
            => Inner.SubmitAsync(batch, disbursements, cancellationToken);
    }
}

/// <summary>
/// The Plaid services and an in-memory transfer event cursor.
/// </summary>
internal sealed class PlaidTransferTestContext
{
    private readonly PlaidTestContext _plaid = new();

    public FakePlaidHandler Handler => _plaid.Handler;

    public FixedPlaidCredentials Credentials => _plaid.Credentials;

    public InMemoryPlaidItemStore Store => _plaid.Store;

    public PlaidClient Client => _plaid.Client;

    public CrestApps.OrchardCore.SensitiveData.ISensitiveValueProtector Protector => _plaid.Protector;

    public InMemoryPlaidTransferCursorStore Cursor { get; } = new();
}

/// <summary>
/// The last applied transfer event id, in memory.
/// </summary>
internal sealed class InMemoryPlaidTransferCursorStore : IPlaidTransferCursorStore
{
    public long LastEventId { get; set; }

    public Task<long> GetAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(LastEventId);

    public Task SaveAsync(long lastEventId, CancellationToken cancellationToken = default)
    {
        LastEventId = lastEventId;

        return Task.CompletedTask;
    }
}
