using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// A payment taken after the moment a site was restored to is put back on what it paid, so it isn't charged again.
/// </summary>
public sealed class RestoredPaymentRecorderTests
{
    private static readonly DateTime _now = new(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc);

    private readonly Dictionary<string, PaymentAttempt> _attempts = new(StringComparer.Ordinal);

    private readonly Transaction _transaction = new()
    {
        ItemId = "transaction-1",
        Currency = "USD",
        Amount = 99.5m,
        TotalAmount = 99.5m,
        Status = TransactionStatus.Outstanding,
        DueUtc = _now.AddDays(-1),
        AutoCharge = new TransactionAutoCharge { SavedPaymentMethodId = "card-1", NextAttemptUtc = _now.AddDays(-1) },
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APaymentTheSiteLost_SettlesTheTransaction_Once()
    {
        // Act
        var first = await RecordAsync(Payment("transaction-1"));
        var second = await RecordAsync(Payment("transaction-1"));

        // Assert
        Assert.True(first);
        Assert.True(second);
        Assert.Equal(0m, _transaction.OutstandingAmount);
        Assert.Single(_transaction.Events, entry => entry.Type == TransactionEventType.PaymentRecorded);
        var attempt = Assert.Single(_attempts).Value;
        Assert.Equal(PaymentAttemptState.Succeeded, attempt.State);
        Assert.Equal("pi_1", attempt.ProviderReference);
        Assert.Equal("Transaction", attempt.ReferenceType);
    }

    [Theory]
    [InlineData(TransactionsConstants.ReferenceTypes.Transaction, "transaction-2")]
    [InlineData("Order", "transaction-1")]
    [InlineData(null, null)]
    public async Task APaymentForSomethingTheSiteNoLongerHas_IsReported(string referenceType, string referenceId)
    {
        // Act
        var isKnown = await RecordAsync(Payment(referenceId, referenceType));

        // Assert
        Assert.False(isKnown);
        Assert.Empty(_attempts);
        Assert.Equal(99.5m, _transaction.OutstandingAmount);
    }

    [Fact]
    public async Task APaymentThatBeganBefore_IsLeftToItsOwnAttempt()
    {
        // Arrange
        _attempts["attempt-1"] = new PaymentAttempt { ItemId = "attempt-1", State = PaymentAttemptState.Pending };

        // Act
        var isKnown = await RecordAsync(Payment("transaction-1"));

        // Assert
        Assert.True(isKnown);
        Assert.Equal(PaymentAttemptState.Pending, _attempts["attempt-1"].State);
        Assert.Equal(99.5m, _transaction.OutstandingAmount);
    }

    private static RestoredPayment Payment(string referenceId, string referenceType = TransactionsConstants.ReferenceTypes.Transaction)
        => new()
        {
            PaymentAttemptId = "attempt-1",
            SessionId = "session-1",
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            ProviderKey = "Stripe",
            ProviderReference = "pi_1",
            GatewayMode = GatewayMode.Live,
            Amount = 99.5m,
            Currency = "USD",
            IsOffSession = true,
            PaidUtc = _now.AddHours(-3),
        };

    private async Task<bool> RecordAsync(RestoredPayment payment)
    {
        var transactions = new Mock<ITransactionManager>();
        transactions
            .Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => id == _transaction.ItemId ? _transaction : null);
        var attempts = new Mock<IPaymentAttemptStore>();
        attempts
            .Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _attempts.GetValueOrDefault(id));
        attempts
            .Setup(store => store.CreateAsync(It.IsAny<PaymentAttempt>(), It.IsAny<CancellationToken>()))
            .Returns((PaymentAttempt attempt, CancellationToken _) =>
            {
                _attempts.Add(attempt.ItemId, attempt);

                return ValueTask.CompletedTask;
            });
        await using var services = new ServiceCollection().BuildServiceProvider();
        var settlement = new TransactionSettlementService(
            transactions.Object,
            services,
            new TestClock(_now),
            NullLogger<TransactionSettlementService>.Instance,
            new PassThroughStringLocalizer<TransactionSettlementService>());

        return await new RestoredPaymentRecorder(transactions.Object, settlement, [attempts.Object]).RecordAsync(payment, Token);
    }
}
