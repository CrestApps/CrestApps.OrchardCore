using System.Collections.Concurrent;
using System.Net.Http.Json;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PointOfSale;
using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using YesSql;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// The store cancels an order that has several unfinished checkouts, or a checkout is canceled while it is paid, on a real site:
/// what one checkout can't save costs the others nothing, and no payment is lost or listed by mistake.
/// </summary>
public sealed class CanceledOrderCheckoutsTests : IClassFixture<CanceledOrderCheckoutsFixture>
{
    private readonly CanceledOrderCheckoutsFixture _site;

    public CanceledOrderCheckoutsTests(CanceledOrderCheckoutsFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task ACheckoutThatCantBeCanceled_CostsTheOthersNothing_AndItsMoneyIsRecordedLater()
    {
        // Arrange: the first checkout took the money without completing, and the buyer opened two more.
        var cancellationToken = TestContext.Current.CancellationToken;
        var orderId = await _site.CreateOrderAsync();
        var paid = await _site.PayWithoutCompletingAsync(orderId);
        var second = await _site.StartCheckoutAsync(orderId);
        var third = await _site.StartCheckoutAsync(orderId);
        BrokenCheckouts.CantBeCanceled[paid] = true;

        // Act
        var result = await _site.InTenantAsync(async services => await services.GetRequiredService<IOrderOperationsService>().CancelAsync(
            await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, cancellationToken),
            "Out of stock",
            refund: false,
            restock: false,
            "admin",
            cancellationToken));

        // Assert: the order, its note and the other checkouts are saved, and nothing is kept of the checkout that failed.
        Assert.True(result.Succeeded, string.Join(' ', result.Errors));
        Assert.Contains("look for it under Payments", Assert.Single(result.Messages), StringComparison.Ordinal);
        Assert.Equal(OrderStatus.Canceled, await _site.GetOrderStatusAsync(orderId));
        Assert.Equal(
            (CheckoutSessionStatus.PaymentPending, CheckoutSessionStatus.Canceled, CheckoutSessionStatus.Canceled),
            (await _site.GetStatusAsync(paid), await _site.GetStatusAsync(second), await _site.GetStatusAsync(third)));
        Assert.Contains("Canceled the order: Out of stock", await _site.ListNotesAsync(orderId));
        Assert.Empty(await _site.ListIssuesAsync(paid));

        // Act: the sweep completes what stayed paid and open, once nothing is in its way.
        BrokenCheckouts.CantComplete.TryRemove(paid, out _);
        await _site.InTenantAsync(services => services.GetRequiredService<ICheckoutEngine>().TryCompleteAsync(paid, cancellationToken));

        // Assert: the money is recorded for a refund after all, once, and the order stays canceled.
        var issue = Assert.Single(await _site.ListIssuesAsync(paid));
        Assert.Equal((PaymentIssueKinds.PaymentNotApplied, 40m), (issue.Kind, issue.Amount));
        Assert.Equal(OrderStatus.Canceled, await _site.GetOrderStatusAsync(orderId));
    }

