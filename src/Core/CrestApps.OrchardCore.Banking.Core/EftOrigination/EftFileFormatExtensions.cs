using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Core;

/// <summary>
/// Which bank accounts a format reaches.
/// </summary>
public static class EftFileFormatExtensions
{
    /// <summary>
    /// Returns whether a format's files reach an account, by its country and currency.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="account">The account.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public static bool Reaches(this IEftFileFormat format, BankAccount account)
    {
        ArgumentNullException.ThrowIfNull(format);

        return account is not null
            && format.Countries.Contains(account.Country, StringComparer.OrdinalIgnoreCase)
            && format.Currencies.Contains(account.Currency, StringComparer.OrdinalIgnoreCase);
    }
}
