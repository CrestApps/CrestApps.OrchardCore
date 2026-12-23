using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Asks a person to look at a refund the bank returned after it was recorded as paid: a refund that ended stays as it is. The
/// others are told to Checkout by <see cref="BankDebitRefundsBackgroundTask"/>, because a change of a whole batch must not
/// save a refund in its middle.
/// </summary>
internal sealed class BankDebitRefundObserver : IDisbursementObserver
{
    private readonly IBankDebitStore _debits;
    private readonly IPaymentIssueRecorder _issues;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitRefundObserver"/> class.
    /// </summary>
    /// <param name="debits">Finds the debit that was refunded.</param>
    /// <param name="issues">Keeps what a person has to look at.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public BankDebitRefundObserver(
        IBankDebitStore debits,
        IPaymentIssueRecorder issues,
        IStringLocalizer<BankDebitRefundObserver> stringLocalizer)
    {
        _debits = debits;
        _issues = issues;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task OnChangedAsync(DisbursementChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var refund = change.Disbursement;

        if (refund.SourceKind != CheckoutBankDebitsConstants.RefundSourceKind ||
            change.PreviousStatus != DisbursementStatus.Settled ||
            refund.Status is not (DisbursementStatus.Returned or DisbursementStatus.Failed))
        {
            return;
        }

        var debit = await _debits.FindByIdAsync(refund.SourceId, cancellationToken);

        await _issues.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.RefundFailed,
            Message = S["The bank returned a refund that was recorded as paid. The payer did not get the money. Send it another way."].Value,
            Error = refund.FailureReason,
            ReferenceType = debit?.Source.Kind,
            ReferenceId = debit?.Source.Id,
            ProviderKey = CheckoutBankDebitsConstants.ProviderKey,
            ProviderReference = refund.ItemId,
            Amount = refund.Amount,
            Currency = refund.Currency,
        }, cancellationToken);
    }
}