    /// <summary>
    /// The buyer's cancel reads the checkout, then waits for the payment that is completing it. It is canceled no more: its
    /// payment paid the order, and listing it would have staff give back the money of an order that was delivered.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACheckoutThatCompletesWhileItsCancelWaits_StaysCompleted_AndItsPaymentIsNotListed(bool readsPayments)
    {
        // Arrange
        var orderId = await _site.CreateOrderAsync();
        var checkoutId = await _site.StartCheckoutAsync(orderId);
        await _site.BeginPaymentAsync(checkoutId);

        // Act
        var result = await _site.AfterReadingAsync(checkoutId, readsPayments, () => _site.TryCompleteAsync(checkoutId), engine => engine.CancelAsync(checkoutId, "Canceled by the buyer.", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(CheckoutCompletionStatus.AlreadyCompleted, result.Status);
        Assert.Equal((CheckoutSessionStatus.Completed, OrderStatus.Paid), (await _site.GetStatusAsync(checkoutId), await _site.GetOrderStatusAsync(orderId)));
        Assert.Empty(await _site.ListIssuesAsync(checkoutId));
    }

    /// <summary>
    /// The payment succeeds while the cancel waits, and the checkout doesn't complete. The money is listed, although the
    /// payment was still open when the cancel read it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APaymentThatSucceedsWhileTheCancelOfItsCheckoutWaits_IsListed(bool readsPayments)
    {
        // Arrange
        var orderId = await _site.CreateOrderAsync();
        var checkoutId = await _site.StartCheckoutAsync(orderId);
        await _site.BeginPaymentAsync(checkoutId);
        BrokenCheckouts.CantComplete[checkoutId] = true;

        // Act
        var result = await _site.AfterReadingAsync(checkoutId, readsPayments, () => _site.TryCompleteAsync(checkoutId), engine => engine.CancelAsync(checkoutId, "Canceled by the buyer.", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((CheckoutCompletionStatus.Canceled, CheckoutSessionStatus.Canceled), (result.Status, await _site.GetStatusAsync(checkoutId)));
        Assert.Equal(40m, Assert.Single(await _site.ListIssuesAsync(checkoutId)).Amount);
    }

    /// <summary>
    /// The other way round: the buyer's page asks whether the payment is done, or pays again, and waits for a cancel that lists
    /// the payment for a refund. The checkout stays canceled. Completed after all, its order would be paid while staff are told
    /// to give the money back.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARequestThatWaitsForTheCancel_NeitherCompletesTheCheckout_NorPaysAgain(bool paysAgain)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var orderId = await _site.CreateOrderAsync();
        var checkoutId = await _site.PayWithoutCompletingAsync(orderId);
        BrokenCheckouts.CantComplete.TryRemove(checkoutId, out _);

        // Act
        var succeeded = await _site.AfterReadingAsync(checkoutId, readsPayments: false, () => _site.CancelAsync(checkoutId), async engine => paysAgain
            ? (await engine.BeginPaymentAsync(checkoutId, new BeginPaymentOptions { ProviderKey = "test" }, cancellationToken)).Succeeded
            : (await engine.TryCompleteAsync(checkoutId, cancellationToken)).IsCompleted);

        // Assert
        Assert.False(succeeded);
        Assert.Equal((CheckoutSessionStatus.Canceled, OrderStatus.Draft), (await _site.GetStatusAsync(checkoutId), await _site.GetOrderStatusAsync(orderId)));
        Assert.Equal(40m, Assert.Single(await _site.ListIssuesAsync(checkoutId)).Amount);
    }

    /// <summary>
    /// The sweep read the payment while it was open. It then succeeded, and the cancel listed it for a refund. The provider
    /// isn't asked to cancel it as well, which can give the money back without anyone knowing.
    /// </summary>
    [Fact]
    public async Task APaymentTheCancelListed_IsNotCanceledAtTheProviderToo()
    {
        // Arrange
        var checkoutId = await _site.StartCheckoutAsync(await _site.CreateOrderAsync());
        await _site.BeginPaymentAsync(checkoutId);
        BrokenCheckouts.CantComplete[checkoutId] = true;

        // Act
        var result = await _site.AfterReadingAsync(
            checkoutId,
            readsPayments: true,
            async () =>
            {
                await _site.TryCompleteAsync(checkoutId);
                await _site.CancelAsync(checkoutId);
            },
            engine => engine.TryCompleteAsync(checkoutId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(CheckoutCompletionStatus.Canceled, result.Status);
        Assert.Equal([PaymentAttemptState.Succeeded], await _site.ListPaymentStatesAsync(checkoutId));
        Assert.Single(await _site.ListIssuesAsync(checkoutId));
    }

    /// <summary>
    /// Whoever cancels a checkout to charge the buyer another way asks right after whether a payment is still open.
    /// </summary>
    [Fact]
    public async Task TheCallerOfACancel_SeesThatTheOpenPaymentIsCanceled()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var checkoutId = await _site.StartCheckoutAsync(await _site.CreateOrderAsync());
        await _site.BeginPaymentAsync(checkoutId);

        // Act
        var states = await _site.InTenantAsync(async services =>
        {
            await services.GetRequiredService<ICheckoutEngine>().CancelAsync(checkoutId, "Canceled by the buyer.", cancellationToken);

            return (await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(checkoutId, cancellationToken)).Select(attempt => attempt.State).ToList();
        });

        // Assert
        Assert.Equal([PaymentAttemptState.Canceled], states);
        Assert.Equal([PaymentAttemptState.Canceled], await _site.ListPaymentStatesAsync(checkoutId));
    }

    /// <summary>
    /// A checkout has a payment that succeeded and one still open. The open one's provider commits its own work as it is
    /// canceled, and its answer meets a notification of the same payment. The checkout is canceled all the same: the money of
    /// the first is listed once, its order is let go, and what the caller saves afterwards is saved.
    /// </summary>
    [Fact]
    public async Task ACancelThatIsInterruptedAtAProvider_LosesNothing_AndListsThePaymentOnce()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var orderId = await _site.CreateOrderAsync();
        var otherOrderId = await _site.CreateOrderAsync();
        var checkoutId = await _site.PayWithoutCompletingAsync(orderId);
        await _site.InTenantAsync(async services =>
        {
            await services.GetRequiredService<IPaymentAttemptStore>().CreateAsync(
                new PaymentAttempt { ItemId = "open-" + checkoutId[..12], SessionId = checkoutId, ObligationId = "other", ProviderKey = InterruptedProvider.ProviderKey, State = PaymentAttemptState.Pending, ExpectedAmount = 5m, Currency = "USD" },
                cancellationToken);

            return true;
        });

        // Act
        var result = await _site.InTenantAsync(async services =>
        {
            var canceled = await services.GetRequiredService<ICheckoutEngine>().CancelAsync(checkoutId, "Canceled by the buyer.", cancellationToken);

            var orders = services.GetRequiredService<IOrderStore>();
            var other = await orders.FindByIdAsync(otherOrderId, cancellationToken);
            other.Status = OrderStatus.Canceled;
            await orders.UpdateAsync(other, cancellationToken);

            return canceled;
        });
        await _site.CancelAsync(checkoutId);

        // Assert
        Assert.Equal((CheckoutCompletionStatus.Canceled, CheckoutSessionStatus.Canceled), (result.Status, await _site.GetStatusAsync(checkoutId)));
        Assert.Equal(40m, Assert.Single(await _site.ListIssuesAsync(checkoutId)).Amount);
        Assert.Equal((OrderStatus.Draft, OrderStatus.Canceled), (await _site.GetOrderStatusAsync(orderId), await _site.GetOrderStatusAsync(otherOrderId)));
        Assert.True(InterruptedProvider.Canceled.ContainsKey(checkoutId));
    }

    /// <summary>
    /// Somebody changes the order while the note of its cancellation is saved. Both are kept, and whoever canceled it can go on
    /// saving: the assistant would say that nothing was saved otherwise, of an order that is canceled.
    /// </summary>
    [Fact]
    public async Task AnOrderThatChangesWhileItsCancellationIsNoted_KeepsBoth()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var orderId = await _site.CreateOrderAsync();
        var checkoutId = await _site.StartCheckoutAsync(orderId);
        ChangedOrders.Changes[orderId] = () => _site.InTenantAsync(async services =>
        {
            var orders = services.GetRequiredService<IOrderStore>();
            var order = await orders.FindByIdAsync(orderId, cancellationToken);
            order.CustomerEmail = "new@example.com";
            await orders.UpdateAsync(order, cancellationToken);

            return true;
        });

        // Act
        var result = await _site.InTenantAsync(async services =>
        {
            var order = await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, cancellationToken);
            var canceled = await services.GetRequiredService<IOrderOperationsService>().CancelAsync(order, "Out of stock", refund: false, restock: false, "admin", cancellationToken);
            await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

            return canceled;
        });

        // Assert
        var saved = await _site.InTenantAsync(async services => await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, cancellationToken));
        Assert.True(result.Succeeded, string.Join(' ', result.Errors));
        Assert.Equal((OrderStatus.Canceled, "new@example.com"), (saved.Status, saved.CustomerEmail));
        Assert.Equal(CheckoutSessionStatus.Canceled, await _site.GetStatusAsync(checkoutId));
        Assert.Equal("Canceled the order: Out of stock", Assert.Single(await _site.ListNotesAsync(orderId)));
    }

