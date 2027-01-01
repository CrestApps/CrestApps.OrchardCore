using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using Xunit;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// SEC-C1 step 2: an edit to a checkout (shipping, a code, a balance) supersedes a payment begun for the old total, so
/// the stale client secret is dead and the buyer pays the new total on the next begin. A payment the provider says is
/// already taken, or won't cancel, is left alone and the edit is refused instead.
/// </summary>
public sealed class CheckoutPaymentReleaseServiceTests
{
    private const string ProviderKey = "test-provider";

    private static readonly DateTime _now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ReleaseAsync_WithALivePayment_CancelsItAtTheProviderAndSetsItAside()
    {
        var (service, attempts, provider) = Create(PaymentStatus.Unknown, cancelSucceeds: true);

        var result = await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutPaymentReleaseResult.Released, result);
        Assert.Equal(1, provider.CancelCalls);

        var attempt = Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        Assert.Equal(PaymentAttemptState.Canceled, attempt.State);
        Assert.True(attempt.IsSuperseded);
    }

    [Fact]
    public async Task ReleaseAsync_WhenThePaymentWasAlreadyTaken_LeavesItAndRefusesTheEdit()
    {
        var (service, attempts, provider) = Create(PaymentStatus.Succeeded, cancelSucceeds: true);

        var result = await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutPaymentReleaseResult.PaymentInProgress, result);
        Assert.Equal(0, provider.CancelCalls);
        Assert.Equal(PaymentAttemptState.Pending, Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken)).State);
    }

    [Fact]
    public async Task ReleaseAsync_WhenTheProviderWontCancel_RefusesTheEdit()
    {
        var (service, attempts, _) = Create(PaymentStatus.Unknown, cancelSucceeds: false);

        var result = await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutPaymentReleaseResult.PaymentInProgress, result);
        Assert.False(Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken)).IsSuperseded);
    }

    /// <summary>
    /// Round 4: the buyer's 3-D Secure confirm succeeds between the verify and the cancel. A cancel that may refund (as
    /// Stripe's plain cancel does for a succeeded PaymentIntent) dropped a payment the buyer had made. The release cancels
    /// in a mode that never refunds, and the provider's refusal means the payment stands.
    /// </summary>
    [Fact]
    public async Task ReleaseAsync_WhenThePaymentSucceedsBetweenTheVerifyAndTheCancel_NeverRefundsIt_AndRefusesTheEdit()
    {
        var (service, attempts, provider) = Create(PaymentStatus.Unknown);
        provider.OnCancel = context => context.VoidOnly
            ? PaymentCancelResult.Failure("The PaymentIntent succeeded.")
            : PaymentCancelResult.Success();

        var result = await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutPaymentReleaseResult.PaymentInProgress, result);

        var attempt = Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        Assert.False(attempt.IsSuperseded);
        Assert.Equal(PaymentAttemptState.Pending, attempt.State);
    }

    /// <summary>
    /// A provider that doesn't answer in time leaves the payment where it is, and the edit is refused like for any other
    /// payment that can't be canceled. Its time-out looks like a request that ended, which it isn't.
    /// </summary>
    [Fact]
    public async Task ReleaseAsync_WhenTheProviderTimesOut_RefusesTheEdit()
    {
        var (service, attempts, provider) = Create(PaymentStatus.Unknown);
        provider.OnCancel = _ => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.");

        var result = await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutPaymentReleaseResult.PaymentInProgress, result);
        Assert.False(Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken)).IsSuperseded);
    }

    [Fact]
    public async Task ReleaseAsync_WithNoLivePayment_DoesNothing()
    {
        var (service, _, provider) = Create(attemptState: null);

        Assert.Equal(CheckoutPaymentReleaseResult.Released, await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken));
        Assert.Equal(0, provider.CancelCalls);
    }

    /// <summary>
    /// SEC-C1 (review): an offline provider (Pay Later, bank transfer, cash on delivery) verifies as succeeded as soon as
    /// it is begun, though no money moved, so after such a begin every edit was refused with "a payment is in progress",
    /// for good. Its payment is set aside like any other the provider will cancel.
    /// </summary>
    [Fact]
    public async Task ReleaseAsync_WithAPaymentThatIsOnlyDeferred_SetsItAside()
    {
        var (service, attempts, provider) = Create(PaymentStatus.Succeeded, cancelSucceeds: true, defersPayment: true);

        var result = await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutPaymentReleaseResult.Released, result);
        Assert.Equal(1, provider.CancelCalls);
        Assert.True(Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken)).IsSuperseded);
    }

    /// <summary>
    /// SEC-C1 (review): the plan's "an edit while the provider refuses to cancel answers 409", through the endpoint filter
    /// every tender and shipping route carries.
    /// </summary>
    [Theory]
    [InlineData(CheckoutPaymentReleaseResult.PaymentInProgress, "payment-in-progress")]
    [InlineData(CheckoutPaymentReleaseResult.ProviderUnavailable, "payment-method-unavailable")]
    public async Task TheEndpointFilter_WhenThePaymentCantBeSetAside_Answers409_AndSkipsTheEdit(CheckoutPaymentReleaseResult release, string code)
    {
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, Currency = "USD" });

        var releaser = FakePaymentEdit.Releaser(new FakePaymentEdit(release));

        var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            RequestServices = new Microsoft.Extensions.DependencyInjection.ServiceCollection()
                .AddSingleton<ICheckoutSessionStore>(sessions)
                .AddSingleton(releaser)
                .BuildServiceProvider(),
        };
        httpContext.Request.RouteValues["id"] = "session-1";

        var edited = false;
        var result = await new global::CrestApps.OrchardCore.Checkout.Core.Api.ReleaseLivePaymentEndpointFilter().InvokeAsync(
            new Microsoft.AspNetCore.Http.DefaultEndpointFilterInvocationContext(httpContext),
            _ =>
            {
                edited = true;

                return ValueTask.FromResult<object>(null);
            });

        Assert.False(edited);
        Assert.Equal(409, Assert.IsAssignableFrom<Microsoft.AspNetCore.Http.IStatusCodeHttpResult>(result).StatusCode);
        Assert.Equal(code, Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult>(result).ProblemDetails.Extensions["code"]);
    }

    /// <summary>
    /// Issue 1798, item 8: a payment whose method the store turned off since can't be checked or canceled, and answered
    /// "a payment is in progress, wait for it to finish", though nothing was going to finish it. The edit is still refused,
    /// because the old payment page may take the money, but it says why.
    /// </summary>
    [Fact]
    public async Task ReleaseAsync_WhenThePaymentsProviderIsGone_SaysSo_AndRefusesTheEdit()
    {
        // Arrange
        var (service, attempts, _) = Create();
        var attempt = Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        attempt.ProviderKey = "turned-off";

        // Act
        var result = await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutPaymentReleaseResult.ProviderUnavailable, result);
        Assert.Equal((PaymentAttemptState.Pending, false), (attempt.State, attempt.IsSuperseded));
    }

    /// <summary>
    /// A payment that never reached its provider before it was turned off holds nothing there, so it is set aside.
    /// </summary>
    [Fact]
    public async Task ReleaseAsync_WhenThePaymentNeverReachedItsGoneProvider_SetsItAside()
    {
        // Arrange
        var (service, attempts, _) = Create(attemptState: PaymentAttemptState.Created);
        var attempt = Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        attempt.ProviderKey = "turned-off";
        attempt.ProviderReference = null;

        // Act
        var result = await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutPaymentReleaseResult.Released, result);
        Assert.Equal((PaymentAttemptState.Canceled, true), (attempt.State, attempt.IsSuperseded));
    }

    /// <summary>
    /// A payment just begun, with no answer from its provider, may have reached it all the same: a time-out says nothing. For
    /// two minutes it is left alone, as when the buyer pays another way, so they aren't charged for it and the new total.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task ReleaseAsync_WhenAPaymentGotNoAnswerFromItsGoneProvider_WaitsTwoMinutes(int minutesAgo, bool setAside)
    {
        // Arrange
        var (service, attempts, _) = Create(attemptState: PaymentAttemptState.Created);
        var attempt = Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        attempt.ProviderKey = "turned-off";
        attempt.ProviderReference = null;
        attempt.CreatedUtc = _now.AddMinutes(-minutesAgo);

        // Act
        var result = await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(setAside ? CheckoutPaymentReleaseResult.Released : CheckoutPaymentReleaseResult.PaymentInProgress, result);
        Assert.Equal(setAside, attempt.IsSuperseded);
    }

    /// <summary>
    /// A charge that was sent and never answered may have been taken, whatever became of its provider since.
    /// </summary>
    [Fact]
    public async Task ReleaseAsync_WhenAnUnansweredChargesProviderIsGone_LeavesItAlone()
    {
        // Arrange
        var (service, attempts, _) = Create(attemptState: PaymentAttemptState.Created);
        var attempt = Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        attempt.ProviderKey = "turned-off";
        attempt.ProviderReference = null;
        attempt.IsUnanswered = true;

        // Act
        var result = await service.ReleaseAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutPaymentReleaseResult.PaymentInProgress, result);
        Assert.False(attempt.IsSuperseded);
    }

    private static (CheckoutPaymentReleaseService Service, InMemoryPaymentAttemptStore Attempts, CancelRecordingProvider Provider) Create(
        PaymentStatus verification = PaymentStatus.Unknown,
        bool cancelSucceeds = true,
        PaymentAttemptState? attemptState = PaymentAttemptState.Pending,
        bool defersPayment = false)
    {
        var attempts = new InMemoryPaymentAttemptStore();

        if (attemptState is { } state)
        {
            attempts.CreateAsync(new PaymentAttempt
            {
                ItemId = "attempt-1",
                SessionId = "session-1",
                ProviderKey = ProviderKey,
                ObligationId = CheckoutObligations.OneTime,
                ExpectedAmount = 30m,
                Currency = "USD",
                State = state,
                ProviderReference = "pi_1",
            }).AsTask().GetAwaiter().GetResult();
        }

        var sessionStore = new InMemoryCheckoutSessionStore();
        sessionStore.Seed(new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.AwaitingProvider, Currency = "USD" });

        var provider = new CancelRecordingProvider(verification, cancelSucceeds) { Capabilities = { DefersPayment = defersPayment } };
        var resolver = new Mock<ICheckoutPaymentProviderResolver>();
        resolver.Setup(r => r.GetProvider(ProviderKey)).Returns(provider);

        var distributedLock = new Mock<IDistributedLock>();
        distributedLock
            .Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((Mock.Of<ILocker>(), true));

        var service = new CheckoutPaymentReleaseService(
            sessionStore,
            attempts,
            resolver.Object,
            distributedLock.Object,
            new Mock<ISession>().Object,
            new TestClock(_now),
            NullLogger<CheckoutPaymentReleaseService>.Instance);

        return (service, attempts, provider);
    }

    private sealed class CancelRecordingProvider : ICheckoutPaymentProvider
    {
        private readonly PaymentStatus _verification;
        private readonly bool _cancelSucceeds;

        public CancelRecordingProvider(PaymentStatus verification, bool cancelSucceeds)
        {
            _verification = verification;
            _cancelSucceeds = cancelSucceeds;
        }

        public int CancelCalls { get; private set; }

        public Func<CancelPaymentContext, PaymentCancelResult> OnCancel { get; set; }

        public string Key => ProviderKey;

        public string DisplayName => ProviderKey;

        public PaymentProviderCapabilities Capabilities { get; init; } = new() { SupportsOneTimePayments = true };

        public Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(PaymentBeginResult.Success("ref"));

        public Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(new PaymentVerificationResult { Status = _verification, TransactionId = _verification == PaymentStatus.Succeeded ? "txn" : null });

        public Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
        {
            CancelCalls++;

            if (OnCancel is not null)
            {
                return Task.FromResult(OnCancel(context));
            }

            return Task.FromResult(_cancelSucceeds ? PaymentCancelResult.Success() : PaymentCancelResult.Failure("processing"));
        }
    }
}
