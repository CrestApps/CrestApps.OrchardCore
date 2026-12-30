using System.Globalization;
using CrestApps.OrchardCore.Currencies;

namespace CrestApps.OrchardCore.Banking.Disbursements.Core.Services;

/// <summary>
/// Keeps the amounts of the small deposits that check a bank account away from people: whoever knows them could verify an
/// account that isn't theirs. Everything that shows, reports, records or exports the amount of a payment asks here first.
/// </summary>
public static class AccountCheckAmounts
{
    /// <summary>
    /// The text shown instead of a hidden amount.
    /// </summary>
    public const string Mask = "•••";

    /// <summary>
    /// Returns whether the amounts of a source kind are hidden.
    /// </summary>
    /// <param name="sourceKind">The source kind of the payment, its batch or its file.</param>
    public static bool AreHidden(string sourceKind)
        => string.Equals(sourceKind, DisbursementsConstants.AccountCheckSourceKind, StringComparison.Ordinal);

    /// <summary>
    /// Returns the amount, or <see langword="null"/> when it is hidden.
    /// </summary>
    /// <param name="sourceKind">The source kind of the payment, its batch or its file.</param>
    /// <param name="amount">The amount.</param>
    public static decimal? Visible(string sourceKind, decimal? amount)
        => AreHidden(sourceKind) ? null : amount;

    /// <summary>
    /// Returns the amount as text for a page, or <see cref="Mask"/> when it is hidden.
    /// </summary>
    /// <param name="sourceKind">The source kind of the payment, its batch or its file.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="currency">The currency.</param>
    public static string Display(string sourceKind, decimal amount, string currency)
        => AreHidden(sourceKind) ? Mask : CurrencyScale.FormatForDisplay(amount, currency, CultureInfo.CurrentCulture);
}