    /// <summary>
    /// A sale rung up at the web register took the money without completing, and the register voids it.
    /// </summary>
    [Fact]
    public async Task ASaleTheRegisterVoids_ListsTheMoneyItTook()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var checkoutId = await _site.PayWithoutCompletingAsync(await _site.CreateOrderAsync());
        var registerId = await _site.RingUpAsync(checkoutId);
        using var staff = await _site.SignInAsync();
        var till = await staff.GetStringAsync($"Admin/pos-register/Till/{registerId}", cancellationToken);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"Admin/pos-register/Cancel/{registerId}") { Content = JsonContent.Create(new { checkoutId }) };
        request.Headers.Add("RequestVerificationToken", OrchardTestHost.AntiforgeryToken(till));

        // Act
        using var voided = await staff.SendAsync(request, cancellationToken);

        // Assert
        voided.EnsureSuccessStatusCode();
        Assert.Equal(CheckoutSessionStatus.Canceled, await _site.GetStatusAsync(checkoutId));

        var issue = Assert.Single(await _site.ListIssuesAsync(checkoutId));
        Assert.Equal((PaymentIssueKinds.PaymentNotApplied, 40m), (issue.Kind, issue.Amount));
    }
}

/// <summary>
/// A site that sells orders paid with the test payment method, with checkouts a test can break.
/// </summary>
public sealed class CanceledOrderCheckoutsFixture : IAsyncLifetime
{
    private static readonly string[] _features =
    [
        CheckoutConstants.Features.TestProvider,
        OrderConstants.Features.Orders,
        TransactionsConstants.Features.Area,
        PosConstants.WebRegisterFeature,
    ];

