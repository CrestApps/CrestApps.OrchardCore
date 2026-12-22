using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Asks staff to correct an authorization that names another bank account than the one it is linked to. No debit exists then
/// that could carry the question.
/// </summary>
internal sealed class BankAuthorizationIssues
{
    private readonly IPaymentIssueStore _store;
    private readonly IPaymentIssueRecorder _recorder;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankAuthorizationIssues"/> class.
    /// </summary>
    /// <param name="store">Finds the issue of an authorization.</param>
    /// <param name="recorder">Keeps what a person has to look at.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public BankAuthorizationIssues(
        IPaymentIssueStore store,
        IPaymentIssueRecorder recorder,
        IStringLocalizer<BankAuthorizationIssues> stringLocalizer)
    {
        _store = store;
        _recorder = recorder;
        S = stringLocalizer;
    }

    /// <summary>
    /// Records the issue when a debit was refused for such an authorization, once for each authorization however often the
    /// payer tries. An issue somebody closed without correcting the authorization is opened again.
    /// </summary>
    /// <param name="request">The refused request.</param>
    /// <param name="result">The answer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task ReportAsync(BankDebitRequest request, BankDebitResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(result);

        if (result.Failure != BankDebitFailure.AuthorizationMismatch || string.IsNullOrEmpty(result.AuthorizationId))
        {
            return;
        }

        // The issue has the ID of the authorization, which is what makes it one per authorization.
        if (await _store.FindByIdAsync(result.AuthorizationId, cancellationToken) is { } known)
        {
            if (known.Status != PaymentIssueStatus.Open)
            {
                known.Status = PaymentIssueStatus.Open;
                known.ResolvedUtc = null;
                known.ResolvedBy = null;
                await _store.UpdateAsync(known, cancellationToken);
            }

            return;
        }

        await _recorder.RecordAsync(new PaymentIssue
        {
            ItemId = result.AuthorizationId,
            Kind = CheckoutBankDebitsConstants.AuthorizationMismatchIssueKind,
            Message = S["Authorization {0} shows other last digits than the bank account it is linked to, so nothing is collected with it. Revoke it and request a new one for the right account.", result.AuthorizationId].Value,
            ReferenceType = request.Source.Kind,
            ReferenceId = request.Source.Id,
            ProviderKey = CheckoutBankDebitsConstants.ProviderKey,
            ProviderReference = result.AuthorizationId,
            Amount = request.Amount,
            Currency = request.Currency,
        }, cancellationToken);
    }
}
