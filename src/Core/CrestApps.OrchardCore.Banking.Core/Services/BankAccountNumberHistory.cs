using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.Core.Services;

/// <summary>
/// Tells a correction by the account's own bank from other numbers a person entered. After a correction it is still the
/// account that was checked and signed for; after a person's change nobody knows.
/// </summary>
public static class BankAccountNumberHistory
{
    /// <summary>
    /// Returns whether a person entered other numbers after a moment.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="sinceUtc">The moment.</param>
    public static bool WasReplacedSince(BankAccount account, DateTime sinceUtc)
    {
        ArgumentNullException.ThrowIfNull(account);

        return (account.Corrections.Count > 0 ? account.Corrections[0].PreviousChangedUtc : account.NumberChangedUtc) > sinceUtc;
    }

    /// <summary>
    /// Returns whether the bank corrected the account after a moment.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="sinceUtc">The moment.</param>
    public static bool WasCorrectedSince(BankAccount account, DateTime sinceUtc)
    {
        ArgumentNullException.ThrowIfNull(account);

        return account.Corrections.Any(correction => correction.CorrectedUtc > sinceUtc);
    }

    /// <summary>
    /// Returns the last digits the account had at a moment. They are only sure when no person replaced the numbers since.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="atUtc">The moment.</param>
    public static string LastDigitsAt(BankAccount account, DateTime atUtc)
    {
        ArgumentNullException.ThrowIfNull(account);

        return account.Corrections.FirstOrDefault(correction => correction.CorrectedUtc > atUtc) is { } next
            ? next.PreviousLastDigits
            : BankAccountNumbers.LastDigits(account);
    }

    /// <summary>
    /// Returns when the numbers a check was made for were entered: the numbers of now, and those the bank corrected into them.
    /// </summary>
    /// <param name="account">The account.</param>
    internal static IEnumerable<DateTime> GetVersions(BankAccount account)
        => account.Corrections.Select(correction => correction.PreviousChangedUtc)
            .Append(account.NumberChangedUtc)
            .Select(changedUtc => changedUtc ?? account.CreatedUtc);
}
