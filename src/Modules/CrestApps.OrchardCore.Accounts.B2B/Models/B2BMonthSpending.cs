namespace CrestApps.OrchardCore.Accounts.B2B.Models;

/// <summary>
/// What an account's orders spent or committed in a calendar month.
/// </summary>
public sealed class B2BMonthSpending
{
    /// <summary>
    /// Gets what was spent or committed, in the store's currency: every amount in it, and those that could be converted.
    /// </summary>
    public decimal Amount { get; init; }

    /// <summary>
    /// Gets the amounts that couldn't be converted into the store's currency, added up for each currency. They are never part
    /// of <see cref="Amount"/>, nor compared with it.
    /// </summary>
    public IReadOnlyDictionary<string, decimal> NotConverted { get; init; } = new Dictionary<string, decimal>();
}
