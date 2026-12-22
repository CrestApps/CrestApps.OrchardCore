using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;

/// <summary>
/// Follows the small deposits of an account check: their amounts can be entered once both went to the bank, and the check
/// ends when one can't arrive. Changed in the unit of work of the deposit.
/// </summary>
public sealed class SmallDepositsObserver : IDisbursementObserver
{
    // The disbursement service asks for its observers, so it is asked for only when a deposit has to be canceled.
    private readonly IServiceProvider _serviceProvider;
    private readonly IBankAccountCheckStore _checks;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IBankAccountService _bankAccountService;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmallDepositsObserver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider.</param>
    /// <param name="checks">The checks.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="bankAccountService">Changes the state of accounts.</param>
    /// <param name="siteService">The site settings.</param>
    /// <param name="clock">The clock.</param>
    public SmallDepositsObserver(
        IServiceProvider serviceProvider,
        IBankAccountCheckStore checks,
        IBankAccountManager bankAccounts,
        IBankAccountService bankAccountService,
        ISiteService siteService,
        IClock clock)
    {
        _serviceProvider = serviceProvider;
        _checks = checks;
        _bankAccounts = bankAccounts;
        _bankAccountService = bankAccountService;
        _siteService = siteService;
        _clock = clock;
    }

    /// <inheritdoc />
    public async Task OnChangedAsync(DisbursementChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var deposit = change.Disbursement;

        if (deposit.SourceKind != DisbursementsConstants.AccountCheckSourceKind
            || deposit.SourceId?.Split(':')[0] is not { Length: > 0 } checkId
            || await _checks.FindByIdAsync(checkId, cancellationToken) is not { } check)
        {
            return;
        }

        switch (change.Kind)
        {
            case DisbursementChangeKind.Submitted when check.Status == BankAccountCheckStatus.Sending && !check.SentIds.Contains(deposit.ItemId):
                check.SentIds.Add(deposit.ItemId);

                if (check.SentIds.Count >= check.Amounts.Count)
                {
                    var settings = (await _siteService.GetSettingsAsync<BankDebitSettings>()).Normalized();

                    check.Status = BankAccountCheckStatus.Sent;
                    check.SentUtc = _clock.UtcNow;
                    check.ExpiresUtc = _clock.UtcNow.AddDays(settings.CheckDays);
                }

                await _checks.UpdateAsync(check, cancellationToken);

                break;
            case DisbursementChangeKind.Unbatched when check.SentIds.Remove(deposit.ItemId):
                if (check.Status == BankAccountCheckStatus.Sent)
                {
                    check.Status = BankAccountCheckStatus.Sending;
                    check.SentUtc = null;
                    check.ExpiresUtc = _clock.UtcNow.AddDays((await _siteService.GetSettingsAsync<BankDebitSettings>()).Normalized().CheckDays);
                }

                await _checks.UpdateAsync(check, cancellationToken);

                break;
            case DisbursementChangeKind.Returned or DisbursementChangeKind.Failed or DisbursementChangeKind.Canceled:
                await EndAsync(check, deposit, cancellationToken);

                break;
            default:
                break;
        }
    }

    private async Task EndAsync(BankAccountCheck check, Disbursement deposit, CancellationToken cancellationToken)
    {
        var wasOpen = check.Status is BankAccountCheckStatus.Sending or BankAccountCheckStatus.Sent;

        if (wasOpen || check.Status == BankAccountCheckStatus.Passed)
        {
            BankAccountCheckService.Close(check, BankAccountCheckStatus.Returned, _clock.UtcNow);
            await _checks.UpdateAsync(check, cancellationToken);
        }

        await ApplyAsync(check, deposit, wasOpen, cancellationToken);

        // Without both amounts nobody can confirm the check, so the other deposit would be a gift.
        if (wasOpen)
        {
            await SmallDeposits.CancelAsync(_serviceProvider, check, deposit.FailureReason, cancellationToken);
        }
    }

    private async Task ApplyAsync(BankAccountCheck check, Disbursement deposit, bool wasOpen, CancellationToken cancellationToken)
    {
        var account = await _bankAccounts.FindByIdAsync(check.BankAccountId, cancellationToken);

        // The deposit checked the number it was sent to. An account that passed is taken back too: its bank refused a deposit.
        if (account is null
            || !BankAccountCheckService.IsFor(check, account)
            || account.VerificationMethod != BankDebitsConstants.SmallDepositsVerifier
            || account.Status is not (BankAccountStatus.VerificationSent or BankAccountStatus.Verified))
        {
            return;
        }

        if (NachaPrenoteObserver.NeverReachedTheBank(deposit))
        {
            // The deposits of a check that was over already say nothing about the one that may run now.
            if (wasOpen && account.Status == BankAccountStatus.VerificationSent)
            {
                await _bankAccountService.ChangeStatusAsync(account, BankAccountStatus.Unverified, deposit.FailureReason, null, cancellationToken);
            }

            return;
        }

        await _bankAccountService.ChangeStatusAsync(account, BankAccountStatus.Failed, deposit.FailureCode ?? deposit.FailureReason, BankDebitsConstants.SmallDepositsVerifier, cancellationToken);
    }
}