    private OrchardTestHost _host;

    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(CanceledOrderCheckoutsFixture).Assembly,
            Name = "canceled-orders",
            RunBackgroundTasks = false,
            ConfigureOrchard = builder => builder.ConfigureServices(services => services
                .AddScoped<ICheckoutHandler, BrokenCheckouts>()
                .AddScoped<ITimelineEntryHandler, ChangedOrders>()
                .AddScoped<ICheckoutPaymentProvider, InterruptedProvider>()),
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, _features);
    }

    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Creates an order the store made and sent to its buyer to pay.
    /// </summary>
    public async Task<string> CreateOrderAsync()
    {
        var orderId = "order-" + Guid.NewGuid().ToString("N")[..8];

        await _host.InTenantAsync(ShellSettings.DefaultShellName, async services => await services.GetRequiredService<IOrderStore>().CreateAsync(
            new Order
            {
                ItemId = orderId,
                OrderNumber = orderId,
                Status = OrderStatus.Draft,
                Currency = "USD",
                Subtotal = 40m,
                CustomerEmail = "dana@example.com",
                CreatedUtc = DateTime.UtcNow,
                ModifiedUtc = DateTime.UtcNow,
                Invoice = new OrderInvoice { CreatedBy = "admin", SentUtc = DateTime.UtcNow },
                Lines = [new OrderLine { LineId = "line-1", Title = "Enamel camp mug", Quantity = 1, UnitPrice = 40m, LineTotal = 40m }],
            },
            TestContext.Current.CancellationToken));

        return orderId;
    }

    /// <summary>
    /// Makes a checkout a sale the administrator rang up at a register with an open shift, and returns the register's id.
    /// </summary>
    public Task<string> RingUpAsync(string sessionId)
        => InTenantAsync(async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var register = new Register { ItemId = IdGenerator.GenerateId(), Name = "Front counter", Currency = "USD", CreatedUtc = DateTime.UtcNow, ModifiedUtc = DateTime.UtcNow };
            var shift = new RegisterShift { ItemId = IdGenerator.GenerateId(), RegisterId = register.ItemId, Currency = "USD", Status = RegisterShiftStatus.Open, OpenedUtc = DateTime.UtcNow };
            await services.GetRequiredService<IRegisterStore>().CreateAsync(register, cancellationToken);
            await services.GetRequiredService<IRegisterShiftStore>().CreateAsync(shift, cancellationToken);

            var sessions = services.GetRequiredService<ICheckoutSessionStore>();
            var session = await sessions.GetAsync(sessionId, cancellationToken);
            session.OwnerId = ((User)await services.GetRequiredService<IUserService>().GetUserAsync(TestSiteLogin.UserName)).UserId;
            session.Put(new CheckoutCounterSale { RegisterId = register.ItemId, ShiftId = shift.ItemId });
            await sessions.SaveAsync(session, cancellationToken);

            return register.ItemId;
        });

    /// <summary>
    /// Creates a client signed in as the site's administrator.
    /// </summary>
    public Task<HttpClient> SignInAsync()
        => _host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

    public Task<string> StartCheckoutAsync(string orderId)
        => InTenantAsync(async services => (await services.GetRequiredService<ICheckoutEngine>().StartAsync(
            new StartCheckoutRequest { ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = orderId },
            TestContext.Current.CancellationToken)).SessionId);

    /// <summary>
    /// Starts a checkout of the order whose payment succeeds and that doesn't complete.
    /// </summary>
    public async Task<string> PayWithoutCompletingAsync(string orderId)
    {
        var sessionId = await StartCheckoutAsync(orderId);
        BrokenCheckouts.CantComplete[sessionId] = true;
        await BeginPaymentAsync(sessionId);

        var result = await TryCompleteAsync(sessionId);
        Assert.Equal((CheckoutCompletionStatus.Pending, CheckoutSessionStatus.PaymentPending), (result.Status, await GetStatusAsync(sessionId)));

        return sessionId;
    }

    public async Task BeginPaymentAsync(string sessionId)
    {
        var begun = await InTenantAsync(services => services.GetRequiredService<ICheckoutEngine>().BeginPaymentAsync(sessionId, new BeginPaymentOptions { ProviderKey = "test" }, TestContext.Current.CancellationToken));

        Assert.True(begun.Succeeded, begun.ErrorMessage);
    }

    public Task<CheckoutCompletionResult> TryCompleteAsync(string sessionId)
        => InTenantAsync(services => services.GetRequiredService<ICheckoutEngine>().TryCompleteAsync(sessionId, TestContext.Current.CancellationToken));

    public Task<CheckoutCompletionResult> CancelAsync(string sessionId)
        => InTenantAsync(services => services.GetRequiredService<ICheckoutEngine>().CancelAsync(sessionId, "Canceled by the buyer.", TestContext.Current.CancellationToken));

    /// <summary>
    /// Does something with a checkout in a request that read it before another request did, as the buyer's API does.
    /// </summary>
    public Task<T> AfterReadingAsync<T>(string sessionId, bool readsPayments, Func<Task> meanwhile, Func<ICheckoutEngine, Task<T>> operation)
        => InTenantAsync(async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;

            Assert.NotNull(await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(sessionId, cancellationToken));

            if (readsPayments)
            {
                Assert.NotEmpty(await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(sessionId, cancellationToken));
            }

            await meanwhile();

            return await operation(services.GetRequiredService<ICheckoutEngine>());
        });

    public Task<CheckoutSessionStatus> GetStatusAsync(string sessionId)
        => InTenantAsync(async services => (await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(sessionId, TestContext.Current.CancellationToken)).Status);

    public Task<OrderStatus> GetOrderStatusAsync(string orderId)
        => InTenantAsync(async services => (await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken)).Status);

    public Task<List<PaymentIssue>> ListIssuesAsync(string sessionId)
        => InTenantAsync(async services => (await services.GetRequiredService<IPaymentIssueStore>().GetAllAsync(TestContext.Current.CancellationToken)).Where(issue => issue.ReferenceId == sessionId).ToList());

    public Task<List<PaymentAttemptState>> ListPaymentStatesAsync(string sessionId)
        => InTenantAsync(async services => (await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(sessionId, TestContext.Current.CancellationToken)).Select(attempt => attempt.State).ToList());

    public Task<List<string>> ListNotesAsync(string orderId)
        => InTenantAsync(async services => (await services.GetRequiredService<ITimelineService>().ListAsync(
            new TimelineQuery { Subject = new RecordRef(OrderConstants.RecordKind, orderId), IncludeInternal = true },
            TestContext.Current.CancellationToken)).Entries.Select(entry => entry.Body).ToList());

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }
}

