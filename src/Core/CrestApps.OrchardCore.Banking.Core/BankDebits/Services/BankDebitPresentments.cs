using System.Globalization;
using CrestApps.OrchardCore.Banking.BankDebits.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Names the times a debit is presented: the first by the debit itself, the others with a number.
/// </summary>
internal static class BankDebitPresentments
{
    /// <summary>
    /// Names the next time a debit is presented.
    /// </summary>
    /// <param name="debit">The debit.</param>
    public static string NextOwnerId(BankDebit debit)
        => string.Create(CultureInfo.InvariantCulture, $"{debit.ItemId}-{debit.Presentments.Count + 1}");

    /// <summary>
    /// Returns the debit an entry of a bank file belongs to.
    /// </summary>
    /// <param name="ownerId">The owner of the entry.</param>
    public static string DebitIdOf(string ownerId)
    {
        var separator = ownerId?.IndexOf('-') ?? -1;

        return separator < 0 ? ownerId : ownerId[..separator];
    }
}
