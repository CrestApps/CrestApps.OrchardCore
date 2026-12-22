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
    /// Returns which numbers the account has now. A saved time keeps whole seconds, so an account that was just added and
    /// the same account read again give the same answer.
    /// </summary>
    /// <param name="account">The account.</param>
    internal static long VersionOf(BankAccount account)
        => VersionOf(account, account.NumberChangedUtc);

    /// <summary>
    /// Returns the numbers the account has now and those it had before each correction by its bank.
    /// </summary>
    /// <param name="account">The account.</param>
    internal static IEnumerable<long> GetVersions(BankAccount account)
        => account.Corrections.Select(correction => correction.PreviousChangedUtc)
            .Append(account.NumberChangedUtc)
            .Select(changedUtc => VersionOf(account, changedUtc));

    private static long VersionOf(BankAccount account, DateTime? changedUtc)
    {
        var ticks = (changedUtc ?? account.CreatedUtc).Ticks;

        return ticks - (ticks % TimeSpan.TicksPerSecond);
    }
}
