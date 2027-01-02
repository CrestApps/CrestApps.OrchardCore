using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Transactions.Core.Services;

/// <summary>
/// The default <see cref="IRestoredPaymentRecorder"/>. It writes the payment attempt again as it ended, and settles the
/// transaction with it like a checkout does, so refunds and receipts of the payment work as well.
/// </summary>
public sealed class RestoredPaymentRecorder : IRestoredPaymentRecorder
{
    private readonly ITransactionManager _transactions;
    private readonly ITransactionSettlementService _settlement;
    private readonly IEnumerable<IPaymentAttemptStore> _attempts;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestoredPaymentRecorder"/> class.
    /// </summary>
    /// <param name="transactions">The transactions.</param>
    /// <param name="settlement">Applies the payment.</param>
    /// <param name="attempts">The payment attempts, when the site takes payments.</param>
    public RestoredPaymentRecorder(
        ITransactionManager transactions,
        ITransactionSettlementService settlement,
        IEnumerable<IPaymentAttemptStore> attempts)
    {
        _transactions = transactions;
        _settlement = settlement;
        _attempts = attempts;
    }

    /// <inheritdoc/>
    public async Task<bool> RecordAsync(RestoredPayment payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);

        if (_attempts.LastOrDefault() is not { } attempts || string.IsNullOrEmpty(payment.PaymentAttemptId))
        {
            return false;
        }

        if (await attempts.FindByIdAsync(payment.PaymentAttemptId, cancellationToken) is not null)
        {
            // It began before the moment. What looks after open payments asks the provider how it ended.
            return true;
        }

        if (!string.Equals(payment.ReferenceType, TransactionsConstants.ReferenceTypes.Transaction, StringComparison.OrdinalIgnoreCase) ||
            await _transactions.FindByIdAsync(payment.ReferenceId, cancellationToken) is not { } transaction)
        {
            return false;
        }

        var attempt = new PaymentAttempt
        {
            ItemId = payment.PaymentAttemptId,
            SessionId = payment.SessionId,
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transaction.ItemId,
            ProviderKey = payment.ProviderKey,
            ProviderReference = payment.ProviderReference,
            TransactionId = payment.ProviderReference,
            GatewayMode = payment.GatewayMode,
            ExpectedAmount = payment.Amount,
            ConfirmedAmount = payment.Amount,
            Currency = payment.Currency,
            IsOffSession = payment.IsOffSession,
            State = PaymentAttemptState.Succeeded,
            CreatedUtc = payment.PaidUtc,
            UpdatedUtc = payment.PaidUtc,
        };
        await attempts.CreateAsync(attempt, cancellationToken);

        // When it can't be applied, such as in another currency, the next charge finds the attempt and doesn't take the
        // money again.
        await _settlement.ApplyAsync(transaction, [attempt], payment.SessionId, cancellationToken);

        return true;
    }
}
