using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Says whether money may be taken from an account now. The same questions are asked when a debit is made, when it goes in
/// a bank file, and while that file is still here.
/// </summary>
public sealed class BankDebitRules
{
    // The Nacha rules let a returned debit be presented again within this many days of the first time.
    private const int RepresentmentWindowDays = 180;

    private readonly IBankDebitStore _store;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IPaymentAuthorizationService _authorizations;
    private readonly IEnumerable<IBankRoutingValidator> _routingValidators;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitRules"/> class.
    /// </summary>
    /// <param name="store">The debits.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="authorizations">The payment authorizations.</param>
    /// <param name="routingValidators">The routing number checks.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitRules(
        IBankDebitStore store,
        IBankAccountManager bankAccounts,
        IPaymentAuthorizationService authorizations,
        IEnumerable<IBankRoutingValidator> routingValidators,
        IStringLocalizer<BankDebitRules> stringLocalizer)
    {
        _store = store;
        _bankAccounts = bankAccounts;
        _authorizations = authorizations;
        _routingValidators = routingValidators;
        S = stringLocalizer;
    }

    /// <summary>
    /// Checks the account alone.
    /// </summary>
    /// <param name="account">The account.</param>
    public BankDebitVerdict CheckAccount(BankAccount account)
    {
        if (account is null)
        {
            return Unusable(S["The bank account no longer exists."]);
        }

        if (account.Status != BankAccountStatus.Verified)
        {
            return Unusable(S["The bank account is not verified."]);
        }

        if (!BankAccountNumbers.HasNumbers(account) || !BankAccountKinds.IsDeposit(account.Kind) || !AchRoutingNumbers.IsValid(_routingValidators, account.RoutingNumber))
        {
            return Unusable(S["Only a checking or savings account at a bank in the United States can be debited."]);
        }

        if (!string.Equals(account.Currency, BankDebitsConstants.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return Unusable(S["Only an account in US dollars can be debited."]);
        }

        return BankDebitVerdict.Allowed;
    }

    /// <summary>
    /// Checks a debit that was made: its account, its authorization, and what the bank said about earlier debits.
    /// </summary>
    /// <param name="debit">The debit.</param>
    /// <param name="effectiveDate">The day the money would move, or <see langword="null"/> when that is settled.</param>
    /// <param name="today">Today on the site.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<BankDebitVerdict> CheckAsync(BankDebit debit, DateOnly? effectiveDate, DateOnly today, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(debit);

        var account = string.IsNullOrEmpty(debit.BankAccountId) ? null : await _bankAccounts.FindByIdAsync(debit.BankAccountId, cancellationToken);
        var verdict = CheckAccount(account);

        if (!verdict.IsAllowed)
        {
            return verdict;
        }

        var authorization = await _authorizations.FindAsync(debit.AuthorizationId, cancellationToken);

        verdict = await CheckAuthorizationAsync(account, authorization, effectiveDate, today, cancellationToken);

        if (!verdict.IsAllowed)
        {
            return verdict;
        }

        var first = debit.Presentments.Count > 1 ? debit.Presentments[0].EffectiveDate : null;

        return first is { } day && effectiveDate > day.AddDays(RepresentmentWindowDays)
            ? new BankDebitVerdict(S["It is too late to present the debit again."], BankDebitFailure.InsufficientFunds)
            : BankDebitVerdict.Allowed;
    }

    /// <summary>
    /// Checks an authorization for an account that passed <see cref="CheckAccount"/>.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="authorization">The authorization.</param>
    /// <param name="effectiveDate">The day the money would move, or <see langword="null"/> when that is settled.</param>
    /// <param name="today">Today on the site.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<BankDebitVerdict> CheckAuthorizationAsync(BankAccount account, PaymentAuthorization authorization, DateOnly? effectiveDate, DateOnly today, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (authorization is not { GrantedUtc: { } granted } || authorization.Rail != PaymentAuthorizationsConstants.Rails.BankDebit)
        {
            return Unauthorized();
        }

        // An authorization that ran out covers what is already in a bank file for a day it still covered.
        var status = authorization.GetStatus(today);

        if (status != PaymentAuthorizationStatus.Active && !(status == PaymentAuthorizationStatus.Expired && effectiveDate is null))
        {
            return Unauthorized();
        }

        if (effectiveDate is { } day && (authorization.Scope?.EndDate < day || authorization.Scope?.StartDate > day))
        {
            return new BankDebitVerdict(S["The authorization does not cover the day the money would move."], BankDebitFailure.AuthorizationRevoked);
        }

        // The account holder authorized the numbers they saw. Also after the bank corrected them, the account is checked and
        // authorized again.
        if (account.NumberChangedUtc > granted)
        {
            return new BankDebitVerdict(S["The bank account's numbers changed after the authorization was signed. A new authorization is needed."], BankDebitFailure.AuthorizationRevoked);
        }

        // Staff can type the reference and the digits of a payment method by hand. The account holder signed for the digits,
        // so a reference to another of their accounts takes nothing from it.
        if (!string.Equals(authorization.Last4 ?? string.Empty, BankAccountNumbers.LastDigits(account) ?? string.Empty, StringComparison.Ordinal))
        {
            return new BankDebitVerdict(
                S["Authorization {0} names another bank account than the one it is linked to. It has to be corrected before anything is collected.", authorization.ItemId],
                BankDebitFailure.AuthorizationMismatch,
                authorization.ItemId);
        }

        // Read from the returns themselves, in this unit of work, so a debit stops the moment a return is saved, however
        // long it takes until the authorization is revoked and the account failed.
        foreach (var returned in await _store.ListStoppingAsync(account.ItemId, authorization.ItemId, cancellationToken))
        {
            if (returned.Failure == BankDebitFailure.AuthorizationRevoked && (returned.AuthorizationId == authorization.ItemId || returned.EndedUtc >= granted))
            {
                return Unauthorized();
            }

            if (returned.Failure == BankDebitFailure.AccountUnusable && returned.BankAccountId == account.ItemId && !(account.VerifiedUtc > returned.EndedUtc))
            {
                return Unusable(S["The bank returned an earlier debit because the account can't be debited."]);
            }
        }

        return BankDebitVerdict.Allowed;
    }

    /// <summary>
    /// Finds the active authorization that covers a debit, without counting the debit on it.
    /// </summary>
    /// <param name="debit">The debit.</param>
    /// <param name="payers">Who can have given it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<PaymentAuthorization> FindAuthorizationAsync(BankDebit debit, IEnumerable<PartyRef> payers, CancellationToken cancellationToken = default)
    {
        foreach (var payer in payers)
        {
            if (await _authorizations.GetActiveForAsync(Query(debit, payer), cancellationToken) is { } authorization)
            {
                return authorization;
            }
        }

        return null;
    }

    /// <summary>
    /// Describes a debit to Payment Authorizations.
    /// </summary>
    /// <param name="debit">The debit.</param>
    /// <param name="payer">Who gave the authorization.</param>
    internal static PaymentAuthorizationQuery Query(BankDebit debit, PartyRef payer)
        => new()
        {
            Payer = payer,
            Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
            MethodReference = debit.MethodReference,
            Sources = [.. debit.CoveredBy],
            Amount = debit.Amount,
            Currency = debit.Currency,
        };

    internal BankDebitVerdict Unauthorized()
        => new(S["No active authorization covers this debit."], BankDebitFailure.AuthorizationRevoked);

    private static BankDebitVerdict Unusable(string reason)
        => new(reason, BankDebitFailure.AccountUnusable);
}