/// <summary>
/// Fails the checkouts a test names: as they complete, like a server that stops there, or as they are canceled.
/// </summary>
internal sealed class BrokenCheckouts : CheckoutHandlerBase
{
    public static ConcurrentDictionary<string, bool> CantComplete { get; } = new(StringComparer.Ordinal);

    public static ConcurrentDictionary<string, bool> CantBeCanceled { get; } = new(StringComparer.Ordinal);

    public override Task CompletingAsync(CheckoutFlowCompletingContext context)
        => FailIfNamed(CantComplete, context.Flow);

    public override Task CancelingAsync(CheckoutFlowCancelingContext context, CancellationToken cancellationToken = default)
        => FailIfNamed(CantBeCanceled, context.Flow);

    private static Task FailIfNamed(ConcurrentDictionary<string, bool> named, CheckoutFlow flow)
        => named.ContainsKey(flow.Session.SessionId) ? throw new InvalidOperationException("The test breaks this checkout.") : Task.CompletedTask;
}

/// <summary>
/// Changes the orders a test names, once each, while a note of theirs is being added.
/// </summary>
internal sealed class ChangedOrders : ITimelineEntryHandler
{
    public static ConcurrentDictionary<string, Func<Task>> Changes { get; } = new(StringComparer.Ordinal);

