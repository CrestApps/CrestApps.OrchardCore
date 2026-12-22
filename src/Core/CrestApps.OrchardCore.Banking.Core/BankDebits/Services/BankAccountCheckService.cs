using System.Globalization;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.SensitiveData;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Compares the amounts an account holder saw with the small deposits that were sent.
/// </summary>
public sealed class BankAccountCheckService : IBankAccountCheckService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IBankAccountCheckStore _checks;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IBankAccountService _bankAccountService;
    private readonly ISensitiveValueProtector _protector;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankAccountCheckService"/> class.
    /// </summary>
    /// <param name="checks">The checks.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="bankAccountService">Changes the state of accounts.</param>
    /// <param name="protector">Reads the amounts.</param>
    /// <param name="locks">The locks.</param>
    /// <param name="session">The unit of work.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankAccountCheckService(
        IBankAccountCheckStore checks,
        IBankAccountManager bankAccounts,
        IBankAccountService bankAccountService,
        ISensitiveValueProtector protector,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        IStringLocalizer<BankAccountCheckService> stringLocalizer)
    {
        _checks = checks;
        _bankAccounts = bankAccounts;
        _bankAccountService = bankAccountService;
        _protector = protector;
        _locks = locks;
        _session = session;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<BankAccountCheckState> GetStateAsync(BankAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        return await _checks.FindLastAsync(account.ItemId, cancellationToken) is { } check && IsFor(check, account)
            ? new BankAccountCheckState(StatusOf(check, _clock.UtcNow), Math.Max(0, check.MaxTries - check.Tries), check.ExpiresUtc)
            : null;
    }

    /// <inheritdoc />
    public async Task<BankAccountCheckResult> ConfirmAsync(string bankAccountId, decimal first, decimal second, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(bankAccountId);

        // One try at a time, from the read to the commit, so tries sent together are counted one by one.
        var (locker, locked) = await _locks.TryAcquireLockAsync(BankDebitLockKeys.Check(bankAccountId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new BankAccountCheckResult(false, 0, S["The account is being checked. Try again in a moment."]);
        }

        await using (locker)
        {
            var now = _clock.UtcNow;
            var account = await _bankAccounts.FindByIdAsync(bankAccountId, cancellationToken);
            var check = account is null ? null : await _checks.FindLastAsync(bankAccountId, cancellationToken);

            if (check is null || !IsFor(check, account) || account.Status != BankAccountStatus.VerificationSent)
            {
                return new BankAccountCheckResult(false, 0, S["No deposits wait to be confirmed for this account."]);
            }

            switch (StatusOf(check, now))
            {
                case BankAccountCheckStatus.Sent:
                    break;
                case BankAccountCheckStatus.Sending:
                    return new BankAccountCheckResult(false, check.MaxTries - check.Tries, S["The deposits were not sent yet. They arrive one or two banking days after they are sent."]);
                case BankAccountCheckStatus.Expired:
                    return new BankAccountCheckResult(false, 0, S["The time to confirm the deposits is over. Ask for new ones."]);
                default:
                    return new BankAccountCheckResult(false, 0, S["No deposits wait to be confirmed for this account."]);
            }

            check.Tries++;

            var matches = Matches(check, first, second);
            var triesLeft = Math.Max(0, check.MaxTries - check.Tries);

            if (matches)
            {
                Close(check, BankAccountCheckStatus.Passed, now);

                // The deposits went to the numbers from before the correction, and say nothing about the new ones.
                var needsCheck = account.NeedsCheckBeforePayout && check.NumberVersion != VersionOf(account);

                if (_bankAccountService.TrySetStatus(account, BankAccountStatus.Verified, null, BankDebitsConstants.SmallDepositsVerifier))
                {
                    account.NeedsCheckBeforePayout = needsCheck;
                    await _bankAccounts.UpdateAsync(account, cancellationToken: cancellationToken);
                }
            }
            else if (triesLeft == 0)
            {
                Close(check, BankAccountCheckStatus.Failed, now);
                await _bankAccountService.ChangeStatusAsync(account, BankAccountStatus.Failed, S["The amounts of the small deposits were entered wrong too often."], BankDebitsConstants.SmallDepositsVerifier, cancellationToken);
            }

            // The try is saved before anybody hears whether it was right.
            await _checks.UpdateAsync(check, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            return matches
                ? new BankAccountCheckResult(true, triesLeft)
                : new BankAccountCheckResult(false, triesLeft, triesLeft == 0
                    ? S["The amounts don't match, and there are no tries left."]
                    : S["The amounts don't match. Check your bank statement and try again."]);
        }
    }

    /// <summary>
    /// Returns which number of an account a check is about.
    /// </summary>
    /// <param name="account">The account.</param>
    internal static long VersionOf(BankAccount account)
        => BankAccountNumberHistory.VersionOf(account);

    // Also for the numbers the bank corrected since: its correction says the deposits went to the same account.
    internal static bool IsFor(BankAccountCheck check, BankAccount account)
        => BankAccountNumberHistory.GetVersions(account).Contains(check.NumberVersion);

    /// <summary>
    /// Returns whether the deposits of a check are on their way or wait for an answer.
    /// </summary>
    /// <param name="check">The check.</param>
    /// <param name="now">The time, in UTC.</param>
    internal static bool IsUnderWay(BankAccountCheck check, DateTime now)
        => StatusOf(check, now) is BankAccountCheckStatus.Sending or BankAccountCheckStatus.Sent;

    /// <summary>
    /// Returns what a deposit is made for, which is unique per check and deposit.
    /// </summary>
    /// <param name="check">The check.</param>
    /// <param name="index">The place of the deposit.</param>
    internal static string SourceIdOf(BankAccountCheck check, int index)
        => string.Create(CultureInfo.InvariantCulture, $"{check.ItemId}:{index + 1}");

    /// <summary>
    /// Reads an amount.
    /// </summary>
    /// <param name="protector">Reads the amounts.</param>
    /// <param name="amount">The amount.</param>
    internal static int CentsOf(ISensitiveValueProtector protector, ProtectedValue amount)
        => int.Parse(protector.Unprotect(BankDebitsConstants.CheckAmountPurpose, amount), NumberStyles.None, CultureInfo.InvariantCulture);

    internal static void Close(BankAccountCheck check, BankAccountCheckStatus status, DateTime now)
    {
        check.Status = status;
        check.ClosedUtc = now;
    }

    private static BankAccountCheckStatus StatusOf(BankAccountCheck check, DateTime now)
        => check.Status is BankAccountCheckStatus.Sending or BankAccountCheckStatus.Sent && check.ExpiresUtc < now ? BankAccountCheckStatus.Expired : check.Status;

    // The two can come in either order.
    private bool Matches(BankAccountCheck check, decimal first, decimal second)
    {
        if (check.Amounts.Count != 2)
        {
            return false;
        }

        var sent = check.Amounts.Select(amount => (decimal)CentsOf(_protector, amount)).Order().ToArray();
        var entered = new[] { first * 100m, second * 100m }.Order().ToArray();

        return sent.SequenceEqual(entered);
    }
}
