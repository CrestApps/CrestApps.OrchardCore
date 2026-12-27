using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Core;

/// <summary>
/// Which bank accounts an EFT file reaches.
/// </summary>
public static class EftBankAccounts
{
    /// <summary>
    /// The currency of the files.
    /// </summary>
    public const string Currency = "CAD";

    /// <summary>
    /// Returns whether an account is in Canada and holds Canadian dollars.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <returns><see langword="true"/> when an EFT file reaches it.</returns>
    public static bool IsCanadian(BankAccount account)
        => account is not null
            && string.Equals(account.Country, BankingConstants.Countries.Canada, StringComparison.OrdinalIgnoreCase)
            && string.Equals(account.Currency, Currency, StringComparison.OrdinalIgnoreCase);
}
