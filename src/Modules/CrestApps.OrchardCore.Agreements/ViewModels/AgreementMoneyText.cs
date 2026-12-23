using CrestApps.OrchardCore.Agreements.Core.Services;
using Microsoft.AspNetCore.Mvc.Localization;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// Writes an agreement's amounts of money on its editor's cards.
/// </summary>
internal static class AgreementMoneyText
{
    /// <summary>
    /// Writes an amount with its currency, or says that the agreement has none.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <param name="currency">The agreement's currency.</param>
    /// <param name="T">The view's texts.</param>
    /// <returns>The text.</returns>
    public static string Of(decimal amount, string currency, IHtmlLocalizer T)
        => string.IsNullOrEmpty(currency)
            ? T.GetString("{0} (no currency)", AgreementCurrencyRules.Format(amount, null)).Value
            : AgreementCurrencyRules.Format(amount, currency);
}
