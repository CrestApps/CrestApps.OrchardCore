using CrestApps.OrchardCore.Banking.Checks.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;

namespace CrestApps.OrchardCore.Banking.Checks.Core.Services;

/// <summary>
/// What happened when the next check number of a bank account was set.
/// </summary>
public enum CheckNextNumberOutcome
{
    /// <summary>
    /// The next check of the account gets the number.
    /// </summary>
    Set,

    /// <summary>
    /// The account is not one of the business's own bank accounts, or it doesn't exist.
    /// </summary>
    NotABusinessAccount,

    /// <summary>
    /// The number is less than 1.
    /// </summary>
    InvalidNumber,

    /// <summary>
    /// A check of the account already has the number or a later one.
    /// </summary>
    NumberUsed,
}

/// <summary>
/// Sets the number the next check of a bank account gets, as Banking › Checks › Next Check Number does: only for one of
/// the business's own accounts, and never to a number a check already has.
/// </summary>
public static class CheckNextNumbers
{
    /// <summary>
    /// Sets the next check number of a bank account.
    /// </summary>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="checks">The check service.</param>
    /// <param name="bankAccountId">The bank account.</param>
    /// <param name="next">The number of the next check.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What happened, and the account when it is one of the business's.</returns>
    public static async Task<(CheckNextNumberOutcome Outcome, BankAccount Account)> SetAsync(IBankAccountManager bankAccounts, ICheckService checks, string bankAccountId, long next, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bankAccounts);
        ArgumentNullException.ThrowIfNull(checks);

        var account = string.IsNullOrEmpty(bankAccountId) ? null : await bankAccounts.FindByIdAsync(bankAccountId, cancellationToken);

        if (account is null || !account.Owner.IsEmpty)
        {
            return (CheckNextNumberOutcome.NotABusinessAccount, null);
        }

        if (next < 1)
        {
            return (CheckNextNumberOutcome.InvalidNumber, account);
        }

        return await checks.SetNextNumberAsync(account.ItemId, next, cancellationToken)
            ? (CheckNextNumberOutcome.Set, account)
            : (CheckNextNumberOutcome.NumberUsed, account);
    }
}
