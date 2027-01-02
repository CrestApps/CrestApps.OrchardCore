using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Transactions.AI;

/// <summary>
/// Says which money a refund, a settled refund or a payment with store credit moves, before a person approves it.
/// </summary>
internal sealed class PaymentCallDescriber : IAIToolCallDescriber
{
    private readonly ITransactionManager _transactions;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentCallDescriber"/> class.
    /// </summary>
    /// <param name="transactions">The transactions.</param>
    /// <param name="localClock">The user's or the site's time zone.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PaymentCallDescriber(
        ITransactionManager transactions,
        ILocalClock localClock,
        IStringLocalizer<PaymentCallDescriber> stringLocalizer)
    {
        _transactions = transactions;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
        => toolName switch
        {
            RefundPaymentTool.TheName => await DescribeRefundAsync(arguments, cancellationToken),
            ResolveRefundTool.TheName => await DescribeSettledRefundAsync(arguments, cancellationToken),
            ApplyTransactionCreditTool.TheName => await DescribeCreditAsync(arguments, cancellationToken),
            _ => null,
        };

    private async Task<string> DescribeRefundAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = AIModuleTools.ReadString(arguments, "paymentId");
        var payment = id is null ? null : await arguments.Services.GetRequiredService<IPaymentAttemptStore>().FindByIdAsync(id, cancellationToken);

        if (payment is null)
        {
            return S["This will be refused: no payment has the id '{0}'.", id];
        }

        var (refunded, _) = await PaymentLedgerAIToolBase.GetRefundedAsync(arguments.Services.GetRequiredService<IPaymentRefundStore>(), payment, cancellationToken);
        var remaining = PaymentLedgerAIToolBase.Settled(payment) - refunded;

        if (!AIModuleTools.TryReadDecimal(arguments, "amount", out var amount) || amount is not > 0m || amount > remaining ||
            !string.Equals(AIModuleTools.ReadString(arguments, "currency"), payment.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return S["This will be refused: {0} of this payment can still be refunded, and the amount given does not fit that.", AIToolCallText.Money(Math.Max(0m, remaining), payment.Currency)];
        }

        if ((AIModuleTools.TryReadBool(arguments, "refundAll", out var all) && all == true) != (amount.Value == remaining))
        {
            return S["This will be refused: {0} is everything that can still be refunded, and the amount and what the call says about it don't agree.", AIToolCallText.Money(remaining, payment.Currency)];
        }

        return S["Refund {0} of the payment of {1} made on {2}, through the payment provider. This can't be undone.", AIToolCallText.Money(amount.Value, payment.Currency), AIToolCallText.Money(PaymentLedgerAIToolBase.Settled(payment), payment.Currency), await AIToolCallText.LocalTimeAsync(_localClock, payment.CreatedUtc)];
    }

    private async Task<string> DescribeSettledRefundAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = AIModuleTools.ReadString(arguments, "refundId");

        if (id is null || await arguments.Services.GetRequiredService<IPaymentRefundStore>().FindByIdAsync(id, cancellationToken) is not { } refund)
        {
            return S["This will be refused: no refund has the id '{0}'.", id];
        }

        return refund.Status == RefundStatus.PendingManualReview
            ? S["Mark the refund of {0} as paid back by hand, with the reference '{1}'. The site moves no money.", AIToolCallText.Money(refund.RefundGrossAmount, refund.Currency), AIModuleTools.ReadString(arguments, "reference")]
            : S["This will be refused: the refund of {0} doesn't wait to be settled by hand.", AIToolCallText.Money(refund.RefundGrossAmount, refund.Currency)];
    }

    private async Task<string> DescribeCreditAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = AIModuleTools.ReadString(arguments, "transactionId");

        if (id is null || await _transactions.FindByIdAsync(id, cancellationToken) is not { } transaction)
        {
            return S["This will be refused: no transaction has the id '{0}'.", id];
        }

        var owed = transaction.OutstandingAmount;

        if (!AIModuleTools.TryReadDecimal(arguments, "amount", out var amount) || amount is not > 0m || amount > owed ||
            !string.Equals(AIModuleTools.ReadString(arguments, "currency"), transaction.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return S["This will be refused: '{0}' still owes {1}, and the amount given does not fit that.", transaction.Title, AIToolCallText.Money(owed, transaction.Currency)];
        }

        if ((AIModuleTools.TryReadBool(arguments, "entireBalance", out var all) && all == true) != (amount.Value == owed))
        {
            return S["This will be refused: {0} is everything '{1}' still owes, and the amount and what the call says about it don't agree.", AIToolCallText.Money(owed, transaction.Currency), transaction.Title];
        }

        return S["Pay {0} of '{1}' with the customer's store credit. It then still owes {2}.", AIToolCallText.Money(amount.Value, transaction.Currency), transaction.Title, AIToolCallText.Money(owed - amount.Value, transaction.Currency)];
    }
}
