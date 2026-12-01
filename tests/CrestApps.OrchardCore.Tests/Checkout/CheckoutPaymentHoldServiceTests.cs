using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Locking;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// Round 4: a record one checkout holds for its payment (an order, a pay link's balance) must not be paid by a second
/// checkout while the first one's payment may still go through.
/// </summary>
public sealed class CheckoutPaymentHoldServiceTests
{
    private static readonly DateTime _now = new(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// The holder's card was declined and it retries: the retry's attempt is committed only once the provider answers, so
    /// until then only the failed attempt is on record. The begin-in-flight lock was checked only for a holder with no
    /// attempts, so a second tab took the hold in that window and both payments could go through.
    /// </summary>
    [Fact]
    public async Task AHolderRetryingAfterADecline_StillHoldsTheRecord_WhileItsBeginIsUnderWay()
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(new CheckoutSession { SessionId = "session-a", Status = CheckoutSessionStatus.Pending, Currency = "USD" });

        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            ItemId = "attempt-declined",
            SessionId = "session-a",
            ObligationId = CheckoutObligations.OneTime,
            ProviderKey = "card",
            State = PaymentAttemptState.Failed,
            CreatedUtc = _now.AddMinutes(-10),
        });

        var distributedLock = new LocalLock(NullLogger<LocalLock>.Instance);
        var holds = new CheckoutPaymentHoldService(attempts, sessions, Mock.Of<ICheckoutPaymentReleaseService>(), distributedLock, new TestClock(_now));
        var hold = new CheckoutPaymentHold { SessionId = "session-a", HeldUtc = _now.AddMinutes(-10) };

        var (locker, locked) = await distributedLock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + "session-a", TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
        Assert.True(locked);

        // Act
        bool whileBeginning;

        await using (locker)
        {
            whileBeginning = await holds.IsHeldByAnotherAsync(hold, "session-b", cancellationToken: TestContext.Current.CancellationToken);
        }

        var afterwards = await holds.IsHeldByAnotherAsync(hold, "session-b", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(whileBeginning);
        Assert.False(afterwards);
    }
}
