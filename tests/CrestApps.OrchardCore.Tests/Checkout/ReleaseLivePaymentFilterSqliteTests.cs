using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Api;
using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Locking;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// Issue 1798, item 3: an API change of a checkout cancels its live payment at the provider and commits that together with
/// the change. A change that failed was rolled back, and with it the only record that the payment was canceled: the checkout
/// went on waiting for a payment nobody could finish. On a real store, because the rollback is the point.
/// </summary>
public sealed class ReleaseLivePaymentFilterSqliteTests : IAsyncLifetime
{
    private const string SessionId = "session-1";
    private const string ProviderKey = "card";

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-release-filter-{Guid.NewGuid():N}.db");
    private readonly LocalLock _lock = new(NullLogger<LocalLock>.Instance);
    private readonly TestClock _clock = new(DateTime.UtcNow);
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new PaymentAttemptIndexProvider(), new CheckoutSessionIndexProvider()]);
        await _store.InitializeAsync(cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            await CheckoutMigrationTestHelper.Create(new SchemaBuilder(_store.Configuration, transaction)).CreateAsync();
            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            await session.SaveAsync(new CheckoutSession { SessionId = SessionId, Status = CheckoutSessionStatus.AwaitingProvider, Currency = "USD" }, cancellationToken: cancellationToken);
            await new PaymentAttemptStore(session, _clock).CreateAsync(new PaymentAttempt
            {
                ItemId = "attempt-1",
                SessionId = SessionId,
                ProviderKey = ProviderKey,
                ObligationId = CheckoutObligations.OneTime,
                ProviderReference = "pi_1",
                ExpectedAmount = 30m,
                Currency = "USD",
                State = PaymentAttemptState.Pending,
            }, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AChangeThatFails_KeepsThePaymentItCanceledSetAside()
    {
        // Act: the request fails after the payment was canceled at the provider, and its unit of work is dropped.
        await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync((_, _) => throw new InvalidOperationException("The shipping provider is down.")));

        // Assert
        var attempt = await ReadAttemptAsync();

        Assert.Equal((PaymentAttemptState.Canceled, true), (attempt.State, attempt.IsSuperseded));
        Assert.False(await _lock.IsLockAcquiredAsync(CheckoutConstants.SessionLockPrefix + SessionId));
    }

    /// <summary>
    /// The release is committed on its own, before the change: the change still saves the one checkout there is, and the
    /// checkout's lock is held until it is committed.
    /// </summary>
    [Fact]
    public async Task AChangeThatWorks_IsSavedOnTheSameCheckout_WhileTheLockIsHeld()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var releasedBeforeTheChange = false;
        var locked = false;

        // Act
        await RequestAsync(async (sessions, session) =>
        {
            releasedBeforeTheChange = (await ReadAttemptAsync()).IsSuperseded;
            locked = await _lock.IsLockAcquiredAsync(CheckoutConstants.SessionLockPrefix + SessionId);

            var checkout = await sessions.GetAsync(SessionId, cancellationToken);
            checkout.CurrentStep = "shipping";
            await sessions.SaveAsync(checkout, cancellationToken);
        });

        // Assert
        await using var check = _store.CreateSession();
        var saved = await check.Query<CheckoutSession, CheckoutSessionIndex>(index => index.SessionId == SessionId).ListAsync(cancellationToken);

        Assert.True(releasedBeforeTheChange);
        Assert.True(locked);
        Assert.Equal("shipping", Assert.Single(saved).CurrentStep);
        Assert.False(await _lock.IsLockAcquiredAsync(CheckoutConstants.SessionLockPrefix + SessionId));
    }

    // One API request through the filter: committed when the change works, dropped when it throws, as a tenant's request is.
    private async Task RequestAsync(Func<ICheckoutSessionStore, ISession, Task> change)
    {
        await using var session = _store.CreateSession();
        var sessions = Sessions(session);

        var provider = new Mock<ICheckoutPaymentProvider>();
        provider.SetupGet(value => value.Key).Returns(ProviderKey);
        provider.SetupGet(value => value.Capabilities).Returns(new PaymentProviderCapabilities { SupportsOneTimePayments = true });
        provider.Setup(value => value.VerifyAsync(It.IsAny<VerifyPaymentContext>(), It.IsAny<CancellationToken>())).ReturnsAsync(new PaymentVerificationResult { Status = PaymentStatus.Unknown });
        provider.Setup(value => value.CancelAsync(It.IsAny<CancelPaymentContext>(), It.IsAny<CancellationToken>())).ReturnsAsync(PaymentCancelResult.Success());

        var resolver = new Mock<ICheckoutPaymentProviderResolver>();
        resolver.Setup(value => value.GetProvider(ProviderKey)).Returns(provider.Object);

        var releaser = new CheckoutPaymentReleaseService(sessions, new PaymentAttemptStore(session, _clock), resolver.Object, _lock, session, _clock, NullLogger<CheckoutPaymentReleaseService>.Instance);
        var httpContext = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(sessions).AddSingleton<ICheckoutPaymentReleaseService>(releaser).BuildServiceProvider(),
        };
        httpContext.Request.RouteValues[ReleaseLivePaymentEndpointFilter.RouteValueName] = SessionId;

        try
        {
            await new ReleaseLivePaymentEndpointFilter().InvokeAsync(new DefaultEndpointFilterInvocationContext(httpContext), async _ =>
            {
                await change(sessions, session);

                return Results.Ok();
            });
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        catch
        {
            await session.CancelAsync();

            throw;
        }
    }

    // The checkouts of this request, read and saved through its session.
    private static ICheckoutSessionStore Sessions(ISession session)
    {
        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken cancellationToken) => session.Query<CheckoutSession, CheckoutSessionIndex>(index => index.SessionId == id).FirstOrDefaultAsync(cancellationToken));
        sessions.Setup(store => store.GetAsync(It.IsAny<string>(), It.IsAny<CheckoutSessionStatus>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CheckoutSessionStatus status, CancellationToken cancellationToken) => session.Query<CheckoutSession, CheckoutSessionIndex>(index => index.SessionId == id && index.Status == status).FirstOrDefaultAsync(cancellationToken));
        sessions.Setup(store => store.SaveAsync(It.IsAny<CheckoutSession>(), It.IsAny<CancellationToken>()))
            .Returns((CheckoutSession checkout, CancellationToken cancellationToken) => session.SaveAsync(checkout, cancellationToken: cancellationToken));

        return sessions.Object;
    }

    private async Task<PaymentAttempt> ReadAttemptAsync()
    {
        await using var session = _store.CreateSession();

        return await new PaymentAttemptStore(session, _clock).FindByIdAsync("attempt-1", TestContext.Current.CancellationToken);
    }
}
