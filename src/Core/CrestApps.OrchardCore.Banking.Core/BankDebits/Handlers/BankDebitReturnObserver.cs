using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;

/// <summary>
/// Ends what a return says is no longer good: the authorization after a debit the customer did not allow, and the account
/// after one that can't be debited. New debits are refused from the moment the return is saved, before this runs.
/// </summary>
public sealed class BankDebitReturnObserver : IBankDebitObserver
{
    private readonly IPaymentAuthorizationService _authorizations;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IBankAccountService _bankAccountService;
    private readonly IBankDebitService _debits;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitReturnObserver"/> class.
    /// </summary>
    /// <param name="authorizations">The payment authorizations.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="bankAccountService">Changes the state of accounts.</param>
    /// <param name="debits">The debits.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitReturnObserver(
        IPaymentAuthorizationService authorizations,
        IBankAccountManager bankAccounts,
        IBankAccountService bankAccountService,
        IBankDebitService debits,
        IStringLocalizer<BankDebitReturnObserver> stringLocalizer)
    {
        _authorizations = authorizations;
        _bankAccounts = bankAccounts;
        _bankAccountService = bankAccountService;
        _debits = debits;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task OnChangedAsync(BankDebitChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var debit = change.Debit;

        // One that never reached the bank no longer counts on its authorization. One the bank returned does.
        if (change.Kind == BankDebitChangeKind.Canceled)
        {
            await _authorizations.ReleaseAsync(debit.AuthorizationId, BankDebitChargeKeys.Of(debit.IdempotencyKey), cancellationToken);

            return;
        }

        // One that ended while it waited to be presented again ended for another reason than the bank's code.
        if (change.Kind != BankDebitChangeKind.Returned || string.IsNullOrEmpty(debit.Current?.ReturnCode))
        {
            return;
        }

        if (debit.Failure == BankDebitFailure.AuthorizationRevoked)
        {
            await _authorizations.RevokeAsync(new PaymentAuthorizationRevoke
            {
                AuthorizationId = debit.AuthorizationId,
                Reason = S["The bank returned a debit as not authorized ({0}).", debit.ReturnCode],
            }, cancellationToken);
            await _debits.StopAsync(debit.BankAccountId, debit.AuthorizationId, cancellationToken);
        }
        else if (debit.Failure == BankDebitFailure.AccountUnusable
            && await _bankAccounts.FindByIdAsync(debit.BankAccountId, cancellationToken) is { Status: BankAccountStatus.Verified } account
            && !(account.NumberChangedUtc > (debit.Current.BatchedUtc ?? debit.CreatedUtc))
            && !(account.VerifiedUtc > debit.EndedUtc))
        {
            // Saved with the work, and heard of by the observer of accounts, which stops the other debits.
            await _bankAccountService.ChangeStatusAsync(account, BankAccountStatus.Failed, debit.ReturnCode, account.VerificationMethod, cancellationToken);
        }
    }
}
