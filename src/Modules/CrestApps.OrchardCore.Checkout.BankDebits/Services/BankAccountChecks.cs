using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Looks after what waits for the check of a bank account: payment methods that missed a change of their account, and debits
/// that wait although nobody finishes the check.
/// </summary>
internal sealed class BankAccountChecks
{
    private const int PageSize = 100;

    // As long as a charge waits for a payment method before a person is told.
    private static readonly TimeSpan _longestCheck = TimeSpan.FromDays(7);

    private readonly IBankAccountStore _bankAccounts;
    private readonly ISavedPaymentMethodStore _store;
    private readonly BankPaymentMethods _methods;
    private readonly IBankDebitStore _debits;
    private readonly IPaymentIssueStore _issues;
    private readonly IPaymentIssueRecorder _recorder;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankAccountChecks"/> class.
    /// </summary>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="store">The payment methods of all parties.</param>
    /// <param name="methods">The payment methods that stand for bank accounts.</param>
    /// <param name="debits">The bank debits.</param>
    /// <param name="issues">Finds the issue of a debit.</param>
    /// <param name="recorder">Keeps what a person has to look at.</param>
    /// <param name="siteService">Gives the settings.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public BankAccountChecks(
        IBankAccountStore bankAccounts,
        ISavedPaymentMethodStore store,
        BankPaymentMethods methods,
        IBankDebitStore debits,
        IPaymentIssueStore issues,
        IPaymentIssueRecorder recorder,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<BankAccountChecks> stringLocalizer)
    {
        _bankAccounts = bankAccounts;
        _store = store;
        _methods = methods;
        _debits = debits;
        _issues = issues;
        _recorder = recorder;
        _siteService = siteService;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the payment methods that don't say what their bank account says, such as after this feature was off for a while.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The IDs of the payment methods.</returns>
    public async Task<IReadOnlyList<string>> ListOutdatedAsync(CancellationToken cancellationToken = default)
    {
        var ids = new List<string>();
        var keepAfterCorrection = await KeepsAfterCorrectionAsync();

        for (var page = 1; ; page++)
        {
            var methods = await _store.ListByProviderAsync(CheckoutBankDebitsConstants.ProviderKey, page, PageSize, cancellationToken);
            var accounts = await FindAccountsAsync(methods.Select(method => method.PaymentMethod.PaymentMethodReference), cancellationToken);

            ids.AddRange(methods
                .Where(method => IsOutdated(method, accounts.GetValueOrDefault(method.PaymentMethod.PaymentMethodReference), keepAfterCorrection))
                .Select(method => method.ItemId));

            if (methods.Count < PageSize)
            {
                return ids;
            }
        }
    }

    /// <summary>
    /// Brings a payment method in line with its bank account. The caller saves the session.
    /// </summary>
    /// <param name="id">The ID of the payment method.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns><see langword="true"/> when it changed.</returns>
    public async Task<bool> UpdateMethodAsync(string id, CancellationToken cancellationToken = default)
    {
        if (await _store.FindByIdAsync(id, cancellationToken) is not { Owner: var owner })
        {
            return false;
        }

        // Its owner can remove it and the account can change at the same time. Both take this lock, so both are read after it.
        await _store.LockAsync(owner, cancellationToken);

        if (await _store.FindAsync(owner, id, cancellationToken) is not { } method)
        {
            return false;
        }

        var keepAfterCorrection = await KeepsAfterCorrectionAsync();
        var account = await _bankAccounts.FindByIdAsync(method.PaymentMethod.PaymentMethodReference, cancellationToken);

        if (!IsOutdated(method, account, keepAfterCorrection))
        {
            return false;
        }

        if (!BankPaymentMethods.CanStandFor(account, owner))
        {
            await _store.RemoveAsync(owner, method.ItemId, cancellationToken);
        }
        else if (BankPaymentMethods.HasOtherNumbers(account, method, keepAfterCorrection))
        {
            await _methods.RenewAsync(account, owner, method.AddedById, cancellationToken);
        }
        else
        {
            await _methods.KeepAsync(account, owner, method.AddedById, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Tells staff about each debit that is in no bank file because the check of its account got no further for a week, once
    /// for each debit.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>How many were told now.</returns>
    public async Task<int> ReportWaitingAsync(CancellationToken cancellationToken = default)
    {
        var since = _clock.UtcNow - _longestCheck;
        var query = new BankDebitQuery { Status = BankDebitStatus.Created };
        var reported = 0;

        for (var skip = 0; ; skip += PageSize)
        {
            var (_, debits) = await _debits.ListPageAsync(query, skip, PageSize, cancellationToken);
            var accounts = await FindAccountsAsync(debits.Select(debit => debit.BankAccountId), cancellationToken);

            foreach (var debit in debits)
            {
                if (debit.Source.Kind == TransactionsConstants.RecordKind
                    && accounts.GetValueOrDefault(debit.BankAccountId ?? string.Empty) is { } account
                    && BankPaymentMethods.IsBeingChecked(account)
                    && account.StatusChangedUtc <= since
                    && await ReportAsync(debit, cancellationToken))
                {
                    reported++;
                }
            }

            if (debits.Count < PageSize)
            {
                return reported;
            }
        }
    }

    // The issue has the ID of the debit, which is what makes it one per debit, also after somebody closed it.
    private async Task<bool> ReportAsync(BankDebit debit, CancellationToken cancellationToken)
        => await _issues.FindByIdAsync(debit.ItemId, cancellationToken) is null
            && await _recorder.RecordAsync(new PaymentIssue
            {
                ItemId = debit.ItemId,
                Kind = PaymentIssueKinds.AutoChargeFailed,
                Message = S["The bank debit for {0} isn't collected, because the check of its bank account got no further for a week. Finish the check and the debit goes on by itself, or cancel it and ask the payer to pay another way.", debit.Description ?? debit.Source.Id].Value,
                ReferenceType = debit.Source.Kind,
                ReferenceId = debit.Source.Id,
                ProviderKey = CheckoutBankDebitsConstants.ProviderKey,
                ProviderReference = debit.ItemId,
                Amount = debit.Amount,
                Currency = debit.Currency,
            }, cancellationToken);

    private static bool IsOutdated(CustomerPaymentMethod method, BankAccount account, bool keepAfterCorrection)
        => !BankPaymentMethods.CanStandFor(account, method.Owner)
            || method.PaymentMethod.IsSuspended != BankPaymentMethods.IsBeingChecked(account)
            || BankPaymentMethods.HasOtherNumbers(account, method, keepAfterCorrection);

    private async Task<bool> KeepsAfterCorrectionAsync()
        => (await _siteService.GetSettingsAsync<BankDebitSettings>()).KeepAuthorizationAfterCorrection;

    private async Task<Dictionary<string, BankAccount>> FindAccountsAsync(IEnumerable<string> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        return wanted.Length == 0
            ? []
            : (await _bankAccounts.GetAsync(wanted, cancellationToken)).ToDictionary(account => account.ItemId, StringComparer.Ordinal);
    }
}