    public Task AddedAsync(TimelineEntry entry, CancellationToken cancellationToken = default)
        => Changes.TryRemove(entry.Subject.Id, out var change) ? change() : Task.CompletedTask;
}

/// <summary>
/// A provider that commits its own work as it cancels a payment, while a notification changes the same payment.
/// </summary>
internal sealed class InterruptedProvider : ICheckoutPaymentProvider
{
    public const string ProviderKey = "interrupted";

    private readonly IStore _store;
    private readonly ISession _session;

    public InterruptedProvider(IStore store, ISession session)
    {
        _store = store;
        _session = session;
    }

    public static ConcurrentDictionary<string, bool> Canceled { get; } = new(StringComparer.Ordinal);

    public string Key => ProviderKey;

    public string DisplayName => "Interrupted";

    public PaymentProviderCapabilities Capabilities { get; } = new() { SupportsOneTimePayments = true };

    public Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(new PaymentVerificationResult { Status = PaymentStatus.Unknown });

    public async Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
    {
        Canceled[context.Session.SessionId] = true;

        await _session.SaveChangesAsync(cancellationToken);

        await using var other = _store.CreateSession();
        var attempt = await other.Query<PaymentAttempt, PaymentAttemptIndex>(index => index.ItemId == context.Attempt.ItemId).FirstOrDefaultAsync(cancellationToken);
        attempt.FailureReason = "Changed by a notification.";
        await other.SaveAsync(attempt, checkConcurrency: true, cancellationToken: cancellationToken);
        await other.SaveChangesAsync(cancellationToken);

        return PaymentCancelResult.Success();
    }
}
