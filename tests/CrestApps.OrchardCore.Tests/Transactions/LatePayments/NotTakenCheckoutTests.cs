using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Transactions.LatePayments;

/// <summary>
/// The checkout of a payment that a person closed as not taken ends with it. After a payment the payer made failed, the engine
/// leaves the checkout open for another one, and a busy checkout is only looked at later, so in both cases it is closed.
/// Otherwise the buyer could start another payment of the same debt from the old page.
/// </summary>
public sealed class NotTakenCheckoutTests
{
    private static readonly DateTime _now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(CheckoutCompletionStatus.Blocked, true)]
    [InlineData(CheckoutCompletionStatus.Pending, true)]
    [InlineData(CheckoutCompletionStatus.Failed, false)]
    [InlineData(CheckoutCompletionStatus.Canceled, false)]
    public async Task TheCheckout_IsClosed_UnlessItEndedAlready(CheckoutCompletionStatus afterwards, bool closes)
    {
        // Arrange
        var attempt = new PaymentAttempt
        {
            ItemId = "attempt-1",
            SessionId = "session-1",
            State = PaymentAttemptState.Pending,
            IsUnanswered = true,
            Currency = "USD",
            ExpectedAmount = 100m,
            CreatedUtc = _now.AddHours(-3),
        };

        var engine = new Mock<ICheckoutEngine>();
        engine.SetupSequence(value => value.TryCompleteAsync("session-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending })
            .ReturnsAsync(new CheckoutCompletionResult { Status = afterwards });
        engine.Setup(value => value.CloseUnpaidAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Canceled });

        var inFlight = new Mock<IPaymentsInFlight>();
        inFlight.Setup(value => value.FindAsync("transaction-1", It.IsAny<CancellationToken>())).ReturnsAsync(attempt);

        var commands = TransactionCommandServiceFactory.Create(
            TransactionManagerFactory.Create(new FakeTransactionStore(new Transaction { ItemId = "transaction-1", Currency = "USD", TotalAmount = 100m, Status = TransactionStatus.Outstanding })),
            new TestClock(_now),
            new ServiceCollection()
                .AddSingleton<IPaymentAttemptStore>(new InMemoryPaymentAttemptStore(attempt))
                .AddSingleton(engine.Object)
                .AddSingleton(inFlight.Object)
                .BuildServiceProvider());

        // Act
        var result = await commands.ConfirmPaymentNotTakenAsync("transaction-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        engine.Verify(value => value.CloseUnpaidAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()), closes ? Times.Once() : Times.Never());
    }
}
