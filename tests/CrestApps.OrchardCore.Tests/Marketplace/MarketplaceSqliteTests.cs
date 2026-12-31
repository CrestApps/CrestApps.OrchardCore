using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Handlers;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Indexes;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Indexes;
using CrestApps.OrchardCore.Banking.Disbursements.Migrations;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Marketplace;
using CrestApps.OrchardCore.Marketplace.Controllers;
using CrestApps.OrchardCore.Marketplace.Indexes;
using CrestApps.OrchardCore.Marketplace.Migrations;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Marketplace.ViewModels;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Tests.Checks;
using CrestApps.OrchardCore.Tests.Disbursements;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Users.Services;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Marketplace;

/// <summary>
/// Vendor payouts and the disbursements that send them on a real SQLite store, where a commit makes the session forget
/// what it read and saving a copy read before it adds a second row.
/// </summary>
public sealed class MarketplaceSqliteTests : IAsyncLifetime
{
    private static readonly DateTime _beforeMidnight = new(2026, 10, 20, 23, 59, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-marketplace-{Guid.NewGuid():N}.db");
    private readonly Vendor _vendor = new() { ItemId = "vendor-1", Name = "Northwind Pottery", PayoutsEnabled = true };
    private readonly RecordingPayoutProvider _provider = new();
    private DateTime _utcNow = _beforeMidnight;
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new VendorIndexProvider(), new VendorEarningIndexProvider(), new VendorPayoutIndexProvider()], MarketplaceConstants.CollectionName);
        _store.RegisterIndexes([new DisbursementIndexProvider(), new DisbursementBatchIndexProvider()], DisbursementsConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(MarketplaceConstants.CollectionName, cancellationToken);
        await _store.InitializeCollectionAsync(DisbursementsConstants.CollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

        await new MarketplaceMigrations(Mock.Of<IContentDefinitionManager>()) { SchemaBuilder = schemaBuilder }.CreateAsync();
        await new DisbursementsMigrations { SchemaBuilder = schemaBuilder }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// The day was read once per run, so a payout sent after midnight asked for a batch of the day before. The batch was
    /// refused, and the copy of the disbursement canceled for it was no longer the session's: canceling it added a second
    /// row, and the first one stayed pending, for anyone to send beside the payout that replaced it.
    /// </summary>
    [Fact]
    public async Task PayOutAsync_WhenMidnightPassesDuringTheRun_RecordsEachPayoutOnce_AndPaysThemAll()
    {
        // Arrange: two orders to pay out, and midnight passes while the first one is sent.
        await SaveAsync(Earning("earning-1", "order-1", _beforeMidnight.AddDays(-2)), Earning("earning-2", "order-2", _beforeMidnight.AddDays(-1)));
        _provider.Submitting = () => _utcNow = _beforeMidnight.AddMinutes(2);

        // Act
        var (paid, failures) = await PayOutAsync();

        // Assert
        Assert.Empty(failures);
        Assert.Equal(20m, paid);

        await using var check = _store.CreateSession();
        var disbursements = await ListAsync<Disbursement>(check, DisbursementsConstants.CollectionName);
        var payouts = await ListAsync<VendorPayout>(check, MarketplaceConstants.CollectionName);

        Assert.Equal(["order-1", "order-2"], disbursements.Select(disbursement => disbursement.SourceId).Order(StringComparer.Ordinal));
        Assert.All(disbursements, disbursement => Assert.Equal(DisbursementStatus.Settled, disbursement.Status));
        Assert.Equal(2, payouts.Count);
        Assert.All(payouts, payout => Assert.Equal(VendorPayoutStatus.Paid, payout.Status));
    }

    /// <summary>
    /// Whatever refuses the batch, the disbursement that was recorded is the one that is canceled, so nothing is left to
    /// send beside the payout that replaces it.
    /// </summary>
    [Fact]
    public async Task PayOutAsync_WhenTheBatchIsRefused_CancelsTheDisbursementItRecorded()
    {
        // Arrange
        await SaveAsync(Earning("earning-1", "order-1", _beforeMidnight.AddDays(-1)));
        _provider.Refusal = "The payout account is closed.";

        // Act
        var (paid, failures) = await PayOutAsync();

        // Assert
        Assert.Equal(0m, paid);
        Assert.Equal(["The payout account is closed."], failures);

        await using var check = _store.CreateSession();
        var disbursement = Assert.Single(await ListAsync<Disbursement>(check, DisbursementsConstants.CollectionName));

        Assert.Equal(DisbursementStatus.Canceled, disbursement.Status);
        Assert.Equal(VendorPayoutStatus.Failed, Assert.Single(await ListAsync<VendorPayout>(check, MarketplaceConstants.CollectionName)).Status);
    }

    /// <summary>
    /// "Payouts to check" was picked from the vendor's latest hundred payouts, so an older one waiting for staff was never
    /// shown, and nobody could mark it as not made: its earnings stayed unpaid for good.
    /// </summary>
    [Fact]
    public async Task Detail_ShowsAPayoutToCheck_HoweverManyPayoutsCameAfterIt()
    {
        // Arrange
        await SaveAsync(_vendor);
        await SaveOldPayoutToCheckAsync(laterPayouts: 100);

        await using var session = _store.CreateSession();

        // Act
        var result = await CreateController(session).Detail(_vendor.ItemId);

        // Assert
        var model = Assert.IsType<VendorDashboardViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal("payout-to-check", Assert.Single(model.PayoutsToCheck).ItemId);
        Assert.Equal(100, model.Payouts.Count);
    }

    /// <summary>
    /// The page of all payouts reaches the ones the vendor's own page leaves out, each once, whatever time they share.
    /// </summary>
    [Fact]
    public async Task PageByVendorAsync_ReturnsEveryPayoutOnce_TheLatestFirst()
    {
        // Arrange: a run records several payouts at one time, and another vendor has payouts too.
        await SaveAsync([.. Enumerable.Range(1, 25).Select(number => new VendorPayout
        {
            ItemId = $"payout-{number:000}",
            VendorId = number == 25 ? "vendor-2" : _vendor.ItemId,
            CreatedUtc = _utcNow.AddDays(number / 10),
        })]);

        await using var session = _store.CreateSession();
        var store = new VendorPayoutStore(session);

        // Act
        var (count, first) = await store.PageByVendorAsync(_vendor.ItemId, 0, 10, TestContext.Current.CancellationToken);
        var (_, second) = await store.PageByVendorAsync(_vendor.ItemId, 10, 10, TestContext.Current.CancellationToken);
        var (_, third) = await store.PageByVendorAsync(_vendor.ItemId, 20, 10, TestContext.Current.CancellationToken);
        VendorPayout[] all = [.. first, .. second, .. third];

        // Assert
        Assert.Equal((24, 10, 10, 4), (count, first.Count, second.Count, third.Count));
        Assert.Equal(24, all.Select(payout => payout.ItemId).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(all.OrderByDescending(payout => payout.CreatedUtc).Select(payout => payout.CreatedUtc), all.Select(payout => payout.CreatedUtc));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    public async Task Payouts_OfNoVendor_AreNotFound(string itemId)
    {
        // Arrange
        await using var session = _store.CreateSession();

        // Act
        var result = await CreateController(session).Payouts(itemId, new PagerParameters(), Options.Create(new PagerOptions()));

        // Assert
        Assert.IsType<NotFoundResult>(result);
    }

    // The vendor's oldest payout, which the provider has shown no transfer for, and the payouts made since.
    private async Task SaveOldPayoutToCheckAsync(int laterPayouts)
    {
        var earning = Earning("earning-to-check", "order-to-check", _utcNow.AddDays(-200));
        earning.PayoutId = "payout-to-check";

        await SaveAsync([
            earning,
            new VendorPayout
            {
                ItemId = "payout-to-check",
                VendorId = _vendor.ItemId,
                OrderNumber = "ORDER-TO-CHECK",
                Amount = 10m,
                Currency = "USD",
                EarningIds = [earning.ItemId],
                Provider = _provider.Name,
                Status = VendorPayoutStatus.Pending,
                UnconfirmedSinceUtc = _utcNow.AddDays(-199),
                CreatedUtc = _utcNow.AddDays(-200),
            },
            .. Enumerable.Range(1, laterPayouts).Select(number => new VendorPayout
            {
                ItemId = $"payout-{number:000}",
                VendorId = _vendor.ItemId,
                OrderNumber = $"ORDER-{number:000}",
                Amount = number,
                Currency = "USD",
                Provider = _provider.Name,
                Status = VendorPayoutStatus.Paid,
                CreatedUtc = _utcNow.AddDays(-150).AddHours(number),
            }),
        ]);
    }

    private VendorsAdminController CreateController(ISession session)
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => _utcNow);

        return new VendorsAdminController(
            new VendorStore(session),
            new VendorEarningStore(session),
            new VendorPayoutStore(session),
            CreateService(session),
            Mock.Of<IUserService>(),
            TestSecurity.Granting(MarketplacePermissions.ManageMarketplace),
            new RecordingNotifier(),
            Mock.Of<IShapeFactory>(),
            Mock.Of<IDisplayManager<VendorEditViewModel>>(),
            Mock.Of<IUpdateModelAccessor>(),
            clock.Object,
            new PassThroughHtmlLocalizer<VendorsAdminController>(),
            new PassThroughStringLocalizer<VendorsAdminController>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = new ServiceCollection().BuildServiceProvider(),
                    User = TestSecurity.User("pat"),
                },
            },
            TempData = Mock.Of<ITempDataDictionary>(),
        };
    }

    private static VendorEarning Earning(string itemId, string orderId, DateTime createdUtc)
        => new()
        {
            ItemId = itemId,
            VendorId = "vendor-1",
            OrderId = orderId,
            OrderNumber = orderId.ToUpperInvariant(),
            Currency = "USD",
            Gross = 12m,
            Commission = 2m,
            Net = 10m,
            Status = VendorEarningStatus.Available,
            CreatedUtc = createdUtc,
        };

    private static async Task<IReadOnlyList<T>> ListAsync<T>(ISession session, string collection)
        where T : class
        => [.. await session.Query<T>(collection: collection).ListAsync(TestContext.Current.CancellationToken)];

    private async Task SaveAsync(params object[] records)
    {
        await using var session = _store.CreateSession();

        foreach (var record in records)
        {
            await session.SaveAsync(record, false, MarketplaceConstants.CollectionName, TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // One payout run, in a session of its own, as a request has.
    private async Task<(decimal Paid, IReadOnlyList<string> Failures)> PayOutAsync()
    {
        await using var session = _store.CreateSession();

        return await CreateService(session).PayOutAsync(_vendor, TestContext.Current.CancellationToken);
    }

    private MarketplaceService CreateService(ISession session)
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => _utcNow);

        var localClock = new FixedOffsetLocalClock(() => _utcNow, TimeSpan.Zero);
        var banking = new ChecksTestContext().Banking;
        var locks = new KeyedDistributedLock();
        var manager = new DisbursementManager(new DisbursementStore(session), [new DisbursementHandler(clock.Object)], NullLogger<CatalogManager<Disbursement>>.Instance);
        var batchStore = new DisbursementBatchStore(session);
        var batches = new DisbursementBatchManager(batchStore, [new DisbursementBatchHandler(clock.Object)], NullLogger<CatalogManager<DisbursementBatch>>.Instance);
        var committer = new Mock<IDisbursementCommitter>();
        committer.Setup(value => value.CommitAsync(It.IsAny<CancellationToken>())).Returns((CancellationToken cancellationToken) => session.SaveChangesAsync(cancellationToken));

        var disbursements = new DisbursementService(
            manager,
            batches,
            batchStore,
            new InMemoryDisbursementFileStore(),
            banking.Manager,
            [_provider],
            [],
            banking.HttpContextAccessor,
            locks,
            committer.Object,
            localClock,
            clock.Object,
            NullLogger<DisbursementService>.Instance,
            RecipeRoundTrip.Localizer<DisbursementService>(),
            []);

        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => new Order { ItemId = id, OrderNumber = id.ToUpperInvariant() });

        return new MarketplaceService(
            new VendorStore(session),
            new VendorEarningStore(session),
            new VendorPayoutStore(session),
            Mock.Of<IContentManager>(),
            orders.Object,
            SiteServiceFactory.Create(new MarketplaceSettings()),
            [_provider],
            new MarketplacePayoutServices([disbursements], [manager], [batches], locks, session),
            localClock,
            clock.Object,
            NullLogger<MarketplaceService>.Instance,
            new PassThroughStringLocalizer<MarketplaceService>());
    }

    /// <summary>
    /// Settles what it is given, unless it refuses the batch.
    /// </summary>
    private sealed class RecordingPayoutProvider : IVendorPayoutProvider
    {
        public Action Submitting { get; set; }

        public string Refusal { get; set; }

        public string Name => "Test";

        public LocalizedString DisplayName => new("Test", "Test");

        public string Method => "Test";

        public Task<IReadOnlyList<string>> CheckBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(Refusal is null ? [] : [Refusal]);

        public Task<DisbursementSubmitResult> SubmitAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
        {
            Submitting?.Invoke();

            var result = new DisbursementSubmitResult { Succeeded = true };

            foreach (var disbursement in disbursements)
            {
                result.Statuses[disbursement.ItemId] = DisbursementStatus.Settled;
                result.TraceNumbers[disbursement.ItemId] = "tr_" + disbursement.SourceId;
            }

            return Task.FromResult(result);
        }

        public Task<VendorPayoutResult> FindTransferAsync(Disbursement disbursement, CancellationToken cancellationToken = default)
            => Task.FromResult<VendorPayoutResult>(null);
    }
}
