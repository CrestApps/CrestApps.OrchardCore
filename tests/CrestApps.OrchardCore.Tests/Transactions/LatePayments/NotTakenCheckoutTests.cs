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
        var engine = Engine(afterwards);
        engine.Setup(value => value.CloseUnpaidAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Canceled });
        var commands = Commands(engine, out _);

        // Act
        var result = await commands.ConfirmPaymentNotTakenAsync("transaction-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        engine.Verify(value => value.CloseUnpaidAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()), closes ? Times.Once() : Times.Never());
    }

    /// <summary>
    /// The buyer may be making another payment of the same checkout just now, such as at their bank. Closing the checkout would
    /// cancel it under their hands, so the checkout is left to what becomes of that one.
    /// </summary>
    [Fact]
    public async Task TheCheckout_IsLeftAlone_WhileAnotherPaymentOfItIsOpen()
    {
        // Arrange
        var engine = Engine(CheckoutCompletionStatus.Pending);
        var other = new PaymentAttempt { ItemId = "attempt-2", SessionId = "session-1", State = PaymentAttemptState.Pending, ProviderReference = "pi_2", Currency = "USD", ExpectedAmount = 100m, CreatedUtc = _now.AddMinutes(-1) };
        var commands = Commands(engine, out _, other);

        // Act
        var result = await commands.ConfirmPaymentNotTakenAsync("transaction-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        engine.Verify(value => value.CloseUnpaidAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// The payment is closed by then. A checkout that can't be closed ends when it expires, and doesn't keep the transaction
    /// from saying who closed the payment, which no later try would add.
    /// </summary>
    [Fact]
    public async Task ACheckoutThatCantBeClosed_StillLeavesTheNoteOnTheTransaction()
    {
        // Arrange
        var engine = Engine(CheckoutCompletionStatus.Blocked);
        engine.Setup(value => value.CloseUnpaidAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("What the checkout took couldn't be recorded."));
        var commands = Commands(engine, out var transaction);

        // Act
        var result = await commands.ConfirmPaymentNotTakenAsync("transaction-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Contains(transaction.Events, entry => entry.Type == TransactionEventType.Note && entry.PaymentAttemptId == "attempt-1");
    }

    // The engine doesn't know what became of the payment, and says how its checkout stands once a person closed it.
    private static Mock<ICheckoutEngine> Engine(CheckoutCompletionStatus afterwards)
    {
        var engine = new Mock<ICheckoutEngine>();
        engine.SetupSequence(value => value.TryCompleteAsync("session-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending })
            .ReturnsAsync(new CheckoutCompletionResult { Status = afterwards });

        return engine;
    }

    private static DefaultTransactionCommandService Commands(Mock<ICheckoutEngine> engine, out Transaction transaction, params PaymentAttempt[] others)
    {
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

        var inFlight = new Mock<IPaymentsInFlight>();
        inFlight.Setup(value => value.FindAsync("transaction-1", It.IsAny<CancellationToken>())).ReturnsAsync(attempt);

        transaction = new Transaction { ItemId = "transaction-1", Currency = "USD", TotalAmount = 100m, Status = TransactionStatus.Outstanding };

        return TransactionCommandServiceFactory.Create(
            TransactionManagerFactory.Create(new FakeTransactionStore(transaction)),
            new TestClock(_now),
            new ServiceCollection()
                .AddSingleton<IPaymentAttemptStore>(new InMemoryPaymentAttemptStore([attempt, .. others]))
                .AddSingleton(engine.Object)
                .AddSingleton(inFlight.Object)
                .BuildServiceProvider());
    }
}
