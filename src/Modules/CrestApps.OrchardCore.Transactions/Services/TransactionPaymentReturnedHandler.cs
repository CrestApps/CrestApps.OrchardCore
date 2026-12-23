using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Takes a returned payment back on every transaction it paid. It throws when a transaction could not be changed, so the
/// return is posted again: each transaction takes a payment back once.
/// </summary>
public sealed class TransactionPaymentReturnedHandler : PaymentEventBase
{
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="TransactionPaymentReturnedHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider the ledger services are resolved from when a payment is returned;
    /// every payment event of a provider creates this handler.</param>
    public TransactionPaymentReturnedHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc/>
    public override async Task PaymentReturnedAsync(PaymentReturnedContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.IsNullOrEmpty(context.PaymentAttemptId) ||
            await _serviceProvider.GetRequiredService<IPaymentAttemptStore>().FindByIdAsync(context.PaymentAttemptId, cancellationToken) is not { } attempt)
        {
            return;
        }

        var commands = _serviceProvider.GetRequiredService<ITransactionCommandService>();

        foreach (var transactionId in await ListTransactionsAsync(attempt, cancellationToken))
        {
            var result = await commands.RecordPaymentReturnAsync(transactionId, attempt.ItemId, context.ReasonCode, context.Reason, cancellationToken);

            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"The return of payment attempt '{attempt.ItemId}' could not be posted on transaction '{transactionId}': {string.Join(" ", result.Errors)}");
            }
        }
    }

    // The transactions the payment names, and those of its checkout that recorded a share of it, such as an invoice posted
    // for the order the checkout paid.
    private async Task<IReadOnlyCollection<string>> ListTransactionsAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);

        if (SharedPaymentAttempts.PaysSeveralTransactions(attempt))
        {
            ids.UnionWith(await SharedPaymentAttempts.GetTransactionIdsAsync(_serviceProvider, attempt, cancellationToken));
        }
        else if (string.Equals(attempt.ReferenceType, TransactionsConstants.ReferenceTypes.Transaction, StringComparison.OrdinalIgnoreCase))
        {
            ids.Add(attempt.ReferenceId);
        }

        if (!string.IsNullOrEmpty(attempt.SessionId))
        {
            var ofCheckout = await _serviceProvider.GetRequiredService<ITransactionStore>().GetByCheckoutSessionAsync(attempt.SessionId, cancellationToken) ?? [];

            ids.UnionWith(ofCheckout
                .Where(transaction => SharedPaymentAttempts.GetAppliedAmount(transaction, attempt.ItemId) > 0m)
                .Select(transaction => transaction.ItemId));
        }

        return ids;
    }
}
